using System.Text.RegularExpressions;
using Nagi.Core;
using Nagi.Storage;

namespace Nagi.Server;

internal static partial class Api
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    private static IResult Json(object? value) => value == null
        ? Results.Text("null", "application/json") : Results.Json(value, Wire.Json);
    private static IResult Shell() => File.Exists(Path.Combine(Root, "index.html"))
        ? Results.File(Path.Combine(Root, "index.html"), "text/html; charset=utf-8")
        : Results.Text("Build the web client and restart Nagi Motorsport.", statusCode: 503);

    [GeneratedRegex(@"^[a-zA-Z0-9_-]{1,128}\.(js|css|woff2?|svg|png)$", RegexOptions.CultureInvariant)]
    private static partial Regex AssetName();
    private static IResult Asset(string name)
    {
        if (!AssetName().IsMatch(name)) return Results.NotFound();
        var path = Path.Combine(Root, "assets", name);
        if (!File.Exists(path)) return Results.NotFound();
        return Results.File(path, Path.GetExtension(name) switch
        {
            ".js" => "text/javascript", ".css" => "text/css", ".svg" => "image/svg+xml",
            ".woff2" => "font/woff2", ".woff" => "font/woff", _ => "image/png"
        });
    }

    private static bool IsOverlay(string kind) => kind switch
    {
        "driver" => false, "overlay" => true, _ => throw new ArgumentException("Invalid view")
    };

    public static void Register(WebApplication app)
    {
        app.MapGet("/", () => Results.Redirect("/dashboard"));
        app.MapGet("/notices", () => Results.File(Path.Combine(Root, "web-notices.txt"), "text/plain; charset=utf-8"));
        foreach (var path in new[] { "/dashboard", "/editor", "/history", "/history/session/{id}",
                     "/history/lap/{id}", "/challenge", "/settings", "/debug", "/overlay/editor" })
            app.MapGet(path, Shell);

        // These are the only four routes admitted on the optional viewer socket.
        var viewer = new ViewerEndpoint();
        app.MapGet("/assets/{name}", Asset).WithMetadata(viewer);
        app.MapGet("/overlay", Shell).WithMetadata(viewer);
        app.MapGet("/api/viewer/layout", (LayoutStore layouts) => Json(layouts.ForViewer())).WithMetadata(viewer);
        app.MapGet("/ws/overlay", (HttpContext c, Streaming stream) =>
            stream.Handle(c, true, app.Lifetime.ApplicationStopping)).WithMetadata(viewer);

        app.MapGet("/ws/driver", (HttpContext c, Streaming stream) =>
            stream.Handle(c, false, app.Lifetime.ApplicationStopping));
        app.MapGet("/api/live", (Streaming stream) => Json(stream.Summary()));
        // Only the local controller can see this identity. A port alone cannot identify a process.
        var instance = app.Services.GetRequiredService<Streaming>().Instance;
        app.MapGet("/api/instance", (Options o, Live live) => Json(new
        {
            product = "Nagi Motorsport", instance, pid = Environment.ProcessId, o.Port, o.Mode, live.Ready
        }));
        app.MapGet("/api/settings", (Options o) => Json(new
        {
            o.Mode, o.Port, o.SampleHz, o.SimHub, o.DirtGame, o.DirtPort,
            lanEnabled = o.Viewer.Enabled, viewerPort = o.Viewer.Port, version = "0.1.0"
        }));
        app.MapGet("/api/layouts/{kind}", (string kind, LayoutStore layouts) => Json(layouts.Get(IsOverlay(kind))));
        app.MapPut("/api/layouts/{kind}", (string kind, LayoutBook book, LayoutStore layouts) =>
        {
            layouts.Save(IsOverlay(kind), book);
            return Results.NoContent();
        });

        app.MapPost("/api/control/{action}", (string action, Options o, Live live, HttpContext c) =>
        {
            if (action == "stop")
            {
                if (c.Request.Headers.TryGetValue("X-Nagi-Instance", out var expected) && expected != instance)
                    return Results.Conflict();
                c.Response.OnCompleted(() => { app.Lifetime.StopApplication(); return Task.CompletedTask; });
                return Results.Accepted();
            }
            if (o.Mode == CaptureMode.Practice || live.Ended || !live.Ready) return Results.Conflict();
            switch (action)
            {
                case "pause": live.Paused = true; live.Offline = false; break;
                case "offline": live.Offline = true; live.Paused = false; break;
                case "resume": live.Offline = live.Paused = false; break;
                default: return Results.BadRequest();
            }
            return Results.NoContent();
        });

        app.MapGet("/api/challenge", (Journal j) => Json(new { state = j.ChallengeState(), laps = j.Credits() }));
        app.MapPost("/api/challenge/{action}", (string action, Journal j, Live live) =>
        {
            if (!live.Ready || live.StorageError != null || live.Latest.Phase is not (Phase.Waiting or Phase.Disconnected))
                return Results.Conflict();
            var state = j.SetChallenge(action);
            live.Stats = j.Statistics(null, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            return Json(state);
        });

        app.MapGet("/api/history", (Journal j, string? date, string? game, string? car, string? track) =>
            Json(j.History(date, game, car, track)));
        app.MapGet("/api/history/progression", (Journal j, string? date, string? game, string? car, string? track) =>
            Json(j.Progression(date, game, car, track)));
        app.MapGet("/api/sessions/{id}", (string id, Journal j) => j.Session(id) is { } run
            ? Json(new { run, laps = j.Laps(id), events = j.Events(id), chunks = j.Chunks(id).Count }) : Results.NotFound());
        app.MapGet("/api/laps/{id}", (string id, Journal j) =>
        {
            if (j.FindLap(id) is not { } lap) return Results.NotFound();
            var run = j.Session(lap.RunId);
            return Json(new { lap, run, peers = j.PeerLaps(lap, run) });
        });
        app.MapGet("/api/sessions/{id}/trace", (string id, Archive a, CancellationToken ct) => a.Trace(id, null, ct));
        app.MapGet("/api/laps/{id}/trace", (string id, Archive a, Journal j, CancellationToken ct) =>
            j.FindLap(id) is { } lap ? a.Trace(lap.RunId, lap, ct) : Results.NotFound());
        app.MapGet("/api/sessions/{id}/export/{format}", (string id, string format, Archive a, CancellationToken ct) =>
            a.ExportAsync(id, format, ct));
        app.MapPost("/api/sessions/{id}/{action}", (string id, string action, Archive a, CancellationToken ct) =>
            a.InspectAsync(id, action, ct));
    }
}
