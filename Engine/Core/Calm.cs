using System.Runtime;

namespace Sapien;

/// <summary>
/// Keeps .NET from cleaning its memory in the middle of play, which stops the game for 1 to 18 ms: room for minutes of play is set aside while loading, and again whenever
/// nobody minds (a menu, lying dead). If it runs out before that, memory is cleaned the usual way.
/// </summary>
public static class Calm
{
    const long Room = 200L << 20;
    static long _from;
    static bool _on;

    /// <summary>Cleans up and sets the room aside: some 30 ms.</summary>
    public static void Begin()
    {
        Leave();
        try { _on = GC.TryStartNoGCRegion(Room); }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidOperationException) { _on = false; }       // a computer with too little memory
        _from = GC.GetTotalAllocatedBytes();
    }

    /// <summary>Every frame. <paramref name="now"/>: a longer frame would not be noticed.</summary>
    public static void Tend(bool now)
    {
        if (now && _on && GC.GetTotalAllocatedBytes() - _from > Room / 4) Begin();
    }

    /// <summary>Back to the usual cleaning. False: it was that already.</summary>
    public static bool Leave()
    {
        if (GCSettings.LatencyMode != GCLatencyMode.NoGCRegion) return false;
        try { GC.EndNoGCRegion(); return true; } catch (InvalidOperationException) { return false; }        // the room ran out a moment ago
    }
}
