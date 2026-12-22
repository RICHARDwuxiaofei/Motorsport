namespace Nagi.Core;

public sealed class RouteBuilder
{
    private readonly List<RoutePoint> points = [];
    private long lastUs = -1;
    private double spacing = 1.2;
    public int Count => points.Count;
    public bool Discontinuous { get; private set; }

    public void Add(Sample s, long us)
    {
        if (s.Location is not { } v || s.Phase != Phase.Live || s.InPit == true || s.PlayerControlled == false)
            return;
        if (lastUs >= 0 && us - lastUs < 40000) return;
        if (points.Count > 0)
        {
            var last = points[^1];
            var meters = Math.Sqrt(Math.Pow(v.X - last.X, 2) + Math.Pow(v.Z - last.Z, 2));
            if (meters < spacing) return;
            if (meters > 25 + Math.Max(0, us - lastUs) * 0.0002)
            {
                Discontinuous = true;
                points.Clear();
            }
        }
        if (points.Count >= 6000)
        {
            // Preserve the origin and order even on an unusually long open route.
            for (int i = 0; i < 3000; i++) points[i] = points[2 * i];
            points.RemoveRange(3000, 3000);
            spacing *= 1.7;
        }
        points.Add(new(v.X, v.Z, s.Progress, s.Sector));
        lastUs = us;
    }

    public Route Snapshot(bool complete, bool open) => new(points.ToArray(), complete && !Discontinuous, open);
}
