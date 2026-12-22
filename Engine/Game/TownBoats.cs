using System.Numerics;
using Sapien.City;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>The boats on the city's water, the carts and coaches in its streets, and whoever drives, rows or steers them. Where they are and what of them is solid: <see cref="Vehicles"/>.</summary>
sealed class TownBoats
{
    /// <summary>Bodies set aside for drivers and rowers, before those of the animals.</summary>
    public const int Crew = 32;
    const float Reach = 500f, CartReach = 150f, CrewReach = 110f;
    const int HorsesFrom = 3_000_000, CrewFrom = 5_000_000;
    static readonly int s_horse = TownBeasts.KindOf("horse");
    static readonly Movable[] s_loads = [Movable.CartSacks, Movable.CartBarrels, Movable.CartCrates], s_barges = [Movable.BargeCrates, Movable.BargeCloth, Movable.BargeSacks];

    readonly Vehicles _vehicles;
    readonly Traffic _traffic;
    readonly Boxes _boxes;
    readonly People _people;
    readonly Looks _looks;
    readonly uint _wood;
    readonly int _first;
    /// <summary>How far the wheels of each have rolled, metres.</summary>
    readonly float[] _rolled;
    /// <summary>Who sits in each of the crew's bodies: the boat's or cart's number, or -1; and whether they were seen this frame.</summary>
    readonly (int of, bool seen)[] _crew = new (int, bool)[Crew];
    public required TownBeasts Beasts;

    public TownBoats(Vehicles vehicles, Boxes boxes, People people, Looks looks, uint wood)
    {
        (_vehicles, _traffic, _boxes, _people, _looks, _wood) = (vehicles, vehicles.Traffic, boxes, people, looks, wood);
        _first = people.Count - TownBeasts.Most - Crew;
        _rolled = new float[_traffic.Count];
        Array.Fill(_crew, (-1, false));
    }

    /// <param name="shown">The moment of this player's own body, so that whoever rides stands still on the deck.</param>
    public void Frame(double shown, Vector3 eye, float dt)
    {
        int tick = (int)Math.Floor(shown);
        float part = (float)(shown - tick);
        for (int i = 0; i < _traffic.Count; i++)
        {
            var a = _traffic.Where(i, tick);
            if (a.Away || Vector3.DistanceSquared(a.At, eye) > Reach * Reach) continue;
            var of = _traffic.Of(i);
            if (!_vehicles.Where(i, tick, out var f) || !_vehicles.Where(i, tick + 1, out var g)) continue;
            float yaw = Maths.LerpAngle(a.Yaw, _traffic.Where(i, tick + 1).Yaw, part), swell = (float)(shown / 60.0) + i * 1.7f;
            var ahead = Vector3.Normalize(Vector3.Lerp(f.Ahead, g.Ahead, part));
            var right = Vector3.Normalize(Vector3.Cross(Vector3.Lerp(f.Up, g.Up, part), ahead));
            var hull = new Pose(right, Vector3.Cross(ahead, right), ahead, Vector3.Lerp(f.At, g.At, part));
            float far = Vector3.Distance(hull.At, eye);
            if (of.Kind == "cart")
            {
                if (far > CartReach) continue;
                _rolled[i] += a.Speed * dt;
                if (Vehicles.IsCoach(of)) Coach(i, in hull, yaw, a.Speed, far); else Cart(i, of.Name.StartsWith("Wool") ? Movable.CartWool : s_loads[i % s_loads.Length], in hull, yaw, a.Speed, far);
                continue;
            }
            if (of.Kind == "barge")
            {
                _boxes.Put(s_barges[i % s_barges.Length], in hull, default, new(4.6f, 1.6f, 16f), _wood);
                Aboard(i, hull.Move(new(0.9f, 0.66f, -4.3f)), yaw, Motion.Work.Crank, far);
            }
            else if (of.Kind != "boat")
            {
                _boxes.Put(Movable.FishingBoat, in hull, default, new(2.6f, 1.2f, 8f), _wood);
                // the sail is furled when it lies still
                _boxes.Put(a.Speed > 0.3f ? Movable.Sail : Movable.SailFurled, hull with { At = hull.Move(new(0, 0, 0.6f)) }, new(0, 4f, 0), new(3.8f, 4f, 0.08f), _wood);
                Aboard(i, hull.Move(new(0, 0.02f, -1.64f)), yaw, Motion.Work.Sit, far);
            }
            else Rowing(i, in hull, yaw, a.Speed, swell, far);
        }
        for (int c = 0; c < Crew; c++)
        {
            if (_crew[c].of >= 0 && !_crew[c].seen) { _people.Hide(_first + c); _crew[c].of = -1; }
            _crew[c].seen = false;
        }
    }

    /// <summary>One of the city's people at work on board; their feet, or for one who sits the ground under the bench, at a point.</summary>
    void Aboard(int of, Vector3 at, float yaw, Motion.Work does, float far)
    {
        if (far > CrewReach) return;
        int c = Array.FindIndex(_crew, k => k.of == of);
        if (c < 0)
        {
            c = Array.FindIndex(_crew, k => k.of < 0);
            if (c < 0) return;
            _people.Dress(_first + c, _looks.Of(CrewFrom + of));
            _people.Wear(_first + c, _looks.Townsfolk(CrewFrom + of));
        }
        _crew[c] = (of, true);
        _people.Show(_first + c, new() { At = at, Yaw = yaw, Is = Motion.Is.Grounded, Health = 1f, Work = does });
    }

    void Wheels(Movable wheel, in Pose on, float z, float aside, float r, float rolled)
    {
        var (sin, cos) = MathF.SinCos(rolled / r);
        for (int s = -1; s <= 1; s += 2) _boxes.Put(wheel, on.Then(new(Vector3.UnitX, new(0, cos, sin), new(0, -sin, cos), new(s * aside, r, z))), default, new(0.08f, 2f * r, 2f * r), _wood);
    }

    /// <summary>Two wheels, a load and a horse before it; the bed leans with the street.</summary>
    void Cart(int i, Movable load, in Pose bed, float yaw, float speed, float far)
    {
        Beasts.Show(HorsesFrom + 2 * i, s_horse, bed.Move(new(0, 0, Vehicles.CartHorse - Vehicles.CartAxle)), yaw, speed);
        _boxes.Put(load, in bed, new(0, 1.2f, 0), new(1.3f, 0.8f, 2.3f), _wood);
        Wheels(Movable.CartWheel, in bed, 0f, 0.82f, 0.7f, _rolled[i]);
        Aboard(i, bed.Move(new(0, 1f, 0.95f)), yaw, Motion.Work.Sit, far);
    }

    /// <summary>Four wheels and a pair of horses.</summary>
    void Coach(int i, in Pose on, float yaw, float speed, float far)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            var horse = on.Move(new(0.5f * s, 0, Vehicles.CoachHorses));
            horse.Y = _vehicles.Street(horse);
            Beasts.Show(HorsesFrom + 2 * i + (s + 1) / 2, s_horse, horse, yaw, speed);
        }
        _boxes.Put(Movable.Coach, in on, new(0, 1.5f, 0), new(1.3f, 1.4f, 3f), _wood);
        Wheels(Movable.CoachWheelBack, in on, Vehicles.CoachBack, 0.8f, 0.62f, _rolled[i]);
        Wheels(Movable.CoachWheelFront, in on, Vehicles.CoachFront, 0.8f, 0.45f, _rolled[i]);
        Aboard(i, on.Move(new(0, 0.98f, 1.5f)), yaw, Motion.Work.Sit, far);
    }

    void Rowing(int i, in Pose hull, float yaw, float speed, float swell, float far)
    {
        _boxes.Put(Movable.RowingBoat, in hull, new(0, 0.2f, 0), new(1.6f, 0.8f, 5f), _wood);
        // whoever rows sits with their back to the way, on the middle bench
        Aboard(i, hull.Move(new(0, -0.16f, 0)), yaw + 180f, Motion.Work.Sit, far);
        float stroke = speed > 0.1f ? swell * 2.6f : 0f, swing = 0.45f * MathF.Sin(stroke), lift = speed > 0.1f ? 0.13f * MathF.Cos(stroke) : 0.1f;
        for (int s = -1; s <= 1; s += 2)
        {
            // through the rowlock, the blade out and down
            var lie = Vector3.Normalize(new Vector3(s, -0.2f + lift, swing));
            var along = hull.Turn(lie);
            _boxes.Put(Movable.Oar, Boxes.Along(along, hull.Move(new(s * 0.82f, 0.62f, -0.75f)) - along * 0.35f), new(0, 0, 1.2f), new(0.06f, 0.06f, 3.4f), _wood);
        }
    }
}
