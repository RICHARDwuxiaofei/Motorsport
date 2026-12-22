using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nagi.Core;

namespace Nagi.GameAdapters;

/// <summary>One monotonic deadline per poll. There is no catch-up burst after a slow tick.</summary>
public sealed class SamplingClock : IDisposable
{
    private readonly long interval;
    private readonly long origin = Stopwatch.GetTimestamp();
    private readonly EventWaitHandle? timer;
    private long due;
    public SamplingClock(int hz = Wire.MaxHz)
    {
        if (hz is < 1 or > Wire.MaxHz) throw new ArgumentOutOfRangeException(nameof(hz));
        interval = (Stopwatch.Frequency + hz - 1) / hz;
        if (OperatingSystem.IsWindows())
        {
            var handle = CreateWaitableTimerExW(0, null, 2, 0x00100002);
            if (!handle.IsInvalid)
            {
                timer = new(false, EventResetMode.AutoReset) { SafeWaitHandle = handle };
            }
            else handle.Dispose();
        }
    }

    public long NowUs => Stopwatch.GetElapsedTime(origin).Ticks / 10;
    public bool Next(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            var now = Stopwatch.GetTimestamp();
            if (now >= due)
            {
                due = now + interval;
                return true;
            }
            long delay = -Math.Max(1, (due - now) * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
            if (timer != null && SetWaitableTimer(timer.SafeWaitHandle, ref delay, 0, 0, 0, false))
                timer.WaitOne(1050);
            else if (cancel.WaitHandle.WaitOne(Math.Max(1, (int)(-delay / TimeSpan.TicksPerMillisecond))))
                return false;
        }
        return false;
    }

    public void Dispose() => timer?.Dispose();

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long time, int period,
        nint completion, nint argument, bool resume);
}
