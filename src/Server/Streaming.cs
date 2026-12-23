using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nagi.Core;

namespace Nagi.Server;

/// <summary>Per-client latest-value streaming. A slow client can only delay its own sends.</summary>
internal sealed partial class Streaming(Live live, Options options, LayoutStore layouts)
{
    private readonly SemaphoreSlim clients = new(12);
    private readonly string generation = Guid.NewGuid().ToString("N");
    internal string Instance { get; } = Guid.NewGuid().ToString("N");

    [GeneratedRegex(@"^[\p{L}\p{M}0-9 _()+.,#'’&-]{1,70}$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedName();
    [GeneratedRegex(@"\d{8}|(?:\d+\.){3}\d+|[a-z]\.[a-z]{2,}(?:\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveName();
    internal static string? Safe(string? value) =>
        value != null && AllowedName().IsMatch(value) && !SensitiveName().IsMatch(value) ? value : null;

    private ChallengeEntry Entry(Observation current, RecordState storage) =>
        ChallengeRules.Entry(options.Mode, storage.Run, current.Phase, live.Recording, current.Data?.Info, current.Source);

    public object Summary()
    {
        var o = live.Latest;
        var storage = live.Storage;
        var current = o.Phase is Phase.Live or Phase.Paused ? o.Data : null;
        return new
        {
            Instance, options.Mode, live.Ready, o.Phase, o.Source, o.Sequence, o.Data?.Info,
            sample = current, live.Recording, storage, live.Stats, live.Diagnostics, entry = Entry(o, storage),
            error = live.StorageError ?? live.Error, live.Paused, live.Offline, live.Ended
        };
    }

    private object Drive(Observation o, bool overlay)
    {
        var s = o.Phase is Phase.Live or Phase.Paused ? o.Data : null;
        var lap = live.Storage.Lap;
        if (overlay) return new
        {
            type = "drive", options.Mode, o.Phase, lap,
            data = s == null ? null : new
            {
                s.Speed, s.Gear, s.Rpm, s.MaxRpm, s.Throttle, s.Brake, s.CurrentMs, s.LastMs, s.BestMs, s.DeltaMs,
                s.Progress, s.LapValid, s.InPit,
                location = s.Location is { } v ? new { v.X, v.Z } : null
            }
        };
        return new
        {
            type = "drive", options.Mode, o.Phase, lap, o.Sequence, o.Source, live.Recording, live.Storage.Splits,
            time = o.MonoUs / 1000d, sessionId = live.Storage.Run?.Id,
            data = s == null ? null : new
            {
                s.Speed, s.Gear, s.Rpm, s.MaxRpm, s.Throttle, s.Brake, s.Clutch, s.Handbrake, s.CurrentMs,
                s.LastMs, s.BestMs, s.DeltaMs, s.IdealMs, s.PredictedMs, s.Steer, s.SteeringInput, s.Progress,
                s.AccelerationG, s.Location, s.TcActive, s.AbsActive, s.LapValid, s.InPit, s.PitLimiter, s.Sector,
                s.SplitsMs, s.Completed, s.PlayerControlled
            }
        };
    }

    private object Vehicle(Sample? s, bool overlay)
    {
        if (overlay) return new { type = "vehicle", data = s == null ? null : new { s.Pressure, s.TyreCore } };
        return new
        {
            type = "vehicle",
            data = s == null ? null : new
            {
                s.Pressure, s.TyreCore, s.TyreSurface, s.Wear, s.BrakeTemp, s.Fuel, s.FuelCapacity, s.FuelPerLap,
                s.FuelLaps, s.Tc, s.Abs, s.Air, s.Road, s.Coolant, s.EngineMap, s.BrakeBias, s.Fps, s.Weather,
                s.Damage, s.BatteryVoltage, s.FuelPressure, s.Supplement
            }
        };
    }

    private object Totals(bool overlay)
    {
        var s = live.Stats;
        if (overlay) return new
        {
            type = "stats", data = s == null ? null : new
            {
                s.PersonalBest, s.TodayBest, s.SessionBest, s.Last, s.LastDelta,
                total = new { s.Total.DriveMs, s.Total.DistanceM }, challenge = new
                {
                    s.Challenge.Count, s.Challenge.Target, s.Challenge.Rule,
                    completedCount = s.Challenge.Rule == ChallengeRule.Completed ? (int?)s.Challenge.CompletedCount : null
                }
            }
        };
        var storage = live.Storage;
        return new { type = "stats", data = s, storage.Run, storage.Buffered, storage.WrittenMs,
            entry = Entry(live.Latest, storage) };
    }

    public async Task Handle(HttpContext context, bool overlay, CancellationToken stopping)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        if (!clients.Wait(0)) { context.Response.StatusCode = 429; return; }
        try
        {
            using var ws = await context.WebSockets.AcceptWebSocketAsync();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping);
            var ct = cts.Token;
            var listener = ReceiveAsync(ws, cts);
            async ValueTask Send(object value)
            {
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Wire.Json);
                cts.CancelAfter(5000);
                await ws.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, ct);
                cts.CancelAfter(Timeout.Infinite);
            }

            try
            {
                await Send(new { type = "hello", generation, options.Mode });
                Observation? last = null;
                RecordState? rec = null;
                SessionInfo? info = null;
                Nagi.Core.Route? route = null;
                long carDue = 0, statsDue = 0, layoutVersion = -1;
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(9));
                do
                {
                    long now = Environment.TickCount64;
                    var o = live.Latest;
                    var state = live.Storage;
                    bool changed = last == null || last.Phase != o.Phase || state.Run?.Id != rec?.Run?.Id;
                    if (changed || o.Data?.Info != info)
                    {
                        info = o.Data?.Info;
                        object? meta = overlay ? info == null ? null : new
                        { game = Safe(info.Game), track = Safe(info.Track), layout = Safe(info.Layout) } : info;
                        await Send(new { type = "session", data = meta });
                    }
                    if (o != last || changed || state.Lap != rec?.Lap) await Send(Drive(o, overlay));
                    if (changed || now >= carDue)
                    {
                        await Send(Vehicle(o.Phase is Phase.Live or Phase.Paused ? o.Data : null, overlay));
                        carDue = now + 100;
                    }
                    if (changed || now >= statsDue)
                    {
                        await Send(Totals(overlay));
                        if (!overlay)
                            await Send(new { type = "diagnostics", data = live.Diagnostics,
                                error = live.StorageError ?? live.Error, live.Ready, live.Recording, live.Ended, live.Offline, live.Paused });
                        statsDue = now + 1000;
                    }
                    var nextRoute = state.Run?.Info.TrackKey == info?.TrackKey ? live.Map : null;
                    if (changed || !ReferenceEquals(route, nextRoute))
                    {
                        route = nextRoute;
                        await Send(new { type = "map", data = route });
                    }
                    if (!overlay && state.Event != null && state.Event != rec?.Event)
                        await Send(new { type = "event", data = state.Event });
                    if (layoutVersion != layouts.Version)
                    {
                        layoutVersion = layouts.Version;
                        await Send(new { type = "layout", version = layoutVersion });
                    }
                    last = o; rec = state;
                } while (await timer.WaitForNextTickAsync(ct));
            }
            finally
            {
                await cts.CancelAsync();
                ws.Abort();
                await listener;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException) { }
        finally { clients.Release(); }
    }

    private static async Task ReceiveAsync(WebSocket ws, CancellationTokenSource cts)
    {
        try
        {
            // Push-only protocol. A close or unexpected client data ends this connection.
            await ws.ReceiveAsync(new Memory<byte>(new byte[1]), cts.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { }
        finally { await cts.CancelAsync(); }
    }
}
