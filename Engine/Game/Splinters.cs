using System.Numerics;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>
/// The shapes of small things the game makes itself, in metres: broken wood, clay and iron, bundles. A broken piece lies flat: its thin
/// side is up, its long side ahead.
/// </summary>
static class Splinters
{
    /// <summary>A sheet with a top, a bottom and an edge all round, every face with its own light.</summary>
    /// <param name="single">Only its top: it encloses a body.</param>
    /// <param name="closed">Along leads back to where it began.</param>
    /// <param name="at">A point of the sheet for its place across and along, counted in steps, and which way its top looks there.</param>
    static Raw Sheet(int across, int along, float thick, bool closed, Func<int, int, (Vector3 at, Vector3 up)> at, bool single = false)
    {
        var points = new List<Vector3>(); var normals = new List<Vector3>(); var tris = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-16f) return;
            n = Vector3.Normalize(n);
            foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c]) { tris.Add(points.Count); points.Add(p); normals.Add(n); }
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Face(a, b, c); Face(a, c, d); }
        Vector3 Top(int x, int z) { var (p, up) = at(x, z); return p + up * (thick / 2f); }
        Vector3 Low(int x, int z) { var (p, up) = at(x, z); return p - up * (thick / 2f); }
        for (int z = 0; z < along; z++)
        {
            for (int x = 0; x < across; x++)
            {
                Quad(Top(x, z), Top(x, z + 1), Top(x + 1, z + 1), Top(x + 1, z));
                if (!single) Quad(Low(x, z), Low(x + 1, z), Low(x + 1, z + 1), Low(x, z + 1));
            }
            if (single) continue;
            Quad(Low(0, z), Low(0, z + 1), Top(0, z + 1), Top(0, z));
            Quad(Low(across, z + 1), Low(across, z), Top(across, z), Top(across, z + 1));
        }
        for (int x = 0; x < across && !closed; x++)
        {
            Quad(Low(x + 1, 0), Low(x, 0), Top(x, 0), Top(x + 1, 0));
            Quad(Low(x, along), Low(x + 1, along), Top(x + 1, along), Top(x, along));
        }
        return new([.. points], [.. normals], new Vector2[points.Count], [.. tris]);
    }

    static float Roll(Random dice, float a, float b) => a + (b - a) * dice.NextSingle();

    /// <summary>A board sawn at one end and torn off at the other.</summary>
    public static Raw Board(float length, float width, float thick, int seed) => Stave(length, width, 0f, seed, thick);

    /// <summary>A barrel's stave: bent along, wider in the middle, one end torn.</summary>
    public static Raw Stave(float length, float width, float bow, int seed, float thick = 0.02f)
    {
        const int Across = 5, Along = 6;
        var dice = new Random(seed);
        var torn = new float[Across + 1];
        for (int i = 0; i < torn.Length; i++) torn[i] = i % 2 == 0 ? Roll(dice, 0.02f, 0.1f) : Roll(dice, 0.12f, 0.3f);
        return Sheet(Across, Along, thick, false, (x, z) =>
        {
            float u = x / (float)Across - 0.5f, v = z / (float)Along;
            v *= 1f - torn[x] * v * v * MathF.Min(1f, 0.4f / length);
            float t = v - 0.5f, wide = width * (bow > 0f ? 1f - 0.9f * t * t : 1f);
            return (new(u * wide, bow * (0.33f - 4f * t * t) - (bow > 0f ? 1.2f * width * u * u * 0.3f : 0f), t * length), Vector3.Normalize(new(0f, 1f, 8f * bow * t / length)));
        });
    }

    /// <summary>A length of iron hoop, a little out of round.</summary>
    /// <param name="round">How much of the whole round is left.</param>
    public static Raw Hoop(float radius, float high, float round) => Sheet(1, 20, 0.007f, false, (x, z) =>
    {
        float a = z / 20f * MathF.Tau * round, r = radius * (1f + 0.06f * MathF.Sin(2f * a + 0.6f));
        var way = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
        return (way * r + Vector3.UnitY * high * (x - 0.5f), way);
    });

    /// <summary>Somewhat more than half a round board, broken across.</summary>
    public static Raw Lid(float radius, int seed)
    {
        const int Across = 8;
        var dice = new Random(seed);
        var torn = new float[Across + 1];
        for (int i = 0; i < torn.Length; i++) torn[i] = Roll(dice, -0.28f, 0.02f);
        return Sheet(Across, 3, 0.024f, false, (x, z) =>
        {
            float u = MathF.Sin((x / (float)Across - 0.5f) * MathF.PI * 0.98f), edge = MathF.Sqrt(1f - u * u);
            return (new Vector3(u, 0f, float.Lerp(MathF.Max(torn[x], -edge), edge, z / 3f) - 0.3f) * radius, Vector3.UnitY);
        });
    }

    /// <summary>A shard of a round pot.</summary>
    /// <param name="size">From end to end.</param>
    /// <param name="round">The radius of the pot it was part of.</param>
    public static Raw Shard(float size, float round, int seed)
    {
        const int N = 4;
        var dice = new Random(seed);
        // a sheet pulled into an uneven shape with three to five corners
        Vector2 a = new(-Roll(dice, 0.3f, 0.5f), -Roll(dice, 0.35f, 0.5f)), b = new(Roll(dice, 0.1f, 0.5f), -Roll(dice, 0.3f, 0.5f)), c = new(Roll(dice, 0.25f, 0.5f), Roll(dice, 0.2f, 0.5f)), d = new(-Roll(dice, 0.0f, 0.4f), Roll(dice, 0.35f, 0.5f));
        var off = new Vector2[N + 1, N + 1];
        for (int x = 0; x <= N; x++) for (int z = 0; z <= N; z++) off[x, z] = new Vector2(Roll(dice, -1f, 1f), Roll(dice, -1f, 1f)) * 0.045f;
        return Sheet(N, N, 0.013f, false, (x, z) =>
        {
            float u = x / (float)N, v = z / (float)N;
            var p = (Vector2.Lerp(Vector2.Lerp(a, b, u), Vector2.Lerp(d, c, u), v) + off[x, z]) * size;
            var up = Vector3.Normalize(new(p.X, MathF.Sqrt(MathF.Max(0.01f, round * round - p.LengthSquared())), p.Y));
            return (up * round - Vector3.UnitY * (round - size * size / round / 14f), up);
        });
    }

    /// <summary>Something soft and round, turned about its height, closed where the outline ends at nothing.</summary>
    /// <param name="side">The outline from the top down: how wide and how high.</param>
    /// <param name="deep">How deep it is for its width.</param>
    /// <param name="folds">How far its cloth bulges in and out.</param>
    public static Raw Turned((float r, float y)[] side, float deep, float folds)
    {
        const int Round = 16;
        int last = side.Length - 1;
        return Sheet(last, Round, 0f, true, (x, z) =>
        {
            // from the bottom up, or it would be inside out
            float a = z % Round / (float)Round * MathF.Tau, r = side[last - x].r, y = side[last - x].y;
            r *= 1f + folds * (MathF.Sin(3f * a + 4f * y) + 0.5f * MathF.Sin(7f * a));
            return (new(MathF.Sin(a) * r, y, MathF.Cos(a) * r * deep), Vector3.UnitY);
        }, single: true);
    }

    /// <summary>The neck of a pot with its lip, torn off below.</summary>
    public static Raw Neck(float radius, float high, int seed)
    {
        const int Round = 14;
        var dice = new Random(seed);
        var torn = new float[Round];
        for (int i = 0; i < Round; i++) torn[i] = Roll(dice, 0f, 0.4f);
        (float r, float y)[] side = [(1.22f, 0f), (1f, 0.18f), (0.95f, 0.5f), (1.35f, 1f)];
        return Sheet(3, Round, 0.012f, true, (x, z) =>
        {
            float a = z % Round / (float)Round * MathF.Tau;
            var way = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
            float down = x == 0 ? side[3].y - torn[z % Round] : side[3 - x].y;
            return (way * side[3 - x].r * radius + Vector3.UnitY * high * (0.5f - down), way);
        });
    }
}
