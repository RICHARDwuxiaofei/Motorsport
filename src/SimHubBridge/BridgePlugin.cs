using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using GameReaderCommon;
using SimHub.Plugins;

namespace Nagi.SimHubBridge;

[PluginName("Nagi Motorsport Bridge")]
[PluginAuthor("Nagi Motorsport")]
[PluginDescription("Forwards private local telemetry over a named pipe to Nagi Motorsport.")]
public sealed class BridgePlugin : IPlugin, IDataPlugin
{
    private const string Pipe = "Nagi.Motorsport.v1";
    private readonly BlockingCollection<Dictionary<string, object>> queue = new(8);
    private long next;
    private int dropped;
    private Thread sender;
    private volatile NamedPipeClientStream client;
    public PluginManager PluginManager { get; set; }

    public void Init(PluginManager pluginManager)
    {
        PluginManager = pluginManager;
        sender = new Thread(Send) { IsBackground = true, Name = "Nagi Motorsport IPC" };
        sender.Start();
    }

    public void End(PluginManager pluginManager)
    {
        queue.CompleteAdding();
        client?.Dispose();
        sender?.Join(500);
    }

    public void DataUpdate(PluginManager pluginManager, ref GameData data)
    {
        // Snapshot scalars during SDK ownership. No references to mutable game objects cross threads.
        long now = Stopwatch.GetTimestamp();
        if (now < next || queue.IsAddingCompleted || !data.GameRunning || data.NewData == null) return;
        next = now + (Stopwatch.Frequency + 59) / 60;
        try
        {
            var packet = new Dictionary<string, object>
            {
                ["Protocol"] = 1, ["Game"] = data.GameName, ["Paused"] = data.GamePaused,
                ["Replay"] = data.GameReplay, ["Spectating"] = data.NewData.Spectating,
                ["Menu"] = data.GameInMenu, ["SourceUtc"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ["Dropped"] = dropped
            };
            var src = data.NewData;
            foreach (string name in Names)
                Add(packet, name, Get(src, name), true);
            var coordinates = Get(src, "CarCoordinates");
            if (coordinates != null)
            {
                var vector = coordinates as Array;
                string[] axes = { "X", "Y", "Z" };
                for (int i = 0; i < axes.Length; i++)
                    Add(packet, axes[i], vector != null && vector.Rank == 1 && vector.Length > i
                        ? vector.GetValue(i) : Get(coordinates, axes[i]), false);
            }
            var raw = Get(src, "RawData") ?? Get(src, "Raw");
            if (raw != null)
            {
                var extra = new Dictionary<string, object>();
                CollectRaw(extra, raw, "");
                foreach (var page in new[] { "Physics", "Graphics", "Static", "Telemetry", "CarData" })
                {
                    var child = Get(raw, page);
                    if (child != null) CollectRaw(extra, child, page + ".");
                }
                if (extra.Count > 0) packet["Raw"] = extra;
            }
            if (!queue.TryAdd(packet)) dropped++;
        }
        catch (Exception) { dropped++; } // A game-specific getter must never propagate into SimHub.
    }

    private static readonly string[] Names = (
        "SpeedKmh Rpms MaxRpm Gear Throttle Brake Clutch Handbrake SteeringInput SteeringWheelAngleDegrees " +
        "TrackName TrackConfig TrackId CarModel CarId CarClass TrackLength ReportedTrackLength TrackPositionMeters " +
        "CurrentLapTime LastLapTime BestLapTime DeltaToSessionBest CompletedLaps IsLapValid LapInvalidated " +
        "CurrentSectorIndex Sector1Time Sector2Time Sector1LastLapTime Sector2LastLapTime Sector3LastLapTime " +
        "SessionTypeName IsInPit IsInPitLane PitLimiterOn IsGameReplay Fuel MaxFuel FuelUnit FuelPressure " +
        "AirTemperature RoadTemperature TemperatureUnit WaterTemperature OilTemperature BatteryVoltage " +
        "TyrePressureUnit ABSActive ABSLevel TCActive TCLevel BrakeBias EngineMap EngineBrakeLevel " +
        "TyreTemperatureFrontLeft TyreTemperatureFrontRight TyreTemperatureRearLeft TyreTemperatureRearRight " +
        "TyrePressureFrontLeft TyrePressureFrontRight TyrePressureRearLeft TyrePressureRearRight " +
        "TyreWearFrontLeft TyreWearFrontRight TyreWearRearLeft TyreWearRearRight " +
        "BrakeTemperatureFrontLeft BrakeTemperatureFrontRight BrakeTemperatureRearLeft BrakeTemperatureRearRight " +
        "CarDamage1 CarDamage2 CarDamage3 CarDamage4 CarDamage5 AccelerationSway AccelerationSurge AccelerationHeave " +
        "OrientationPitch OrientationYaw OrientationRoll TurboBar PacketTime").Split(' ');

    // Only named numeric vehicle channels, never driver, opponent, account, licence or path fields.
    private static readonly string[] RawNames = (
        "packetId gas brake clutch handbrake fuel gear rpms steerAngle speedKmh velocity accG wheelSlip " +
        "wheelLoad wheelsPressure wheelAngularSpeed tyreWear tyreCoreTemperature camberRAD suspensionTravel " +
        "drs tc heading pitch roll carDamage numberOfTyresOut abs airTemp roadTemp localAngularVel " +
        "brakeTemp tyreTempI tyreTempM tyreTempO brakeBias slipRatio slipAngle suspensionDamage " +
        "waterTemp brakeTorque tcInAction absInAction isValidLap is_valid_lap npos current_lap_time_ms " +
        "last_laptime_ms total_lap_count completedLaps normalizedCarPosition iCurrentTime iLastTime iBestTime " +
        "speed rpm throttle steering stageTime stageDistance lapDistance").Split(' ');

    private const BindingFlags Public = BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase;
    private static readonly ConcurrentDictionary<(Type, string), Func<object,object>> Readers = new();

    private static Func<object,object> Bind((Type, string) key)
    {
        var (type, name) = key;
        var prop = type.GetProperty(name, Public);
        if (prop != null && prop.GetIndexParameters().Length == 0) return prop.GetValue;
        var field = type.GetField(name, Public);
        return field != null ? field.GetValue : _ => null;
    }

    private static object Get(object source, string name)
    {
        try
        {
            return Readers.GetOrAdd((source.GetType(), name), Bind)(source);
        }
        catch (Exception) { return null; }
    }

    private static void CollectRaw(Dictionary<string, object> output, object raw, string prefix)
    {
        foreach (var name in RawNames)
        {
            var value = Get(raw, name);
            if (value is Array a && a.Rank == 1 && a.Length <= 12)
            {
                for (int i = 0; i < a.Length; i++) Add(output, prefix + name + i, a.GetValue(i), false);
            }
            else Add(output, prefix + name, value, false);
        }
    }

    private static void Add(Dictionary<string, object> packet, string key, object value, bool allowLabels)
    {
        if (value == null) return;
        if (value is TimeSpan duration) packet[key] = duration.TotalMilliseconds;
        else if (value is float f && (float.IsNaN(f) || float.IsInfinity(f))) return;
        else if (value is double d && (double.IsNaN(d) || double.IsInfinity(d))) return;
        else if (value is bool || value is byte || value is sbyte || value is short || value is ushort ||
            value is int || value is uint || value is long || value is float || value is double || value is decimal)
            packet[key] = value;
        else if (allowLabels && (value is string || value.GetType().IsEnum))
        {
            var label = value.ToString();
            if (label.Length <= 80 && label.IndexOfAny(new[] { '@', '\\', '\r', '\n' }) < 0) packet[key] = label;
        }
    }

    private void Send()
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 65536 };
        while (!queue.IsAddingCompleted)
        {
            try
            {
                using (var stream = new NamedPipeClientStream(".", Pipe, PipeDirection.Out,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Identification))
                {
                    client = stream;
                    stream.Connect(150);
                    using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
                    foreach (var frame in queue.GetConsumingEnumerable())
                    {
                        if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (long)frame["SourceUtc"] > 500) continue;
                        var bytes = Encoding.UTF8.GetBytes(json.Serialize(frame));
                        if (bytes.Length > 65536) continue;
                        writer.Write(bytes.Length);
                        writer.Write(bytes);
                        writer.Flush();
                    }
                }
            }
            catch (Exception) { if (!queue.IsAddingCompleted) Thread.Sleep(150); }
            finally { client = null; }
        }
    }
}
