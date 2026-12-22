using System.Numerics;
using MeshOptimizer;
using Sapien.Core;

namespace Sapien.Bake;

/// <summary>Triangles as they come from a file, already in the engine's axes, facing out where the cross product of two edges points out.</summary>
sealed class Mesh
{
    public Vector3[] At = [], Normal = [];
    public Vector2[] Uv = [];
    public Vector2[]? Uv2;
    public uint[]? Colour, Free, Skin, Points;
    /// <summary>Places on the cut to a neighbouring piece of the same thing: they stay where they are on every level, or gaps would open.</summary>
    public HashSet<Vector3>? Held;
    public uint[] Tris = [];
    public Dictionary<string, (Vector3[] at, Vector3[] normal)> Fits = [];

    public static Mesh Join(IReadOnlyList<Mesh> all)
    {
        if (all.Count == 1) return all[0];
        T[] Many<T>(Func<Mesh, T[]> of) => [.. all.SelectMany(of)];
        T[]? Some<T>(Func<Mesh, T[]?> of, T fill) => all.All(m => of(m) == null) ? null : [.. all.SelectMany(m => of(m) ?? Enumerable.Repeat(fill, m.At.Length))];
        var tris = new List<uint>();
        uint first = 0;
        foreach (var m in all) { foreach (uint t in m.Tris) tris.Add(t + first); first += (uint)m.At.Length; }
        return new() { At = Many(m => m.At), Normal = Many(m => m.Normal), Uv = Many(m => m.Uv), Uv2 = Some(m => m.Uv2, default), Colour = Some(m => m.Colour, uint.MaxValue), Free = Some(m => m.Free, 0u), Skin = null, Tris = [.. tris] };
    }

    /// <summary>The same mesh somewhere else. A mirrored one is turned right side out again.</summary>
    public Mesh Moved(Matrix4x4 m)
    {
        bool mirrored = m.GetDeterminant() < 0;
        Matrix4x4.Invert(m, out var back);
        var turn = Matrix4x4.Transpose(back);
        var tris = (uint[])Tris.Clone();
        if (mirrored) for (int i = 0; i < tris.Length; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
        return new()
        {
            At = [.. At.Select(p => Vector3.Transform(p, m))], Normal = [.. Normal.Select(n => Shapes.Unit(Vector3.TransformNormal(n, turn)))], Uv = Uv, Uv2 = Uv2, Colour = Colour, Free = Free, Skin = Skin, Points = Points, Tris = tris,
        };
    }

    /// <summary>Only some of the triangles, with only their corners.</summary>
    public Mesh Pick(List<int> triangles)
    {
        var tris = new uint[triangles.Count * 3];
        for (int i = 0; i < triangles.Count; i++) for (int k = 0; k < 3; k++) tris[i * 3 + k] = Tris[triangles[i] * 3 + k];
        return Only(tris, out _);
    }

    public Mesh Only(uint[] tris, out int[] from)
    {
        var to = new Dictionary<uint, uint>();
        var list = new List<int>();
        var made = new uint[tris.Length];
        for (int i = 0; i < tris.Length; i++)
        {
            if (!to.TryGetValue(tris[i], out uint v)) { to[tris[i]] = v = (uint)list.Count; list.Add((int)tris[i]); }
            made[i] = v;
        }
        var f = from = [.. list];
        T[] P<T>(T[] a) => [.. f.Select(i => a[i])];
        return new()
        {
            At = P(At), Normal = P(Normal), Uv = P(Uv), Uv2 = Uv2 == null ? null : P(Uv2), Colour = Colour == null ? null : P(Colour), Free = Free == null ? null : P(Free), Points = Points == null ? null : P(Points),
            Skin = Skin == null ? null : [.. f.SelectMany(i => new[] { Skin[i * 2], Skin[i * 2 + 1] })], Tris = made, Fits = Fits.ToDictionary(k => k.Key, k => (P(k.Value.at), P(k.Value.normal))),
        };
    }
}

static unsafe class Shapes
{
    public const int MaxCorners = 64, MaxTriangles = 124, MostLevels = 8;

    public static Vector3 Unit(Vector3 v) { float l = v.Length(); return l > 1e-20f ? v / l : Vector3.UnitY; }

    /// <summary>common.glsl: Unpack.</summary>
    public static uint Fold(Vector3 n)
    {
        n /= MathF.Max(MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z), 1e-12f);
        float x = n.X, y = n.Y;
        if (n.Z < 0) (x, y) = ((1 - MathF.Abs(n.Y)) * (n.X >= 0 ? 1 : -1), (1 - MathF.Abs(n.X)) * (n.Y >= 0 ? 1 : -1));
        static uint S(float v) => (ushort)(short)MathF.Round(Math.Clamp(v, -1, 1) * 32767);
        return S(x) | S(y) << 16;
    }

    public static (Vector3 lo, Vector3 hi) Box(IEnumerable<Vector3> points)
    {
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var p in points) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        return (lo, hi);
    }

    /// <summary>Triangles without a surface and doubled corners taken out.</summary>
    public static Mesh Clean(Mesh m)
    {
        var tris = new List<uint>(m.Tris.Length);
        for (int i = 0; i + 2 < m.Tris.Length; i += 3)
        {
            Vector3 a = m.At[m.Tris[i]], b = m.At[m.Tris[i + 1]], c = m.At[m.Tris[i + 2]];
            if (a != b && b != c && a != c && Vector3.Cross(b - a, c - a).LengthSquared() > 1e-22f) tris.AddRange([m.Tris[i], m.Tris[i + 1], m.Tris[i + 2]]);
        }
        // corners that agree in everything are one, except on a body with fits, whose corners may part on another body
        var same = new Dictionary<(Vector3, uint, Vector2, Vector2, uint, uint, uint, uint), uint>();
        if (m.Fits.Count == 0)
            for (int i = 0; i < tris.Count; i++)
            {
                uint v = tris[i];
                var key = (m.At[v], Fold(m.Normal[v]), m.Uv[v], m.Uv2?[v] ?? default, m.Colour?[v] ?? 0, m.Free?[v] ?? 0, m.Skin?[v * 2] ?? 0, m.Skin?[v * 2 + 1] ?? 0);
                if (same.TryGetValue(key, out uint first)) tris[i] = first; else same[key] = v;
            }
        return m.Only([.. tris], out _);
    }

    /// <summary>
    /// Halves a wide mesh until its pieces are no wider than <paramref name="width"/> or hold only a few clusters, so that a street's near end can be fine
    /// while its far end is coarse.
    /// </summary>
    public static List<Mesh> Split(Mesh m, float width)
    {
        const int Few = 600;
        var middle = new Vector3[m.Tris.Length / 3];
        for (int t = 0; t < middle.Length; t++) middle[t] = (m.At[m.Tris[t * 3]] + m.At[m.Tris[t * 3 + 1]] + m.At[m.Tris[t * 3 + 2]]) / 3;
        var done = new List<List<int>>();
        void Halve(List<int> list)
        {
            var (lo, hi) = Box(list.Select(t => middle[t]));
            var size = hi - lo;
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
            if (list.Count <= Few || size[axis] <= width) { done.Add(list); return; }
            float at = (lo[axis] + hi[axis]) / 2;
            Halve([.. list.Where(t => middle[t][axis] < at)]);
            Halve([.. list.Where(t => middle[t][axis] >= at)]);
        }
        Halve([.. Enumerable.Range(0, middle.Length)]);
        if (done.Count == 1) return [m];
        // only what two pieces share: a loose stone without an underside has open edges too, and those may go
        var (first, shared) = (new Dictionary<Vector3, int>(), new HashSet<Vector3>());
        for (int i = 0; i < done.Count; i++)
            foreach (int t in done[i]) for (int e = 0; e < 3; e++) { var p = m.At[m.Tris[t * 3 + e]]; if (first.GetValueOrDefault(p, i) != i) shared.Add(p); else first[p] = i; }
        return [.. done.Select(d => { var piece = m.Pick(d); piece.Held = shared; return piece; })];
    }

    /// <summary>
    /// Finest first, each about half of the one before, until halving would show. The error is in metres. With <paramref name="edges"/> the open edges stay
    /// where they are, so that pieces cut from one wall still meet whatever level each has.
    /// </summary>
    public static List<(Mesh mesh, float error, int[] from)> Coarser(Mesh m, bool edges)
    {
        var fine = m.Only(m.Tris, out int[] all);
        var made = new List<(Mesh, float, int[])> { (fine, 0, all) };
        var (lo, hi) = Box(m.At);
        float size = (hi - lo).Length(), most = size * 0.04f;
        // armour has a place for each corner on every body: what looks flat on one may be round on another
        var fits = Apart(m, 6);
        int own = m.Skin == null ? 5 : 9, stride = own + fits.Count * 3;
        // a slip of the picture counts as a slip of the surface, both as shares of the mesh's size
        float perMetre = Density(m) / MathF.Max(size, 1e-6f);
        var facts = new float[m.At.Length * stride];
        for (int i = 0; i < m.At.Length; i++)
        {
            (facts[i * stride], facts[i * stride + 1], facts[i * stride + 2]) = (m.Normal[i].X, m.Normal[i].Y, m.Normal[i].Z);
            (facts[i * stride + 3], facts[i * stride + 4]) = (m.Uv[i].X * perMetre, m.Uv[i].Y * perMetre);
            if (m.Skin != null)
                // what moves a corner, folded into four numbers: keeps edges where the bending changes
                for (int b = 0; b < 4; b++) { uint bone = m.Skin[i * 2] >> 8 * b & 255; facts[i * stride + 5 + (int)(bone & 3)] += (m.Skin[i * 2 + 1] >> 8 * b & 255) / 255f * (1 + bone / 64f); }
            for (int k = 0; k < fits.Count; k++) for (int c = 0; c < 3; c++) facts[i * stride + own + k * 3 + c] = (fits[k][i][c] - m.At[i][c]) / MathF.Max(size, 1e-6f);
        }
        // a facing counts as metres too: as a share of a whole wall's size it would outweigh every place, and nothing on the wall could go
        bool thing = m.Skin == null && m.Fits.Count == 0;
        float turn = thing ? 0.4f * MathF.Min(1, Turned / MathF.Max(size, 1e-6f)) : 0.4f;
        float[] weights = [turn, turn, turn, 0.7f, 0.7f, .. Enumerable.Repeat(1f, stride - 5)];
        float[] far = [.. weights.Select((w, i) => thing ? i < 3 ? w : w * 0.03f : i < 5 ? w * 0.1f : w * 0.3f)];
        uint[] tris = m.Tris;
        // somebody whole: gear, which lies in layers on many bodies, is halved more carefully
        bool body = m.Skin != null && m.Fits.Count == 0 && !edges;
        // eight halvings of a sculpted body still leave a heavy one, and nobody gets lighter after the last: its steps are longer, down to what
        // somebody a street away is worth. A step is only shown where it errs less than a pixel, so close up nothing is lost.
        float shorter = body ? Math.Clamp(MathF.Pow(tris.Length / 3 / 250f, 1f / (MostLevels - 1)), 2.4f, 3.5f) : 2;
        Near? painted = null; Tops? tops = null; float[]? width = null;
        float sum = 0, area = MathF.Max(Area(m, tris), 1e-9f);
        // meshoptimizer 1.0: 1 locks open edges, 4 errors in metres, 8 drops small loose bits, 32 may join corners whose facts differ
        // (dropping loose bits takes a house apart: it is nothing but loose stones and boards)
        int way = 4 | (body || thing ? 0 : 8) | (edges && m.Held == null ? 1 : 0);
        var held = new byte[m.At.Length];
        if (m.Held != null) for (int i = 0; i < held.Length; i++) held[i] = m.Held.Contains(m.At[i]) ? (byte)1 : (byte)0;
        while (made.Count < MostLevels && tris.Length > 3 * 24)
        {
            var next = new uint[tris.Length];
            float error = 0;
            nuint n, goal = (nuint)(tris.Length / (3 * shorter)) * 3;
            fixed (uint* to = next, f = tris)
            fixed (Vector3* v = m.At)
            fixed (float* q = facts, w = weights)
            fixed (byte* stays = held)
            {
                n = Meshopt.SimplifyWithAttributes(to, f, (nuint)tris.Length, (float*)v, (nuint)m.At.Length, 12, q, (nuint)(stride * 4), w, (nuint)stride, stays, goal, most, (SimplificationOptions)way, &error);
                // ornate walls are thousands of loose boxes with hard edges, which that can't take apart
                if (n > (nuint)(tris.Length * 0.7f))
                    n = Meshopt.SimplifyWithAttributes(to, f, (nuint)tris.Length, (float*)v, (nuint)m.At.Length, 12, q, (nuint)(stride * 4), w, (nuint)stride, stays, goal, most, (SimplificationOptions)(way | 32), &error);
                // somebody far off: how the picture lies on them matters little by now, that they are small does; and a thing's picture is laid on anew below
                if (n > (nuint)(tris.Length * 0.7f) && (body || thing))
                    fixed (float* less = far)
                        n = Meshopt.SimplifyWithAttributes(to, f, (nuint)tris.Length, (float*)v, (nuint)m.At.Length, 12, q, (nuint)(stride * 4), less, (nuint)stride, stays, goal, most, (SimplificationOptions)(way | 32), &error);
                if (n > (nuint)(tris.Length * 0.7f) && (!edges || m.Held != null) && (m.Skin == null || body))
                {
                    n = Meshopt.SimplifySloppy(to, f, (nuint)tris.Length, (float*)v, (nuint)m.At.Length, 12, stays, goal, most / Meshopt.SimplifyScale((float*)v, (nuint)m.At.Length, 12), &error);
                    error *= Meshopt.SimplifyScale((float*)v, (nuint)m.At.Length, 12);
                }
            }
            if (n > (nuint)(tris.Length * 0.8f) || n == 0) break;
            tris = next[..(int)n];
            var part = m.Only(tris, out int[] from);
            if (body) Grow(part, area, size * MostGrown);
            if (body || thing) part = Repainted(part, fine, ref from, painted ??= new(fine), thing);
            // how much a picture slid on somebody's clothes weighs far too much in that error: they would be drawn in full until they are thirty pixels high
            if (body) error = Slip(m, part);
            if (thing)
            {
                if (m.Colour != null) Recoloured(part, painted!);
                Raise(part, tops ??= new(fine, m.Held), Shift(m, part, 0, size, null) * 1.5f + 0.001f);
                // both ways round: nothing may be missing, and nothing may stand where nothing was
                error = MathF.Max(Shift(m, part, perMetre * size, size, width ??= Widths(m)), Shift(part, m, 0, size, null));
            }
            // loose tiles that went missing leave holes, which show far more than a surface that moved a little
            else error *= 1 + 3 * Math.Clamp((0.95f - Area(part, part.Tris) / area) / 0.3f, 0, 1);
            // armour lies in layers a few millimetres apart: a slip the eye wouldn't see on one shows as the layer under it coming through
            if (m.Fits.Count > 0) error *= 2;
            sum = MathF.Max(sum, error);
            made.Add((part, MathF.Max(sum, size * 1e-5f), from));
        }
        return made;
    }

    /// <summary>Finds the triangle of a mesh that is nearest to a point and looks the same way.</summary>
    sealed class Near
    {
        readonly Mesh _m; readonly Dictionary<(int, int, int), List<int>> _in = []; readonly float _cell; readonly Vector3[] _middle, _up; readonly float[] _size;
        public Near(Mesh m)
        {
            var (lo, hi) = Box(m.At);
            (_m, _cell, _middle, _up, _size) = (m, MathF.Max((hi - lo).Length() / 80, 1e-5f), new Vector3[m.Tris.Length / 3], new Vector3[m.Tris.Length / 3], new float[m.Tris.Length / 3]);
            for (int t = 0; t < _middle.Length; t++)
            {
                Vector3 a = m.At[m.Tris[t * 3]], b = m.At[m.Tris[t * 3 + 1]], c = m.At[m.Tris[t * 3 + 2]];
                _middle[t] = (a + b + c) / 3;
                var up = Vector3.Cross(b - a, c - a); _size[t] = up.Length(); _up[t] = up / MathF.Max(up.Length(), 1e-12f);
                var cell = Cell(_middle[t]);
                if (!_in.TryGetValue(cell, out var list)) _in[cell] = list = [];
                list.Add(t);
            }
        }
        (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / _cell), (int)MathF.Floor(p.Y / _cell), (int)MathF.Floor(p.Z / _cell));

        public int Of(Vector3 p, Vector3 up)
        {
            var (x, y, z) = Cell(p);
            int best = -1; float least = float.MaxValue;
            for (int ring = 1; ring <= 8 && best < 0; ring *= 2)
                for (int i = -ring; i <= ring; i++) for (int j = -ring; j <= ring; j++) for (int k = -ring; k <= ring; k++)
                    if (_in.TryGetValue((x + i, y + j, z + k), out var list))
                        foreach (int t in list)
                        {
                            float d = Vector3.DistanceSquared(p, _middle[t]) * (2 - Vector3.Dot(up, _up[t]));
                            if (d < least) (least, best) = (d, t);
                        }
            return best;
        }

        /// <summary>Which way the surface round a point looks as a whole, single scales and folds left out; nothing where it has no side.</summary>
        public Vector3 Out(Vector3 p, float reach)
        {
            var (x, y, z) = Cell(p);
            int ring = Math.Max((int)MathF.Ceiling(reach / _cell), 1);
            var sum = Vector3.Zero; float all = 0;
            for (int i = -ring; i <= ring; i++) for (int j = -ring; j <= ring; j++) for (int k = -ring; k <= ring; k++)
                if (_in.TryGetValue((x + i, y + j, z + k), out var list))
                    foreach (int t in list)
                    {
                        float w = MathF.Max(1 - Vector3.Distance(p, _middle[t]) / reach, 0) * _size[t];
                        sum += _up[t] * w; all += w;
                    }
            float long_ = sum.Length();
            return long_ > all * 0.15f && all > 0 ? sum / long_ : default;
        }

        /// <summary>The colour of a triangle, all its corners together.</summary>
        public uint Colour(int t)
        {
            uint a = _m.Colour![_m.Tris[t * 3]], b = _m.Colour[_m.Tris[t * 3 + 1]], c = _m.Colour[_m.Tris[t * 3 + 2]], all = 0;
            for (int s = 0; s < 32; s += 8) all |= ((a >> s & 255) + (b >> s & 255) + (c >> s & 255)) / 3 << s;
            return all;
        }

        /// <summary>Where on the picture a point beside triangle <paramref name="t"/> lies, if the picture went on like it does there.</summary>
        public Vector2 Uv(int t, Vector3 p)
        {
            uint i = _m.Tris[t * 3], j = _m.Tris[t * 3 + 1], k = _m.Tris[t * 3 + 2];
            Vector3 u = _m.At[j] - _m.At[i], v = _m.At[k] - _m.At[i], w = p - _m.At[i];
            float uu = Vector3.Dot(u, u), uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v), wu = Vector3.Dot(w, u), wv = Vector3.Dot(w, v), all = uu * vv - uv * uv;
            if (all < 1e-20f) return _m.Uv[i];
            float a = (vv * wu - uv * wv) / all, b = (uu * wv - uv * wu) / all;
            // the picture has to go on at its own density, or the sampler takes a finer size than fits and the figure sparkles; nonsense from slivers is cut off
            float far = MathF.Max(MathF.Abs(a - 1 / 3f), MathF.Abs(b - 1 / 3f));
            if (far > 12) (a, b) = (1 / 3f + (a - 1 / 3f) * 12 / far, 1 / 3f + (b - 1 / 3f) * 12 / far);
            return _m.Uv[i] + (_m.Uv[j] - _m.Uv[i]) * a + (_m.Uv[k] - _m.Uv[i]) * b;
        }
    }

    /// <summary>
    /// The levels of what is made of loose cut-out cards, such as a tree's leaves: each keeps every second card of the one before, evenly over the whole crown, and
    /// makes those larger, so that as much sky shows through as before. No simplifier can do that: a card has nothing left to take away. Nothing for a mesh that is
    /// no such heap of cards.
    /// </summary>
    public static List<(Mesh mesh, float error)> Thinner(Mesh m, int most)
    {
        var made = new List<(Mesh, float)>();
        // corners at one place belong together
        var first = new Dictionary<Vector3, int>();
        var root = new int[m.At.Length];
        for (int i = 0; i < root.Length; i++) root[i] = first.TryGetValue(m.At[i], out int f) ? f : first[m.At[i]] = i;
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        for (int t = 0; t < m.Tris.Length; t += 3) for (int k = 1; k < 3; k++) root[Root((int)m.Tris[t + k])] = Root((int)m.Tris[t]);
        var cards = Enumerable.Range(0, m.Tris.Length / 3).GroupBy(t => Root((int)m.Tris[t * 3])).Select(g => g.ToList()).ToList();
        if (m.Skin != null || cards.Count < 2 * FewCards || m.Tris.Length / 3 > cards.Count * 16) return made;

        var (lo, hi) = Box(m.At);
        var size = Vector3.Max(hi - lo, new(1e-6f));
        var middle = new Vector3[cards.Count]; var areas = new float[cards.Count];
        for (int c = 0; c < cards.Count; c++)
        {
            var tris = cards[c].SelectMany(t => new[] { m.Tris[t * 3], m.Tris[t * 3 + 1], m.Tris[t * 3 + 2] }).ToArray();
            var (a, b) = Box(tris.Select(i => m.At[i]));
            (middle[c], areas[c]) = ((a + b) / 2, Area(m, tris));
        }
        // neighbours in space are neighbours in the list: every second one is an even half
        ulong Along(Vector3 p)
        {
            var q = (p - lo) / size * 1023; ulong key = 0;
            for (int bit = 9; bit >= 0; bit--) for (int axis = 0; axis < 3; axis++) key = key << 1 | (uint)q[axis] >> bit & 1;
            return key;
        }
        int[] order = [.. Enumerable.Range(0, cards.Count).OrderBy(c => Along(middle[c]))];
        float whole = areas.Sum(), card = MathF.Sqrt(whole / cards.Count);
        for (int step = 2; made.Count < most && cards.Count / step >= FewCards; step *= 2)
        {
            int[] kept = [.. order.Where((_, i) => i % step == step / 2)];
            float grown = MathF.Sqrt(whole / MathF.Max(kept.Sum(c => areas[c]), 1e-9f));
            var part = m.Pick([.. kept.SelectMany(c => cards[c])]);
            var at = new Vector3[part.At.Length];
            int corner = 0;
            foreach (int c in kept)
            {
                var own = new HashSet<uint>(cards[c].SelectMany(t => new[] { m.Tris[t * 3], m.Tris[t * 3 + 1], m.Tris[t * 3 + 2] }));
                // it grows within the crown rather than out of it
                for (int i = 0; i < own.Count; i++, corner++) at[corner] = Vector3.Clamp(middle[c] + (part.At[corner] - middle[c]) * grown, lo - new Vector3(card / 2), hi + new Vector3(card / 2));
            }
            part.At = at;
            made.Add((part, card * grown * CardOff));
        }
        return made;
    }
    /// <summary>Fewer cards than this make no crown; and how far off a crown of larger cards is, as a share of a card: it takes over when a card is a few pixels wide.</summary>
    const int FewCards = 24; const float CardOff = 0.12f;

    /// <summary>
    /// Where halving joined corners from different places of the picture, a triangle would smear everything between them over itself. Those triangles get
    /// corners of their own that show what the finest level has there. With <paramref name="hard"/> edges, as stone has, so do those that face elsewhere than
    /// their corners say.
    /// </summary>
    static Mesh Repainted(Mesh m, Mesh fine, ref int[] from, Near near, bool hard)
    {
        float perMetre = Density(fine);
        if (perMetre <= 0) return m;
        var (lo, hi) = Box(fine.At);
        float little = (hi - lo).Length() * 0.004f;
        var torn = new List<int>();
        for (int t = 0; t < m.Tris.Length; t += 3)
        {
            Vector3 p = m.At[m.Tris[t]], face = hard ? Vector3.Cross(m.At[m.Tris[t + 1]] - p, m.At[m.Tris[t + 2]] - p) : default;
            float long_ = face.Length() * 0.88f;
            for (int e = 0; e < 3; e++)
            {
                uint a = m.Tris[t + e], b = m.Tris[t + (e + 1) % 3];
                if (hard && Vector3.Dot(m.Normal[a], face) < long_ || (m.Uv[a] - m.Uv[b]).Length() * perMetre > 2.5f * (m.At[a] - m.At[b]).Length() + little) { torn.Add(t); break; }
            }
        }
        if (torn.Count == 0) return m;
        // one entry for each corner first, then every corner of a torn triangle stands alone
        var corners = Enumerable.Range(0, m.At.Length).ToList();
        var tris = (uint[])m.Tris.Clone();
        foreach (int t in torn) for (int e = 0; e < 3; e++) { corners.Add((int)tris[t + e]); tris[t + e] = (uint)(corners.Count - 1); }
        T[] P<T>(T[] a) => [.. corners.Select(i => a[i])];
        var made = new Mesh
        {
            At = P(m.At), Normal = P(m.Normal), Uv = P(m.Uv), Uv2 = m.Uv2 == null ? null : P(m.Uv2), Colour = m.Colour == null ? null : P(m.Colour), Free = m.Free == null ? null : P(m.Free),
            Points = m.Points == null ? null : P(m.Points), Skin = m.Skin == null ? null : [.. corners.SelectMany(i => new[] { m.Skin[i * 2], m.Skin[i * 2 + 1] })], Tris = tris,
            Fits = m.Fits.ToDictionary(k => k.Key, k => (P(k.Value.at), P(k.Value.normal))),
        };
        foreach (int t in torn)
        {
            Vector3 a = made.At[tris[t]], b = made.At[tris[t + 1]], c = made.At[tris[t + 2]], middle = (a + b + c) / 3;
            var up = Vector3.Cross(b - a, c - a);
            up /= MathF.Max(up.Length(), 1e-12f);
            // joining corners turns some triangles over, and a corner's direction no longer fits: black and white specks
            var way = hard ? default : near.Out(middle, little * 6);
            if (way != default && Vector3.Dot(way, up) < 0) { (tris[t + 1], tris[t + 2]) = (tris[t + 2], tris[t + 1]); up = -up; }
            for (int e = 0; e < 3; e++) { var there = hard ? default : near.Out(made.At[tris[t + e]], little * 6); made.Normal[tris[t + e]] = there == default ? up : there; }
            int at = near.Of(middle, up);
            if (at < 0) continue;
            for (int e = 0; e < 3; e++) made.Uv[tris[t + e]] = near.Uv(at, made.At[tris[t + e]]);
        }
        var old = from;
        var result = made.Only(tris, out int[] kept);
        from = [.. kept.Select(i => old[corners[i]])];
        return result;
    }

    /// <summary>How far the surface of the finest level lies from a coarser one: nearly all of it lies closer than this many metres.</summary>
    static float Slip(Mesh fine, Mesh coarse)
    {
        const int Samples = 1000;
        int each = Math.Max(fine.Tris.Length / 3 / Samples, 1), count = fine.Tris.Length / 3 / each;
        var far = new float[count];
        Parallel.For(0, count, k =>
        {
            int t = k * each * 3;
            var p = (fine.At[fine.Tris[t]] + fine.At[fine.Tris[t + 1]] + fine.At[fine.Tris[t + 2]]) / 3;
            float best = float.MaxValue;
            for (int i = 0; i < coarse.Tris.Length; i += 3)
                best = MathF.Min(best, Away(p, coarse.At[coarse.Tris[i]], coarse.At[coarse.Tris[i + 1]], coarse.At[coarse.Tris[i + 2]]));
            far[k] = best;
        });
        Array.Sort(far);
        return count == 0 ? 0 : MathF.Sqrt(far[count * 95 / 100]);
    }

    /// <summary>
    /// A corner that joins several stones may bring the colour of the joint between them: every corner gets the colour the finest level has beside it, on the
    /// triangle's side. Changes the mesh.
    /// </summary>
    static void Recoloured(Mesh m, Near near)
    {
        var (middle, area) = (new Vector3[m.At.Length], new float[m.At.Length]);
        for (int t = 0; t < m.Tris.Length; t += 3)
        {
            Vector3 a = m.At[m.Tris[t]], b = m.At[m.Tris[t + 1]], c = m.At[m.Tris[t + 2]];
            float size = Vector3.Cross(b - a, c - a).Length() + 1e-12f;
            for (int e = 0; e < 3; e++) { middle[m.Tris[t + e]] += (a + b + c) / 3 * size; area[m.Tris[t + e]] += size; }
        }
        var colour = (uint[])m.Colour!.Clone();
        Parallel.For(0, colour.Length, i =>
        {
            if (area[i] == 0) return;
            int t = near.Of(Vector3.Lerp(m.At[i], middle[i] / area[i], 0.15f), m.Normal[i]);
            if (t >= 0) colour[i] = near.Colour(t);
        });
        m.Colour = colour;
    }

    /// <summary>The corners of the finest level by place, and those that must stay where they are: on the cut between two pieces.</summary>
    sealed class Tops
    {
        /// <summary>Metres looked round: on a wall enough for a joint's width, on a weapon in the hand as much less as it is smaller.</summary>
        public readonly float Cell;
        public readonly Mesh Fine;
        public readonly Dictionary<(int, int, int), List<int>> In = [];
        public readonly HashSet<Vector3>? Fixed;
        public (int, int, int) At(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));
        public Tops(Mesh fine, HashSet<Vector3>? held)
        {
            (Fine, Fixed) = (fine, held);
            var (lo, hi) = Box(fine.At);
            Cell = MathF.Min(0.1f, MathF.Max((hi - lo).Length() * 0.02f, 1e-4f));
            var had = new HashSet<(Vector3, uint)>();
            for (int i = 0; i < fine.At.Length; i++)
            {
                if (!had.Add((fine.At[i], Fold(fine.Normal[i])))) continue;
                if (!In.TryGetValue(At(fine.At[i]), out var list)) In[At(fine.At[i])] = list = [];
                list.Add(i);
            }
        }
    }

    /// <summary>
    /// Joining corners across a joint pulls stones down into it, and the mortar behind them comes through, which shows from far although it is only a finger
    /// deep. Corners move out again to where the finest level is highest round them, by no more than the level is off anyway. Changes the mesh.
    /// </summary>
    static void Raise(Mesh m, Tops tops, float most)
    {
        most = MathF.Min(most, tops.Cell);
        var fine = tops.Fine;
        var move = new Dictionary<Vector3, Vector3>();
        var done = new HashSet<(Vector3, Vector3)>();
        for (int i = 0; i < m.Tris.Length; i++)
        {
            var p = m.At[m.Tris[i]];
            if (tops.Fixed?.Contains(p) == true) continue;
            // the way the triangle faces: a corner's own direction may still be that of the stone's side it came from
            int t = i - i % 3;
            var n = Vector3.Cross(m.At[m.Tris[t + 1]] - m.At[m.Tris[t]], m.At[m.Tris[t + 2]] - m.At[m.Tris[t]]);
            if (n.LengthSquared() < 1e-14f) continue;
            n = Vector3.Normalize(n);
            if (!done.Add((p, new(MathF.Round(n.X, 1), MathF.Round(n.Y, 1), MathF.Round(n.Z, 1))))) continue;
            var sofar = move.GetValueOrDefault(p);
            float up = 0;
            var (x, y, z) = tops.At(p);
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                if (tops.In.TryGetValue((x + dx, y + dy, z + dz), out var list))
                    foreach (int k in list)
                    {
                        if (Vector3.Dot(fine.Normal[k], n) < 0.8f) continue;
                        var to = fine.At[k] - p;
                        float high = Vector3.Dot(to, n);
                        if (high > up && high <= most && to.LengthSquared() < tops.Cell * tops.Cell) up = high;
                    }
            up -= Vector3.Dot(sofar, n);
            if (up > 0) move[p] = sofar + n * up;
        }
        for (int i = 0; i < m.At.Length; i++) if (move.TryGetValue(m.At[i], out var by)) m.At[i] += by;
    }

    /// <summary>Metres that a facing turned right round counts for, divided by 0.4, when a thing larger than that is halved.</summary>
    const float Turned = 0.5f;

    /// <summary>
    /// How far a coarser level of a thing that stands still lies off, in metres: places on the finest level looked up on the coarser one. A hole is as deep as
    /// whatever lies behind it. How far the picture slid there counts for a quarter, because a slip along the wall shows less than a dent.
    /// </summary>
    /// <param name="width">For each triangle of the finest level how wide the loose bit is that it belongs to (<see cref="Widths"/>): losing all of a twig is no more than its width off.</param>
    static float Shift(Mesh fine, Mesh coarse, float perMetre, float size, float[]? width)
    {
        // half of the places by triangle, for what is ornate, half by surface, for what is plain and wide
        int count = Math.Clamp((int)(30_000_000L / Math.Max(coarse.Tris.Length / 3, 1)), 300, 2000), all = fine.Tris.Length / 3;
        var sum = new float[all];
        float area = 0;
        for (int t = 0; t < all; t++) sum[t] = area += Vector3.Cross(fine.At[fine.Tris[t * 3 + 1]] - fine.At[fine.Tris[t * 3]], fine.At[fine.Tris[t * 3 + 2]] - fine.At[fine.Tris[t * 3]]).Length();
        // only what faces the same way counts: the underside of a slab is near its top, but whoever stands on it sees through
        var (up, ball) = (new Vector3[coarse.Tris.Length / 3], new Vector4[coarse.Tris.Length / 3]);
        for (int t = 0; t < up.Length; t++)
        {
            Vector3 a = coarse.At[coarse.Tris[t * 3]], b = coarse.At[coarse.Tris[t * 3 + 1]], c = coarse.At[coarse.Tris[t * 3 + 2]], n = Vector3.Cross(b - a, c - a), middle = (a + b + c) / 3;
            up[t] = n / MathF.Max(n.Length(), 1e-12f);
            ball[t] = new(middle, MathF.Sqrt(MathF.Max(Vector3.DistanceSquared(a, middle), MathF.Max(Vector3.DistanceSquared(b, middle), Vector3.DistanceSquared(c, middle)))) * 1.0001f);
        }
        var (far, slid) = (new float[count], new float[count]);
        // one twig fewer doesn't show, but a fence without half of its laths does
        float lost = 1 + 6 * Math.Clamp(1 - Area(coarse, coarse.Tris) / MathF.Max(area / 2, 1e-9f), 0, 1);
        Parallel.For(0, count, k =>
        {
            int t = k % 2 == 0 ? (int)((long)k * all / count) : Array.BinarySearch(sum, area * k / count) is var at && at >= 0 ? at : Math.Min(~at, all - 1);
            // anywhere on the triangle, the same place every time
            float u = k * 0.7548777f % 1, v = k * 0.5698403f % 1;
            if (u + v > 1) (u, v) = (1 - u, 1 - v);
            uint a = fine.Tris[t * 3], b = fine.Tris[t * 3 + 1], c = fine.Tris[t * 3 + 2];
            var p = fine.At[a] + (fine.At[b] - fine.At[a]) * u + (fine.At[c] - fine.At[a]) * v;
            var here = fine.Uv[a] + (fine.Uv[b] - fine.Uv[a]) * u + (fine.Uv[c] - fine.Uv[a]) * v;
            var face = Vector3.Cross(fine.At[b] - fine.At[a], fine.At[c] - fine.At[a]);
            face /= MathF.Max(face.Length(), 1e-12f);
            float best = size * size, reach = size; int on = 0;
            for (int i = 0; i < coarse.Tris.Length; i += 3)
            {
                var round = ball[i / 3];
                float within = reach + round.W;
                if (Vector3.DistanceSquared(p, round.AsVector3()) > within * within || Vector3.Dot(up[i / 3], face) < 0.5f) continue;
                float d = Away(p, coarse.At[coarse.Tris[i]], coarse.At[coarse.Tris[i + 1]], coarse.At[coarse.Tris[i + 2]]);
                if (d < best) (best, on, reach) = (d, i, MathF.Sqrt(d) * 1.0001f + 1e-6f);
            }
            // tiles look the same one further on
            var by = UvAt(coarse, on, p) - here;
            by -= new Vector2(MathF.Round(by.X), MathF.Round(by.Y));
            // a wrong place on the picture shows no more than the whole bit missing would: on a sheet of small islands the next one may lie metres away
            (far[k], slid[k]) = width == null ? (MathF.Sqrt(best), by.Length() * perMetre) : (MathF.Min(MathF.Sqrt(best), width[t] * lost), MathF.Min(by.Length() * perMetre, width[t]));
        });
        Array.Sort(far); Array.Sort(slid);
        return count == 0 ? 0 : MathF.Max(far[count * 99 / 100], slid[count * 85 / 100] * 0.25f);
    }

    /// <summary>For each triangle how wide the loose bit of the mesh is that it belongs to: a pole's thickness, about half a slab's side.</summary>
    static float[] Widths(Mesh m)
    {
        var first = new Dictionary<Vector3, int>();
        var root = new int[m.At.Length];
        for (int i = 0; i < root.Length; i++) root[i] = first.TryGetValue(m.At[i], out int f) ? f : first[m.At[i]] = i;
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        for (int t = 0; t < m.Tris.Length; t += 3) for (int k = 1; k < 3; k++) root[Root((int)m.Tris[t + k])] = Root((int)m.Tris[t]);
        var width = new float[m.Tris.Length / 3];
        foreach (var bit in Enumerable.Range(0, width.Length).GroupBy(t => Root((int)m.Tris[t * 3])))
        {
            var tris = bit.SelectMany(t => new[] { m.Tris[t * 3], m.Tris[t * 3 + 1], m.Tris[t * 3 + 2] }).ToArray();
            var (lo, hi) = Box(tris.Select(i => m.At[i]));
            float w = Area(m, tris) / (MathF.PI * MathF.Max((hi - lo).Length(), 1e-6f));
            foreach (int t in bit) width[t] = w;
        }
        return width;
    }

    /// <summary>Where on the picture the place of a triangle nearest to a point lies, near enough.</summary>
    static Vector2 UvAt(Mesh m, int t, Vector3 p)
    {
        uint i = m.Tris[t], j = m.Tris[t + 1], k = m.Tris[t + 2];
        Vector3 u = m.At[j] - m.At[i], v = m.At[k] - m.At[i], w = p - m.At[i];
        float uu = Vector3.Dot(u, u), uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v), wu = Vector3.Dot(w, u), wv = Vector3.Dot(w, v), all = uu * vv - uv * uv;
        if (all < 1e-20f) return m.Uv[i];
        float a = Math.Clamp((vv * wu - uv * wv) / all, 0, 1), b = Math.Clamp((uu * wv - uv * wu) / all, 0, 1);
        if (a + b > 1) (a, b) = (a / (a + b), b / (a + b));
        return m.Uv[i] + (m.Uv[j] - m.Uv[i]) * a + (m.Uv[k] - m.Uv[i]) * b;
    }

    /// <summary>Squared distance from a point to a triangle.</summary>
    static float Away(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return ap.LengthSquared();
        var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return bp.LengthSquared();
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return (ap - ab * (d1 / (d1 - d3))).LengthSquared();
        var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return cp.LengthSquared();
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return (ap - ac * (d2 / (d2 - d6))).LengthSquared();
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return (bp - (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6))).LengthSquared();
        float all = va + vb + vc;
        if (all == 0) return ap.LengthSquared();
        return (ap - ab * (vb / all) - ac * (vc / all)).LengthSquared();
    }

    /// <summary>As a share of the mesh's size: about two centimetres on a person.</summary>
    public const float MostGrown = 0.012f;

    /// <summary>
    /// Scales, straps and cut skin lose surface at every halving, and gaps open between them that show from afar. The open edges move outwards until the
    /// surface is about <paramref name="area"/> again, by no more than <paramref name="most"/> metres. Changes the mesh.
    /// </summary>
    public static void Grow(Mesh m, float area, float most)
    {
        float lost = area - Area(m, m.Tris);
        if (lost < area * 0.02f) return;
        // corners at one place are one corner here: a seam of the picture is no open edge
        var first = new Dictionary<Vector3, int>();
        var same = new int[m.At.Length];
        for (int i = 0; i < same.Length; i++) if (!first.TryGetValue(m.At[i], out same[i])) first[m.At[i]] = same[i] = i;
        var sides = new Dictionary<(int, int), (int count, int triangle)>();
        for (int t = 0; t < m.Tris.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = same[m.Tris[t + e]], b = same[m.Tris[t + (e + 1) % 3]];
                if (a == b) continue;
                var key = a < b ? (a, b) : (b, a);
                sides[key] = (sides.GetValueOrDefault(key).count + 1, t);
            }
        var way = new Vector3[m.At.Length];
        float open = 0;
        foreach (var ((a, b), (count, t)) in sides)
        {
            if (count != 1) continue;
            Vector3 p = m.At[m.Tris[t]], q = m.At[m.Tris[t + 1]], r = m.At[m.Tris[t + 2]], along = m.At[b] - m.At[a];
            var up = Vector3.Cross(q - p, r - p);
            float length = along.Length();
            if (up.LengthSquared() < 1e-16f || length < 1e-6f) continue;
            var side = Vector3.Normalize(Vector3.Cross(along, up));
            if (Vector3.Dot(side, (p + q + r) / 3 - m.At[a]) > 0) side = -side;
            way[a] += side; way[b] += side;
            open += length;
        }
        if (open < 1e-6f) return;
        float by = MathF.Min(lost / open, most);
        for (int i = 0; i < m.At.Length; i++)
        {
            var w = way[same[i]];
            float long_ = w.Length();
            if (long_ < 1e-3f) continue;
            // a sharp corner has to go further for both its sides to move by as much, up to twice
            var move = w / long_ * by * MathF.Min(2 / long_, 2);
            m.At[i] += move;
            foreach (var (at, _) in m.Fits.Values) at[i] += move;
        }
    }

    /// <summary>The places of a mesh on up to <paramref name="most"/> other bodies, those that differ the most from it and from each other.</summary>
    static List<Vector3[]> Apart(Mesh m, int most)
    {
        var kept = new List<Vector3[]>();
        var left = m.Fits.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Value.at).ToList();
        var far = left.Select(f => Between(f, m.At)).ToList();
        while (kept.Count < most && left.Count > 0)
        {
            int best = far.IndexOf(far.Max());
            if (far[best] < 1e-5f) break;
            kept.Add(left[best]);
            left.RemoveAt(best); far.RemoveAt(best);
            for (int i = 0; i < left.Count; i++) far[i] = MathF.Min(far[i], Between(left[i], kept[^1]));
        }
        return kept;

        static float Between(Vector3[] a, Vector3[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i += 7) sum += (a[i] - b[i]).LengthSquared();
            return (float)Math.Sqrt(sum / (a.Length / 7 + 1));
        }
    }

    public static float Area(Mesh m, uint[] tris)
    {
        double sum = 0;
        for (int i = 0; i < tris.Length; i += 3) sum += Vector3.Cross(m.At[tris[i + 1]] - m.At[tris[i]], m.At[tris[i + 2]] - m.At[tris[i]]).Length();
        return (float)(sum / 2);
    }

    static float Density(Mesh m)
    {
        double flat = 0, real = 0;
        for (int i = 0; i < m.Tris.Length; i += 3)
        {
            uint a = m.Tris[i], b = m.Tris[i + 1], c = m.Tris[i + 2];
            Vector2 u = m.Uv[b] - m.Uv[a], v = m.Uv[c] - m.Uv[a];
            flat += Math.Abs(u.X * v.Y - u.Y * v.X);
            real += Vector3.Cross(m.At[b] - m.At[a], m.At[c] - m.At[a]).Length();
        }
        return flat > 1e-12 ? (float)Math.Sqrt(real / flat) : 0;
    }

    /// <summary>Clusters and everything else the card wants of one level.</summary>
    public static Level Pack(Mesh m)
    {
        int count = m.Tris.Length / 3;
        // corners at one place count as one here: finding the triangle needs places only, and texture seams would otherwise fill the clusters
        var place = new Dictionary<Vector3, uint>();
        var same = new uint[m.At.Length];
        for (int i = 0; i < same.Length; i++) same[i] = place.TryGetValue(m.At[i], out uint p) ? p : place[m.At[i]] = (uint)i;
        // a triangle whose corners are at the same places as another's keeps its own colours: found again by its three places
        var byPlace = new Dictionary<(uint, uint, uint), Queue<int>>();
        var tris = new uint[m.Tris.Length];
        for (int t = 0; t < count; t++)
        {
            for (int k = 0; k < 3; k++) tris[t * 3 + k] = same[m.Tris[t * 3 + k]];
            var key = (tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2]);
            if (!byPlace.TryGetValue(key, out var q)) byPlace[key] = q = new();
            q.Enqueue(t);
        }
        int most = (int)Meshopt.BuildMeshletsBound((nuint)tris.Length, MaxCorners, MaxTriangles);
        var lets = new Meshlet[most];
        var corners = new uint[most * MaxCorners];
        var locals = new byte[most * MaxTriangles * 3];
        int made;
        fixed (Meshlet* a = lets)
        fixed (uint* b = corners, f = tris)
        fixed (byte* d = locals)
        fixed (Vector3* v = m.At)
            made = (int)Meshopt.BuildMeshlets(a, b, d, f, (nuint)tris.Length, (float*)v, (nuint)m.At.Length, 12, MaxCorners, MaxTriangles, 0.35f);
        var level = new Level
        {
            Corners = [.. Enumerable.Range(0, m.At.Length).Select(i => new Corner { At = m.At[i], Normal = Fold(m.Normal[i]), Uv = m.Uv[i] })],
            Skin = m.Skin ?? [], Colour = m.Colour ?? [], Free = m.Free ?? [], Uv2 = m.Uv2 ?? [], Points = m.Points ?? [], Cuts = new Cut[made], Triangles = new uint[m.Tris.Length], Local = new uint[count],
        };
        var used = new List<uint>();
        int at = 0;
        for (int c = 0; c < made; c++)
        {
            var l = lets[c];
            level.Cuts[c] = new() { Corners = (uint)used.Count, Triangles = (uint)at, Counts = l.vertex_count | l.triangle_count << 8 };
            for (int i = 0; i < l.vertex_count; i++) used.Add(corners[l.vertex_offset + i]);
            for (int t = 0; t < l.triangle_count; t++, at++)
            {
                uint a = locals[l.triangle_offset + t * 3], b = locals[l.triangle_offset + t * 3 + 1], d = locals[l.triangle_offset + t * 3 + 2];
                level.Local[at] = a | b << 8 | d << 16;
                int from = byPlace[(corners[l.vertex_offset + a], corners[l.vertex_offset + b], corners[l.vertex_offset + d])].Dequeue();
                for (int k = 0; k < 3; k++) level.Triangles[at * 3 + k] = m.Tris[from * 3 + k];
            }
        }
        level.CutCorners = [.. used];
        Measure(level, m.At, level.Cuts);
        if (m.Skin != null)
            for (int c = 0; c < made; c++)
            {
                var bones = new SortedSet<uint>();
                for (uint i = 0; i < (level.Cuts[c].Counts & 255); i++)
                {
                    uint v = level.CutCorners[level.Cuts[c].Corners + i];
                    for (int b = 0; b < 32; b += 8) if ((m.Skin[v * 2 + 1] >> b & 255) != 0) bones.Add(m.Skin[v * 2] >> b & 255);
                }
                uint pack = uint.MaxValue;
                if (bones.Count <= 4) { int b = 0; foreach (uint j in bones) { pack = pack & ~(255u << b) | j << b; b += 8; } }
                level.Cuts[c].Bones = pack;
            }
        return level;
    }

    /// <summary>A sphere round each cluster and a cone of its facings.</summary>
    public static void Measure(Level level, Vector3[] at, Cut[] cuts)
    {
        for (int c = 0; c < cuts.Length; c++)
        {
            ref var k = ref cuts[c];
            uint corners = k.Counts & 255, triangles = k.Counts >> 8;
            var own = level.CutCorners.AsSpan((int)k.Corners, (int)corners);
            Vector3 lo = at[own[0]], hi = lo, axis = Vector3.Zero;
            foreach (uint v in own) { lo = Vector3.Min(lo, at[v]); hi = Vector3.Max(hi, at[v]); }
            var middle = (lo + hi) / 2;
            float r = 0;
            foreach (uint v in own) r = MathF.Max(r, (at[v] - middle).Length());
            var facing = new Vector3[triangles];
            for (uint t = 0; t < triangles; t++)
            {
                uint p = level.Local[k.Triangles + t];
                Vector3 a = at[own[(int)(p & 255)]], b = at[own[(int)(p >> 8 & 255)]], d = at[own[(int)(p >> 16 & 255)]], n = Vector3.Cross(b - a, d - a);
                axis += facing[t] = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.Zero;
            }
            axis = axis.LengthSquared() > 1e-9f ? Vector3.Normalize(axis) : Vector3.UnitY;
            float narrow = 1;
            foreach (var n in facing) if (n != Vector3.Zero) narrow = MathF.Min(narrow, Vector3.Dot(axis, n));
            // seen from behind when the view direction is within 90 degrees less the cone's half angle of the axis; 2: never
            (k.Centre, k.Radius, k.Axis, k.Cutoff) = (middle, r * 1.0001f + 1e-5f, axis, narrow <= 0.1f ? 2 : MathF.Sqrt(1 - narrow * narrow) + 1e-3f);
        }
    }
}
