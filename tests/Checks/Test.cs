using System.Diagnostics;

namespace Nagi.Checks;

public static class Test
{
    public static int Passed { get; private set; }
    public static void Is(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void Equal<T>(T want, T got, string? detail = null) =>
        Is(EqualityComparer<T>.Default.Equals(want, got), $"{detail} expected {want}, got {got}");

    public static void Run(string title, Action check)
    {
        var start = Stopwatch.GetTimestamp();
        check();
        Passed++;
        Console.WriteLine($"PASS {title} ({Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms)");
    }

    public static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
