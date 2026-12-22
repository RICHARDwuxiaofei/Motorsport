using Nagi.Core;
using Nagi.GameAdapters;
using Nagi.Storage;

namespace Nagi.Server;

/// <summary>Validates a single recording in timestamp order. A directory must identify one session.</summary>
internal sealed class Playback : IDisposable
{
    private readonly IEnumerator<RawFrame> frames;
    private long? firstUs;
    public bool Finished { get; private set; }

    public Playback(string path)
    {
        frames = Read(path).GetEnumerator();
        if (!frames.MoveNext()) throw new InvalidDataException("Empty recording");
    }

    public Reading? Next(long elapsedUs)
    {
        if (Finished) return null;
        var frame = frames.Current;
        firstUs ??= frame.Raw.MonoUs;
        if (frame.Raw.MonoUs - firstUs > elapsedUs) return null;
        var sample = Decoder.Decode(frame.Raw);
        Finished = !frames.MoveNext();
        return new(frame.Raw, sample);
    }

    private static IEnumerable<RawFrame> Read(string path)
    {
        var paths = Directory.Exists(path) ? Directory.EnumerateFiles(path, "*.nagi").Order(StringComparer.Ordinal).ToArray()
            : [path];
        string? id = null;
        long? next = null;
        long lastUs = -1;
        foreach (string file in paths)
        {
            var chunk = ChunkFile.Read(file);
            id ??= chunk.Header.Session.Id;
            if (chunk.Header.Session.Id != id || next != null && next != chunk.Header.FirstSequence)
                throw new InvalidDataException("Wrong session or missing chunk");
            foreach (var frame in chunk.Frames)
            {
                if (frame.Raw.MonoUs < lastUs) throw new InvalidDataException("Nonmonotonic replay");
                lastUs = frame.Raw.MonoUs;
                next = frame.Sequence + 1;
                yield return frame;
            }
        }
    }

    public void Dispose() => frames.Dispose();
}
