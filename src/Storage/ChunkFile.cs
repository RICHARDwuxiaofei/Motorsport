using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nagi.Core;

namespace Nagi.Storage;

public sealed record RawFrame(long Sequence, int Lap, Snapshot Raw);
public sealed record ChunkHeader(int Version, Run Session, int Count, long FirstSequence,
    Lap[] Laps, LapEvent[] Events, DayActivity[] Activity, Route? Route, long[]? StaleSequences = null);
public sealed record Chunk(ChunkHeader Header, RawFrame[] Frames, string Digest);

/// <summary>L0, self-contained and private. Each file is synced and renamed before indexing.
/// Magic, compressed length, SHA-256 of compressed payload, then a bounded Brotli stream.</summary>
public static class ChunkFile
{
    private static ReadOnlySpan<byte> Magic => "NAGIM001"u8;
    public const int MaxRecords = 120;
    private const int MaxPage = 1024 * 1024;
    private const int MaxBytes = 80 * 1024 * 1024;
    private const int MaxMetadata = 2 * 1024 * 1024;

    public static string Write(string path, Batch batch)
    {
        if (batch.Frames.Length is < 1 or > MaxRecords) throw new InvalidDataException("Invalid chunk length");
        var header = new ChunkHeader(1, batch.Run, batch.Frames.Length, batch.Frames[0].Sequence, batch.Laps,
            batch.Events, batch.Activity, batch.Route,
            batch.Frames.Where(f => f.Raw.StalePages).Select(f => f.Sequence).ToArray());
        using var buffer = new MemoryStream();
        using (var compress = new BrotliStream(buffer, CompressionLevel.Fastest, true))
        using (var w = new BinaryWriter(compress, Encoding.UTF8, true))
        {
            WriteField(w, JsonSerializer.SerializeToUtf8Bytes(header, Wire.Json), MaxMetadata);
            foreach (var frame in batch.Frames)
            {
                var r = frame.Raw;
                if (r.Source != batch.Run.Source) throw new InvalidDataException("Mixed sources");
                w.Write(frame.Sequence); w.Write(frame.Lap); w.Write(r.UtcMs); w.Write(r.MonoUs);
                WriteField(w, r.Physics); WriteField(w, r.Graphics); WriteField(w, r.Static);
                WriteField(w, r.Auxiliary);
            }
        }
        var bytes = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Chunk too large");
        var digest = SHA256.HashData(bytes);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            output.Write(Magic);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            output.Write(length);
            output.Write(digest);
            output.Write(bytes);
            output.Flush(true);
        }
        File.Move(temp, path, false);
        return Convert.ToHexString(digest);
    }

    public static Chunk Read(string path, string? expectedDigest = null)
    {
        using var file = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[44];
        file.ReadExactly(prefix);
        int length = BinaryPrimitives.ReadInt32LittleEndian(prefix[8..]);
        if (!prefix[..8].SequenceEqual(Magic) || length is < 1 or > MaxBytes || length != file.Length - 44)
            throw new InvalidDataException("Unknown or truncated chunk");
        byte[] digest = SHA256.HashData(file);
        string hex = Convert.ToHexString(digest);
        if (!digest.AsSpan().SequenceEqual(prefix[12..]) || (expectedDigest != null && expectedDigest != hex))
            throw new InvalidDataException("Chunk integrity mismatch");
        file.Position = 44;
        using var decompress = new BrotliStream(file, CompressionMode.Decompress);
        using var reader = new BinaryReader(decompress, Encoding.UTF8, true);
        var header = JsonSerializer.Deserialize<ChunkHeader>(ReadField(reader, MaxMetadata), Wire.Json);
        if (header is not { Version: 1, Count: >= 1 and <= MaxRecords, FirstSequence: >= 0 } ||
            header.Session == null || !Guid.TryParseExact(header.Session.Id, "N", out _) ||
            header.FirstSequence + header.Count != header.Session.Frames)
            throw new InvalidDataException("Invalid chunk descriptor");
        var frames = new RawFrame[header.Count];
        for (int i = 0; i < frames.Length; ++i)
        {
            long seq = reader.ReadInt64();
            int lap = reader.ReadInt32();
            long utc = reader.ReadInt64(), mono = reader.ReadInt64();
            if (seq != header.FirstSequence + i || lap < 1 || mono < 0 ||
                (i != 0 && mono < frames[i - 1].Raw.MonoUs) || utc is < 0 or > 253402300799999)
                throw new InvalidDataException("Broken sequence");
            byte[] p = ReadField(reader), g = ReadField(reader), s = ReadField(reader), a = ReadField(reader);
            frames[i] = new(seq, lap, new(utc, mono, header.Session.Source, p, g, s, a.Length == 0 ? null : a,
                header.StaleSequences?.Contains(seq) == true));
        }
        if (decompress.ReadByte() != -1) throw new InvalidDataException("Unexpected payload");
        return new(header, frames, hex);
    }

    private static void WriteField(BinaryWriter w, byte[]? bytes, int max = MaxPage)
    {
        int size = bytes?.Length ?? 0;
        if (size > max) throw new InvalidDataException("Oversize field");
        w.Write(size);
        if (bytes != null) w.Write(bytes);
    }

    private static byte[] ReadField(BinaryReader reader, int max = MaxPage)
    {
        int size = reader.ReadInt32();
        if (size < 0 || size > max) throw new InvalidDataException("Invalid field length");
        var bytes = reader.ReadBytes(size);
        if (bytes.Length != size) throw new EndOfStreamException();
        return bytes;
    }
}
