using System.Globalization;
using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>Our own models that stand in the finished level for good: open gates, signposts, a stall. Where is in Content/world/placed.txt.</summary>
sealed class Placed
{
    /// <summary>Metres the eye goes before the levels of detail are chosen again.</summary>
    const float Every = 3;
    public static readonly string File_ = Path.Combine(AppContext.BaseDirectory, "Content", "world", "placed.txt");
    public readonly record struct Place(string Model, Vector3 At, float Yaw, float Size);
    readonly List<(Things.Thing Thing, Things.Made Made, Pose At)> _all = []; readonly Things? _things; Vector3 _seen = new(1e6f);

    public static IEnumerable<Place> Read() => !File.Exists(File_) ? [] : File.ReadLines(File_).Where(l => l.Length > 0 && l[0] != '#').Select(l =>
    {
        var w = l.Split(' ', StringSplitOptions.RemoveEmptyEntries); float N(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
        return new Place(w[0], new(N(1), 0, N(2)), N(3), N(4));
    });

    /// <summary>Reads all there is; before the first picture.</summary>
    public Placed(Scene scene, Ground land)
    {
        if ((_things = Things.Of(scene)) == null) return;
        foreach (var p in Read())
            if (_things.Has(p.Model)) { var made = _things.Get(p.Model); var place = _things.Place(made); place.Still = true; _all.Add((place, made, Pose.Yaw(p.Yaw, p.At with { Y = land.Height(p.At.X, p.At.Z) }).Scaled(p.Size))); }
    }

    /// <summary>Metres between each of them and the nearest place the middle of a rider can steer to, and how many it takes: 0.4 for the rider, and a hand's breadth. Arms of a signpost hang over their heads, but count as well.</summary>
    public static IEnumerable<(Place What, float Free, float Takes)> Clear(Roads roads)
    {
        foreach (var p in Read())
        {
            Vector2[] ends = p.Model.Contains("signpost") ? [default, .. new[] { 102f, 261, 6, 190 }.Take(p.Model[^1] - '0').Select(a => new Vector2(MathF.Sin(a * MathF.PI / 180), MathF.Cos(a * MathF.PI / 180)) * 0.9f)]
                : p.Model.Contains("gate") ? [new(-2, 0), new(2, 0), new(-2.35f, 2), new(2.35f, 2), new(-2.17f, 1), new(2.17f, 1)] : [new(-1.33f, -0.72f), new(1.33f, -0.72f), new(-1.33f, 0.72f), new(1.33f, 0.72f), new(0, 0.72f), new(0, -0.72f)];
            float turn = p.Yaw * MathF.PI / 180, free = float.MaxValue;
            foreach (var e in ends)
            {
                var at = new Vector2(p.At.X, p.At.Z) + new Vector2(e.X * MathF.Cos(turn) + e.Y * MathF.Sin(turn), e.Y * MathF.Cos(turn) - e.X * MathF.Sin(turn)) * p.Size;
                foreach (var r in roads.All)
                    for (float a = 0; a < r.Length + 0.25f; a += 0.25f)
                    {
                        var (mid, ahead) = r.Where(a); var way = Vector2.Normalize(new(ahead.X, ahead.Z)); var to = at - new Vector2(mid.X, mid.Z); if (to.LengthSquared() > 100) continue;
                        var (left, right) = r.Room(a); var side = new Vector2(way.Y, -way.X); free = MathF.Min(free, Vector2.Distance(to, side * Math.Clamp(Vector2.Dot(to, side), -left, right)));
                    }
            }
            yield return (p, free, 0.5f);
        }
    }

    public void Frame()
    {
        if (_things == null || Vector3.DistanceSquared(_things.Eye, _seen) < Every * Every) return;
        _seen = _things.Eye; foreach (var (thing, made, at) in _all) thing.Put(made, at);
    }
}
