using System.IO.Compression;
using Nagi.Core;
using Nagi.GameAdapters;
using Nagi.Storage;

namespace Nagi.Server;

/// <summary>Bounded private downloads. IDs resolve through SQLite and never name arbitrary files.</summary>
internal sealed class Archive(Journal journal)
{
    private readonly SemaphoreSlim jobs = new(2);
    private readonly SemaphoreSlim inspection = new(1);

    public IResult Trace(string id, Lap? lap, CancellationToken ct)
    {
        var run = journal.Session(id);
        if (run == null) return Results.NotFound();
        if (!jobs.Wait(0)) return Results.StatusCode(429);
        try
        {
            long from = lap?.FromFrame ?? 0;
            long to = Math.Min(run.Frames - 1, lap?.ToFrame ?? long.MaxValue);
            long stride = Math.Max(1, (to - from + 1500) / 1500);
            long? start = null;
            var points = new List<double?[]>(1502);
            foreach (var chunk in journal.Read(id, Decoder.Decode, from, to))
            {
                ct.ThrowIfCancellationRequested();
                foreach (var f in chunk)
                {
                    if ((f.Sequence - from) % stride != 0 && f.Sequence != to) continue;
                    start ??= f.Raw.MonoUs;
                    var s = f.Sample.Phase == Phase.Live ? f.Sample : null;
                    points.Add([(f.Raw.MonoUs - start) / 1000000d, s?.Speed, s?.Throttle, s?.Brake, s?.Steer,
                        s?.Progress, s?.Location?.X, s?.Location?.Z, s?.Rpm, s?.Gear]);
                }
            }
            return Results.Json(new { points, stride, frames = Math.Max(0, to - from + 1) });
        }
        finally { jobs.Release(); }
    }

    public async Task<IResult> InspectAsync(string id, string action, CancellationToken ct)
    {
        if (action is not ("verify" or "reparse")) return Results.NotFound();
        if (journal.Session(id) is not { } run) return Results.NotFound();
        if (!inspection.Wait(0)) return Results.StatusCode(429);
        try { return Results.Json(await journal.InspectAsync(run, action == "reparse", Decoder.Decode, ct)); }
        finally { inspection.Release(); }
    }

    public async Task<IResult> ExportAsync(string id, string format, CancellationToken ct)
    {
        var run = journal.Session(id);
        if (run == null || format is not ("raw" or "csv" or "parquet")) return Results.NotFound();
        if (run.EndMs == null || run.Frames == 0) return Results.Conflict();
        if (!jobs.Wait(0)) return Results.StatusCode(429);
        string file = Path.Combine(journal.Root, "download-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            IEnumerable<TimedFrame[]> Read()
            {
                long frames = 0;
                foreach (var group in journal.Read(id, Decoder.Decode))
                {
                    ct.ThrowIfCancellationRequested();
                    if (group[0].Sequence != frames) throw new InvalidDataException("Gap in session");
                    frames += group.Length;
                    yield return group;
                }
                if (frames != run.Frames) throw new InvalidDataException("Incomplete export");
            }

            if (format == "parquet") await Columns.WriteAsync(file, run, Read());
            else
            {
                await using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    65536, FileOptions.Asynchronous);
                if (format == "csv") await Columns.CsvAsync(output, run, Read(), ct);
                else
                {
                    using var zip = new ZipArchive(output, ZipArchiveMode.Create, true);
                    long frames = 0;
                    foreach (var item in journal.Chunks(id))
                    {
                        ct.ThrowIfCancellationRequested();
                        string path = journal.FileFor(id, item.First);
                        await using var input = File.OpenRead(path);
                        var chunk = ChunkFile.Read(path, item.Digest);
                        if (chunk.Header.Session.Id != run.Id || chunk.Header.FirstSequence != frames ||
                            chunk.Frames.Length != item.Count) throw new InvalidDataException("Broken archive");
                        frames += item.Count;
                        var entry = zip.CreateEntry(Path.GetFileName(path), CompressionLevel.NoCompression);
                        await using var to = entry.Open();
                        await input.CopyToAsync(to, ct);
                    }
                    if (frames != run.Frames) throw new InvalidDataException("Incomplete archive");
                }
            }
            var mime = format switch
            {
                "raw" => "application/zip", "csv" => "text/csv; charset=utf-8", _ => "application/vnd.apache.parquet"
            };
            var name = "nagi-" + id + (format == "raw" ? "-private.zip" : "." + format);
            return Results.File(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose), mime, name);
        }
        catch
        {
            if (File.Exists(file)) File.Delete(file);
            throw;
        }
        finally { jobs.Release(); }
    }
}
