using System.Numerics;

namespace Sapien.Interface;

/// <summary>Where a box and what is in it land on the picture: the corner, how large a unit is, and turned how far.</summary>
struct Pose
{
    public Vector2 At, Scale, Turn;
    /// <summary>Its size is just changing: letters are stretched instead of cut anew at every size.</summary>
    public bool Rough;
    public readonly Vector2 Of(Vector2 p) { p *= Scale; return At + new Vector2(p.X * Turn.X - p.Y * Turn.Y, p.X * Turn.Y + p.Y * Turn.X); }
    public readonly bool Straight => Turn.Y == 0 && Turn.X > 0;
}

/// <summary>Turns a screen into its row of shapes. Runs only for screens where something changed.</summary>
sealed class Painter(Stage stage)
{
    Flat[] _flats = [];
    int _count;
    Vector4 _clip;
    float _clipLean;

    public void Paint(Screen s)
    {
        (_flats, _count) = (s.Flats, 0);
        _clip = new(0, 0, stage.Pixels.X, stage.Pixels.Y);
        Box(s, new() { Scale = new(stage.Scale), Turn = new(1, 0) }, 1);
        (s.Flats, s.FlatCount) = (_flats, _count);
        _flats = [];
    }

    ref Flat Next()
    {
        if (_count == _flats.Length) Array.Resize(ref _flats, Math.Max(64, _count * 2));
        ref var f = ref _flats[_count++];
        f = default;
        f.Clip = _clip; f.Lean.Y = _clipLean; f.Turn = new(1, 0);
        return ref f;
    }

    void Box(Element e, Pose around, float fade)
    {
        var l = e.Look;
        if (l.Gone) return;
        fade *= Motion.Now(e, Motion.Fade).X;
        if (fade < 0.002f) return;
        // where it is
        var size = new Vector2(e.Place.W, e.Place.H);
        var scale = Motion.Now(e, Motion.Scale);
        var s = new Vector2(scale.X, scale.Y);
        float turn = float.IsNaN(e.SetTurn) ? l.Turn : e.SetTurn;
        var pose = around;
        pose.Rough |= e.Motion != null && e.Motion.Runs(Motion.Scale, out _) || e.SetScale is { } own && own != Vector2.One;
        var corner = new Vector2(e.Place.X, e.Place.Y) + e.ShiftNow;
        if (turn != 0)
        {
            var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180);
            pose.Turn = new(around.Turn.X * cos - around.Turn.Y * sin, around.Turn.X * sin + around.Turn.Y * cos);
        }
        pose.Scale = around.Scale * s;
        var about = l.About * size;
        pose.At = around.Of(corner + about);
        pose.At = pose.Of(-about);

        var kept = _clip; float keptLean = _clipLean;
        if (!l.Hidden) Look(e, l, in pose, size, fade);
        if (e.In.Count == 0 && !e.Paints) return;
        if (l.Clips && pose.Straight)
        {
            var a = pose.Of(new(l.Edge.X, l.Edge.Y)); var b = pose.Of(size - new Vector2(l.Edge.Z, l.Edge.W));
            _clip = new(MathF.Max(kept.X, MathF.Round(a.X)), MathF.Max(kept.Y, MathF.Round(a.Y)), MathF.Min(kept.Z, MathF.Round(b.X)), MathF.Min(kept.W, MathF.Round(b.Y)));
            if (_clip.X >= _clip.Z || _clip.Y >= _clip.W) { _clip = kept; return; }
            _clipLean = l.Lean;
        }
        if (!l.Hidden) e.Paint(this, in pose, fade);
        foreach (var c in e.In) Box(c, pose, fade);
        (_clip, _clipLean) = (kept, keptLean);
    }

    // ---------------------------------------------------------------- the box itself

    void Look(Element e, Look l, in Pose at, Vector2 size, float fade)
    {
        uint back = Colour.Faded(Colour.Close(Motion.Now(e, Motion.Back)), fade);
        bool edges = l.Edge != default, picture = e.SetImage.Is || l.Picture.Length > 0;
        if (back >> 24 == 0 && !edges && !picture && l.Blend == null && !l.Shade.Is) return;
        // to whole pixels, unless it is turned
        Vector2 a = at.Of(default), b = at.Of(size), mid, half;
        if (at.Straight) { (a, b) = Snap(a, b); (mid, half) = ((a + b) / 2, (b - a) / 2); }
        else (mid, half) = (at.Of(size / 2), size * at.Scale / 2);
        if (half.X <= 0 || half.Y <= 0) return;
        float reach = l.Shade.Is && !l.Shade.Inner ? (MathF.Abs(l.Shade.X) + MathF.Abs(l.Shade.Y) + l.Shade.Blur * 1.5f + l.Shade.Spread) * at.Scale.X : 0;
        float wide = (at.Straight ? half.X : half.Length()) + MathF.Abs(l.Lean) * half.Y, high = at.Straight ? half.Y : wide;
        if (mid.X + wide + reach < _clip.X || mid.X - wide - reach > _clip.Z || mid.Y + high + reach < _clip.Y || mid.Y - high - reach > _clip.W) return;
        var box = new Vector4(mid, half.X, half.Y);
        var round = Vector4.Min(l.Round * at.Scale.X, new Vector4(MathF.Min(half.X, half.Y)));

        int first = _count;
        if (l.Shade is { Is: true, Inner: false }) Shade(l, in at, box, round, fade, Flat.Shadow);
        if (back >> 24 != 0) { ref var f = ref Next(); (f.Box, f.Round, f.Ink, f.Turn, f.Kind) = (box, round, back, at.Turn, Flat.Fill); }
        uint tint = Colour.Faded(Colour.Close(Motion.Now(e, Motion.Tint)), fade);
        if (l.Blend != null && !e.SetImage.Is) Blend(l.Blend, in at, box, round, tint);
        else if (picture)
        {
            var p = e.SetImage.Is ? e.SetImage : l.Found ??= stage.Pictures.Find(l.Picture);
            Show(l, in p, in at, box, round, tint);
        }
        if (l.Shade is { Is: true, Inner: true }) Shade(l, in at, box, round, fade, Flat.Hollow);
        if (edges)
        {
            ref var f = ref Next();
            (f.Box, f.Round, f.Turn, f.Kind) = (box, round, at.Turn, Flat.Edge);
            f.Edges = new(Thin(l.Edge.X * at.Scale.X), Thin(l.Edge.Y * at.Scale.Y), Thin(l.Edge.Z * at.Scale.X), Thin(l.Edge.W * at.Scale.Y));
            f.Ink = Colour.Faded(Colour.Close(Motion.Now(e, Motion.Edge)), fade);
            f.Ink1 = l.EdgeInkTop != 0 ? Colour.Faded(l.EdgeInkTop, fade) : f.Ink;
        }
        if (l.Lean != 0) for (int i = first; i < _count; i++) _flats[i].Lean.X = l.Lean;
    }

    /// <summary>To whole pixels, halves always up, so that a line a pixel thick is one wherever it lies. What was there stays at least a pixel.</summary>
    static (Vector2, Vector2) Snap(Vector2 a, Vector2 b)
    {
        static float Whole(float v) => MathF.Floor(v + 0.5f);
        var from = new Vector2(Whole(a.X), Whole(a.Y));
        var to = new Vector2(Whole(b.X), Whole(b.Y));
        if (b.X > a.X + 0.01f) to.X = MathF.Max(to.X, from.X + 1);
        if (b.Y > a.Y + 0.01f) to.Y = MathF.Max(to.Y, from.Y + 1);
        return (from, to);
    }

    static float Thin(float w) => w <= 0 ? 0 : MathF.Max(1, MathF.Round(w));

    void Shade(Look l, in Pose at, Vector4 box, Vector4 round, float fade, uint kind)
    {
        ref var f = ref Next();
        float s = at.Scale.X;
        (f.Box, f.Round, f.Turn, f.Kind, f.Ink) = (box, round, at.Turn, kind, Colour.Faded(l.Shade.Colour, fade));
        f.Edges = new(l.Shade.X * s, l.Shade.Y * s, l.Shade.Spread * s, 0);
        f.Blur = l.Shade.Blur * s;
    }

    void Blend(Blend b, in Pose at, Vector4 box, Vector4 round, uint tint)
    {
        ref var f = ref Next();
        (f.Box, f.Round, f.Turn) = (box, round, at.Turn);
        bool down = b.Way.Y != 0, back = b.Way.X + b.Way.Y < 0;
        f.Kind = b.Round ? Flat.Glow : down ? Flat.Blend | Flat.Down : Flat.Blend;
        // stops as shares of the way; a round one runs out to the far corner
        float along = b.Round ? 1 : (down ? box.W : box.Z) * 2 / (down ? at.Scale.Y : at.Scale.X);
        Span<float> to = stackalloc float[4]; Span<uint> ink = stackalloc uint[4];
        for (int i = 0; i < 4; i++)
        {
            var (colour, stop) = b.Stops[Math.Min(i, b.Stops.Length - 1)];
            to[i] = stop.U == Unit.Px ? stop.V / along : stop.V / 100;
            ink[i] = Times(colour, tint);
        }
        if (back) { for (int i = 0; i < 4; i++) to[i] = 1 - to[i]; to.Reverse(); ink.Reverse(); }
        f.Uv = new(to[0], to[1], to[2], to[3]);
        (f.Ink, f.Ink1, f.Ink2, f.Ink3) = (ink[0], ink[1], ink[2], ink[3]);
    }

    static uint Times(uint a, uint b) => b == 0xFFFFFFFF ? a : Colour.Close(Colour.Open(a) * Colour.Open(b));

    void Show(Look l, in Picture p, in Pose at, Vector4 box, Vector4 round, uint tint)
    {
        uint kind = Flat.Picture | (uint)p.Page << 8;
        if (l.Slice != default) { Nine(l, in p, in at, box, tint, kind); return; }
        var uv = p.Uv;
        Vector2 full = new(box.Z * 2, box.W * 2), size = l.FitSize * at.Scale;
        if (l.Tiles)
        {
            if (l.Fit != 3) size = p.Size * at.Scale;
            var times = full / size;
            var from = -(full - size) * l.FitAt / size;
            uv = new(from.X, from.Y, from.X + times.X, from.Y + times.Y);
            kind = Flat.Tiles | (uint)p.Page << 8;
        }
        else if (l.Fit == 1)
        {
            float s = MathF.Max(full.X / p.Size.X, full.Y / p.Size.Y);
            var part = full / (p.Size * s);
            var from = (Vector2.One - part) * l.FitAt;
            var whole = new Vector2(uv.Z - uv.X, uv.W - uv.Y);
            uv = new(uv.X + from.X * whole.X, uv.Y + from.Y * whole.Y, uv.X + (from.X + part.X) * whole.X, uv.Y + (from.Y + part.Y) * whole.Y);
        }
        else if (l.Fit != 0)
        {
            if (l.Fit == 2) size = p.Size * MathF.Min(full.X / p.Size.X, full.Y / p.Size.Y);
            var off = (full - size) * (l.FitAt - new Vector2(0.5f));
            // what is larger than its box is cut off at the box
            Vector2 lo = Vector2.Max(off - size / 2, -full / 2), hi = Vector2.Min(off + size / 2, full / 2);
            Vector2 a = (lo - off) / size + new Vector2(0.5f), b = (hi - off) / size + new Vector2(0.5f), whole = new(uv.Z - uv.X, uv.W - uv.Y);
            uv = new(uv.X + a.X * whole.X, uv.Y + a.Y * whole.Y, uv.X + b.X * whole.X, uv.Y + b.Y * whole.Y);
            (off, size) = ((lo + hi) / 2, hi - lo);
            var mid = new Vector2(box.X, box.Y) + new Vector2(off.X * at.Turn.X - off.Y * at.Turn.Y, off.X * at.Turn.Y + off.Y * at.Turn.X);
            box = new(mid, size.X / 2, size.Y / 2);
            round = default;
        }
        ref var f = ref Next();
        (f.Box, f.Round, f.Uv, f.Ink, f.Turn, f.Kind) = (box, round, uv, tint, at.Turn, kind);
    }

    /// <summary>A frame: its corners keep their size, its sides stretch.</summary>
    void Nine(Look l, in Picture p, in Pose at, Vector4 box, uint tint, uint kind)
    {
        var s = l.Slice * l.SliceScale * at.Scale.X;
        float x0 = box.X - box.Z, y0 = box.Y - box.W, w = box.Z * 2, h = box.W * 2;
        float shrink = MathF.Min(1, MathF.Min(w / MathF.Max(s.X + s.Z, 1), h / MathF.Max(s.Y + s.W, 1)));
        s *= shrink;
        Span<float> xs = [x0, x0 + MathF.Round(s.X), x0 + w - MathF.Round(s.Z), x0 + w], ys = [y0, y0 + MathF.Round(s.Y), y0 + h - MathF.Round(s.W), y0 + h];
        Span<float> us = [0, l.Slice.X / p.Size.X, 1 - l.Slice.Z / p.Size.X, 1], vs = [0, l.Slice.Y / p.Size.Y, 1 - l.Slice.W / p.Size.Y, 1];
        var whole = new Vector2(p.Uv.Z - p.Uv.X, p.Uv.W - p.Uv.Y);
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                float a = xs[i], b = xs[i + 1], c = ys[j], d = ys[j + 1];
                if (b <= a || d <= c) continue;
                ref var f = ref Next();
                f.Box = new((a + b) / 2, (c + d) / 2, (b - a) / 2, (d - c) / 2);
                f.Uv = new(p.Uv.X + us[i] * whole.X, p.Uv.Y + vs[j] * whole.Y, p.Uv.X + us[i + 1] * whole.X, p.Uv.Y + vs[j + 1] * whole.Y);
                (f.Ink, f.Kind) = (tint, kind);
            }
    }

    /// <summary>A part of a ring as large as the box, clockwise from the top, 0 to 1 all the way round.</summary>
    public void Arc(Element e, in Pose at, float fade, float from, float to, float thick)
    {
        if (to <= from) return;
        var half = new Vector2(e.Place.W, e.Place.H) * at.Scale / 2;
        ref var f = ref Next();
        (f.Box, f.Turn, f.Kind) = (new(at.Of(new Vector2(e.Place.W, e.Place.H) / 2), half.X, half.Y), at.Turn, Flat.Arc);
        f.Uv = new(from * MathF.Tau, to * MathF.Tau, 0, 0);
        f.Edges.X = thick * at.Scale.X;
        f.Ink = Colour.Faded(Colour.Close(Motion.Now(e, Motion.Ink)), fade);
    }

    // ---------------------------------------------------------------- words

    public void Say(Label e, in Pose at, float fade)
    {
        var l = e.Look; var w = e.Words;
        if (e.Text.Length == 0) return;
        w.Shape(stage.Fonts, l);
        float left = l.Edge.X + Or0(l.Pad.L), top = l.Edge.Y + Or0(l.Pad.T), roomW = e.Place.W - left - l.Edge.Z - Or0(l.Pad.R), roomH = e.Place.H - top - l.Edge.W - Or0(l.Pad.B);
        w.Break(l.Wraps ? roomW : float.PositiveInfinity, out _, out _);
        float high = w.Lines.Count * w.LineHigh;
        top += l.DownText switch { Lie.Middle => MathF.Max((roomH - high) / 2, 0), Lie.End => roomH - high, _ => 0f };
        uint ink = Colour.Close(Motion.Now(e, Motion.Ink));
        if (l.TextShade.Is) Pass(w, l, in at, left, top, roomW, fade, ink, true);
        Pass(w, l, in at, left, top, roomW, fade, ink, false);
    }

    static float Or0(Len v) => v.U == Unit.Px ? v.V : 0;

    void Pass(Words w, Look l, in Pose at, float left, float top, float roomW, float fade, uint ink, bool shade)
    {
        float want = l.Size * at.Scale.Y;
        int size = at.Rough ? Math.Max(4, (int)MathF.Ceiling(want / 2) * 8) : Math.Max(4, (int)MathF.Round(want * 4));
        float stretch = at.Rough || !at.Straight || at.Scale.X != at.Scale.Y ? want * 4 / size : 1;
        int blur = shade ? (int)MathF.Round(l.TextShade.Blur * at.Scale.Y * 2) : 0;
        var moved = shade ? new Vector2(l.TextShade.X, l.TextShade.Y) * at.Scale : default;
        for (int n = 0; n < w.Lines.Count; n++)
        {
            var line = w.Lines[n];
            float x = left + l.AlongText switch { Lie.Middle => (roomW - line.Wide) / 2, Lie.End => roomW - line.Wide, _ => 0f }, y = top + n * w.LineHigh + w.Up;
            int to = line.To; float dots = float.NaN;
            if (l.Dots && line.Wide > roomW + 0.5f)
            {
                stage.Fonts.Shape(w.Glyphs[line.From].Face, "…", out var g, out var p);
                float dot = p[0].XAdvance * l.Size / stage.Fonts[w.Glyphs[line.From].Face].Em, sum = 0;
                to = line.From;
                while (to < line.To && sum + w.Glyphs[to].Moves + dot <= roomW) sum += w.Glyphs[to++].Moves;
                dots = left + sum;
                x = left;
                var last = new Words.Glyph { Id = g[0].Codepoint, Face = w.Glyphs[line.From].Face };
                One(in last, in at, dots, y);
            }
            for (int i = line.From; i < to; i++)
            {
                ref var g = ref w.Glyphs[i];
                if (!g.Space) One(in g, in at, x, y);
                x += g.Moves;
            }
        }

        void One(in Words.Glyph g, in Pose at, float x, float y)
        {
            var pen = at.Of(new(x + g.OffX, y - g.OffY)) + moved;
            bool sharp = stretch == 1 && at.Straight;
            int part = 0;
            // under a wide glow nobody sees a part of a pixel, so its letters are cut once and not four times
            if (sharp && blur >= 6) pen = new(MathF.Round(pen.X), MathF.Round(pen.Y));
            else if (sharp) { float q = MathF.Floor(pen.X * 4 + 0.5f) / 4; part = (int)((q - MathF.Floor(q)) * 4); pen = new(MathF.Floor(q), MathF.Round(pen.Y)); }
            if (pen.X > _clip.Z + 64 || pen.X < _clip.X - 128) return;
            var cut = stage.Fonts.Letter(g.Face, g.Id, size, part, blur);
            if (cut.W == 0) return;
            var half = new Vector2(cut.W, cut.H) * stretch / 2;
            var mid = new Vector2(cut.OffX, cut.OffY) * stretch + half;
            mid = pen + new Vector2(mid.X * at.Turn.X - mid.Y * at.Turn.Y, mid.X * at.Turn.Y + mid.Y * at.Turn.X);
            ref var f = ref Next();
            f.Box = new(mid, half.X, half.Y);
            f.Uv = new Vector4(cut.X, cut.Y, cut.X + cut.W, cut.Y + cut.H) / Fonts.Side;
            (f.Turn, f.Kind) = (at.Turn, Flat.Letter);
            f.Ink = Colour.Faded(shade ? l.TextShade.Colour : g.Ink != 0 ? g.Ink : ink, fade);
        }
    }
}
