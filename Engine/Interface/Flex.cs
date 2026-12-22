namespace Sapien.Interface;

/// <summary>
/// Works out where boxes lie: the part of the web's flexbox the sheets use (rows and columns, growing, shrinking, folding, shares, boxes taken
/// out of the row). Sizes include border and padding. Takes no memory, and skips whatever has not changed. Checked against a browser by Tests/Interface.
/// </summary>
sealed class Flex
{
    struct Child { public Element E; public float Main, Cross, Before, After, CrossBefore, CrossAfter, Low, High; public bool Frozen, Stretched; public int Line; }

    Child[] _all = new Child[1024];
    int _used;

    static float Or0(float v) => float.IsNaN(v) ? 0 : v;
    static float Clamp(float v, float low, float high) => MathF.Max(float.IsNaN(high) ? v : MathF.Min(v, high), Or0(low));

    public void Run(Element root, float width, float height)
    {
        root.Place = new() { W = width, H = height };
        _used = 0;
        Fill(root, width, height, float.PositiveInfinity, float.PositiveInfinity, true, out _, out _);
    }

    static float Left(Element e, float whole) => !float.IsNaN(e.SetLeftPart) ? e.SetLeftPart * whole : float.IsNaN(e.SetLeft) ? e.Look.Off.L.Of(whole) : e.SetLeft;
    static float Wide(Element e, float whole) => !float.IsNaN(e.SetWidthPart) ? e.SetWidthPart * whole : float.IsNaN(e.SetWidth) ? e.Look.Width.Of(whole) : e.SetWidth;
    static float High(Element e, float whole) => float.IsNaN(e.SetHeight) ? e.Look.Height.Of(whole) : e.SetHeight;

    /// <summary>How large a box gets. NaN: as large as what is in it, up to the most.</summary>
    void Size(Element e, float wide, float high, float mostW, float mostH, out float w, out float h)
    {
        foreach (ref var k in e.Known.AsSpan())
            if (k.Is && k.Wide.Equals(wide) && k.High.Equals(high) && k.MostW == mostW && k.MostH == mostH) { (w, h) = (k.W, k.H); return; }
        Fill(e, wide, high, mostW, mostH, false, out w, out h);
        e.Known[e.KnownNext++ & 3] = new() { Is = true, Wide = wide, High = high, MostW = mostW, MostH = mostH, W = w, H = h };
    }

    void Settle(Element e, float x, float y, float w, float h)
    {
        bool same = e.Place.W == w && e.Place.H == h && !e.LayoutOld;
        e.Place = new() { X = x, Y = y, W = w, H = h };
        if (!same) Fill(e, w, h, float.PositiveInfinity, float.PositiveInfinity, true, out _, out _);
    }

    /// <param name="settle">Put everything inside where it belongs; otherwise only the size is asked for.</param>
    void Fill(Element e, float wide, float high, float mostW, float mostH, bool settle, out float outW, out float outH)
    {
        var look = e.Look;
        float padL = Or0(look.Pad.L.Of(0)) + look.Edge.X, padT = Or0(look.Pad.T.Of(0)) + look.Edge.Y, padW = padL + Or0(look.Pad.R.Of(0)) + look.Edge.Z, padH = padT + Or0(look.Pad.B.Of(0)) + look.Edge.W;
        float inW = MathF.Max(wide - padW, 0), inH = MathF.Max(high - padH, 0);        // NaN stays NaN
        if (float.IsNaN(wide)) inW = float.NaN;
        if (float.IsNaN(high)) inH = float.NaN;
        float roomW = float.IsNaN(inW) ? MathF.Max(mostW - padW, 0) : inW, roomH = float.IsNaN(inH) ? MathF.Max(mostH - padH, 0) : inH;

        if (e.Measure(roomW, out float wordsW, out float wordsH))
        {
            outW = float.IsNaN(wide) ? MathF.Min(wordsW + padW, mostW) : wide;
            outH = float.IsNaN(high) ? wordsH + padH : high;
            if (settle) e.LayoutOld = false;
            return;
        }

        bool row = look.Row;
        float mainIn = row ? inW : inH, crossIn = row ? inH : inW, mainRoom = row ? roomW : roomH, crossRoom = row ? roomH : roomW;
        int first = _used;
        foreach (var c in e.In)
        {
            var l = c.Look;
            if (l.Gone || l.Absolute) continue;
            if (_used == _all.Length) Array.Resize(ref _all, _used * 2);
            float left = Or0(l.Margin.L.Of(roomW)), right = Or0(l.Margin.R.Of(roomW)), top = Or0(l.Margin.T.Of(roomW)), bottom = Or0(l.Margin.B.Of(roomW));
            var k = new Child
            {
                E = c, Before = row ? left : top, After = row ? right : bottom, CrossBefore = row ? top : left, CrossAfter = row ? bottom : right,
                Low = row ? l.MinW.Of(inW) : l.MinH.Of(inH), High = row ? l.MaxW.Of(inW) : l.MaxH.Of(inH),
            };
            var align = l.Self == Lie.Auto ? look.Across : l.Self;
            float cross = row ? High(c, inH) : Wide(c, inW);
            float crossLow = row ? l.MinH.Of(inH) : l.MinW.Of(inW), crossHigh = row ? l.MaxH.Of(inH) : l.MaxW.Of(inW);
            k.Stretched = float.IsNaN(cross) && align == Lie.Stretch;
            if (float.IsNaN(cross) && k.Stretched && !float.IsNaN(crossIn) && !look.Folds) cross = MathF.Max(crossIn - k.CrossBefore - k.CrossAfter, 0);
            if (!float.IsNaN(cross)) cross = Clamp(cross, crossLow, crossHigh);
            float main = l.Basis.Is ? l.Basis.Of(mainIn) : row ? Wide(c, inW) : High(c, inH);
            if (float.IsNaN(main))
            {
                float mostCross = float.IsNaN(crossHigh) ? MathF.Max(crossRoom - k.CrossBefore - k.CrossAfter, 0) : crossHigh;
                float w, h;
                // along a row, words may take what they need and are made to shrink after
                if (row) { Size(c, float.NaN, cross, float.PositiveInfinity, mostCross, out w, out h); main = w; }
                else { Size(c, cross, float.NaN, mostCross, float.PositiveInfinity, out w, out h); main = h; }
            }
            if (row) main = MathF.Max(main, Or0(l.Pad.L.Of(0)) + Or0(l.Pad.R.Of(0)) + l.Edge.X + l.Edge.Z); else main = MathF.Max(main, Or0(l.Pad.T.Of(0)) + Or0(l.Pad.B.Of(0)) + l.Edge.Y + l.Edge.W);
            (k.Main, k.Cross) = (main, cross);
            _all[_used++] = k;
        }
        int last = _used;

        // lines
        int lines = last > first ? 1 : 0;
        float longest = 0;
        for (int i = first; i < last;)
        {
            float sum = 0; int to = i;
            for (; to < last; to++)
            {
                ref var k = ref _all[to];
                float takes = Clamp(k.Main, k.Low, k.High) + k.Before + k.After;
                if (look.Folds && to > i && sum + takes > mainRoom + 0.01f) break;
                sum += takes;
                k.Line = lines - 1;
            }
            longest = MathF.Max(longest, sum);
            i = to;
            if (i < last) lines++;
        }
        float main0 = !float.IsNaN(mainIn) ? mainIn : MathF.Min(longest, mainRoom);
        {
            // a box that fits what is in it still keeps its own limits
            float low = row ? look.MinW.Of(float.NaN) - padW : look.MinH.Of(float.NaN) - padH;
            if (float.IsNaN(mainIn) && !float.IsNaN(low)) main0 = MathF.Max(main0, low);
        }

        // growing, shrinking and the other way across, line by line
        float down = 0;
        for (int line = 0, i = first; line < lines; line++)
        {
            int from = i;
            while (i < last && _all[i].Line == line) i++;
            Stretch(from, i, main0);
            float thick = 0;
            for (int j = from; j < i; j++)
            {
                ref var k = ref _all[j];
                var l = k.E.Look;
                if (float.IsNaN(k.Cross))
                {
                    float crossLow = row ? l.MinH.Of(inH) : l.MinW.Of(inW), crossHigh = row ? l.MaxH.Of(inH) : l.MaxW.Of(inW);
                    float most = float.IsNaN(crossHigh) ? MathF.Max(crossRoom - k.CrossBefore - k.CrossAfter, 0) : crossHigh, w, h;
                    if (row) { Size(k.E, k.Main, float.NaN, float.PositiveInfinity, float.PositiveInfinity, out w, out h); k.Cross = Clamp(h, crossLow, crossHigh); }
                    else { Size(k.E, float.NaN, k.Main, most, float.PositiveInfinity, out w, out h); k.Cross = Clamp(w, crossLow, crossHigh); }
                }
                thick = MathF.Max(thick, k.Cross + k.CrossBefore + k.CrossAfter);
            }
            if (lines == 1 && !look.Folds && !float.IsNaN(crossIn)) thick = crossIn;
            if (settle) Lay(e, from, i, row, main0, thick, padL, padT, down);
            down += thick;
        }
        float cross0 = float.IsNaN(crossIn) ? down : crossIn;
        outW = float.IsNaN(wide) ? MathF.Max((row ? main0 : cross0) + padW, Or0(look.MinW.Of(float.NaN))) : wide;
        outH = float.IsNaN(high) ? MathF.Max((row ? cross0 : main0) + padH, Or0(look.MinH.Of(float.NaN))) : high;
        if (!float.IsNaN(look.MaxW.Of(float.NaN)) && float.IsNaN(wide)) outW = MathF.Min(outW, look.MaxW.V);
        if (!float.IsNaN(look.MaxH.Of(float.NaN)) && float.IsNaN(high)) outH = MathF.Min(outH, look.MaxH.V);
        _used = first;
        if (!settle) return;
        foreach (var c in e.In) if (c.Look is { Absolute: true, Gone: false }) Free(e, c, outW, outH, padL, padT, padW, padH);
        e.LayoutOld = false;
    }

    /// <summary>Shares out what is left over in a line, or takes back what is too much.</summary>
    void Stretch(int from, int to, float whole)
    {
        float free = whole;
        for (int j = from; j < to; j++) { ref var k = ref _all[j]; free -= Clamp(k.Main, k.Low, k.High) + k.Before + k.After; }
        bool grows = free > 0;
        for (int j = from; j < to; j++)
        {
            ref var k = ref _all[j];
            float want = Clamp(k.Main, k.Low, k.High);
            k.Frozen = (grows ? k.E.Look.Grow : k.E.Look.Shrink) == 0 || (grows ? k.Main > want : k.Main < want);
            if (k.Frozen) k.Main = want;
        }
        for (int again = 0; again < 8; again++)
        {
            float left = whole, parts = 0;
            for (int j = from; j < to; j++)
            {
                ref var k = ref _all[j];
                left -= k.Main + k.Before + k.After;
                if (!k.Frozen) parts += grows ? k.E.Look.Grow : k.E.Look.Shrink * k.Main;
            }
            if (parts <= 0 || MathF.Abs(left) < 0.001f) break;
            if (grows && parts < 1) left *= parts;
            float broken = 0;
            for (int j = from; j < to; j++) { ref var k = ref _all[j]; if (!k.Frozen) { float v = Shared(in k); broken += Clamp(v, k.Low, k.High) - v; } }
            bool any = false;
            for (int j = from; j < to; j++)
            {
                ref var k = ref _all[j];
                if (k.Frozen) continue;
                float v = Shared(in k), c = Clamp(v, k.Low, k.High);
                if (broken == 0 || broken > 0 && c > v || broken < 0 && c < v) { k.Main = c; k.Frozen = true; any = true; }
            }
            if (!any || broken == 0) break;
            float Shared(in Child k) => k.Main + left * (grows ? k.E.Look.Grow : k.E.Look.Shrink * k.Main) / parts;
        }
        for (int j = from; j < to; j++) { ref var k = ref _all[j]; if (!k.Frozen) k.Main = Clamp(k.Main, k.Low, k.High); }
    }

    void Lay(Element e, int from, int to, bool row, float main, float thick, float padL, float padT, float down)
    {
        var look = e.Look;
        float left = main; int autos = 0;
        for (int j = from; j < to; j++)
        {
            ref var k = ref _all[j];
            left -= k.Main + k.Before + k.After;
            ref var m = ref k.E.Look.Margin;
            if ((row ? m.L : m.T).U == Unit.Auto) autos++;
            if ((row ? m.R : m.B).U == Unit.Auto) autos++;
        }
        int n = to - from;
        float at = 0, gap = 0, each = autos > 0 && left > 0 ? left / autos : 0;
        if (autos == 0)
            (at, gap) = look.Along switch
            {
                Lie.Middle => (left / 2, 0f), Lie.End => (left, 0f), Lie.Between => (0f, n > 1 && left > 0 ? left / (n - 1) : 0f), Lie.Around => (left > 0 ? left / n / 2 : 0f, left > 0 ? left / n : 0f), _ => (0f, 0f),
            };
        for (int j = from; j < to; j++)
        {
            Child k = _all[j];          // settling what is inside uses the list as well
            var l = k.E.Look;
            if ((row ? l.Margin.L : l.Margin.T).U == Unit.Auto) at += each;
            at += look.Reverse ? k.After : k.Before;
            var align = l.Self == Lie.Auto ? look.Across : l.Self;
            float cross = k.Stretched ? Clamp(MathF.Max(thick - k.CrossBefore - k.CrossAfter, 0), row ? l.MinH.Of(float.NaN) : l.MinW.Of(float.NaN), row ? l.MaxH.Of(float.NaN) : l.MaxW.Of(float.NaN)) : k.Cross;
            float over = thick - cross - k.CrossBefore - k.CrossAfter;
            float aside = down + k.CrossBefore + align switch { Lie.Middle => over / 2, Lie.End => over, _ => 0f };
            bool autoA = (row ? l.Margin.T : l.Margin.L).U == Unit.Auto, autoB = (row ? l.Margin.B : l.Margin.R).U == Unit.Auto;
            if (autoA) aside = down + k.CrossBefore + (autoB ? over / 2 : over);
            float along = look.Reverse ? main - at - k.Main : at;
            float x = padL + (row ? along : aside), y = padT + (row ? aside : along), w = row ? k.Main : cross, h = row ? cross : k.Main;
            // moved from where it would lie, without moving anything else
            float offL = Left(k.E, e.Place.W), offT = float.IsNaN(k.E.SetTop) ? l.Off.T.Of(e.Place.H) : k.E.SetTop;
            x += float.IsNaN(offL) ? -Or0(l.Off.R.Of(e.Place.W)) : offL; y += float.IsNaN(offT) ? -Or0(l.Off.B.Of(e.Place.H)) : offT;
            Settle(k.E, x, y, w, h);
            at += k.Main + (look.Reverse ? k.Before : k.After) + gap;
            if ((row ? l.Margin.R : l.Margin.B).U == Unit.Auto) at += each;
        }
    }

    /// <summary>A box taken out of the row: it hangs on the inner edges of its parent's border.</summary>
    void Free(Element e, Element c, float w, float h, float padL, float padT, float padW, float padH)
    {
        var look = e.Look; var l = c.Look;
        float inW = w - look.Edge.X - look.Edge.Z, inH = h - look.Edge.Y - look.Edge.W;
        float left = Left(c, inW), top = float.IsNaN(c.SetTop) ? l.Off.T.Of(inH) : c.SetTop, right = l.Off.R.Of(inW), bottom = l.Off.B.Of(inH);
        float mL = Or0(l.Margin.L.Of(inW)), mR = Or0(l.Margin.R.Of(inW)), mT = Or0(l.Margin.T.Of(inW)), mB = Or0(l.Margin.B.Of(inW));
        float wide = Wide(c, inW), high = High(c, inH);
        if (float.IsNaN(wide) && !float.IsNaN(left) && !float.IsNaN(right)) wide = MathF.Max(inW - left - right - mL - mR, 0);
        if (float.IsNaN(high) && !float.IsNaN(top) && !float.IsNaN(bottom)) high = MathF.Max(inH - top - bottom - mT - mB, 0);
        float minW = l.MinW.Of(inW), maxW = l.MaxW.Of(inW), minH = l.MinH.Of(inH), maxH = l.MaxH.Of(inH);
        if (!float.IsNaN(wide)) wide = Clamp(wide, minW, maxW);
        if (!float.IsNaN(high)) high = Clamp(high, minH, maxH);
        if (float.IsNaN(wide) || float.IsNaN(high))
        {
            float most = MathF.Max(inW - Or0(left) - Or0(right) - mL - mR, 0);
            if (most <= 0) most = float.PositiveInfinity;       // hung beside its parent, where there is no end of room
            Size(c, wide, high, float.IsNaN(maxW) ? most : MathF.Min(most, maxW), float.PositiveInfinity, out float gotW, out float gotH);
            if (float.IsNaN(wide)) { wide = Clamp(gotW, minW, maxW); if (float.IsNaN(high) && wide != gotW) Size(c, wide, float.NaN, float.PositiveInfinity, float.PositiveInfinity, out _, out gotH); }
            if (float.IsNaN(high)) high = Clamp(gotH, minH, maxH);
        }
        float Side(bool alongRow, float a, float b, float inner, float size, float before, float after, float padA, float padAll, float edge)
        {
            if (!float.IsNaN(a)) return edge + a + before;
            if (!float.IsNaN(b)) return edge + inner - b - after - size;
            // nowhere said: where it would lie if it were the only one
            var lie = alongRow ? look.Along : l.Self == Lie.Auto ? look.Across : l.Self;
            float room = inner + 2 * edge - padAll - size - before - after;
            if (alongRow && look.Reverse) lie = lie == Lie.End ? Lie.Start : lie == Lie.Start ? Lie.End : lie;
            return padA + before + lie switch { Lie.Middle or Lie.Around => room / 2, Lie.End => room, _ => 0f };
        }
        float x = Side(look.Row, left, right, inW, wide, mL, mR, padL, padW, look.Edge.X), y = Side(!look.Row, top, bottom, inH, high, mT, mB, padT, padH, look.Edge.Y);
        Settle(c, x, y, wide, high);
    }
}
