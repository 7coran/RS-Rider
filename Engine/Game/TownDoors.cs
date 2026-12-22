using System.Numerics;
using Sapien.City;
using Sapien.Engine;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// The doors the city's people live and work behind, in plain shapes until the finished buildings bring their own. They swing open for whoever
/// goes in or out. Only a picture: what is behind them is not built, so they stay shut to players.
/// </summary>
sealed class TownDoors
{
    public struct Door
    {
        /// <summary>Where people stand before it, the foot of its middle on the wall, and the way in.</summary>
        public Vector3 Step, Foot, In;
        public float Open, Until;
        public bool Looked, There;
        /// <summary>Metres from the step to where nobody sees them any more.</summary>
        public readonly float Deep => Vector3.Dot(Foot - Step, In) + 0.7f;
    }

    public const int None = -1;
    public const float Wide = 1.3f, High = 2.6f, Reach = 90f;
    const float Cell = 2f;
    const int Slices = 30;

    public readonly Door[] All;
    /// <summary>Those near enough to draw.</summary>
    public readonly List<int> Near = [];
    readonly bool[] _near;
    readonly Dictionary<(int, int), List<int>> _cells = [];
    readonly ISolids _solids;
    readonly uint _frame, _leaf, _dark;
    int _slice;
    float _now;

    public TownDoors(CityData city, ISolids solids, uint frame, uint leaf, uint dark)
    {
        (_solids, _frame, _leaf, _dark) = (solids, frame, leaf, dark);
        var doors = new List<Door>();
        var seen = new HashSet<int>();
        foreach (var s in city.Spots)
        {
            if (!s.Hidden || !seen.Add(s.Point)) continue;
            var key = At(s.At);
            if (!_cells.TryGetValue(key, out var here)) _cells[key] = here = [];
            here.Add(doors.Count);
            doors.Add(new() { Step = s.At, In = -Maths.Look(s.Yaw, 0f) });
        }
        All = [.. doors];
        _near = new bool[All.Length];
    }

    static (int, int) At(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell));

    /// <summary>The door whose step is nearest to a spot, at most <paramref name="within"/> metres off, or <see cref="None"/>.</summary>
    public int Find(Vector3 at, float within)
    {
        int best = None;
        float far = within * within;
        var (x, z) = At(at);
        for (int i = -1; i <= 1; i++)
            for (int k = -1; k <= 1; k++)
            {
                if (!_cells.TryGetValue((x + i, z + k), out var here)) continue;
                foreach (int d in here)
                {
                    float f = Vector3.DistanceSquared(All[d].Step, at);
                    if (f < far && Stands(d)) (best, far) = (d, f);
                }
            }
        return best;
    }

    /// <summary>Looks once for the wall behind the step: flat, upright and wide enough for a door.</summary>
    bool Stands(int i)
    {
        ref var d = ref All[i];
        if (d.Looked || !_solids.Ready(d.Step, 10f)) return d.There;
        d.Looked = true;
        var from = d.Step + Vector3.UnitY * 1.3f;
        if (!_solids.Ray(from, d.In, 8f, out var wall) || MathF.Abs(wall.Normal.Y) > 0.1f || Vector3.Dot(wall.Normal, d.In) > -0.5f) return false;
        var way = Vector3.Normalize(new(-wall.Normal.X, 0f, -wall.Normal.Z));
        var side = Vector3.Cross(Vector3.UnitY, way);
        for (int s = -1; s <= 1; s += 2)
            for (int up = 0; up < 2; up++)
            {
                var corner = wall.Point - way * 0.5f + side * (s * (Wide / 2 + 0.15f)) + Vector3.UnitY * (up * (High - 1.4f));
                if (!_solids.Ray(corner, way, 1f, out var also) || MathF.Abs(also.Far - 0.5f) > 0.06f) return false;
            }
        if (!_solids.Ray(wall.Point - way * 0.2f, -Vector3.UnitY, 3f, out var floor)) return false;
        d.In = way;
        d.Foot = new(wall.Point.X, floor.Point.Y, wall.Point.Z);
        // straight before the door, or going in would lead through the wall beside it
        d.There = MathF.Abs(Vector3.Dot(d.Foot - d.Step, side)) < 0.5f && MathF.Abs(d.Foot.Y - d.Step.Y) < 1f;
        return d.There;
    }

    /// <summary>Somebody is in it at this moment.</summary>
    public void Use(int door) => All[door].Until = _now + 0.5f;

    public void Frame(Boxes boxes, Vector3 eye, float dt)
    {
        _now += dt;
        _slice = (_slice + 1) % Slices;
        for (int i = _slice; i < All.Length; i += Slices)
            if (!_near[i] && Vector3.DistanceSquared(All[i].Step, eye) < Reach * Reach && Stands(i)) { _near[i] = true; Near.Add(i); }
        for (int n = Near.Count - 1; n >= 0; n--)
        {
            int i = Near[n];
            ref var d = ref All[i];
            if (Vector3.DistanceSquared(d.Step, eye) > (Reach + 8f) * (Reach + 8f)) { _near[i] = false; Near[n] = Near[^1]; Near.RemoveAt(Near.Count - 1); continue; }
            d.Open = Math.Clamp(d.Open + (_now < d.Until ? 3f : -1.6f) * dt, 0f, 1f);
            var hole = new Pose(Vector3.Cross(Vector3.UnitY, d.In), Vector3.UnitY, d.In, d.Foot);
            boxes.Put(Movable.DoorFrame, in hole, new(0, High / 2 + 0.07f, 0), new(Wide + 0.3f, High + 0.15f, 0.08f), _frame);
            if (d.Open > 0f) boxes.Put(hole with { At = hole.Move(new(0, High / 2, 0)) }, new(Wide, High, 0.1f), _dark);
            float ease = d.Open * d.Open * (3f - 2f * d.Open);
            var (sin, cos) = MathF.SinCos(ease * 1.75f);
            var hinge = hole.Move(new(-Wide / 2, 0f, -0.05f));
            Vector3 along = hole.Right * cos - hole.Ahead * sin, through = hole.Ahead * cos + hole.Right * sin;
            boxes.Put(Movable.DoorLeaf, new(along, Vector3.UnitY, through, hinge), new(Wide / 2, High / 2, 0), new(Wide, High, 0.07f), _leaf);
        }
    }
}
