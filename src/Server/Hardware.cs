using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nagi.Server;

public sealed record Performance(double? Cpu, double? Gpu, double? MemoryGiB, double? MemoryTotalGiB,
    double? VramGiB, double? VramTotalGiB, double? ProcessCpu, double ProcessMiB, double ManagedMiB);

/// <summary>Sampled once per second outside the producer and recorder. The display driver is optional.</summary>
public sealed class Hardware : IDisposable
{
    private const double GiB = 1073741824;
    private readonly Process process = Process.GetCurrentProcess();
    private ulong lastIdle, lastTotal;
    private TimeSpan lastCpu;
    private long lastTime;
    private nint device;
    private bool nvml;

    public Hardware()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            nvml = nvmlInit_v2() == 0;
            if (nvml && nvmlDeviceGetHandleByIndex_v2(0, out var handle) == 0) device = handle;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { device = 0; }
    }

    public Performance Read()
    {
        process.Refresh();
        var now = Stopwatch.GetTimestamp();
        var cpuTime = process.TotalProcessorTime;
        double? app = lastTime == 0 ? null : (cpuTime - lastCpu).TotalMilliseconds * 100 /
            (Environment.ProcessorCount * Stopwatch.GetElapsedTime(lastTime, now).TotalMilliseconds);
        lastCpu = cpuTime;
        lastTime = now;
        double? cpu = null, graphics = null, used = null, total = null, usedVideo = null, totalVideo = null;
        if (OperatingSystem.IsWindows())
        {
            if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                ulong ticks = kernel + user;
                if (lastTotal != 0 && ticks > lastTotal && idle >= lastIdle)
                    cpu = Math.Clamp(100 - 100d * (idle - lastIdle) / (ticks - lastTotal), 0, 100);
                lastIdle = idle;
                lastTotal = ticks;
            }
            var state = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
            if (GlobalMemoryStatusEx(ref state))
            {
                used = (state.Total - state.Available) / GiB;
                total = state.Total / GiB;
            }
            if (device != 0)
            {
                try
                {
                    if (nvmlDeviceGetUtilizationRates(device, out var u) == 0 && u.Gpu <= 100) graphics = u.Gpu;
                    if (nvmlDeviceGetMemoryInfo(device, out var m) == 0)
                    {
                        usedVideo = m.Used / GiB;
                        totalVideo = m.Total / GiB;
                    }
                }
                catch (EntryPointNotFoundException) { device = 0; }
            }
        }
        return new(cpu, graphics, used, total, usedVideo, totalVideo, app,
            process.WorkingSet64 / 1048576d, GC.GetTotalMemory(false) / 1048576d);
    }

    public void Dispose()
    {
        process.Dispose();
        if (nvml) nvmlShutdown();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Page, AvailablePage, Virtual, AvailableVirtual, Extended;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Util { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct Vram { public ulong Total, Free, Used; }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint result);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(nint gpu, out Util util);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetMemoryInfo(nint gpu, out Vram memory);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] private static extern int nvmlShutdown();
}
