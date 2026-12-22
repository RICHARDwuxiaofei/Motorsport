using Nagi.Core;
using Nagi.Storage;

namespace Nagi.Server;

public sealed record Observation(long Sequence, long Arrived, long MonoUs, Phase Phase, string? Source, Sample? Data);
public sealed record RecordState(Run? Run, int Lap, int?[]? Splits, int Buffered, long WrittenMs, LapEvent? Event);
public sealed record Diagnostics(double? PollHz, double? UniqueHz, double? PhysicsHz, double? GraphicsHz,
    long Duplicates, long Dropped, long Torn, long Rejected, long BridgeDropped, long? AgeMs, int QueueDepth,
    int Capacity, int PhysicsBytes, int GraphicsBytes, int StaticBytes, double? WriteMs, long? FreeBytes,
    Performance? Hardware, Recovery? Recovery, string? Error, string? Bridge, string? Udp,
    long Frames, long? PhysicsAgeMs, long? GraphicsAgeMs, double? StorageDelayMs);

public sealed class Live
{
    public volatile Observation Latest = new(0, 0, 0, Phase.Waiting, null, null);
    public volatile RecordState Storage = new(null, 0, null, 0, 0, null);
    public volatile Nagi.Core.Route? Map;
    public volatile Statistics? Stats;
    public volatile Diagnostics? Diagnostics;
    public volatile string? Error;
    public volatile string? StorageError;
    public volatile bool Ready;
    public volatile bool Ended;
    public volatile bool Paused;
    public volatile bool Offline;
    public long Polls, Samples, Duplicates, Dropped, Torn, Rejections, Physics, Graphics, BridgeDropped;
    public long PhysTick, GraphTick;
    public int PhysicsBytes, GraphicsBytes, StaticBytes;
    public double WriteMs, StorageDelayMs;
    public string? Hub, Udp;
    public bool Recording => Storage.Run != null && StorageError == null &&
        Latest.Phase is Phase.Live or Phase.Paused or Phase.Unsupported;

    public void Accept(Reading frame)
    {
        var count = Interlocked.Increment(ref Samples);
        Latest = new(count, Environment.TickCount64, frame.Raw.MonoUs, frame.Data.Phase, frame.Raw.Source, frame.Data);
    }

    public void SetPhase(Phase phase)
    {
        var current = Latest;
        if (current.Phase == phase && current.Data == null) return;
        Latest = new(current.Sequence, current.Arrived, current.MonoUs, phase, current.Source, null);
    }
}
