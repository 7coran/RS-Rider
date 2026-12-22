using System.Numerics;
using Rider.Rules;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>The round map in the corner: the roads about, turned so that ahead is up, and what lies beside them.</summary>
sealed class SmallMap
{
    /// <summary>Half its width on the screen, and what it shows of the world.</summary>
    const float Half = 112, Metres = 62, Scale = Half / Metres;
    readonly Play _play; readonly Element _box, _north, _way; readonly Element[] _roads = new Element[300]; readonly (Element Dot, string Kind)[] _dots;
    readonly (Vector2 A, Vector2 B, float Wide)[] _parts;

    public SmallMap(Element on, Play play)
    {
        _play = play; _box = Ui.Box(on, "map"); Ui.Box(_box, "map-ground"); var centre = Ui.Box(_box, "map-centre");
        _parts = [.. play.Roads.All.SelectMany(r => Apart(r.Points).Select(p => (p.A, p.B, r.Wide)))];
        for (int i = 0; i < _roads.Length; i++) _roads[i] = Ui.Box(centre, "map-road gone");
        _dots = [.. play.Roads.Spots.Select(s => (Ui.Box(centre, "map-dot map-" + s.Kind + " gone"), s.Kind))];
        _way = Ui.Box(centre, "map-goal gone"); Ui.Box(_way, "map-goal-in"); Ui.Box(centre, "map-me"); Ui.Box(_box, "map-rim"); _north = Ui.Text(_box, "map-north", "N");
    }

    /// <summary>A road's line in pieces of four metres and more: finer than this nobody sees here.</summary>
    static IEnumerable<(Vector2 A, Vector2 B)> Apart(Vector3[] way)
    {
        var a = new Vector2(way[0].X, way[0].Z);
        for (int i = 1; i < way.Length; i++) { var b = new Vector2(way[i].X, way[i].Z); if (i < way.Length - 1 && Vector2.Distance(a, b) < 4) continue; yield return (a, b); a = b; }
    }

    public void Frame()
    {
        var r = _play.Riding; Vector2 me = new(r.At.X, r.At.Z); float c = MathF.Cos(r.Yaw), s = MathF.Sin(r.Yaw);
        // ahead is up, and up is less on a screen
        Vector2 On(Vector2 at) { var d = at - me; return new Vector2(d.X * c - d.Y * s, -(d.X * s + d.Y * c)) * Scale; }
        int n = 0;
        foreach (var (a, b, wide) in _parts)
        {
            Vector2 p = On(a), q = On(b); if (n >= _roads.Length || !Inside(ref p, ref q, Half - 6)) continue;
            var d = q - p; float l = d.Length(); if (l < 0.5f) continue; var e = _roads[n++];
            Ui.On(e, "gone", false); e.Shift = (p + q) / 2; e.Turn = MathF.Atan2(d.Y, d.X) * 180 / MathF.PI; e.Scale = new((l + 4) / 100, Math.Clamp(wide * Scale, 5, 9) / 10);
        }
        for (; n < _roads.Length; n++) Ui.On(_roads[n], "gone", true);
        for (int i = 0; i < _dots.Length; i++) { var at = On(new(_play.Roads.Spots[i].At.X, _play.Roads.Spots[i].At.Z)); bool there = at.Length() < Half - 9; Ui.On(_dots[i].Dot, "gone", !there); if (there) _dots[i].Dot.Shift = at; }
        Ui.On(_way, "gone", _play.Goal == null);
        if (_play.Goal is { } goal) { var at = On(new(goal.At.X, goal.At.Z)); if (at.Length() > Half - 4) at = Vector2.Normalize(at) * (Half - 4); _way.Shift = at; }
        _north.Shift = new Vector2(-s, -c) * (Half + 1);
    }

    /// <summary>Cuts a line to what lies in the circle; false when nothing does.</summary>
    static bool Inside(ref Vector2 a, ref Vector2 b, float r)
    {
        var d = b - a; float q = d.LengthSquared(), h = Vector2.Dot(a, d), k = a.LengthSquared() - r * r; if (q < 1e-4f) return false;
        float under = h * h - q * k; if (under <= 0) return false; under = MathF.Sqrt(under);
        float from = MathF.Max(0, (-h - under) / q), to = MathF.Min(1, (-h + under) / q); if (from >= to) return false;
        (a, b) = (a + d * from, a + d * to); return true;
    }
}

/// <summary>What is being learnt: the skills of the last minute with the way to their next level, and every gain rising past them.</summary>
sealed class Gains
{
    /// <summary>Gains are gathered this long, so that each one that rises is worth a look.</summary>
    const float Beat = 1.2f, Rises = 1.9f, Stays = 40;
    readonly Play _play; readonly double[] _was = new double[Levels.Count], _owed = new double[Levels.Count], _last = new double[Levels.Count];
    readonly (Element Box, Element Sign, Label Name, Label Level, Bar Part, Label Left)[] _tiles = new (Element, Element, Label, Label, Bar, Label)[3]; readonly int[] _shows = [-1, -1, -1];
    readonly (Element Box, Element Sign, Label Text)[] _drops = new (Element, Element, Label)[6]; readonly double[] _born = new double[6]; double _beat; bool _met;

    public static string Sign(Skill s) => "sign-" + s.ToString().ToLowerInvariant();
    static void Show(Element e, Skill s, ref int was) { if (was == (int)s) return; if (was >= 0) Ui.On(e, Sign((Skill)was), false); Ui.On(e, Sign(s), true); was = (int)s; }
    readonly int[] _dropShows = [-1, -1, -1, -1, -1, -1];

    public Gains(Element on, Play play)
    {
        _play = play; var box = Ui.Box(on, "learns");
        for (int i = 0; i < _tiles.Length; i++)
        {
            var t = Ui.Box(box, "learn gone"); var ring = Ui.Box(t, "learn-ring"); var sign = Ui.Box(ring, "sign"); var words = Ui.Box(t, "learn-words"); var top = Ui.Box(words, "learn-top"); var name = Ui.Text(top, "learn-name"); var level = Ui.Text(top, "learn-level"); var part = new Bar("bar-learn"); words.Add(part);
            _tiles[i] = (t, sign, name, level, part, Ui.Text(words, "learn-left"));
        }
        for (int i = 0; i < _drops.Length; i++) { var d = Ui.Box(on, "drop gone"); _drops[i] = (d, Ui.Box(d, "sign"), Ui.Text(d, "drop-text")); _born[i] = -100; }
        Array.Fill(_last, -1000);
    }

    public void Frame()
    {
        var h = _play.Hero; double now = _play.Time;
        for (int i = 0; i < Levels.Count; i++) { double p = h.Points[i]; if (_met && p > _was[i]) { _owed[i] += p - _was[i]; _last[i] = now; } _was[i] = p; }
        _met = true;
        if (now > _beat)
        {
            int best = -1; for (int i = 0; i < Levels.Count; i++) if (_owed[i] >= 1 && (best < 0 || _owed[i] > _owed[best])) best = i;
            if (best >= 0)
            {
                int d = 0; for (int i = 1; i < _drops.Length; i++) if (_born[i] < _born[d]) d = i;
                _born[d] = now; _drops[d].Text.Text = "+" + ((long)_owed[best]).ToString("N0"); _owed[best] -= (long)_owed[best]; Show(_drops[d].Sign, (Skill)best, ref _dropShows[d]);
                _beat = now + (_owed.Any(o => o >= 1) ? Beat / 2 : Beat);
            }
        }
        for (int i = 0; i < _drops.Length; i++)
        {
            float t = (float)(now - _born[i]) / Rises; bool there = t is >= 0 and < 1; Ui.On(_drops[i].Box, "gone", !there); if (!there) continue;
            _drops[i].Box.Shift = new(0, -120 * t); _drops[i].Box.Fade = t < 0.1f ? t * 10 : t > 0.7f ? (1 - t) / 0.3f : 1;
        }
        // the longest known stays on top, so that tiles don't jump about
        for (int i = 0; i < _shows.Length; i++) if (_shows[i] >= 0 && now - _last[_shows[i]] > Stays) _shows[i] = -1;
        for (int k = 0; k < Levels.Count; k++) if (now - _last[k] < 1 && !_shows.Contains(k)) { int free = Array.IndexOf(_shows, -1); if (free < 0) { free = 0; for (int i = 1; i < 3; i++) if (_last[_shows[i]] < _last[_shows[free]]) free = i; if (now - _last[_shows[free]] < 6) continue; } _shows[free] = k; }
        for (int i = 0; i < _tiles.Length; i++)
        {
            var t = _tiles[i]; int k = _shows[i]; Ui.On(t.Box, "gone", k < 0); if (k < 0) continue;
            var s = (Skill)k; double p = h.Points[k]; int l = h[s];
            Show(t.Sign, s, ref _tileShows[i]); t.Name.Text = s.ToString(); t.Level.Text = Ui.Number(l); t.Part.Set(Levels.Part(p)); t.Left.Text = l >= Levels.Most ? "As good as it gets" : $"{Levels.Total(l + 1) - (long)p:N0} to {l + 1}";
        }
    }
    readonly int[] _tileShows = [-1, -1, -1];
}
