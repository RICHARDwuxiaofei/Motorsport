using System.Buffers.Binary;
using System.IO.Pipes;
using Encoding = System.Text.Encoding;
using System.Text.Json;
using Nagi.Core;
using Nagi.GameAdapters;
using static Nagi.Checks.Test;

namespace Nagi.Checks;

internal static class InputChecks
{
    public static byte[] Hub(long utc) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        Protocol = 1, SourceUtc = utc, Game = "AssettoCorsaEvo", Spectating = false,
        SpeedKmh = 130, Rpms = 8120, Gear = "N", Throttle = 25.0, Brake = 52.5,
        TyrePressureFrontLeft = 2.0, TyrePressureUnit = "bar", TyreTemperatureFrontLeft = 212.0,
        TemperatureUnit = "F", CarModel = "ks_bmw_m4_gt3", TrackName = "Nürburgring",
        TrackConfig = "gp", CompletedLaps = 2, CurrentLapTime = 45244,
        Sector1Time = 33200, CurrentSectorIndex = 1, IsLapValid = false
    });

    public static void All()
    {
        Run("SimHub units, freshness and exact-source matching", () =>
        {
            var packet = Hub(900);
            var hub = SimHub.Decode(packet, 1000).Data;
            Equal(.25, hub.Throttle); Equal(.525, hub.Brake); Equal(0, hub.Gear);
            Equal(100.0, hub.TyreCore![0]); Is(hub.Pressure![0] is > 29 and < 30, "bar to psi");
            var primary = Kunos.Decode(Synthetic.Evo());
            var combined = Decoder.Decode(Synthetic.Evo() with { Auxiliary = packet });
            Equal(primary.Speed, combined.Speed); Equal(true, combined.LapValid);
            Equal(33200, combined.SplitsMs![0]); Equal(Wire.Bridge, combined.Supplement);
            Is(!SimHub.Matches(primary, hub with { CurrentMs = 1 }), "timing mismatch");
            Is(!SimHub.Matches(primary, hub with { Info = hub.Info with { Layout = "Sprint" } }), "layout mismatch");
            Is(!SimHub.Matches(primary, hub with { Completed = 3 }), "other lap");
            Throws<InvalidDataException>(() => SimHub.Decode(packet, 5000));
        });
        if (OperatingSystem.IsWindows()) Run("Local named pipe to hub decoder", () => PipeAsync().GetAwaiter().GetResult());
        Run("DiRT extradata 3 leaves unsupported fields absent", () =>
        {
            byte[] b = new byte[264];
            Synthetic.F(b, 28, 25); Synthetic.F(b, 132, 10); Synthetic.F(b, 148, 710);
            Synthetic.F(b, 116, .5f); Synthetic.F(b, 124, .25f); Synthetic.F(b, 244, 5000); Synthetic.F(b, 8, 1000);
            Synthetic.F(b, 220, 200);
            var raw = new Snapshot(0, 0, Wire.Udp, b, [], Encoding.UTF8.GetBytes("DiRT 4"));
            var s = Decoder.Decode(raw);
            Equal(90d, s.Speed); Equal(-1, s.Gear); Equal(7100, s.Rpm); Equal(.2, s.Progress);
            Is(s.Info.OpenRoute && s.Info.Track == null && s.LapValid == null && s.Pressure == null, "unknown route");
            Throws<InvalidDataException>(() => Decoder.Decode(raw with { Physics = b[..120] }));
        });
        Run("Synthetic cycle includes pits, disconnect and reconstruction", () =>
        {
            Is(Demo.At(450000).InPit == true, "pits");
            Equal(Phase.Disconnected, Demo.At(461000).Phase);
            Equal(Phase.Live, Demo.At(Demo.CycleMs).Phase);
            var track = new LapTracker(new("test", Demo.Circuit, Wire.Demo, CaptureMode.Demo, 0, false));
            for (long i = 0; i < 350000; i += 200)
            {
                var raw = Demo.Raw(i, i * 1000, i);
                track.Add(new(raw, Decoder.Decode(raw)), i / 200);
            }
            Equal(3, track.Completed.Count);
            Equal(2, track.Completed.Count(x => x.Verdict == Verdict.Valid));
            Equal(1, track.Completed.Count(x => x.Verdict == Verdict.Invalid));
            Is(track.Completed.All(x => !x.Credited) && track.CurrentRoute().Complete, "demo isolation");
        });
    }

    private static async Task PipeAsync()
    {
        var name = "Nagi.Check." + Guid.NewGuid().ToString("N");
        var server = new HubReceiver(name);
        using var ct = new CancellationTokenSource(5000);
        var listener = server.ListenAsync(ct.Token);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous);
        await client.ConnectAsync(ct.Token);
        var bytes = Hub(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length);
        await client.WriteAsync(prefix, ct.Token);
        await client.WriteAsync(bytes, ct.Token);
        while (server.Latest == null) await Task.Delay(5, ct.Token);
        Equal(8120, server.Latest.Data.Rpm);
        ct.Cancel();
        try { await listener; } catch (OperationCanceledException) { }
    }
}
