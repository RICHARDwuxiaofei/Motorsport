using System.Text.Json;
using System.Text.RegularExpressions;
using Nagi.Core;

namespace Nagi.Server;

public sealed record Tile(string Id, string Kind, int X, int Y, int W, int H, double Scale,
    string Unit, string Color, double Opacity, bool Title, int Seconds, string[] Fields,
    double Rotation = 0, double Zoom = 1);
public sealed record Preset(string Id, string Name, Tile[] Items);
public sealed record LayoutBook(int Schema, string Active, bool Locked, Preset[] Presets);

/// <summary>Server-side persistence so an OBS browser source can follow layout changes from another window.</summary>
public sealed partial class LayoutStore(Options options)
{
    private static readonly HashSet<string> Broadcast = ["brand", "timer", "map", "speed", "pedals", "best", "challenge", "tyres", "duration"];
    private static readonly HashSet<string> Driver = [.. Broadcast, "stats", "sectors", "fuel", "wheel", "curve", "gforce", "system", "status"];
    private static readonly HashSet<string> Channels =
        ["speed", "rpm", "gear", "throttle", "brake", "clutch", "handbrake", "steer", "current", "delta", "last",
         "personal", "session", "today", "previous", "ideal", "pressure", "temperature", "brakes", "fuel", "aids",
         "elapsed", "laps", "valid", "distance", "challenge", "best", "engine", "weather", "version", "progress"];
    private readonly object gate = new();
    private long version;
    public long Version => Interlocked.Read(ref version);
    private string PathFor(bool overlay) => Path.Combine(options.DataDirectory, "layouts",
        overlay ? "overlay.json" : "driver.json");

    [GeneratedRegex("^[a-zA-Z0-9_-]{1,48}$", RegexOptions.CultureInvariant)]
    private static partial Regex Id();
    [GeneratedRegex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex Color();

    public static bool Valid(LayoutBook? layout, bool overlay)
    {
        if (layout is not { Schema: 1, Presets.Length: >= 1 and <= 16 } || layout.Active == null) return false;
        var ids = new HashSet<string>();
        foreach (var p in layout.Presets)
        {
            if (p?.Id == null || !Id().IsMatch(p.Id) || !ids.Add(p.Id) || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > 44 || p.Name.Any(char.IsControl) || p.Items is not { Length: >= 1 and <= 32 }) return false;
            var names = new HashSet<string>();
            var cells = new bool[24,24];
            foreach (var t in p.Items)
            {
                if (t?.Id == null || !names.Add(t.Id) || !Id().IsMatch(t.Id) || !(overlay ? Broadcast : Driver).Contains(t.Kind) ||
                    t.X is < 0 or >= 24 || t.Y is < 0 or >= 24 || t.W is < 2 or > 24 || t.H is < 2 or > 24 ||
                    t.X + t.W > 24 || t.Y + t.H > 24 || t.Scale is < .6 or > 2 || t.Opacity is < 0 or > 1 ||
                    t.Seconds is < 5 or > 120 || t.Unit is not ("metric" or "imperial" or "bar" or "kpa") ||
                    t.Zoom is < .5 or > 4 || t.Rotation is < -360 or > 360 ||
                    t.Color == null || !Color().IsMatch(t.Color) || t.Fields is not { Length: <= 32 } ||
                    t.Fields.Any(f => !Channels.Contains(f))) return false;
                for (int x = t.X; x < t.X + t.W; x++)
                    for (int y = t.Y; y < t.Y + t.H; y++)
                    {
                        if (cells[x,y]) return false;
                        cells[x,y] = true;
                    }
            }
        }
        return ids.Contains(layout.Active);
    }

    public LayoutBook? Get(bool overlay)
    {
        lock (gate)
        {
            string file = PathFor(overlay);
            if (!File.Exists(file)) return null;
            var book = JsonSerializer.Deserialize<LayoutBook>(File.ReadAllBytes(file), Wire.Json);
            if (!Valid(book, overlay)) throw new InvalidDataException("Invalid layout file");
            return book;
        }
    }

    public object? ForViewer()
    {
        var book = Get(true);
        if (book == null) return null;
        var preset = book.Presets.Single(p => p.Id == book.Active);
        // Do not expose custom preset names, inactive pages, identifiers or driver settings.
        return new { items = preset.Items.Select((t, i) => t with { Id = "widget-" + i }) };
    }

    public void Save(bool overlay, LayoutBook book)
    {
        if (!Valid(book, overlay)) throw new ArgumentException("Invalid layout");
        lock (gate)
        {
            var file = PathFor(overlay);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + ".tmp";
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(book, Wire.Json));
            File.Move(tmp, file, true);
            Interlocked.Increment(ref version);
        }
    }
}
