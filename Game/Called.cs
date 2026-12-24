namespace Rider.Game;

public sealed partial class Riding
{
    /// <summary>A side that was asked for by voice, however early: -1 left, 0 straight on, 1 right. It stands until a junction has such a road and that is taken.</summary>
    public int? Called { get; private set; }
    /// <returns>The road at the junction ahead, or null when the next one has none: then it is the first junction that does.</returns>
    public Turn? Call(int side) { (Called, _picked) = (side, null); return Calls(); }
    public void Uncall() => (Called, _picked) = (null, null);
    Turn? Calls() { if (Planned != null) Called = null; if (Called is not { } side || Aside(Ways(), side) is not { } to) return null; _picked = to; return to; }
    /// <summary>What somebody means who says left: what the sign there calls left, or else the outer one of a fork that opens only a little.</summary>
    static Turn? Aside(Turn[] ways, int side)
    {
        if (ways.Length < 2) return null; if (side == 0) return ways.MinBy(w => MathF.Abs(w.Angle)); Turn? best = null;
        foreach (var w in ways) if (w.Angle * side > 28 && (best is not { } b || MathF.Abs(w.Angle * side - 90) < MathF.Abs(b.Angle * side - 90))) best = w;
        return best ?? ((side < 0 ? ways[0] : ways[^1]) is var outer && outer.Angle * side > 12 ? outer : null);
    }
}
