using System.Numerics;

namespace Sapien.World;

/// <summary>
/// Finds what somebody can ride along in a level, from its shapes alone: roof ridges, and the tops of low walls and parapets.
/// For whoever packs a level, into <see cref="LevelHead.Rails"/>; far too slow for a running game.
/// </summary>
public static class RailFinder
{
    /// <summary>Shortest rail, widest wall top, steepest way, how far the ground must fall on both sides, all in metres.</summary>
    const float Least = 8f, Widest = 0.9f, Steepest = 0.6f, Fall = 0.7f;
    const float Step = 0.5f, Gap = 0.6f, Apart = 0.7f;
    static readonly float Turn = MathF.Cos(35f * MathF.PI / 180f);

    readonly record struct Line(Vector3 A, Vector3 B, float Half, bool Ridge);

    public static Rail[] Find(Level level, ISolids solids)
    {
        var lines = new List<Line>();
        var seen = new HashSet<(int, int, int)>();
        var d = new District();
        for (int i = 0; i < level.Head.Districts.Length; i++)
        {
            level.Read(i, d);
            int vertex = 0, corner = 0;
            for (int p = 0; p < d.Pieces; p++)
            {
                ref readonly var piece = ref d.Piece[p];
                // trees sway and break, and are no fun to slide on
                if ((piece.Flags & Piece.Solid) != 0 && piece.Surface != Surface.Tree) Lines(d.Vertex.AsSpan(vertex, piece.Vertices), d.Corner.AsSpan(corner, piece.Triangles * 3), lines, seen);
                (vertex, corner) = (vertex + piece.Vertices, corner + piece.Triangles * 3);
            }
        }
        var taken = new Dictionary<(int, int), List<Vector3>>();
        var found = new List<Rail>();
        // the longest first, so that of two side by side the better one stays
        foreach (var (points, half, ridge) in Join(lines).OrderByDescending(c => Length(c.points)).ThenBy(c => c.points[0].X).ThenBy(c => c.points[0].Z))
            foreach (var run in Free(solids, points, half, taken))
            {
                found.Add(new("", ridge ? "ridge" : "wall", Straighten(run)));
                foreach (var q in run) (taken.TryGetValue(Square(q), out var list) ? list : taken[Square(q)] = []).Add(q);
            }
        return found.ToArray();
    }

    /// <summary>Edges between two roof faces, and the middles of narrow flat tops.</summary>
    static void Lines(ReadOnlySpan<Vector3> v, ReadOnlySpan<ushort> corner, List<Line> into, HashSet<(int, int, int)> seen)
    {
        // corners in one place are one corner
        var at = new Dictionary<(int, int, int), int>();
        Span<int> same = v.Length <= 4096 ? stackalloc int[v.Length] : new int[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var key = Key(v[i], 100f);
            if (!at.TryGetValue(key, out same[i])) same[i] = at[key] = i;
        }
        var edges = new Dictionary<(int, int), (Vector3 normal, int count)>();
        int triangles = corner.Length / 3;
        for (int pass = 0; pass < 2; pass++)
            for (int t = 0; t < triangles; t++)
            {
                int a = same[corner[t * 3]], b = same[corner[t * 3 + 1]], c = same[corner[t * 3 + 2]];
                var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                if (n.LengthSquared() < 1e-8f) continue;
                n = Vector3.Normalize(n);
                Span<(int, int, int)> sides = [(a, b, c), (b, c, a), (c, a, b)];
                foreach (var (p, q, other) in sides)
                {
                    var key = p < q ? (p, q) : (q, p);
                    if (pass == 0) { edges[key] = edges.TryGetValue(key, out var e) ? (e.normal + n, e.count + 1) : (n, 1); continue; }
                    Vector3 way = v[q] - v[p];
                    float far = way.Length();
                    if (far < 1f || MathF.Abs(way.Y) > Steepest * new Vector2(way.X, way.Z).Length()) continue;
                    way /= far;
                    var (sum, count) = edges[key];
                    if (count > 2) continue;
                    Vector3 beside = sum - n;
                    Vector3 mid = (v[p] + v[q]) / 2;
                    if (n.Y > 0.85f)
                    {
                        // the long side of a narrow top; where the next face lies flat too it is only the cut between two triangles
                        if (count == 2 && beside.Y > 0.85f) continue;
                        Vector3 over = v[other] - v[p];
                        over -= way * Vector3.Dot(over, way);
                        float wide = over.Length();
                        if (wide > Widest || wide < 0.1f || wide > far * 0.4f) continue;
                        if (seen.Add(Key(mid + over / 2, 4f))) into.Add(new(v[p] + over / 2, v[q] + over / 2, wide / 2, false));
                    }
                    else if (count == 2 && p < q && n.Y > 0.15f && beside.Y is > 0.15f and <= 0.85f && Vector3.Dot(n, beside) < 0.8f)
                    {
                        // a ridge, not a valley: the other face falls away from this one
                        if (Vector3.Dot(beside, v[other] - v[p]) >= -0.01f) continue;
                        if (seen.Add(Key(mid, 4f))) into.Add(new(v[p], v[q], 0.05f, true));
                    }
                }
            }
    }

    /// <summary>Puts lines that go on in one another together.</summary>
    static List<(List<Vector3> points, float half, bool ridge)> Join(List<Line> lines)
    {
        var ends = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < lines.Count; i++)
            foreach (var p in new[] { lines[i].A, lines[i].B }) (ends.TryGetValue(Square(p), out var list) ? list : ends[Square(p)] = []).Add(i);
        var used = new bool[lines.Count];
        var joined = new List<(List<Vector3>, float, bool)>();
        for (int i = 0; i < lines.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var points = new List<Vector3> { lines[i].A, lines[i].B };
            float half = lines[i].Half;
            for (int side = 0; side < 2; side++, points.Reverse())
                while (true)
                {
                    Vector3 end = points[^1], way = Vector3.Normalize(end - points[^2]);
                    int best = -1; float score = Turn; Vector3 next = default;
                    var (x, z) = Square(end);
                    for (int k = 0; k < 9; k++)
                    {
                        if (!ends.TryGetValue((x + k % 3 - 1, z + k / 3 - 1), out var near)) continue;
                        foreach (int j in near)
                        {
                            if (used[j] || lines[j].Ridge != lines[i].Ridge) continue;
                            var (a, b) = Vector3.DistanceSquared(lines[j].A, end) < Vector3.DistanceSquared(lines[j].B, end) ? (lines[j].A, lines[j].B) : (lines[j].B, lines[j].A);
                            if (Vector3.DistanceSquared(a, end) > Gap * Gap) continue;
                            float along = Vector3.Dot(Vector3.Normalize(b - a), way);
                            if (along > score) (best, score, next) = (j, along, b);
                        }
                    }
                    if (best < 0) break;
                    used[best] = true;
                    half = MathF.Max(half, lines[best].Half);
                    points.Add(next);
                }
            if (Length(points) >= Least) joined.Add((points, half, lines[i].Ridge));
        }
        return joined;
    }

    /// <summary>The parts of a line somebody can really stand on and pass along, cut fine.</summary>
    static IEnumerable<List<Vector3>> Free(ISolids solids, List<Vector3> line, float half, Dictionary<(int, int), List<Vector3>> taken)
    {
        var run = new List<Vector3>();
        for (int i = 1; i < line.Count; i++)
        {
            Vector3 from = line[i - 1], way = line[i] - from;
            int steps = Math.Max(1, (int)MathF.Ceiling(way.Length() / Step));
            Vector3 aside = Vector3.Normalize(new Vector3(way.Z, 0f, -way.X)) * (half + 0.45f);
            for (int k = i == 1 ? 0 : 1; k <= steps; k++)
            {
                Vector3 p = from + way * ((float)k / steps);
                bool good = Stands(solids, ref p, aside) && !Near(taken, p) && (run.Count == 0 || Clear(solids, run[^1], p));
                if (good) { run.Add(p); continue; }
                if (Length(run) >= Least) yield return run;
                run = [];
            }
        }
        if (Length(run) >= Least) yield return run;
    }

    static bool Stands(ISolids solids, ref Vector3 p, Vector3 aside)
    {
        if (!solids.Ray(p + Vector3.UnitY * 0.5f, -Vector3.UnitY, 0.8f, out var top) || MathF.Abs(top.Point.Y - p.Y) > 0.25f) return false;
        p.Y = MathF.Max(p.Y, top.Point.Y);
        // what is level with it on a side is a floor, and nobody wants to be caught by the edge of a floor
        for (int s = -1; s <= 1; s += 2)
            if (solids.Ray(p + aside * s + Vector3.UnitY * 0.5f, -Vector3.UnitY, 0.5f + Fall * (aside.Length() < 0.55f ? 0.5f : 1f), out _)) return false;
        return true;
    }

    /// <summary>A body's room between two spots, both ways, because walls stop from their front only.</summary>
    static bool Clear(ISolids solids, Vector3 a, Vector3 b)
    {
        Vector3 low = Vector3.UnitY * 0.6f, high = Vector3.UnitY * 1.45f, way = b - a;
        float far = way.Length();
        if (far < 1e-3f) return true;
        return !solids.Cast(a + low, a + high, 0.35f, way / far, far, out _) && !solids.Cast(b + low, b + high, 0.35f, -way / far, far, out _);
    }

    static bool Near(Dictionary<(int, int), List<Vector3>> taken, Vector3 p)
    {
        var (x, z) = Square(p);
        for (int k = 0; k < 9; k++)
            if (taken.TryGetValue((x + k % 3 - 1, z + k / 3 - 1), out var list))
                foreach (var q in list) if (Vector3.DistanceSquared(p, q) < Apart * Apart) return true;
        return false;
    }

    /// <summary>Leaves out the points that lie on the straight line between their neighbours.</summary>
    static Vector3[] Straighten(List<Vector3> p)
    {
        var kept = new List<Vector3> { p[0] };
        for (int from = 0; from < p.Count - 1;)
        {
            int to = from + 1;
            while (to + 1 < p.Count && Straight(p, from, to + 1)) to++;
            kept.Add(p[from = to]);
        }
        return kept.ToArray();

        static bool Straight(List<Vector3> p, int from, int to)
        {
            Vector3 way = Vector3.Normalize(p[to] - p[from]);
            for (int i = from + 1; i < to; i++)
            {
                Vector3 off = p[i] - p[from];
                if ((off - way * Vector3.Dot(off, way)).LengthSquared() > 0.04f * 0.04f) return false;
            }
            return true;
        }
    }

    static float Length(List<Vector3> p) { float l = 0; for (int i = 1; i < p.Count; i++) l += Vector3.Distance(p[i - 1], p[i]); return l; }
    static (int, int) Square(Vector3 p) => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z));
    static (int, int, int) Key(Vector3 p, float fine) => ((int)MathF.Round(p.X * fine), (int)MathF.Round(p.Y * fine), (int)MathF.Round(p.Z * fine));
}
