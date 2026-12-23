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
    }

    private static void WithConfig(Action<string, string> test)
    {
        var folder = Directory.CreateTempSubdirectory("NagiConfigTests-");
        try { test(folder.FullName, ConfigStore.ConfigPath(folder.FullName)); }
        finally { folder.Delete(true); }
    }
}
