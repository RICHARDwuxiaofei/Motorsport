using System.Net;
using Microsoft.AspNetCore.Http;
using Nagi.Core;
using Nagi.GameAdapters;
using Nagi.Server;
using Nagi.Storage;
using static Nagi.Checks.Test;

namespace Nagi.Checks;

internal static class ServerChecks
{
    public static void All()
    {
        Run("Viewer network requires a dedicated private socket, exact guest and endpoint", () =>
        {
            // In-memory requests only. No LAN sockets or firewall changes.
            var server = new IPAddress(new byte[] { 10, 0, 0, 2 });
            var guest = new IPAddress(new byte[] { 10, 0, 0, 3 });
            var opt = new Options { Viewer = new(true, server.ToString(), guest.ToString()) };
            var c = new DefaultHttpContext();
            c.Connection.LocalPort = opt.Viewer.Port;
            c.Connection.LocalIpAddress = server;
            c.Connection.RemoteIpAddress = guest;
            c.Request.Host = new HostString(server.ToString(), opt.Viewer.Port);
            c.Request.Method = "GET";
            bool Allowed(bool viewer) => Access.Allowed(opt, c.Connection, c.Request, viewer);
            Is(Allowed(true) && !Allowed(false), "management barred");
            Is(!Access.Allowed(new Options(), c.Connection, c.Request, true), "default disabled");
            c.Request.Method = "POST"; c.Request.Headers["X-Nagi-Request"] = "local";
            Is(!Allowed(true), "LAN writes barred");
            c.Request.Method = "GET"; c.Connection.RemoteIpAddress = IPAddress.Loopback;
            Is(!Allowed(true), "different peer");
            c.Connection.LocalPort = opt.Port;
            c.Connection.LocalIpAddress = IPAddress.Loopback;
            Is(!Allowed(false), "invalid Host");
            c.Request.Host = new HostString("localhost", opt.Port);
            Is(Allowed(false), "local management");
            c.Request.Headers.Origin = "https://example.org";
            Is(!Allowed(false), "foreign origin");
            Is(!ViewerNetwork.PrivateV4("localhost") && !ViewerNetwork.PrivateV4("0.0.0.0") &&
                !ViewerNetwork.PrivateV4("127.0.0.1") && ViewerNetwork.PrivateV4(server.ToString()), "private IPv4 only");
            Throws<ArgumentException>(() => Options.Parse(["--demoo"]));
            Throws<ArgumentException>(() => Options.Parse(["--data"]));
            Throws<ArgumentException>(() => Options.Parse(["--port", "1234", "--port", "1235"]));
        });

        Run("Frozen source pages are still stale after L0 replay and L1 regeneration", () =>
        {
            using var journal = new Journal(StorageChecks.Temp(), CaptureMode.Practice);
            var writer = new Recorder(journal);
            string id = "";
            for (int i = 0; i < 131; i++)
            {
                var raw = StorageChecks.Frame(i).Raw with { StalePages = i == 85 };
                writer.AddAsync(new(raw, Decoder.Decode(raw))).GetAwaiter().GetResult();
                id = writer.Session!.Id;
            }
            writer.EndAsync("Finished").GetAwaiter().GetResult();
            Equal(Verdict.Pending, journal.Laps(id)[0].Verdict);
            Equal(Phase.Stale, journal.Read(id, Decoder.Decode, 85, 85).Single().Single().Sample.Phase);
            Equal(131L, journal.InspectAsync(journal.Session(id)!, true, Decoder.Decode, default).Result.Frames);
            Equal(131L, journal.InspectAsync(journal.Session(id)!, false, Decoder.Decode, default).Result.Frames);
            Equal(0, journal.ChallengeState().Count);
        });
    }
}
