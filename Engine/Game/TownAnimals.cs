using System.Numerics;
using Sapien.City;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>
/// The city's animals as one player sees them, what is not in a pen (<see cref="TownBeasts"/>): dogs beside their owners, cats by house doors that slip
/// inside when somebody comes too near, pigeons that fly up, swans on the river. Nobody else needs to know of them, so nothing is sent.
/// </summary>
sealed class TownAnimals
{
    struct Dog { public int Owner; public Vector3 At; public float Yaw, Speed; }
    struct Cat { public int Door; public float Gone, Wait; }
    /// <summary><see cref="Air"/>: seconds since they flew up, below 0 while they are on the ground.</summary>
    struct Flock { public Vector3 At; public float Air; public uint Seed; }
    struct Swan { public Vector3 Round; public float Turn; }

    const float Sees = 70f, Flight = 9f;
    const int Birds = 9;
    readonly TownCrowd _crowd;
    readonly TownDoors _doors;
    readonly TownBeasts _beasts;
    readonly Boxes _boxes;
    static readonly int s_dog = TownBeasts.KindOf("dog"), s_dove = TownBeasts.KindOf("dove"), s_goose = TownBeasts.KindOf("goose");
    /// <summary>Animals are known to <see cref="TownBeasts"/> by numbers from here on.</summary>
    const int DogsFrom = 1_000_000, DovesFrom = 2_000_000, SwansFrom = 4_000_000;
    readonly float _water;
    readonly uint _dark, _pale;
    readonly Dog[] _dogs;
    readonly List<Cat> _cats = [];
    readonly Flock[] _flocks;
    readonly Swan[] _swans;
    float _time;

    public TownAnimals(CityData city, TownCrowd crowd, TownDoors doors, TownBeasts beasts, Boxes boxes, float water, uint dark, uint pale)
    {
        (_crowd, _doors, _beasts, _boxes, _water, _dark, _pale) = (crowd, doors, beasts, boxes, water, dark, pale);
        _dogs = new Dog[crowd.All.Length];
        for (int i = 0; i < _dogs.Length; i++) _dogs[i].Owner = -1;
        for (int i = 0; i < doors.All.Length; i++) if (Dice(i, 1) < 0.14f) _cats.Add(new() { Door = i });
        var flocks = new List<Flock>();
        for (int i = 0; i < city.Spots.Length; i++)
        {
            ref var s = ref city.Spots[i];
            if (s.Kind == SpotKind.Stroll && s.Room > 2.5f && Dice(i, 2) < 0.12f) flocks.Add(new() { At = s.At, Air = -1f, Seed = (uint)i });
        }
        _flocks = [.. flocks];
        // beside the ways of the rowing boats, two by two
        var swans = new List<Swan>();
        for (int i = 0; i < city.Movers.Length; i++)
        {
            var m = city.Movers[i];
            if (m.Kind != "boat" || Dice(i, 3) > 0.4f) continue;
            var middle = m.Points[m.Points.Length / (m.Loop ? 4 : 2)];
            for (int k = 0; k < 2; k++) swans.Add(new() { Round = middle, Turn = k * 0.5f + i });
        }
        _swans = [.. swans];
    }

    static float Dice(int who, int what) => DayPlan.Dice((uint)who * 2654435761u + 977u, 0, 900 + what);

    void Part(in Pose at, float x, float y, float z, float w, float h, float l, uint tone) => _boxes.Put(at with { At = at.Move(new(x, y, z)) }, new(w, h, l), tone);

    /// <param name="hour">The hour of the city's day.</param>
    public void Frame(float hour, Vector3 feet, float dt)
    {
        _time += dt;
        Dogs(feet, dt);
        Cats(feet, dt);
        if (hour is > 5.5f and < 21f) Pigeons(feet, dt);
        for (int i = 0; i < _swans.Length; i++)
        {
            var s = _swans[i];
            if (Vector3.DistanceSquared(s.Round, feet) > 200f * 200f) continue;
            float a = _time * 0.09f + s.Turn;
            var at = new Vector3(s.Round.X + 5f * MathF.Sin(a), _water, s.Round.Z + 5f * MathF.Cos(a));
            // a big goose with its legs under water
            _beasts.Show(SwansFrom + i, s_goose, at - Vector3.UnitY * 0.36f, a * Maths.ToDegrees + 90f, 0f, size: 1.5f);
        }
    }

    void Dogs(Vector3 feet, float dt)
    {
        var people = _crowd.All;
        for (int i = 0; i < _dogs.Length; i++)
        {
            ref var o = ref people[i];
            ref var d = ref _dogs[i];
            if (o.Person < 0 || o.Far > Sees || Dice(o.Person, 4) > 0.04f) { d.Owner = -1; continue; }
            var pose = Pose.Yaw(o.Yaw, o.At);
            var to = pose.Move(new(0.75f, 0f, -0.35f));
            if (d.Owner != o.Person) d = new() { Owner = o.Person, At = to, Yaw = o.Yaw };
            var way = to - d.At;
            float far = new Vector2(way.X, way.Z).Length();
            // it sits still until its owner is a few steps off, then catches up
            float want = far > (d.Speed > 0.1f ? 0.15f : 0.7f) ? MathF.Min(far * 2.5f, 7f) : 0f;
            d.Speed += (want - d.Speed) * MathF.Min(1f, dt * 8f);
            if (far > 0.01f)
            {
                d.At += way * MathF.Min(1f, d.Speed * dt / far);
                if (d.Speed > 0.1f) d.Yaw = Maths.LerpAngle(d.Yaw, MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, MathF.Min(1f, dt * 8f));
            }
            d.At.Y += (o.At.Y - d.At.Y) * MathF.Min(1f, dt * 10f);
            _beasts.Show(DogsFrom + o.Person, s_dog, d.At, d.Yaw, d.Speed);
        }
    }

    void Cats(Vector3 feet, float dt)
    {
        for (int i = 0; i < _cats.Count; i++)
        {
            var c = _cats[i];
            ref var door = ref _doors.All[c.Door];
            if (!door.There || Vector3.DistanceSquared(door.Step, feet) > Sees * Sees) continue;
            var hole = new Pose(Vector3.Cross(Vector3.UnitY, door.In), Vector3.UnitY, door.In, door.Foot);
            float side = Dice(c.Door, 6) < 0.5f ? -1f : 1f;
            Vector3 sits = new(side * 1.25f, 0f, -0.4f), before = new(0f, 0f, -0.4f), gone = new(0f, 0f, 0.6f);
            float near = Vector3.Distance(hole.Move(sits), feet);
            // Gone: 0 sits by the wall, 1 before the door, 2 inside
            bool leaves = near < 3f || c.Wait > 0f;
            if (near < 3f) c.Wait = 15f; else c.Wait -= dt;
            float was = c.Gone;
            c.Gone = Math.Clamp(c.Gone + (leaves ? 4f : -0.7f) * dt, 0f, 2f);
            _cats[i] = c;
            if (was != c.Gone && c.Gone > 0.3f) _doors.Use(c.Door);
            if (c.Gone >= 2f) continue;
            var at = hole.Move(c.Gone < 1f ? Vector3.Lerp(sits, before, c.Gone) : Vector3.Lerp(before, gone, c.Gone - 1f));
            bool moves = was != c.Gone;
            var way = !moves ? feet - at : (c.Gone < 1f ? hole.Turn(before - sits) : hole.Turn(gone - before)) * (leaves ? 1f : -1f);
            // sitting it looks out, and at whoever is near
            if (!moves && near > 9f) way = -door.In;
            var p = Pose.Yaw(MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, at);
            uint coat = Dice(c.Door, 7) < 0.5f ? _dark : _pale;
            if (moves)
            {
                float s = 0.09f * MathF.Sin(_time * 24f);
                Part(p, 0, 0.23f, 0, 0.13f, 0.14f, 0.36f, coat);
                Part(p, 0, 0.32f, 0.22f, 0.12f, 0.11f, 0.12f, coat);
                _boxes.Stick(p.Move(new(0, 0.18f, 0.13f)), p.Move(new(0, 0f, 0.13f + s)), 0.09f, coat);
                _boxes.Stick(p.Move(new(0, 0.18f, -0.13f)), p.Move(new(0, 0f, -0.13f - s)), 0.09f, coat);
                _boxes.Stick(p.Move(new(0, 0.27f, -0.17f)), p.Move(new(0, 0.4f, -0.4f)), 0.04f, coat);
                continue;
            }
            _boxes.Stick(p.Move(new(0, 0.02f, -0.1f)), p.Move(new(0, 0.32f, 0.03f)), 0.16f, coat);
            Part(p, 0, 0.4f, 0.07f, 0.13f, 0.12f, 0.13f, coat);
            for (int k = -1; k <= 1; k += 2) Part(p, k * 0.045f, 0.48f, 0.06f, 0.035f, 0.06f, 0.03f, coat);
            _boxes.Stick(p.Move(new(0.08f, 0.03f, -0.14f)), p.Move(new(0.14f, 0.03f, 0.14f)), 0.04f, coat);
        }
    }

    void Pigeons(Vector3 feet, float dt)
    {
        for (int f = 0; f < _flocks.Length; f++)
        {
            ref var flock = ref _flocks[f];
            if (Vector3.DistanceSquared(flock.At, feet) > Sees * Sees) { flock.Air = -1f; continue; }
            if (flock.Air < 0f ? Startled(flock.At, feet) : flock.Air < Flight) flock.Air = MathF.Max(flock.Air, 0f) + dt;
            else if (flock.Air >= Flight) flock.Air = Startled(flock.At, feet) ? 2f : -1f;
            for (int b = 0; b < Birds; b++)
            {
                int id = (int)flock.Seed * 16 + b;
                float own = Dice(id, 8), other = Dice(id, 9);
                // on the ground they walk a little to a new spot every few seconds
                float beat = _time / (2.5f + own * 2f) + other * 7f;
                int turn = (int)beat;
                float part = Math.Clamp((beat - turn) * 4f, 0f, 1f);
                Vector3 a = Ground(id, turn), to = Ground(id, turn + 1);
                var at = flock.At + Vector3.Lerp(a, to, part);
                float yaw = MathF.Atan2(to.X - a.X, to.Z - a.Z) * Maths.ToDegrees;
                float air = flock.Air < 0f ? 0f : Math.Clamp((flock.Air - own * 0.4f) / (Flight - 0.4f), 0f, 1f);
                if (air is > 0f and < 1f)
                {
                    float up = MathF.Min(1f, MathF.Min(air * 5f, (1f - air) * 3.5f));
                    up = up * up * (3f - 2f * up);
                    float round = air * (9f + own * 2f) + f + own, wide = 7f + other * 4f;
                    var high = flock.At + new Vector3(wide * MathF.Sin(round), 7f + own * 4f, wide * MathF.Cos(round));
                    at = Vector3.Lerp(at, high, up);
                    yaw = Maths.LerpAngle(yaw, round * Maths.ToDegrees + 90f, up);
                    var fly = Pose.Yaw(yaw, at);
                    float flap = 0.16f * MathF.Sin(_time * 38f + own * 9f);
                    Part(fly, 0, 0.1f, 0, 0.1f, 0.1f, 0.26f, _dark);
                    for (int s = -1; s <= 1; s += 2) _boxes.Stick(fly.Move(new(0, 0.12f, 0)), fly.Move(new(s * 0.3f, 0.12f + flap, -0.04f)), 0.07f, _pale);
                    continue;
                }
                _beasts.Show(DovesFrom + id, s_dove, at, yaw, part is > 0f and < 1f ? Vector3.Distance(a, to) * 4f / (2.5f + own * 2f) : 0f, eats: part >= 1f);
            }
        }
    }

    static Vector3 Ground(int bird, int turn)
    {
        float a = Dice(bird + turn * 7919, 10) * MathF.Tau, r = 0.4f + 1.9f * Dice(bird + turn * 7919, 11);
        return new(r * MathF.Sin(a), 0f, r * MathF.Cos(a));
    }

    /// <summary>The player, or anybody who runs, comes near.</summary>
    bool Startled(Vector3 at, Vector3 feet)
    {
        if (Vector3.DistanceSquared(at, feet) < 25f) return true;
        foreach (ref var p in _crowd.All.AsSpan()) if (p.Person >= 0 && p.Runs && Vector3.DistanceSquared(at, p.At) < 25f) return true;
        return false;
    }
}
