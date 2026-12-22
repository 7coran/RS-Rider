using Sapien.Combat;

namespace Sapien.Online;

/// <summary>
/// A body has one number in the whole world, whichever server it is on, and there are 65,534 of them. No server knows more than a few thousand
/// bodies at a time, and what it keeps of them for every player must be no longer than that: so each body it knows gets a spot in its tables, and
/// everything in <see cref="Host"/> that is "by spot" is by that. Only numbers go over a line.
/// </summary>
public sealed partial class Host
{
    /// <summary>By number: the spot, 0 = none. By spot: the number.</summary>
    readonly ushort[] _spotOf = new ushort[Protocol.MostBodies + 1];
    readonly int[] _idAt;
    readonly Stack<int> _emptySpots = new();
    /// <summary>Ticks for which a spot stays empty after its body has left: longer than anybody fights or is told of who is gone.</summary>
    const int Empty = 240;

    int SpotOf(int id) => (uint)id < (uint)_spotOf.Length ? _spotOf[id] : 0;

    /// <summary>The spot of this body; a new one if it has none; 0 when all are taken: then nobody is told of it.</summary>
    int Spot(Body b)
    {
        if (SpotOf(b.Id) is var had and not 0) return had;
        if ((uint)b.Id >= (uint)_spotOf.Length) return 0;
        if (!_emptySpots.TryPop(out int spot)) { if (_top + 1 >= _most) return 0; spot = ++_top; }
        (_spotOf[b.Id], _idAt[spot], _leftAt[spot]) = ((ushort)spot, b.Id, Tick);
        return spot;
    }

    /// <summary>Its body has long left: the spot is free, unless somebody still has to be told that it went.</summary>
    void Clear(int spot)
    {
        if (Fight.Find(_idAt[spot]) != null) return;
        foreach (var g in _guests) if (g.Circle.SlotOf[spot] != 255) return;
        foreach (var g in _expected.Values) if (g.Circle.SlotOf[spot] != 255) return;
        foreach (var g in _guests) g.Clear(spot);
        foreach (var g in _expected.Values) g.Clear(spot);
        (_spotOf[_idAt[spot]], _idAt[spot]) = (0, 0);
        (_worn[spot], _outfit[spot], _generation[spot], _rounds[spot], _hidden[spot], _deep[spot], _copyOf[spot]) = (default, 0, 0, 0, false, false, null);
        (_hidAt[spot], _actTick[spot], _act[spot], _sudden[spot]) = (0, 0, 0, 0);
        for (int back = 0; back < Protocol.Kept; back++) _rows[(back * _most + spot) * 4] = 0;
        _emptySpots.Push(spot);
    }
}
