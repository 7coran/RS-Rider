using System.Numerics;

namespace Sapien.Interface;

/// <summary>Small pictures over places in the world, seen through walls: what the tracking skills found. Made once, afterwards only moved.</summary>
public sealed class SenseSigns
{
    public const int Most = 24;
    readonly Element[] _sign = new Element[Most];
    readonly int[] _icon = new int[Most];
    readonly uint[] _tint = new uint[Most];
    int _n, _shown;

    public SenseSigns(Element parent)
    {
        var root = Ui.Box(parent, "sense-signs");
        for (int i = 0; i < Most; i++) { _sign[i] = Ui.Box(root, "sense-sign gone"); _icon[i] = -1; }
    }

    public void Begin() => _n = 0;

    /// <param name="at">Its middle, in panel units.</param><param name="scale">1 = as large as on the compass.</param>
    public void Put(Vector2 at, float scale, MapIcon icon, uint tint)
    {
        if (_n == Most) return;
        var e = _sign[_n];
        if (_icon[_n] != (int)icon) { _icon[_n] = (int)icon; e.Image = Art.Map(icon); }
        if (_tint[_n] != tint) { _tint[_n] = tint; e.Tint = Colour.Rgba(tint); }
        e.Shift = new(at.X - 13f, at.Y - 13f);
        e.Scale = new(scale, scale);
        if (_n >= _shown) Ui.On(e, "gone", false);
        _n++;
    }

    public void End()
    {
        for (int i = _n; i < _shown; i++) Ui.On(_sign[i], "gone", true);
        _shown = _n;
    }
}
