using System.Buffers.Binary;
using System.Text;
using Nagi.Core;

namespace Nagi.GameAdapters;

/// <summary>Bounds-checked little-endian reads. Never normalize a missing observation to zero.</summary>
internal readonly struct Page(byte[] bytes)
{
    public int Size => bytes.Length;
    public int? Int(int at, int min = int.MinValue, int max = int.MaxValue)
    {
        if (at < 0 || at + 4 > Size) return null;
        int n = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at, 4));
        return n >= min && n <= max ? n : null;
    }

    public int? Short(int at, int min = short.MinValue, int max = short.MaxValue)
    {
        if (at < 0 || at + 2 > Size) return null;
        short n = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(at, 2));
        return n >= min && n <= max ? n : null;
    }

    public int? UShort(int at, int min = 0, int max = ushort.MaxValue)
    {
        if (at < 0 || at + 2 > Size) return null;
        ushort n = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at, 2));
        return n >= min && n <= max ? n : null;
    }

    public int? Byte(int at, int max = 255) =>
        at >= 0 && at < Size && bytes[at] <= max ? bytes[at] : null;
    public bool? Bool(int at) => Byte(at) switch { 0 => false, 1 => true, _ => null };
    public bool? Flag(int at) => Int(at) switch { 0 => false, 1 => true, _ => null };

    public double? Float(int at, double min = -1e7, double max = 1e7)
    {
        if (at < 0 || at + 4 > Size) return null;
        float value = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at, 4));
        return float.IsFinite(value) && value >= min && value <= max ? value : null;
    }

    public double?[]? Floats(int at, int count = 4, double min = -1e7, double max = 1e7, bool allZeroMissing = false)
    {
        if (at < 0 || at + count * 4 > Size) return null;
        var a = new double?[count];
        for (int i = 0; i < count; i++) a[i] = Float(at + i * 4, min, max);
        return a.All(v => v is null || allZeroMissing && v == 0) ? null : a;
    }

    public string? Text(int at, int length, bool wide = false)
    {
        if (at < 0 || at + length > Size) return null;
        var field = bytes.AsSpan(at, length);
        int end = 0;
        while (end < length && (field[end] != 0 || wide && end + 1 < length && field[end + 1] != 0))
            end += wide ? 2 : 1;
        if (end == 0 || end > length) return null;
        var value = (wide ? Encoding.Unicode : Encoding.UTF8).GetString(field[..end]).Trim();
        return PublicLabel(value);
    }

    public static string? PublicLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 80 ||
            value.Any(c => char.IsControl(c) || c is '\uFFFD' or '@' or '\\' or '<' or '>') ||
            value.Contains("://") || value.Contains(":\\") || value.Contains("..")) return null;
        return value.Trim();
    }

    public bool HasId(int at) => at + 16 <= Size && bytes.AsSpan(at, 16).IndexOfAnyExcept((byte)0) >= 0;
    public bool EqualIds(int a, int b) => a + 16 <= Size && b + 16 <= Size &&
        bytes.AsSpan(a, 16).SequenceEqual(bytes.AsSpan(b, 16));

    public Position? Point(int at, string origin)
    {
        if (Float(at, -1e6, 1e6) is not double x || Float(at + 4, -1e5, 1e5) is not double y ||
            Float(at + 8, -1e6, 1e6) is not double z || (x == 0 && y == 0 && z == 0)) return null;
        return new(x, y, z, origin);
    }
}
