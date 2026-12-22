using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Nagi.Core;
using Nagi.GameAdapters;
using Nagi.Storage;

namespace Nagi.Server;

/// <summary>The sampler owns no database, network client or compression stream. The bounded channel
/// can hold up to two seconds at 60 Hz. A discontinuity explicitly disqualifies a lap.</summary>
public sealed class CaptureService(Options options, Journal journal, Live live) : BackgroundService
{
    private const int Capacity = 120;
    private sealed record Ticket(Reading? Frame, long Arrival, long Missed, string? End);
    private readonly Channel<Ticket> channel = Channel.CreateBounded<Ticket>(new BoundedChannelOptions(Capacity)
    {
        SingleWriter = true, SingleReader = true, FullMode = BoundedChannelFullMode.Wait,
        AllowSynchronousContinuations = false
    });
    private readonly HubReceiver hub = new();
    private Recorder recorder = new(journal);
    private Recovery? recovered;
    private long missed;
    private long lastMap;
    private long lastRevision;
    private long lastStats;
    private long demoStart;
    private bool recordingStarted;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var ct = scope.Token;
        Task bridge = Task.CompletedTask, observe = Task.CompletedTask, consume = Task.CompletedTask;
        try
        {
            recovered = await journal.RecoverAsync(Decoder.Decode);
            if (options.Mode == CaptureMode.Demo) await SeedDemoAsync(ct);
            Refresh(true);
            if (options.Mode == CaptureMode.Practice && options.SimHub && OperatingSystem.IsWindows())
                bridge = hub.ListenAsync(ct);
            observe = MonitorAsync(ct);
            consume = ConsumeAsync();
            live.Ready = true;
            await Task.Factory.StartNew(() => Produce(ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (!ct.IsCancellationRequested && options.Mode == CaptureMode.Replay)
            {
                live.Ended = true;
                live.SetPhase(Phase.Disconnected);
                channel.Writer.TryComplete();
                await consume;
                await Task.Delay(Timeout.Infinite, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e)
        {
            live.Error = e switch
            {
                InvalidDataException or EndOfStreamException => "InvalidRecording",
                IOException or SqliteException => "JournalUnavailable",
                _ => "CaptureStopped"
            };
            live.SetPhase(Phase.Error);
            Console.Error.WriteLine($"Capture unavailable ({live.Error}, {e.GetType().Name})");
        }
        finally
        {
            await scope.CancelAsync();
            channel.Writer.TryComplete();
            try { await consume; } catch (Exception e) { ReportStorage(e); }
            try { await Task.WhenAll(bridge, observe); } catch (OperationCanceledException) { }
        }
    }

    private async Task SeedDemoAsync(CancellationToken ct)
    {
        // Generate a small, clearly isolated practice history and map. This is offline setup,
        // independent of acquisition. It never runs for Practice or Replay.
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (journal.History().Count == 0)
        {
            for (long i = 0; i < 350000; i += 200)
            {
                ct.ThrowIfCancellationRequested();
                var r = Demo.Raw(now - 3_600_000 + i, i * 1000, i);
                await recorder.AddAsync(new(r, Decoder.Decode(r)));
            }
            await recorder.EndAsync("Demo");
        }
        demoStart = Demo.SeedMs + 47000;
        for (long i = 0; i < demoStart; i += 200)
        {
            ct.ThrowIfCancellationRequested();
            var r = Demo.Raw(now - demoStart + i, i * 1000, i);
            await recorder.AddAsync(new(r, Decoder.Decode(r)));
        }
        await recorder.FlushAsync();
        recordingStarted = true;
    }

    private void Produce(CancellationToken ct)
    {
        if (options.Mode == CaptureMode.Practice)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Practice requires Windows");
            CollectWindows(ct);
        }
        else if (options.Mode == CaptureMode.Demo)
        {
            Loop((utc, us) =>
            {
                long elapsed = demoStart + us / 1000;
                var r = Demo.Raw(utc, demoStart * 1000 + us, elapsed);
                return new Reading(r, Demo.At(elapsed));
            }, () => false, ct);
        }
        else
        {
            using var playback = new Playback(options.ReplayPath!);
            Loop((_, us) => playback.Next(us), () => false, ct, () => playback.Finished);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void CollectWindows(CancellationToken ct)
    {
        using var source = new LiveInput(options, live, hub);
        Loop(source.Next, () => source.PinnedPause, ct);
    }

    private void Loop(Func<long, long, Reading?> next, Func<bool> paused, CancellationToken ct,
        Func<bool>? finished = null)
    {
        using var clock = new SamplingClock(options.SampleHz);
        long skippedUs = 0, priorUs = 0;
        bool freeze = false;
        while (clock.Next(ct))
        {
            long us = clock.NowUs;
            if (live.Paused || live.Offline || freeze) skippedUs += us - priorUs;
            priorUs = us;
            freeze = live.Paused || live.Offline;
            if (finished?.Invoke() == true) break;
            if (live.Offline) { End(Phase.Disconnected); continue; }
            if (live.Paused)
            {
                if (live.Latest is { Phase: Phase.Live, Data: { } sample } last)
                    live.Latest = last with { Phase = Phase.Paused, Data = sample with { Phase = Phase.Paused } };
                continue;
            }
            long utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            live.Polls++;
            var reading = next(utc, us - skippedUs);
            if (reading != null)
            {
                if (reading.Data.Phase is Phase.Disconnected or Phase.Waiting) { End(reading.Data.Phase); continue; }
                live.Error = null;
                live.Accept(reading);
                if (reading.Data.Phase == Phase.Replay) { EnqueueEnd("GameReplay"); continue; }
                var ticket = new Ticket(reading, Environment.TickCount64, missed, null);
                if (channel.Writer.TryWrite(ticket)) recordingStarted = true;
                else { missed++; live.Dropped++; }
            }
            else
            {
                long age = Environment.TickCount64 - live.Latest.Arrived;
                if (live.Latest.Arrived > 0 && !paused())
                {
                    if (age > Math.Max(3000, 3000 / options.SampleHz)) End(Phase.Disconnected);
                    else if (age > Math.Max(850, 1800 / options.SampleHz)) live.SetPhase(Phase.Stale);
                }
                if (options.Mode == CaptureMode.Practice && live.Latest.Phase is Phase.Waiting or Phase.Disconnected)
                    ct.WaitHandle.WaitOne(180);
            }
        }
    }

    private void End(Phase phase)
    {
        live.SetPhase(phase);
        EnqueueEnd(phase.ToString());
    }

    private void EnqueueEnd(string reason)
    {
        if (recordingStarted && channel.Writer.TryWrite(new(null, Environment.TickCount64, missed, reason)))
            recordingStarted = false;
    }

    private async Task ConsumeAsync()
    {
        long acknowledged = 0;
        await foreach (var ticket in channel.Reader.ReadAllAsync())
        {
            try
            {
                if (live.StorageError != null)
                {
                    // Reconcile durable chunks before admitting more data after a write failure.
                    recovered = await journal.RecoverAsync(Decoder.Decode);
                    recorder = new(journal);
                    live.StorageError = null;
                    Refresh(true);
                }
                if (ticket.Missed != acknowledged) { recorder.Interrupt(); acknowledged = ticket.Missed; }
                var start = Stopwatch.GetTimestamp();
                live.StorageDelayMs = Environment.TickCount64 - ticket.Arrival;
                long rev = recorder.Revision;
                if (ticket.Frame is { } frame) await recorder.AddAsync(frame);
                else await recorder.EndAsync(ticket.End ?? "Stopped");
                if (rev != recorder.Revision) live.WriteMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                Refresh(false);
            }
            catch (Exception e)
            {
                ReportStorage(e);
                await Task.Delay(750);
                while (channel.Reader.TryRead(out _)) live.Dropped++;
            }
        }
        if (live.StorageError == null)
        {
            await recorder.EndAsync(live.Ended ? "PlaybackEnd" : "Shutdown");
            Refresh(true);
        }
    }

    private void ReportStorage(Exception e)
    {
        live.StorageError = e is InvalidDataException ? "IntegrityError" : "WriteFailed";
        Console.Error.WriteLine($"Storage unavailable ({live.StorageError}, {e.GetType().Name})");
        live.Storage = new(null, 0, null, 0, 0, null);
    }

    private void Refresh(bool force)
    {
        long now = Environment.TickCount64;
        var session = recorder.Session;
        bool change = session?.Id != live.Storage.Run?.Id;
        live.Storage = new(session, recorder.Number, recorder.Sectors?.ToArray(), recorder.Buffered,
            recorder.LastCommitted, recorder.LastEvent);
        if (force || change || now - lastMap > 350 && live.Map?.Complete != true)
        {
            lastMap = now;
            live.Map = recorder.Route;
        }
        if (force || change || lastRevision != recorder.Revision || now - lastStats >= 1000)
        {
            live.Stats = journal.Statistics(session?.Info, session?.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            lastStats = now;
            lastRevision = recorder.Revision;
        }
    }

    private async Task MonitorAsync(CancellationToken ct)
    {
        using var device = new Hardware();
        using var tick = new PeriodicTimer(TimeSpan.FromSeconds(1));
        long polls = 0, samples = 0, physics = 0, graphics = 0, start = Environment.TickCount64;
        do
        {
            long now = Environment.TickCount64;
            double delta = (now - start) / 1000d;
            double? Rate(long current, ref long last)
            {
                var value = current - last; last = current;
                return delta < .5 ? null : Math.Round(value / delta, 2);
            }
            long? Age(long timestamp) => timestamp == 0 ? null : Math.Max(0, now - timestamp);
            long? free = null;
            try { free = journal.AvailableBytes; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            var latest = live.Latest;
            live.Diagnostics = new(Rate(live.Polls, ref polls), Rate(live.Samples, ref samples),
                latest.Source is Wire.Evo or Wire.Ac ? Rate(live.Physics, ref physics) : null,
                latest.Source is Wire.Evo or Wire.Ac ? Rate(live.Graphics, ref graphics) : null,
                live.Duplicates, live.Dropped, live.Torn, live.Rejections + hub.Rejected, live.BridgeDropped,
                Age(latest.Arrived), channel.Reader.Count, Capacity, live.PhysicsBytes, live.GraphicsBytes, live.StaticBytes,
                live.WriteMs == 0 ? null : live.WriteMs, free, device.Read(), recovered, live.StorageError ?? live.Error,
                live.Hub, live.Udp, live.Samples, Age(live.PhysTick), Age(live.GraphTick),
                live.Samples == 0 ? null : live.StorageDelayMs);
            start = now;
        } while (await tick.WaitForNextTickAsync(ct));
    }
}
