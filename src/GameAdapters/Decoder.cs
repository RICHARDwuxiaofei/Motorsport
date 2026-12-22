using System.Buffers.Binary;
using Nagi.Core;

namespace Nagi.GameAdapters;

public static class Decoder
{
    public static Sample Decode(Snapshot r)
    {
        var result = r.Source switch
        {
            Wire.Ac or Wire.Evo => Kunos.Decode(r),
            Wire.Bridge => SimHub.Decode(r.Physics).Data,
            Wire.Udp => Dirt.Decode(r),
            Wire.Demo when r.Physics.Length == 8 => Demo.At(BinaryPrimitives.ReadInt64LittleEndian(r.Physics)),
            _ => throw new InvalidDataException("Unsupported frame source")
        };
        if (r.StalePages) return result with { Phase = Phase.Stale };
        if (r.Auxiliary is { Length: > 0 } && r.Source is Wire.Ac or Wire.Evo)
            return SimHub.Merge(result, SimHub.Decode(r.Auxiliary, r.UtcMs).Data);
        return result;
    }
}
