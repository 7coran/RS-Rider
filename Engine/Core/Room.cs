namespace Sapien.Core;

/// <summary>Hands out runs of places in one long buffer and takes them back. The smallest gap that fits goes first; neighbours that come back become one gap again.</summary>
public sealed class Room(uint size)
{
    public const uint Full = uint.MaxValue;
    readonly SortedSet<(uint size, uint at)> _gaps = size > 0 ? [(size, 0)] : [];
    readonly SortedDictionary<uint, uint> _byStart = size > 0 ? new() { [0] = size } : [];
    readonly Dictionary<uint, uint> _byEnd = size > 0 ? new() { [size] = 0 } : [];

    public uint Size => size;
    public uint Used { get; private set; }

    /// <summary>The first place of a run, or Full when no gap is long enough.</summary>
    public uint Take(uint n)
    {
        if (n == 0) return 0;
        var gap = _gaps.GetViewBetween((n, 0), (uint.MaxValue, uint.MaxValue)).Min;
        if (gap.size < n) return Full;
        Remove(gap.at, gap.size);
        if (gap.size > n) Add(gap.at + n, gap.size - n);
        Used += n;
        return gap.at;
    }

    public void Give(uint at, uint n)
    {
        if (n == 0) return;
        Used -= n;
        if (_byStart.TryGetValue(at + n, out uint after)) { Remove(at + n, after); n += after; }
        if (_byEnd.TryGetValue(at, out uint before)) { uint length = at - before; Remove(before, length); at = before; n += length; }
        Add(at, n);
    }

    void Add(uint at, uint n) { _gaps.Add((n, at)); _byStart[at] = n; _byEnd[at + n] = at; }
    void Remove(uint at, uint n) { _gaps.Remove((n, at)); _byStart.Remove(at); _byEnd.Remove(at + n); }
}
