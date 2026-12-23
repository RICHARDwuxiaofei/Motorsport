using System.Text;
using Nagi.Launcher;
using static Nagi.Checks.Test;

namespace Nagi.Checks;

internal static class LauncherChecks
{
    public static void All()
    {
        Run("Launcher protects malformed, unsupported and externally changed configuration", () => WithConfig((root, path) =>
        {
            var doc = new ConfigDocument(root);
            var cfg = new ServerConfig { DataDirectory = "custom folder", Port = 6173 };
            Throws<InvalidOperationException>(() => doc.Save(cfg));
            doc.Reload();
            Is(doc.Error == null && !doc.CanRestore, "missing file can use defaults");
            doc.Save(cfg);
            Equal(cfg, doc.Value);
            var current = File.ReadAllText(path);
            doc.Save(cfg);
            Is(!doc.CanRestore, "unchanged startup must not replace the last backup");
            foreach (var broken in new[] { "", "null", "{", """{"port":0}""", """{"lan":null}""",
                """{"port":6001,"port":6002}""", """{"newField":true}""", """{"sampleHz":61}""" })
            {
                File.WriteAllText(path, broken);
                doc.Reload();
                Is(doc.Error != null, "bad config must block launch");
                Throws<InvalidOperationException>(() => doc.Save(new ServerConfig()));
                Equal(broken, File.ReadAllText(path));
            }
            File.WriteAllText(path, current, new UTF8Encoding(true));
            doc.Reload();
            Equal(cfg, doc.Value);
            Is(doc.Error == null, "UTF-8 BOM config");
            File.WriteAllText(path, """{"port":6565}""");
            Throws<InvalidOperationException>(() => doc.Save(cfg));
            doc.Reload();
            Equal(6565, doc.Value.Port);
            File.Delete(path);
            Throws<InvalidOperationException>(() => doc.Save(cfg));
            Is(!File.Exists(path), "never recreate an externally deleted config");
        }));

        Run("Launcher rotates validated backups and keeps damaged originals for recovery", () => WithConfig((root, path) =>
        {
            var doc = new ConfigDocument(root);
            doc.Reload();
            var cfg = new ServerConfig { DataDirectory = "local runs", Port = 6103 };
            doc.Save(new ServerConfig());
            doc.Save(cfg);
            doc.Save(cfg with { Port = 6104 });
            Is(doc.CanRestore, "last valid config");
            const string damaged = """{"dataDirectory":"test""";
            File.WriteAllText(path, damaged);
            doc.Reload();
            doc.Restore();
            Equal(cfg, doc.Value);
            doc.Reload();
            Is(doc.Error == null && doc.Value == cfg, "successful recovery must persist");
            var folder = Path.Combine(root, ".local");
            Equal(damaged, File.ReadAllText(Directory.GetFiles(folder, "config.replaced-*.json").Single()));
            File.WriteAllText(Path.Combine(folder, "config.previous.json"), "{");
            Throws<System.Text.Json.JsonException>(doc.Restore);
            doc.Reload();
            Equal(cfg, doc.Value);
        }));

        Run("Native dashboard telemetry client decodes driver stream and freezes on disconnect", () => WithConfig((root, _) =>
        {
            // Legacy launcher-prefs without preferNativeDashboard must default to true.
            var prefsPath = ConfigStore.PrefsPath(root);
            Directory.CreateDirectory(Path.GetDirectoryName(prefsPath)!);
            File.WriteAllText(prefsPath, """{"lastMode":"Practice","autoOpenDashboard":true}""");
            var prefs = ConfigStore.LoadPrefs(root);
            Is(prefs.PreferNativeDashboard, "default prefers zero-browser native dashboard");
            Is(!prefs.DashboardFullscreen && !prefs.DashboardHighFps && !prefs.DashboardImperial, "new dashboard prefs default false");

            // Secondary monitor geometry persistence and unplugged-display safety
            var onSecond = ConfigStore.ClampWindowRect(1940, 40, 1480, 860, 0, 0, 3840, 1080);
            Is(onSecond is { Left: 1940, Top: 40, Width: 1480, Height: 860 }, "valid secondary monitor bounds preserved");
            var clampedEdge = ConfigStore.ClampWindowRect(3100, 350, 1480, 860, 0, 0, 3840, 1080);
            Is(clampedEdge is { Left: 2360, Top: 220, Width: 1480, Height: 860 }, "partially off-edge window clamped cleanly");
            var unplugged = ConfigStore.ClampWindowRect(1940, 40, 1480, 860, 0, 0, 1920, 1080);
            Is(unplugged == null, "unplugged monitor falls back to primary CenterScreen");
            var tooSmall = ConfigStore.ClampWindowRect(50, 50, 500, 400, 0, 0, 1920, 1080);
            Is(tooSmall is { Width: 1120, Height: 680 }, "minimum dashboard dimensions enforced");

            var savedPrefs = prefs with { DashboardLeft = 1940, DashboardTop = 40, DashboardWidth = 1480, DashboardHeight = 860, DashboardFullscreen = true, DashboardHighFps = true, DashboardImperial = true };
            ConfigStore.SavePrefs(root, savedPrefs);
            var reloadedPrefs = ConfigStore.LoadPrefs(root);
            Equal(savedPrefs, reloadedPrefs);

            using var client = new TelemetryClient(5279);
            void Feed(string json)
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                client.ApplyMessage(bytes, bytes.Length);
            }
            Feed("""{"type":"session","data":{"game":"ACEVO","track":"Nurburgring","layout":"Gp Strecke","car":"BMW M4 GT3"}}""");
            Feed("""{"type":"drive","mode":"Practice","phase":"Live","source":"ACEVO","recording":true,"lap":3,"time":10000,"data":{"speed":214.5,"gear":4,"rpm":7100,"maxRpm":8200,"throttle":0.95,"brake":0.0,"steer":-18.5,"tcActive":true,"absActive":false,"currentMs":42100,"deltaMs":-230,"lapValid":true,"location":{"x":10,"z":20}}}""");
            Feed("""{"type":"stats","entry":"Active","run":{"challenge":true},"data":{"personalBest":114500,"challenge":{"armed":true,"rule":"Completed","count":5,"completedCount":7,"target":1000}}}""");
            Feed("""{"type":"map","data":{"complete":true,"open":false,"points":[{"x":0,"z":0},{"x":10,"z":20},{"x":20,"z":0}]}}""");
            // Subsequent disconnect frame with null data must freeze prior speed/gear/lap values.
            Feed("""{"type":"drive","mode":"Practice","phase":"Disconnected","recording":false,"lap":3,"data":null}""");

            client.Read(s =>
            {
                Equal("Nurburgring", s.Track);
                Equal("BMW M4 GT3", s.Car);
                Equal("Disconnected", s.Phase);
                Is(s.HasDrive, "retains live flag");
                Equal(214.5, s.Speed);
                Equal(4, s.Gear);
                Equal(42100d, s.CurrentMs);
                Equal(true, s.TcActive);
                Equal(5, s.ChallengeCount);
                Equal(7, s.ChallengeCompleted);
                Equal("Active", s.ChallengeEntry);
                Equal(3, s.RoutePoints.Length);
                Equal(1, s.Trace.Count);
            });
        }));
    }

    private static void WithConfig(Action<string, string> test)
    {
        var folder = Directory.CreateTempSubdirectory("NagiConfigTests-");
        try { test(folder.FullName, ConfigStore.ConfigPath(folder.FullName)); }
        finally { folder.Delete(true); }
    }
}
