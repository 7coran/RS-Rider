using System.Numerics;
using MeshOptimizer;
using Sapien.Bake;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// One shape out of several that hang on the same bones: body, head and everything worn, for the coarse levels where a person is a few centimetres
/// high on the screen. One object instead of six, and full clusters instead of many nearly empty ones. The materials' own colours go into the corners.
/// </summary>
static class Joined
{
    /// <param name="Face">Its small shapes count for more than those of armour.</param>
    public readonly record struct Part(Level Level, Fit? Fit, uint[] Bones, Vector4 Colour, bool Face = false);

    /// <param name="goal">About how many triangles it should have, 0 for all of them.</param>
    /// <param name="error">How far, in metres, a surface may move for that.</param>
    public static Level Make(IReadOnlyList<Part> parts, int goal = 0, float error = 0f)
    {
        if (goal > 0 && parts.Sum(p => p.Level.Local.Length) > goal * 5 / 4) return Lighter(parts, goal, error);
        var corners = new List<Core.Corner>(); var skin = new List<uint>(); var colour = new List<uint>();
        // every triangle's cluster, with true corners
        var cuts = new List<(Cut Cut, uint[] Corners, uint[] Local, uint Bones)>();
        foreach (var (level, fit, to, tone, face) in parts)
        {
            uint first = (uint)corners.Count;
            for (int i = 0; i < level.Corners.Length; i++)
            {
                var c = level.Corners[i];
                if (fit != null) (c.At, c.Normal) = (fit.At[i], fit.Normal[i]);
                corners.Add(c with { Uv = default });
                skin.Add(Scene.Remapped(level.Skin[2 * i], to, false)); skin.Add(level.Skin[2 * i + 1]);
                colour.Add(Times(level.Colour.Length > 0 ? level.Colour[i] : ~0u, tone));
            }
            var own = fit?.Cuts ?? level.Cuts;
            for (int k = 0; k < own.Length; k++)
            {
                var c = level.Cuts[k];      // Without() has moved the triangles; the fit's cuts only say where it lies
                int points = (int)(c.Counts & 255), tris = (int)(c.Counts >> 8);
                if (tris == 0) continue;
                uint bones = own[k].Bones;
                cuts.Add((c with { Centre = own[k].Centre, Radius = own[k].Radius, Axis = own[k].Axis, Cutoff = own[k].Cutoff },
                    [.. level.CutCorners.AsSpan((int)c.Corners, points).ToArray().Select(v => v + first)], level.Local[(int)c.Triangles..((int)c.Triangles + tris)], bones == Scene.None ? bones : Scene.Remapped(bones, to, true)));
            }
        }

        var made = new List<Cut>(); var cutCorners = new List<uint>(); var local = new List<uint>(); var triangles = new List<uint>();
        var left = new List<int>(Enumerable.Range(0, cuts.Count).OrderByDescending(i => cuts[i].Corners.Length));
        while (left.Count > 0)
        {
            var (cut, _, _, bones) = cuts[left[0]];
            uint firstCorner = (uint)cutCorners.Count, firstTriangle = (uint)local.Count;
            int joined = 0;
            void Take(int which)
            {
                var c = cuts[left[which]];
                left.RemoveAt(which);
                uint shift = (uint)cutCorners.Count - firstCorner;
                cutCorners.AddRange(c.Corners);
                foreach (uint t in c.Local)
                {
                    local.Add(t + (shift | shift << 8 | shift << 16));
                    for (int k = 0; k < 3; k++) triangles.Add(c.Corners[(int)(t >> 8 * k & 255)]);
                }
                if (joined++ == 0) return;
                (cut.Centre, cut.Radius) = Around(cut.Centre, cut.Radius, c.Cut.Centre, c.Cut.Radius);
                cut.Cutoff = 2f;
                bones = Both(bones, c.Bones);
            }
            Take(0);
            // the nearest one that still fits, as long as it doesn't make a big ball of two small ones
            while (true)
            {
                int best = -1; float least = float.MaxValue;
                for (int i = 0; i < left.Count; i++)
                {
                    var c = cuts[left[i]];
                    if (cutCorners.Count - firstCorner + c.Corners.Length > 64 || local.Count - firstTriangle + c.Local.Length > 124) continue;
                    float r = Around(cut.Centre, cut.Radius, c.Cut.Centre, c.Cut.Radius).Item2;
                    if (r < least) (best, least) = (i, r);
                }
                if (best < 0) break;
                Take(best);
            }
            made.Add(cut with { Corners = firstCorner, Triangles = firstTriangle, Counts = (uint)cutCorners.Count - firstCorner | ((uint)local.Count - firstTriangle) << 8, Bones = bones });
        }
        return new() { Corners = [.. corners], Skin = [.. skin], Colour = [.. colour], Cuts = [.. made], CutCorners = [.. cutCorners], Local = [.. local], Triangles = [.. triangles] };
    }

    /// <summary>
    /// Every piece of armour alone stops at a few thousand triangles, or its layers would show through one another. Seen together and from afar they
    /// are one figure: what lies inside or is thinner than a pixel goes, and the figure gets no heavier than a bare one twice over.
    /// </summary>
    static unsafe Level Lighter(IReadOnlyList<Part> parts, int goal, float error)
    {
        const int Facts = 6;
        int count = parts.Sum(p => p.Level.Corners.Length);
        var m = new Mesh { At = new Vector3[count], Normal = new Vector3[count], Uv = new Vector2[count], Colour = new uint[count], Skin = new uint[2 * count], Tris = new uint[3 * parts.Sum(p => p.Level.Local.Length)] };
        var facts = new float[Facts * count];
        int n = 0, t = 0;
        foreach (var (level, fit, to, tone, face) in parts)
        {
            foreach (uint k in level.Triangles) m.Tris[t++] = k + (uint)n;
            for (int i = 0; i < level.Corners.Length; i++, n++)
            {
                m.At[n] = fit != null ? fit.At[i] : level.Corners[i].At;
                var up = m.Normal[n] = Unfolded(fit != null ? fit.Normal[i] : level.Corners[i].Normal);
                (m.Skin[2 * n], m.Skin[2 * n + 1]) = (Scene.Remapped(level.Skin[2 * i], to, false), level.Skin[2 * i + 1]);
                uint c = m.Colour[n] = Times(level.Colour.Length > 0 ? level.Colour[i] : ~0u, tone);
                float care = face && error > 0.005f ? 7f : 1f;
                (facts[Facts * n], facts[Facts * n + 1], facts[Facts * n + 2]) = (up.X * care, up.Y * care, up.Z * care);
                for (int k = 0; k < 3; k++) facts[Facts * n + 3 + k] = MathF.Sqrt((c >> 8 * k & 255) / 255f);
            }
        }
        m.Tris = Outside(m, Math.Clamp(0.4f * error, 0.003f, 0.012f));
        float area = Shapes.Area(m, m.Tris), made = 0f;
        var tris = new uint[m.Tris.Length];
        nuint left;
        // a facing that is off weighs as much as a share of the whole figure's size would. Facings are made anew below, so that is far too much for a
        // small figure: plates stayed as they were, and the way out was the rough one below
        float turn = error > 0.005f ? 0.03f : 0.2f, tint = error > 0.005f ? 0.3f : 1f;
        float[] weights = [turn, turn, turn, tint, tint, tint];
        fixed (uint* to = tris, from = m.Tris)
        fixed (Vector3* at = m.At)
        fixed (float* q = facts, w = weights)
        {
            // 4: errors in metres, 8: small loose bits may go, 32: corners whose facts differ may be joined
            left = Meshopt.SimplifyWithAttributes(to, from, (nuint)m.Tris.Length, (float*)at, (nuint)count, 12, q, Facts * 4, w, Facts, null, (nuint)goal * 3, error, (SimplificationOptions)(4 | 8 | 32), &made);
            // straps, scales and rims are all edges, which that keeps
            if (left > (nuint)goal * 5 && error > 0.005f)
            {
                fixed (uint* rough = new uint[m.Tris.Length])
                {
                    nuint less = Meshopt.SimplifySloppy(rough, from, (nuint)m.Tris.Length, (float*)at, (nuint)count, 12, null, (nuint)goal * 3, (error > 0.03f ? 4f : 2f) * error / Meshopt.SimplifyScale((float*)at, (nuint)count, 12), &made);
                    if (less > 0 && less < left) { left = less; new ReadOnlySpan<uint>(rough, (int)less).CopyTo(tris); }
                }
            }
        }
        var whole = m.Only(tris[..(int)left], out _);
        Shapes.Grow(whole, area, 0.5f * error);
        return Shapes.Pack(Rounded(whole));
    }

    // from all round, from a little above and below, and from the top
    static readonly Vector3[] s_from = [.. Enumerable.Range(0, 14).Select(i => Vector3.Normalize(i == 13 ? new(0.05f, 1f, 0.03f) : new(MathF.Sin(i * MathF.Tau / 13f), i % 2 == 0 ? 0.45f : -0.2f, MathF.Cos(i * MathF.Tau / 13f))))];

    /// <summary>
    /// The triangles that can be seen from anywhere outside, and their neighbours, for a joint opens a little as it bends. Armour is made of shells with an
    /// inside, over one another and over cloth: more than half of it is never seen, and can't be thinned away either.
    /// </summary>
    /// <param name="step">Metres between the places looked at.</param>
    static uint[] Outside(Mesh m, float step)
    {
        int count = m.Tris.Length / 3, corners = m.At.Length;
        var seen = new bool[count];
        var at = new Vector3[corners];
        float[] depth = [];
        foreach (var from in s_from)
        {
            Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, from)), up = Vector3.Cross(from, right);
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            for (int i = 0; i < corners; i++)
            {
                var p = m.At[i];
                at[i] = p = new(Vector3.Dot(p, right) / step, Vector3.Dot(p, up) / step, Vector3.Dot(p, from));        // larger is nearer
                (lo, hi) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
            }
            int wide = (int)(hi.X - lo.X) + 3, high = (int)(hi.Y - lo.Y) + 3;
            if (depth.Length < wide * high) depth = new float[wide * high];
            Array.Fill(depth, float.MinValue, 0, wide * high);
            for (int i = 0; i < corners; i++) { at[i].X -= lo.X - 1; at[i].Y -= lo.Y - 1; }
            for (int t = 0; t < count; t++)
            {
                Vector3 a = at[m.Tris[3 * t]], b = at[m.Tris[3 * t + 1]], c = at[m.Tris[3 * t + 2]];
                float twice = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (!(twice > 1e-6f)) continue;       // faces away
                int x0 = (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X))), x1 = (int)MathF.Max(a.X, MathF.Max(b.X, c.X));
                int y0 = (int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), y1 = (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float u = (b.X - x) * (c.Y - y) - (b.Y - y) * (c.X - x), v = (c.X - x) * (a.Y - y) - (c.Y - y) * (a.X - x), w = twice - u - v;
                        if (u < 0 || v < 0 || w < 0) continue;
                        ref float d = ref depth[y * wide + x];
                        d = MathF.Max(d, (u * a.Z + v * b.Z + w * c.Z) / twice);
                    }
            }
            for (int t = 0; t < count; t++)
            {
                if (seen[t]) continue;
                Vector3 a = at[m.Tris[3 * t]], b = at[m.Tris[3 * t + 1]], c = at[m.Tris[3 * t + 2]];
                if (!((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) > 1e-6f)) continue;
                var middle = (a + b + c) / 3;
                seen[t] = Free(middle) || Free((a + middle) / 2) || Free((b + middle) / 2) || Free((c + middle) / 2);
            }
            // the nearest thing may lean, so that it is a little nearer at the place that was looked at than here
            bool Free(Vector3 p) => depth[(int)(p.Y + 0.5f) * wide + (int)(p.X + 0.5f)] < p.Z + step;
        }
        var near = new HashSet<Vector3>();
        for (int t = 0; t < count; t++) if (seen[t]) for (int e = 0; e < 3; e++) near.Add(m.At[m.Tris[3 * t + e]]);
        var kept = new List<uint>(m.Tris.Length);
        for (int t = 0; t < count; t++)
        {
            var own = m.Tris.AsSpan(3 * t, 3);
            // what shares an edge with something seen
            if (!seen[t] && (near.Contains(m.At[own[0]]) ? 1 : 0) + (near.Contains(m.At[own[1]]) ? 1 : 0) + (near.Contains(m.At[own[2]]) ? 1 : 0) < 2) continue;
            kept.AddRange(own);
        }
        return [.. kept];
    }

    /// <summary>Facings made anew from what is left, round wherever the faces at a place meet at less than 55 degrees: a corner that has moved to the other side of a rim would shade a whole plate wrongly.</summary>
    static Mesh Rounded(Mesh m)
    {
        const float Rim = 0.57f;
        var faces = new Vector3[m.Tris.Length / 3];
        var places = new Dictionary<Vector3, List<int>>();
        for (int t = 0; t < faces.Length; t++)
        {
            Vector3 a = m.At[m.Tris[3 * t]], b = m.At[m.Tris[3 * t + 1]], c = m.At[m.Tris[3 * t + 2]];
            faces[t] = Vector3.Cross(b - a, c - a);         // as long as the face is large
            foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c]) { if (!places.TryGetValue(p, out var here)) places[p] = here = []; here.Add(t); }
        }
        var corners = new Dictionary<(uint, uint), uint>();
        var from = new List<int>(); var normal = new List<Vector3>();
        var tris = new uint[m.Tris.Length];
        for (int i = 0; i < tris.Length; i++)
        {
            uint v = m.Tris[i];
            var own = Shapes.Unit(faces[i / 3]); var sum = Vector3.Zero;
            foreach (int t in places[m.At[v]]) if (Vector3.Dot(own, faces[t]) > Rim * faces[t].Length()) sum += faces[t];
            sum = sum.LengthSquared() > 1e-18f ? Vector3.Normalize(sum) : m.Normal[v];
            var key = (v, Shapes.Fold(sum));
            if (!corners.TryGetValue(key, out tris[i])) { corners[key] = tris[i] = (uint)from.Count; from.Add((int)v); normal.Add(sum); }
        }
        return new() { At = [.. from.Select(i => m.At[i])], Normal = [.. normal], Uv = new Vector2[from.Count], Colour = [.. from.Select(i => m.Colour![i])], Skin = [.. from.SelectMany(i => new[] { m.Skin![2 * i], m.Skin[2 * i + 1] })], Tris = tris };
    }

    static Vector3 Unfolded(uint fold)
    {
        var n = new Vector3((short)(fold & 65535) / 32767f, (short)(fold >> 16) / 32767f, 0f);
        n.Z = 1f - MathF.Abs(n.X) - MathF.Abs(n.Y);
        if (n.Z < 0f) (n.X, n.Y) = ((1f - MathF.Abs(n.Y)) * (n.X < 0f ? -1f : 1f), (1f - MathF.Abs(n.X)) * (n.Y < 0f ? -1f : 1f));
        return Vector3.Normalize(n);
    }

    static uint Times(uint colour, Vector4 tone)
    {
        uint r = 0;
        for (int k = 0; k < 4; k++) r |= (uint)MathF.Round((colour >> 8 * k & 255) * Math.Clamp(tone[k], 0f, 1f)) << 8 * k;
        return r;
    }

    static (Vector3, float) Around(Vector3 a, float ra, Vector3 b, float rb)
    {
        float far = Vector3.Distance(a, b);
        if (far + rb <= ra) return (a, ra);
        if (far + ra <= rb) return (b, rb);
        float r = (far + ra + rb) / 2f;
        return (a + (b - a) * ((r - ra) / far), r * 1.0001f);
    }

    /// <summary>Up to four bones, a byte each and 255 for none; all ones when there are more.</summary>
    static uint Both(uint a, uint b)
    {
        if (a == Scene.None || b == Scene.None) return Scene.None;
        Span<uint> all = stackalloc uint[8];
        int n = 0;
        foreach (uint four in (ReadOnlySpan<uint>)[a, b])
            for (int k = 0; k < 32; k += 8) { uint one = four >> k & 255; if (one != 255 && !all[..n].Contains(one)) all[n++] = one; }
        if (n > 4) return Scene.None;
        uint r = 0;
        for (int k = 0; k < 4; k++) r |= (k < n ? all[k] : 255u) << 8 * k;
        return r;
    }
}
