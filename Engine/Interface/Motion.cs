using System.Numerics;

namespace Sapien.Interface;

/// <summary>What of a box is on its way from one value to another, as the sheet's transitions say.</summary>
sealed class Motion(Element of)
{
    public const byte Fade = 0, Shift = 1, Scale = 2, Back = 3, Edge = 4, Ink = 5, Tint = 6, Kinds = 7;
    struct Track { public Vector4 From, To, Now; public float Since, Takes; public byte Ease; public bool On; }
    readonly Track[] _tracks = new Track[Kinds];
    public bool Listed;
    public Element Of => of;

    public bool Runs(byte kind, out Vector4 now) { now = _tracks[kind].Now; return _tracks[kind].On; }

    /// <summary>What the box comes to once everything is still.</summary>
    public static Vector4 Target(Element e, byte kind)
    {
        var l = e.Look;
        switch (kind)
        {
            case Fade: return new(float.IsNaN(e.SetFade) ? l.Fade : e.SetFade);
            case Shift: var s = e.Aimed; return new(s.X, s.Y, 0, 0);
            case Scale: var c = e.SetScale ?? l.Scale; return new(c.X, c.Y, 0, 0);
            case Back: return Colour.Open(e.SetBack ?? l.Back);
            case Edge: return Colour.Open(l.EdgeInk);
            case Ink: return Colour.Open(e.SetInk ?? l.Ink);
            default: return Colour.Open(e.SetTint ?? l.Tint);
        }
    }

    public static Vector4 Now(Element e, byte kind) => e.Motion != null && e.Motion.Runs(kind, out var v) ? v : Target(e, kind);

    /// <summary>Something set a new value: go there from what is shown now, in the time the sheet gives it.</summary>
    public static void Aim(Element e, byte kind, Vector4 was)
    {
        var to = Target(e, kind);
        foreach (ref var c in e.Look.Changes.AsSpan())
        {
            if (c.What != kind || c.Takes + c.Waits <= 0 || e.Stage == null) continue;
            if (e.Motion != null && e.Motion._tracks[kind].On && e.Motion._tracks[kind].To == to || was == to && e.Motion?._tracks[kind].On != true) return;
            var m = e.Motion ??= new(e);
            m._tracks[kind] = new() { From = was, To = to, Now = was, Since = e.Stage.Now + c.Waits, Takes = MathF.Max(c.Takes, 1e-4f), Ease = c.Ease, On = true };
            if (!m.Listed) { m.Listed = true; e.Stage.Moving.Add(m); }
            return;
        }
        if (e.Motion != null) e.Motion._tracks[kind].On = false;
    }

    /// <summary>One step on; false when everything has arrived.</summary>
    public bool Step(float now)
    {
        bool any = false;
        for (int i = 0; i < Kinds; i++)
        {
            ref var t = ref _tracks[i];
            if (!t.On) continue;
            float p = (now - t.Since) / t.Takes;
            if (p >= 1) { t.On = false; any = true; continue; }
            any = true;
            t.Now = Vector4.Lerp(t.From, t.To, Eased(t.Ease, MathF.Max(p, 0)));
        }
        if (any) of.Changed();
        return any;
    }

    public void Drop() { for (int i = 0; i < Kinds; i++) _tracks[i].On = false; }

    static float Eased(byte ease, float x) => ease switch { 1 => x, 2 => Curve(0.42f, 0, 0.58f, 1, x), 3 => Curve(0, 0, 0.58f, 1, x), 4 => Curve(0.42f, 0, 1, 1, x), _ => Curve(0.25f, 0.1f, 0.25f, 1, x) };

    static float Curve(float x1, float y1, float x2, float y2, float x)
    {
        float t = x;
        for (int i = 0; i < 5; i++)
        {
            float u = 1 - t, at = 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t - x, slope = 3 * u * u * x1 + 6 * u * t * (x2 - x1) + 3 * t * t * (1 - x2);
            if (MathF.Abs(slope) < 1e-5f) break;
            t = Math.Clamp(t - at / slope, 0f, 1f);
        }
        float v = 1 - t;
        return 3 * v * v * t * y1 + 3 * v * t * t * y2 + t * t * t;
    }
}
