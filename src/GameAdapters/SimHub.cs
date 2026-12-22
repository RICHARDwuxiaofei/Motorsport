using System.Buffers.Binary;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;
using Nagi.Core;

namespace Nagi.GameAdapters;

public sealed record HubMessage(byte[] Payload, Sample Data, long ReceivedMs, int Dropped, long SourceMs);

public sealed class HubReceiver(string pipeName = "Nagi.Motorsport.v1")
{
    private HubMessage? latest;
    public HubMessage? Latest => Volatile.Read(ref latest);
    public long Rejected { get; private set; }

    public async Task ListenAsync(CancellationToken ct)
    {
        byte[] prefix = new byte[4];
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                while (!ct.IsCancellationRequested)
                {
                    await server.ReadExactlyAsync(prefix, ct);
                    int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
                    if (length is < 2 or > 65536) throw new InvalidDataException("Invalid bridge size");
                    byte[] bytes = new byte[length];
                    await server.ReadExactlyAsync(bytes, ct);
                    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var packet = SimHub.Decode(bytes, now);
                    Volatile.Write(ref latest, packet);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                                      or JsonException or InvalidOperationException or ArgumentException)
            {
                if (e is not EndOfStreamException) Rejected++;
            }
            finally { Volatile.Write(ref latest, null); }
            if (!ct.IsCancellationRequested) await Task.Delay(200, ct);
        }
    }
}

public static class SimHub
{
    private static string Key(string? label) => new((label ?? "").Where(char.IsLetterOrDigit)
        .Select(char.ToLowerInvariant).ToArray());

    public static HubMessage Decode(byte[] packet, long? receivedMs = null)
    {
        using var doc = JsonDocument.Parse(packet, new JsonDocumentOptions { MaxDepth = 6 });
        var json = doc.RootElement;
        JsonElement V(string name) => json.TryGetProperty(name, out var v) ? v : default;
        string? S(string name) => V(name) is { ValueKind: JsonValueKind.String } e ? Page.PublicLabel(e.GetString()) : null;
        double? F(string name, double min = -1e6, double max = 1e6) =>
            V(name) is { ValueKind: JsonValueKind.Number } e && e.TryGetDouble(out double n) &&
            n >= min && n <= max && double.IsFinite(n) ? n : null;
        int? I(string name, int min = 0, int max = 86400000) =>
            F(name, min, max) is double d ? (int)Math.Round(d) : null;
        bool? B(string name) => V(name).ValueKind switch
        {
            JsonValueKind.True => true, JsonValueKind.False => false, _ => null
        };
        if (I("Protocol") != 1 || !V("SourceUtc").TryGetInt64(out long utc) ||
            (receivedMs != null && (utc < receivedMs - 750 || utc > receivedMs + 100)))
            throw new InvalidDataException("Stale or unsupported bridge packet");
        string game = Key(S("Game")) switch
        {
            "assettocorsaevo" or "acevo" or "assettocorsaevoearlyaccess" => Wire.Evo,
            "assettocorsa" or "ac" => Wire.Ac,
            "dirt4" => "DiRT 4",
            "dirtrally" => "DiRT Rally",
            "dirtrally2" or "dirtrally20" => "DiRT Rally 2.0",
            _ => throw new InvalidDataException("Unsupported bridge title")
        };
        var phase = B("Replay") == true || B("IsGameReplay") == true || B("Spectating") == true ? Phase.Replay
            : B("Menu") == true ? Phase.Waiting : B("Paused") == true ? Phase.Paused : Phase.Live;
        var length = F("ReportedTrackLength", 100, 200000) ?? F("TrackLength", 100, 200000);
        bool rally = game.StartsWith("DiRT", StringComparison.Ordinal);
        var info = new SessionInfo(game, null, "Hub/1", S("CarModel") ?? S("CarId"),
            S("TrackName") ?? S("TrackId"), S("TrackConfig"), S("SessionTypeName"), null, length, rally);
        var gear = S("Gear")?.ToUpperInvariant() switch
        {
            "R" => -1, "N" => 0,
            string g when int.TryParse(g, NumberStyles.None, CultureInfo.InvariantCulture, out int x) && x <= 16 => x,
            _ => I("Gear", -1, 16)
        };
        double? Pressure(double? n) => Key(S("TyrePressureUnit")) switch
        {
            "psi" => n, "bar" => n * 14.5037738, "kpa" => n * .145037738, _ => null
        };
        double? Celsius(double? n) => Key(S("TemperatureUnit")) switch
        {
            "c" or "celsius" or "centigrade" => n, "f" or "fahrenheit" => (n - 32) / 1.8, _ => null
        };
        double? Litres(string field) => Key(S("FuelUnit")) switch
        {
            "l" or "liters" or "litres" or "liter" or "litre" => F(field, 0, 2000), _ => null
        };
        double?[]? Wheels(string stem, Func<double?, double?> convert)
        {
            var a = Array.ConvertAll(new[] { "FrontLeft", "FrontRight", "RearLeft", "RearRight" },
                pos => convert(F(stem + pos)));
            return a.All(v => v == null || v == 0) ? null : a;
        }
        var pos = F("TrackPositionMeters", 0, 200000) / length;
        var s = new Sample(info, phase)
        {
            Speed = F("SpeedKmh", 0, 800), Rpm = I("Rpms", 0, 50000), MaxRpm = I("MaxRpm", 1, 50000), Gear = gear,
            Throttle = F("Throttle", 0, 100) / 100, Brake = F("Brake", 0, 100) / 100,
            Clutch = F("Clutch", 0, 100) / 100, Handbrake = F("Handbrake", 0, 100) / 100,
            Steer = F("SteeringWheelAngleDegrees", -2000, 2000),
            SteeringInput = F("SteeringInput", -100, 100) / 100,
            Air = Celsius(F("AirTemperature")), Road = Celsius(F("RoadTemperature")),
            Coolant = Celsius(F("WaterTemperature")), Fuel = Litres("Fuel"), FuelCapacity = Litres("MaxFuel"),
            Pressure = Wheels("TyrePressure", Pressure), TyreCore = Wheels("TyreTemperature", Celsius),
            BrakeTemp = Wheels("BrakeTemperature", Celsius), Wear = Wheels("TyreWear", d => d),
            CurrentMs = I("CurrentLapTime"), LastMs = I("LastLapTime", 1), BestMs = I("BestLapTime", 1),
            DeltaMs = I("DeltaToSessionBest", -3600000, 3600000), Completed = I("CompletedLaps"),
            Sector = I("CurrentSectorIndex", 0, 19) + 1,
            SplitsMs = [I("Sector1Time", 1), I("Sector2Time", 1), null],
            InPit = B("IsInPitLane") ?? B("IsInPit"), InPitBox = B("IsInPit"),
            PitLimiter = B("PitLimiterOn"), PlayerControlled = !B("Spectating"),
            LapValid = B("LapInvalidated") == true ? false : B("IsLapValid"),
            Tc = I("TCLevel", 0, 100), Abs = I("ABSLevel", 0, 100), TcActive = B("TCActive"), AbsActive = B("ABSActive"),
            TurboBar = F("TurboBar"), EngineMap = I("EngineMap"), EngineBrake = I("EngineBrakeLevel"),
            BrakeBias = F("BrakeBias", 0, 100) / 100, BatteryVoltage = F("BatteryVoltage", 0.01, 1000),
            Progress = pos is >= 0 and <= 1 ? pos : null,
            Location = F("X") is double xx && F("Y") is double yy && F("Z") is double zz &&
                       (xx != 0 || yy != 0 || zz != 0) ? new(xx, yy, zz, "SimHub") : null
        };
        return new(packet, s, receivedMs ?? utc, I("Dropped") ?? 0, utc);
    }

    public static bool Matches(Sample s, Sample hub)
    {
        static bool Same(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && Key(a) == Key(b);
        return hub.Phase == s.Phase && s.Info.Game == hub.Info.Game &&
            Same(s.Info.Car, hub.Info.Car) && Same(s.Info.Track, hub.Info.Track) &&
            Key(s.Info.Layout) == Key(hub.Info.Layout) &&
            s.Completed != null && s.Completed == hub.Completed &&
            Math.Abs((s.CurrentMs - hub.CurrentMs) ?? int.MaxValue) <= 350;
    }

    public static Sample Merge(Sample primary, Sample hub)
    {
        if (!Matches(primary, hub)) return primary;
        return primary with
        {
            Supplement = Wire.Bridge,
            Sector = primary.Sector ?? hub.Sector, SplitsMs = primary.SplitsMs ?? hub.SplitsMs,
            Fuel = primary.Fuel ?? hub.Fuel, FuelCapacity = primary.FuelCapacity ?? hub.FuelCapacity,
            MaxRpm = primary.MaxRpm ?? hub.MaxRpm, Pressure = primary.Pressure ?? hub.Pressure,
            BrakeTemp = primary.BrakeTemp ?? hub.BrakeTemp, TyreCore = primary.TyreCore ?? hub.TyreCore,
            Wear = primary.Wear ?? hub.Wear, Location = primary.Location ?? hub.Location,
            Tc = primary.Tc ?? hub.Tc, Abs = primary.Abs ?? hub.Abs
        };
    }
}
