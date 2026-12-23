using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Nagi.Launcher;

internal readonly record struct TraceSample(double TimeSec, double? Speed, double? Throttle, double? Brake, double? Steer);
internal readonly record struct MapPoint(double X, double Z);

internal sealed class NativeTelemetryState
{
    public string Mode { get; set; } = "Practice";
    public string Phase { get; set; } = "Waiting";
    public string? Source { get; set; }
    public bool Connected { get; set; }
    public bool Reconnecting { get; set; }
    public bool Recording { get; set; }
    public int Lap { get; set; }
    public string? Game { get; set; }
    public string? Track { get; set; }
    public string? Layout { get; set; }
    public string? Car { get; set; }

    // Live driving sample (frozen on disconnect/offline — never cleared to null)
    public bool HasDrive { get; set; }
    public double? Speed { get; set; }
    public int? Gear { get; set; }
    public double? Rpm { get; set; }
    public double? MaxRpm { get; set; }
    public double? Throttle { get; set; }
    public double? Brake { get; set; }
    public double? Clutch { get; set; }
    public double? Handbrake { get; set; }
    public double? Steer { get; set; }
    public double? SteeringInput { get; set; }
    public bool? TcActive { get; set; }
    public bool? AbsActive { get; set; }
    public double? CurrentMs { get; set; }
    public double? LastMs { get; set; }
    public double? BestMs { get; set; }
    public double? DeltaMs { get; set; }
    public double? IdealMs { get; set; }
    public double? Progress { get; set; }
    public bool? LapValid { get; set; }
    public bool? InPit { get; set; }
    public bool? PitLimiter { get; set; }
    public bool? PlayerControlled { get; set; }
    public int? Sector { get; set; }
    public double?[] Splits { get; set; } = new double?[3];
    public double? PosX { get; set; }
    public double? PosZ { get; set; }

    // Vehicle state
    public double?[] Pressure { get; set; } = new double?[4];
    public double?[] TyreCore { get; set; } = new double?[4];
    public double?[] BrakeTemp { get; set; } = new double?[4];
    public double? Fuel { get; set; }
    public double? FuelLaps { get; set; }
    public double? Air { get; set; }
    public double? Road { get; set; }
    public double? Coolant { get; set; }
    public int? Tc { get; set; }
    public int? Abs { get; set; }
    public double? BrakeBias { get; set; }
    public int? EngineMap { get; set; }

    // Stats & challenge
    public double? PersonalBest { get; set; }
    public double? SessionBest { get; set; }
    public double? TodayBest { get; set; }
    public double? Theoretical { get; set; }
    public double? LastLap { get; set; }
    public double? LastDelta { get; set; }
    public double?[] SectorBest { get; set; } = new double?[3];
    public double?[] LastSectors { get; set; } = new double?[3];
    public int TodayLaps { get; set; }
    public int TotalLaps { get; set; }
    public long TotalDriveMs { get; set; }
    public double TotalDistanceM { get; set; }
    public bool ChallengeArmed { get; set; }
    public string ChallengeRule { get; set; } = "ValidOnly";
    public int ChallengeCount { get; set; }
    public int ChallengeCompleted { get; set; }
    public int ChallengeTarget { get; set; } = 1000;
    public string? ChallengeEntry { get; set; }
    public bool RunIsChallenge { get; set; }

    // Diagnostics & hardware
    public double? PollHz { get; set; }
    public double? UniqueHz { get; set; }
    public int QueueDepth { get; set; }
    public int Capacity { get; set; } = 120;
    public int Dropped { get; set; }
    public int Torn { get; set; }
    public double? Cpu { get; set; }
    public double? Gpu { get; set; }
    public double? VramGiB { get; set; }
    public double? VramTotalGiB { get; set; }
    public double? ProcessMiB { get; set; }
    public string? Error { get; set; }

    // Track map & rolling curve
    public MapPoint[] RoutePoints { get; set; } = [];
    public bool RouteComplete { get; set; }
    public bool RouteOpen { get; set; }
    public List<TraceSample> Trace { get; } = new(1024);
    public double LastTraceSec { get; set; } = -1;
}

internal sealed class TelemetryClient : IDisposable
{
    private readonly int port;
    private readonly object sync = new();
    private readonly NativeTelemetryState state = new();
    private readonly CancellationTokenSource cts = new();
    private Task? loop;
    private long revision;

    public TelemetryClient(int port) => this.port = port;

    public long Revision => Volatile.Read(ref revision);

    public void Start() => loop ??= Task.Run(() => RunAsync(cts.Token));

    public void Read(Action<NativeTelemetryState> reader)
    {
        lock (sync) reader(state);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var uri = new Uri($"ws://127.0.0.1:{port}/ws/driver");
        int backoffMs = 450;
        var buffer = new byte[64 * 1024];

        while (!ct.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            try
            {
                await ws.ConnectAsync(uri, ct);
                backoffMs = 450;
                lock (sync)
                {
                    state.Connected = true;
                    state.Reconnecting = false;
                }
                Interlocked.Increment(ref revision);

                using var ms = new MemoryStream(16 * 1024);
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await ws.ReceiveAsync(buffer, ct);
                        if (res.MessageType == WebSocketMessageType.Close) break;
                        ms.Write(buffer, 0, res.Count);
                    } while (!res.EndOfMessage);

                    if (res.MessageType == WebSocketMessageType.Close) break;
                    if (ms.Length == 0) continue;

                    ApplyMessage(ms.GetBuffer(), (int)ms.Length);
                }
            }
            catch (OperationCanceledException) { break; }
            catch { }

            lock (sync)
            {
                state.Connected = false;
                state.Reconnecting = true;
            }
            Interlocked.Increment(ref revision);

            try { await Task.Delay(backoffMs, ct); } catch (OperationCanceledException) { break; }
            backoffMs = Math.Min(2000, backoffMs + 350);
        }
    }

    internal void ApplyMessage(byte[] utf8, int length)
    {
        try
        {
            using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(utf8, 0, length));
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var tProp) || tProp.ValueKind != JsonValueKind.String) return;
            string type = tProp.GetString()!;

            lock (sync)
            {
                switch (type)
                {
                    case "hello":
                        state.Mode = Str(root, "mode") ?? state.Mode;
                        break;
                    case "session":
                        if (TryObj(root, "data", out var sess))
                        {
                            state.Game = Str(sess, "game");
                            state.Track = Str(sess, "track");
                            state.Layout = Str(sess, "layout");
                            state.Car = Str(sess, "car");
                        }
                        break;
                    case "drive":
                        ApplyDrive(root);
                        break;
                    case "vehicle":
                        if (TryObj(root, "data", out var veh)) ApplyVehicle(veh);
                        break;
                    case "stats":
                        ApplyStats(root);
                        break;
                    case "map":
                        ApplyMap(root);
                        break;
                    case "diagnostics":
                        ApplyDiagnostics(root);
                        break;
                }
            }
            Interlocked.Increment(ref revision);
        }
        catch { }
    }

    private void ApplyDrive(JsonElement root)
    {
        state.Mode = Str(root, "mode") ?? state.Mode;
        state.Phase = Str(root, "phase") ?? state.Phase;
        state.Source = Str(root, "source") ?? state.Source;
        if (TryBool(root, "recording", out var rec)) state.Recording = rec;
        if (TryInt(root, "lap", out var lap) && lap > 0) state.Lap = lap;
        if (root.TryGetProperty("splits", out var sp) && sp.ValueKind == JsonValueKind.Array)
            ReadArray(sp, state.Splits);

        // Preserve last displayed driving values when data is null (freeze on disconnect).
        if (!TryObj(root, "data", out var d)) return;
        state.HasDrive = true;
        state.Speed = Num(d, "speed");
        state.Gear = Int(d, "gear");
        state.Rpm = Num(d, "rpm");
        state.MaxRpm = Num(d, "maxRpm");
        state.Throttle = Num(d, "throttle");
        state.Brake = Num(d, "brake");
        state.Clutch = Num(d, "clutch");
        state.Handbrake = Num(d, "handbrake");
        state.Steer = Num(d, "steer");
        state.SteeringInput = Num(d, "steeringInput");
        state.TcActive = Bool(d, "tcActive");
        state.AbsActive = Bool(d, "absActive");
        state.CurrentMs = Num(d, "currentMs");
        state.LastMs = Num(d, "lastMs");
        state.BestMs = Num(d, "bestMs");
        state.DeltaMs = Num(d, "deltaMs");
        state.IdealMs = Num(d, "idealMs");
        state.Progress = Num(d, "progress");
        state.LapValid = Bool(d, "lapValid");
        state.InPit = Bool(d, "inPit");
        state.PitLimiter = Bool(d, "pitLimiter");
        state.PlayerControlled = Bool(d, "playerControlled");
        state.Sector = Int(d, "sector");
        if (d.TryGetProperty("splitsMs", out var ds) && ds.ValueKind == JsonValueKind.Array)
        {
            for (int i = 0; i < Math.Min(3, ds.GetArrayLength()); i++)
                if (ds[i].ValueKind == JsonValueKind.Number) state.Splits[i] = ds[i].GetDouble();
        }
        if (TryObj(d, "location", out var loc))
        {
            state.PosX = Num(loc, "x");
            state.PosZ = Num(loc, "z");
        }

        double? timeMs = Num(root, "time");
        if (timeMs is { } ms && double.IsFinite(ms))
        {
            double sec = ms / 1000.0;
            if (state.Trace.Count == 0 || sec > state.LastTraceSec)
            {
                if (state.LastTraceSec >= 0 && sec - state.LastTraceSec > 8.0)
                    state.Trace.Clear();
                state.LastTraceSec = sec;
                state.Trace.Add(new TraceSample(sec, state.Speed, state.Throttle, state.Brake, state.Steer ?? (state.SteeringInput * 180.0)));
                double cutoff = sec - 16.0;
                int remove = 0;
                while (remove < state.Trace.Count && state.Trace[remove].TimeSec < cutoff) remove++;
                if (remove > 32) state.Trace.RemoveRange(0, remove);
            }
        }
    }

    private void ApplyVehicle(JsonElement v)
    {
        if (v.TryGetProperty("pressure", out var pr) && pr.ValueKind == JsonValueKind.Array) ReadArray(pr, state.Pressure);
        if (v.TryGetProperty("tyreCore", out var tc) && tc.ValueKind == JsonValueKind.Array) ReadArray(tc, state.TyreCore);
        if (v.TryGetProperty("brakeTemp", out var bt) && bt.ValueKind == JsonValueKind.Array) ReadArray(bt, state.BrakeTemp);
        state.Fuel = Num(v, "fuel");
        state.FuelLaps = Num(v, "fuelLaps");
        state.Air = Num(v, "air");
        state.Road = Num(v, "road");
        state.Coolant = Num(v, "coolant");
        state.Tc = Int(v, "tc");
        state.Abs = Int(v, "abs");
        state.BrakeBias = Num(v, "brakeBias");
        state.EngineMap = Int(v, "engineMap");
    }

    private void ApplyStats(JsonElement root)
    {
        state.ChallengeEntry = Str(root, "entry") ?? state.ChallengeEntry;
        if (TryObj(root, "run", out var run) && TryBool(run, "challenge", out var rch))
            state.RunIsChallenge = rch;
        if (!TryObj(root, "data", out var s)) return;
        state.PersonalBest = Num(s, "personalBest");
        state.SessionBest = Num(s, "sessionBest");
        state.TodayBest = Num(s, "todayBest");
        state.Theoretical = Num(s, "theoretical");
        state.LastLap = Num(s, "last");
        state.LastDelta = Num(s, "lastDelta");
        if (s.TryGetProperty("sectorBest", out var sb) && sb.ValueKind == JsonValueKind.Array) ReadArray(sb, state.SectorBest);
        if (s.TryGetProperty("lastSectors", out var ls) && ls.ValueKind == JsonValueKind.Array) ReadArray(ls, state.LastSectors);
        if (TryObj(s, "today", out var td)) state.TodayLaps = Int(td, "laps") ?? state.TodayLaps;
        if (TryObj(s, "total", out var tot))
        {
            state.TotalLaps = Int(tot, "laps") ?? state.TotalLaps;
            if (tot.TryGetProperty("driveMs", out var dm) && dm.ValueKind == JsonValueKind.Number)
                state.TotalDriveMs = dm.GetInt64();
            if (tot.TryGetProperty("distanceM", out var dist) && dist.ValueKind == JsonValueKind.Number)
                state.TotalDistanceM = dist.GetDouble();
        }
        if (TryObj(s, "challenge", out var ch))
        {
            state.ChallengeArmed = Bool(ch, "armed") ?? false;
            state.ChallengeRule = Str(ch, "rule") ?? state.ChallengeRule;
            state.ChallengeCount = Int(ch, "count") ?? 0;
            state.ChallengeCompleted = Int(ch, "completedCount") ?? state.ChallengeCount;
            state.ChallengeTarget = Int(ch, "target") ?? 1000;
        }
    }

    private void ApplyMap(JsonElement root)
    {
        if (!TryObj(root, "data", out var m)) return;
        if (!m.TryGetProperty("points", out var pts) || pts.ValueKind != JsonValueKind.Array) return;
        int n = pts.GetArrayLength();
        if (n < 2) return;
        var arr = new MapPoint[n];
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            var p = pts[i];
            if (p.ValueKind == JsonValueKind.Object &&
                p.TryGetProperty("x", out var xv) && xv.ValueKind == JsonValueKind.Number &&
                p.TryGetProperty("z", out var zv) && zv.ValueKind == JsonValueKind.Number)
                arr[k++] = new MapPoint(xv.GetDouble(), zv.GetDouble());
        }
        if (k < 2) return;
        state.RoutePoints = k == n ? arr : arr[..k];
        state.RouteComplete = Bool(m, "complete") ?? false;
        state.RouteOpen = Bool(m, "open") ?? false;
    }

    private void ApplyDiagnostics(JsonElement root)
    {
        state.Error = Str(root, "error");
        if (TryBool(root, "recording", out var rec)) state.Recording = rec;
        if (!TryObj(root, "data", out var d)) return;
        state.PollHz = Num(d, "pollHz");
        state.UniqueHz = Num(d, "uniqueHz");
        state.QueueDepth = Int(d, "queueDepth") ?? 0;
        state.Capacity = Int(d, "capacity") ?? 120;
        state.Dropped = Int(d, "dropped") ?? 0;
        state.Torn = Int(d, "torn") ?? 0;
        if (TryObj(d, "hardware", out var hw))
        {
            state.Cpu = Num(hw, "cpu");
            state.Gpu = Num(hw, "gpu");
            state.VramGiB = Num(hw, "vramGiB");
            state.VramTotalGiB = Num(hw, "vramTotalGiB");
            state.ProcessMiB = Num(hw, "processMiB");
        }
    }

    private static bool TryObj(JsonElement el, string name, out JsonElement obj)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out obj) && obj.ValueKind == JsonValueKind.Object)
            return true;
        obj = default;
        return false;
    }

    private static string? Str(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static double? Num(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : null;

    private static int? Int(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32() : null;

    private static bool? Bool(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : null;

    private static bool TryBool(JsonElement el, string name, out bool value)
    {
        var b = Bool(el, name);
        value = b ?? false;
        return b.HasValue;
    }

    private static bool TryInt(JsonElement el, string name, out int value)
    {
        var v = Int(el, name);
        value = v ?? 0;
        return v.HasValue;
    }

    private static void ReadArray(JsonElement arr, double?[] target)
    {
        for (int i = 0; i < target.Length; i++)
            target[i] = i < arr.GetArrayLength() && arr[i].ValueKind == JsonValueKind.Number ? arr[i].GetDouble() : null;
    }

    public void Dispose()
    {
        cts.Cancel();
        try { loop?.Wait(500); } catch { }
        cts.Dispose();
    }
}
