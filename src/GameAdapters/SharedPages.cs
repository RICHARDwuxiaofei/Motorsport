using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using Nagi.Core;

namespace Nagi.GameAdapters;

public enum Probe { Missing, New, Duplicate, Torn, Denied, Unsupported }

/// <summary>Only opens existing objects. A reader must never create a game mapping or keep an
/// obsolete page alive between sessions. Test publishers use unrelated, random object names.</summary>
[SupportedOSPlatform("windows")]
public sealed class SharedPages(string game, string prefix)
{
    private byte[]? previousPhysics;
    private byte[]? previousGraphics;
    private byte[]? previousStatic;
    public long PhysicsUpdates { get; private set; }
    public long GraphicsUpdates { get; private set; }
    public long LastPhysicsUs { get; private set; }
    public long LastGraphicsUs { get; private set; }
    public int PhysicsBytes => previousPhysics?.Length ?? 0;
    public int GraphicsBytes => previousGraphics?.Length ?? 0;
    public int StaticBytes => previousStatic?.Length ?? 0;
    public static SharedPages Evo() => new(Wire.Evo, @"Local\acevo_pmf_");
    public static SharedPages Ac() => new(Wire.Ac, @"Local\acpmf_");

    public Probe Poll(long utcMs, long monoUs, out Snapshot? raw)
    {
        raw = null;
        try
        {
            // Dispose each view before returning. If the game exits during a read, the
            // next poll must see a missing or fresh mapping instead of a page we pinned.
            var physics = Copy("physics", true);
            var graphics = Copy("graphics", true);
            var meta = Copy("static", false);
            if (physics == null || graphics == null || meta == null) return Probe.Torn;
            bool pNew = !physics.AsSpan().SequenceEqual(previousPhysics);
            bool gNew = !graphics.AsSpan().SequenceEqual(previousGraphics);
            bool sNew = !meta.AsSpan().SequenceEqual(previousStatic);
            if (!pNew && !gNew && !sNew) return Probe.Duplicate;
            if (pNew) { PhysicsUpdates++; LastPhysicsUs = monoUs; previousPhysics = physics; }
            if (gNew) { GraphicsUpdates++; LastGraphicsUs = monoUs; previousGraphics = graphics; }
            if (sNew) previousStatic = meta;
            raw = new(utcMs, monoUs, game, physics, graphics, previousStatic!);
            return Probe.New;
        }
        catch (FileNotFoundException)
        {
            previousPhysics = previousGraphics = previousStatic = null;
            return Probe.Missing;
        }
        catch (UnauthorizedAccessException) { return Probe.Denied; }
        catch (InvalidDataException) { return Probe.Unsupported; }
        catch (IOException) { return Probe.Torn; }
    }

    private byte[]? Copy(string page, bool hasSequence)
    {
        using var mapped = MemoryMappedFile.OpenExisting(prefix + page, MemoryMappedFileRights.Read);
        using var view = mapped.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        if (view.Capacity is < 4 or > (1024 * 1024)) throw new InvalidDataException("Unexpected page capacity");
        var data = GC.AllocateUninitializedArray<byte>((int)view.Capacity);
        var before = view.ReadInt32(0);
        if (view.ReadArray(0, data, 0, data.Length) != data.Length) return null;
        if (hasSequence && (before != BinaryPrimitives.ReadInt32LittleEndian(data) || before != view.ReadInt32(0)))
            return null;
        return data;
    }
}
