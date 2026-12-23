using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Pose = Sapien.Engine.Pose;

namespace Rider.Game;

/// <summary>
/// What a beaten foe leaves: it jumps out where they fell, lies turning on the road until the rider is there, or for a few seconds, and flies to them. Only a picture, the bag has it already. Its shapes (Content/models/loot, made by
/// tools/models/loot.py) go by the names in Rules/Items.cs; what has none, like a cape, comes in a casket.
/// </summary>
sealed class Spoils
{
    /// <summary>At once at most, and the seconds of a jump, of lying there at most and of the way to the rider; metres at which they are picked up.</summary>
    const int Most = 8; const float Jump = 0.55f, Lies = 3.5f, Flies = 0.4f, Size = 1.6f, Reach = 3;
    readonly Dictionary<string, Things.Made> _made = []; readonly Things.Thing[] _places = [];
    readonly List<(Things.Made What, Vector3 From, Vector3 To, float Yaw)> _all = []; readonly double[] _taken = new double[Most]; double _of = -10;

    public Spoils(Scene scene)
    {
        if (Things.Of(scene) is not { } things || !things.Has("loot/casket")) return;
        foreach (string id in Items.All.Keys.Append("casket")) if (things.Has("loot/" + id)) _made[id] = things.Get("loot/" + id);
        var all = _made.Values.ToArray(); _places = [.. Enumerable.Range(0, Most).Select(_ => things.Place(all))];
    }
    public Things.Made? Of(string item) => _made.GetValueOrDefault(item) ?? _made.GetValueOrDefault("casket");
    public IEnumerable<string> Known => _made.Keys;

    /// <param name="fell">When the last one fell; a new time throws out what they had.</param>
    /// <param name="rider">Where it ends up.</param>
    public void Frame(IReadOnlyList<string> items, double fell, Vector3 at, Vector3 rider, Func<float, float, float> height, double now)
    {
        if (_places.Length == 0) return;
        if (fell != _of)
        {
            _of = fell; _all.Clear(); Array.Fill(_taken, double.MaxValue); var way = (rider - at) with { Y = 0 }; way = way.LengthSquared() > 1 ? Vector3.Normalize(way) : Vector3.Zero; var side = new Vector3(way.Z, 0, -way.X);
            // rare things last in the list are the ones worth seeing: of too many the common ones stay away
            var show = items.Distinct().ToArray(); if (show.Length > Most) show = show[^Most..];
            for (int i = 0; i < show.Length; i++)
            {
                var to = at + way * (0.4f + 0.45f * i) + side * ((i % 2 * 2 - 1) * (0.45f + 0.25f * (i % 3))); to.Y = height(to.X, to.Z) + 0.03f; _all.Add((Of(show[i])!, at + Vector3.UnitY * 0.9f, to, i * 2.4f + 0.7f));
            }
        }
        for (int i = 0; i < Most; i++)
        {
            float t = (float)(now - fell) - 0.35f - i * 0.07f;
            if (i < _all.Count && t > Jump && _taken[i] == double.MaxValue && (t > Jump + Lies || Vector3.Distance(rider, _all[i].To) < Reach)) _taken[i] = now;
            if (i >= _all.Count || t <= 0 || now - _taken[i] >= Flies) { _places[i].Hide(); continue; }
            var (what, from, to, yaw) = _all[i]; float j = Math.Clamp(t / Jump, 0, 1), f = Math.Clamp((float)(now - _taken[i]) / Flies, 0, 1); f *= f;
            var p = Vector3.Lerp(from, to, j) + Vector3.UnitY * (1.1f * 4 * j * (1 - j) * 0.6f + (j >= 1 ? 0.10f + 0.05f * MathF.Sin(t * 4 + i) : 0.10f * j)); p = Vector3.Lerp(p, rider, f) + Vector3.UnitY * MathF.Sin(f * MathF.PI) * 0.4f;
            float s = Size * MathF.Min(1, t * 6) * (1 - 0.75f * f), turn = yaw + t * 1.8f; var (sin, cos) = MathF.SinCos(turn);
            _places[i].Put(what, new(new Vector3(cos, 0, -sin) * s, Vector3.UnitY * s, new Vector3(sin, 0, cos) * s, p));
        }
    }
}
