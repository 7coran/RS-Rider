using System.Numerics;
using Rider.Bike;
using Rider.Bike.Pack;

namespace Rider.Game;

/// <summary>What <see cref="Bunch"/> needs to know of this world: a route as a lane with slopes, bends, room, ground, wind and rain.</summary>
public static class PackRoad
{
    /// <summary>Metres to both sides over which wheels round a corner off, as <see cref="Course"/> does it at a good pace.</summary>
    const float Reach = 6;
    /// <summary>
    /// Bends count for the brakes as if they were four times as wide as they are drawn. The map is a small one with a corner every sixty metres: taken as drawn, somebody at 200 watts would
    /// lose two fifths of their work in the brakes, and no two minutes would be ridden evenly. This way it is a twentieth, and fast descents are still braked for.
    /// </summary>
    public const float Wider = 4;
    /// <summary>The weather's wind blows over the roofs. A metre above the road, between walls and hedges, less than half of it is left: a judgement, not a measurement.</summary>
    const float Low = .45f;
    public static Lane Of(Track t, Roads roads, float wider = Wider) => new(t.Length, m => At(t, roads, m), m =>
    {
        var lap = t.Now(m); return new(lap.Wind.Speed * Low, lap.Wind.From * MathF.PI / 180, lap.What == Luck.Rain ? 1 : 0);
    }, Play.Pace, wider);

    static Place At(Track t, Roads roads, float metres)
    {
        const int Parts = 12; Vector3 way = default, turns = default; float all = 0, k = MathF.PI / Reach; var mid = t.At(metres).At;
        for (int i = 1; i < Parts; i++) { float s = -Reach + 2 * Reach * i / Parts; var (sin, cos) = MathF.SinCos(k * s); var q = t.At(metres + s / Play.Pace).At - mid; way += q * (k * sin); turns += q * (-k * k * cos); all += 1 + cos; }
        way /= all; turns /= all; float flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z), bend = flat < .05f ? 0 : (way.Z * turns.X - way.X * turns.Z) / (flat * flat * flat); var (at, ahead) = t.At(metres); var (left, right) = t.Room(metres);
        return new(t.Slope(metres), Math.Clamp(bend, -.5f, .5f), left, right, t.On(Lies.Mud, metres) != null ? Surface.Mud : Track.Under(roads, at), MathF.Atan2(ahead.X, ahead.Z));
    }
}
