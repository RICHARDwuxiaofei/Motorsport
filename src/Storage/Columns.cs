using System.Globalization;
using System.Text;
using Nagi.Core;
using Parquet;
using Parquet.Schema;

namespace Nagi.Storage;

/// <summary>One projection drives Parquet and CSV. All normalized channels, including wheel arrays,
/// are individually addressable. Unavailable signals become nullable cells.</summary>
public static class Columns
{
    private abstract record Column(DataField Field)
    {
        public abstract Task Write(ParquetRowGroupWriter writer, Run run, TimedFrame[] frames);
        public abstract string Text(Run run, TimedFrame frame);
    }

    private sealed record Numeric<T>(string Name, Func<Run, TimedFrame, T?> Get)
        : Column(new DataField<T>(Name, true)) where T : struct
    {
        public override Task Write(ParquetRowGroupWriter writer, Run run, TimedFrame[] frames)
        {
            var values = new T?[frames.Length];
            for (int i = 0; i < frames.Length; i++) values[i] = Get(run, frames[i]);
            return writer.WriteAsync<T>(Field, new ReadOnlyMemory<T?>(values));
        }
        public override string Text(Run run, TimedFrame frame) =>
            Convert.ToString(Get(run, frame), CultureInfo.InvariantCulture) ?? "";
    }

    private sealed record Label(string Name, Func<Run, TimedFrame, string?> Get)
        : Column(new DataField<string>(Name, true))
    {
        public override Task Write(ParquetRowGroupWriter writer, Run run, TimedFrame[] frames) =>
            writer.WriteAsync(Field, Array.ConvertAll(frames, f => Get(run, f)!));
        public override string Text(Run run, TimedFrame frame)
        {
            var text = Get(run, frame) ?? "";
            if (text.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || text.StartsWith('\t'))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }

    private static readonly Column[] All = Build();
    private static readonly ParquetSchema Schema = new(All.Select(c => c.Field).ToArray());

    private static Column[] Build()
    {
        var result = new List<Column>
        {
            new Label("sessionId", (r,_) => r.Id), new Label("source", (r,_) => r.Source),
            new Label("mode", (r,_) => r.Mode.ToString()), new Label("game", (_,f) => f.Sample.Info.Game),
            new Label("version", (_,f) => f.Sample.Info.Version), new Label("protocol", (_,f) => f.Sample.Info.Protocol),
            new Label("car", (_,f) => f.Sample.Info.Car), new Label("carClass", (_,f) => f.Sample.Info.CarClass),
            new Label("track", (_,f) => f.Sample.Info.Track), new Label("layout", (_,f) => f.Sample.Info.Layout),
            new Label("sessionType", (_,f) => f.Sample.Info.SessionType),
            new Numeric<double>("trackLengthM", (_,f) => f.Sample.Info.TrackLengthM),
            new Numeric<long>("sequence", (_,f) => f.Sequence), new Numeric<int>("lap", (_,f) => f.Lap),
            new Numeric<long>("utcMs", (_,f) => f.Raw.UtcMs), new Numeric<long>("monoUs", (_,f) => f.Raw.MonoUs),
            new Label("phase", (_,f) => f.Sample.Phase.ToString()),
            new Numeric<double>("x", (_,f) => f.Sample.Location?.X),
            new Numeric<double>("y", (_,f) => f.Sample.Location?.Y),
            new Numeric<double>("z", (_,f) => f.Sample.Location?.Z),
            new Label("positionSource", (_,f) => f.Sample.Location?.Origin)
        };
        foreach (var p in typeof(Sample).GetProperties())
        {
            var n = char.ToLowerInvariant(p.Name[0]) + p.Name[1..];
            if (p.PropertyType == typeof(int?)) result.Add(new Numeric<int>(n, (_,f) => (int?)p.GetValue(f.Sample)));
            else if (p.PropertyType == typeof(double?)) result.Add(new Numeric<double>(n, (_,f) => (double?)p.GetValue(f.Sample)));
            else if (p.PropertyType == typeof(bool?)) result.Add(new Numeric<bool>(n, (_,f) => (bool?)p.GetValue(f.Sample)));
            else if (p.PropertyType == typeof(string)) result.Add(new Label(n, (_,f) => (string?)p.GetValue(f.Sample)));
            else if (p.PropertyType == typeof(double?[]))
            {
                string[] suffixes = n switch
                {
                    "velocity" or "localVelocity" or "angularVelocity" or "accelerationG" => ["X","Y","Z"],
                    "attitudeRad" => ["Heading","Pitch","Roll"],
                    "damage" => ["Front","Rear","Left","Right","Other"],
                    "rideHeight" => ["Front","Rear"],
                    _ => ["FL","FR","RL","RR"]
                };
                for (int j = 0; j < suffixes.Length; j++)
                {
                    int i = j;
                    result.Add(new Numeric<double>(n + suffixes[i], (_,f) =>
                        ((double?[]?)p.GetValue(f.Sample))?.ElementAtOrDefault(i)));
                }
            }
        }
        for (int j = 0; j < 3; ++j)
        {
            int i = j;
            result.Add(new Numeric<int>($"sector{i+1}Ms", (_,f) => f.Sample.SplitsMs?.ElementAtOrDefault(i)));
        }
        return result.ToArray();
    }

    public static async Task WriteAsync(string path, Run run, IEnumerable<TimedFrame[]> groups)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
            {
                await using (var writer = await ParquetWriter.CreateAsync(Schema, stream))
                {
                    foreach (var frames in groups)
                    {
                        using var rowGroup = writer.CreateRowGroup();
                        foreach (var c in All) await c.Write(rowGroup, run, frames);
                    }
                }
                stream.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static async Task CsvAsync(Stream output, Run run, IEnumerable<TimedFrame[]> groups, CancellationToken ct)
    {
        await using var w = new StreamWriter(output, new UTF8Encoding(false), 65536, true);
        await w.WriteLineAsync(string.Join(',', All.Select(c => c.Field.Name)));
        foreach (var frames in groups)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var f in frames)
                await w.WriteLineAsync(string.Join(',', All.Select(c => c.Text(run, f))));
        }
    }
}
