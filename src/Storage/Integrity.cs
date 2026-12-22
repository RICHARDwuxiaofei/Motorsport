using System.Security.Cryptography;
using Nagi.Core;

namespace Nagi.Storage;

public sealed record Inspection(long Frames, int Chunks, int Rebuilt);

public sealed partial class Journal
{
    private static string FileDigest(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    // Rebuild only derived columns. Neither saved verdicts nor the formal challenge ledger is replayed.
    public async Task<Inspection> InspectAsync(Run run, bool reparse, Func<Snapshot, Sample> decode, CancellationToken ct)
    {
        if (run.EndMs == null || run.Mode != Mode) throw new InvalidOperationException("Close the session first");
        var list = Chunks(run.Id);
        long next = 0, mono = -1;
        int rebuilt = 0;
        using var db = Open();
        foreach (var item in list)
        {
            ct.ThrowIfCancellationRequested();
            var chunk = ChunkFile.Read(FileFor(run.Id, item.First), item.Digest);
            var head = chunk.Header;
            if (item.First != next || head.FirstSequence != item.First || head.Count != item.Count ||
                head.Session.Id != run.Id || head.Session.Info != run.Info || head.Session.Mode != Mode ||
                head.Session.Source != run.Source || head.Session.Challenge != run.Challenge ||
                chunk.Frames[0].Raw.MonoUs < mono || chunk.Frames[0].Raw.UtcMs != item.StartMs ||
                chunk.Frames[^1].Raw.UtcMs != item.EndMs)
                throw new InvalidDataException("Broken chunk chain");
            next += item.Count;
            mono = chunk.Frames[^1].Raw.MonoUs;
            var path = FileFor(run.Id, item.First, true);
            if (reparse)
            {
                var frames = chunk.Frames.Select(f => new TimedFrame(f.Sequence, f.Lap, f.Raw, decode(f.Raw))).ToArray();
                await Columns.WriteAsync(path, run, [frames]);
                Execute(db, null, "INSERT OR REPLACE INTO sidecars VALUES($0,$1,$2)", run.Id, item.First, FileDigest(path));
                rebuilt++;
            }
            else
            {
                using var cmd = Command(db, null, "SELECT digest FROM sidecars WHERE session_id=$0 AND seq=$1",
                    run.Id, item.First);
                if (cmd.ExecuteScalar() as string != FileDigest(path))
                    throw new InvalidDataException("Normalized column integrity mismatch");
            }
        }
        if (next != run.Frames || Directory.EnumerateFiles(Folder(run.Id), "*.nagi").Count() != list.Count)
            throw new InvalidDataException("Missing or unindexed frames");
        return new(next, list.Count, rebuilt);
    }
}
