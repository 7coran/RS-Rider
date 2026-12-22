using System.Numerics;
using Sapien.City;
using Sapien.Engine;
using Sapien.Motion;

namespace Sapien.Game;

/// <summary>
/// Animals to look at. Whoever knows where one is calls <see cref="Show"/> every frame: it gets a modelled body where the content has one
/// (creatures/NAME) and one is free, else plain shapes. The animals in the city's pens, at its troughs and on its perches are moved here, too.
/// </summary>
sealed class TownBeasts
{
    /// <summary>Bodies set aside for them behind the crowd's.</summary>
    public const int Most = 96;
    const float Reach = 90f;
    const int None = -1;

    /// <summary>How it is built, in metres: height of the back, length, width, height of the head; and how it lives in a pen: how far it goes, how fast, how often it lies.</summary>
    readonly record struct Kind(string Name, float Back, float Long, float Wide, float Head, float Roams, float Pace, float Lies, int Tone)
    {
        public bool Bird => Name is "hen" or "goose" or "dove";
    }
    static readonly Kind[] s_kinds =
    [
        new("hen", 0.34f, 0.32f, 0.18f, 0.42f, 1.1f, 0.5f, 0f, 2), new("goose", 0.5f, 0.55f, 0.28f, 0.85f, 1.3f, 0.45f, 0f, 1), new("dove", 0.17f, 0.24f, 0.11f, 0.21f, 0f, 0.3f, 0f, 1),
        new("horse", 1.5f, 1.7f, 0.5f, 1.95f, 0f, 0f, 0f, 2), new("ox", 1.4f, 1.8f, 0.65f, 1.45f, 0f, 0f, 0.2f, 0), new("sheep", 0.75f, 0.95f, 0.42f, 0.9f, 1f, 0.5f, 0.3f, 1),
        new("pig", 0.7f, 1.05f, 0.42f, 0.65f, 0.8f, 0.4f, 0.5f, 1), new("dog", 0.55f, 0.65f, 0.24f, 0.72f, 0f, 0f, 0.4f, 0),
    ];

    struct Taken { public int Key, Kind, Seen; }

    readonly People _people;
    readonly Boxes _boxes;
    readonly uint[] _tones;
    readonly int _first;
    readonly PersonModel?[] _models = new PersonModel?[s_kinds.Length];
    readonly int[] _eats = new int[s_kinds.Length], _lies = new int[s_kinds.Length];
    readonly Taken[] _bodies = new Taken[Most];
    readonly Dictionary<int, int> _place = [];
    /// <summary>Those of the city's list, by kind.</summary>
    readonly (int kind, Vector3 at, float yaw)[] _penned;
    readonly ISolids _solids;
    readonly float[] _floor;
    int _frame, _next;
    float _time;

    /// <summary>Reads the models there are. Before <see cref="People.Ready"/>.</summary>
    public static void Load(People people, string packs)
    {
        foreach (var k in s_kinds) if (Has(packs, k.Name)) people.Animal(packs, "creatures/" + k.Name);
    }
    static bool Has(string packs, string name) => File.Exists(Path.Combine(packs, "creatures", name + ".pack")) || File.Exists(Path.Combine(packs, "creatures", name, name + ".pack"));

    public TownBeasts(CityData city, People people, ISolids solids, string packs, Boxes boxes, uint dark, uint pale, uint brown)
    {
        (_people, _boxes, _solids, _tones, _first) = (people, boxes, solids, [dark, pale, brown], people.Count - Most);
        for (int i = 0; i < s_kinds.Length; i++)
        {
            if (!Has(packs, s_kinds[i].Name)) continue;
            var model = _models[i] = people.Animal(packs, "creatures/" + s_kinds[i].Name);
            (_eats[i], _lies[i]) = (model.Beast!.Find("eat"), model.Beast.Find("lie"));
        }
        for (int i = 0; i < Most; i++) _bodies[i].Key = None;
        _penned = [.. city.Spots.Where(s => s.Kind == SpotKind.Pen && KindOf(s.Name) != None).Select(s => (KindOf(s.Name), s.At, s.Yaw))];
        _floor = new float[_penned.Length];
        Array.Fill(_floor, float.NaN);
    }

    public static int KindOf(string name) => Array.FindIndex(s_kinds, k => k.Name == name);
    static float Dice(int who, int what) => DayPlan.Dice((uint)who * 2654435761u + 331u, 0, 700 + what);

    /// <summary>Everything in the pens near the player.</summary>
    public void Frame(float hour, Vector3 feet, float dt)
    {
        _time += dt;
        _frame++;
        bool night = hour is < 5.5f or > 21f;
        for (int i = 0; i < _penned.Length; i++)
        {
            var (kind, home, stands) = _penned[i];
            float far = Vector3.DistanceSquared(home, feet);
            if (far > Reach * Reach) continue;
            ref readonly var k = ref s_kinds[kind];
            // from place to place about its own; everything follows from the time, so nothing has to be remembered
            float turn = 7f + 8f * Dice(i, 1), beat = _time / turn + 9f * Dice(i, 2);
            int now = (int)beat;
            float into = (beat - now) * turn;
            Vector3 from = Place(i, now, k.Roams), to = Place(i, now + 1, k.Roams), way = to - from;
            float length = way.Length(), walks = k.Pace > 0f ? length / k.Pace : 0f, speed = 0f, yaw = stands;
            bool lies = night ? !k.Bird : Dice(i + now / 6 * 7919, 3) < k.Lies;
            var at = home + from;
            if (lies && k.Roams > 0f) { at = home + Place(i, now / 6 * 6, k.Roams); yaw = stands + 360f * Dice(i, 4); }
            else if (length > 0.05f && !night)
            {
                yaw = MathF.Atan2(way.X, way.Z) * Maths.ToDegrees;
                float start = turn - walks;
                if (into > start) { at = home + from + way * ((into - start) / walks); speed = k.Pace; }
                else
                {
                    var came = from - Place(i, now - 1, k.Roams);
                    // it turns before it goes
                    yaw = Maths.LerpAngle(MathF.Atan2(came.X, came.Z) * Maths.ToDegrees, yaw, Math.Clamp((into - start) * 2f + 1f, 0f, 1f));
                }
            }
            if (float.IsNaN(_floor[i])) _floor[i] = _solids.Ray(home + Vector3.UnitY * 0.6f, -Vector3.UnitY, 1.5f, out var floor) ? floor.Point.Y : home.Y;
            at.Y = _floor[i];
            Show(i, kind, at, yaw, speed, lies, !lies && Dice(i + now * 31, 5) < 0.6f, 0.92f + 0.16f * Dice(i, 6));
        }
        // whoever was not shown this frame or the last gives their body back
        for (int b = 0; b < Most; b++)
        {
            ref var body = ref _bodies[b];
            if (body.Key == None || body.Seen >= _frame - 1) continue;
            _people.Hide(_first + b);
            _place.Remove(body.Key);
            body.Key = None;
        }
    }

    static Vector3 Place(int who, int turn, float roams)
    {
        if (roams <= 0f) return default;
        float a = Dice(who + turn * 7919, 7) * MathF.Tau, r = roams * MathF.Sqrt(Dice(who + turn * 7919, 8));
        return new(r * MathF.Sin(a), 0f, r * MathF.Cos(a));
    }

    /// <param name="key">Its number, its own among all animals: the penned count from 0, others start at a million.</param>
    /// <returns>Whether it has a modelled body.</returns>
    public void Show(int key, int kind, Vector3 at, float yaw, float speed, bool lies = false, bool eats = false, float size = 1f)
    {
        if (_models[kind] is { } model && Body(key, kind) is var place and not None)
        {
            _bodies[place].Seen = _frame;
            _people.Dress(_first + place, model, size);
            _people.ShowAnimal(_first + place, new() { At = at, Yaw = yaw, Speed = speed, Doing = lies ? _lies[kind] : eats ? _eats[kind] : -1 });
            return;
        }
        Shapes(key, in s_kinds[kind], at, yaw, speed, lies, eats, size);
    }

    int Body(int key, int kind)
    {
        if (_place.TryGetValue(key, out int place)) return place;
        for (int i = 0; i < Most; i++)
        {
            int b = (_next + i) % Most;
            if (_bodies[b].Key != None) continue;
            _next = b + 1;
            _bodies[b] = new() { Key = key, Kind = kind };
            _place[key] = b;
            return b;
        }
        return None;
    }

    void Shapes(int key, in Kind k, Vector3 at, float yaw, float speed, bool lies, bool eats, float size)
    {
        var p = Pose.Yaw(yaw, at);
        uint coat = _tones[Dice(key, 9) < 0.7f ? k.Tone : (k.Tone + 1) % 3];
        float back = k.Back * size, length = k.Long * size, wide = k.Wide * size, head = k.Head * size, deep = back * (k.Bird ? 0.6f : 0.45f), drop = lies ? back - deep : 0f;
        void Part(float x, float y, float z, float w, float h, float l, uint tone) => _boxes.Put(p with { At = p.Move(new(x, y, z)) }, new(w, h, l), tone);
        float nod = eats ? MathF.Max(0f, 0.6f + 0.4f * MathF.Sin(_time * 3f + key)) : 0f, face = Maths.Lerp(head - drop, 0.12f * head + 0.05f, nod);
        Part(0, back - deep / 2 - drop, 0, wide, deep, length, coat);
        var neck = new Vector3(0, back - deep * 0.3f - drop, length * 0.42f);
        float fore = length * (k.Bird ? 0.62f : 0.72f);
        _boxes.Stick(p.Move(neck), p.Move(new(0, face, fore)), wide * 0.45f, coat);
        Part(0, face, fore + 0.08f * length, wide * 0.45f, wide * 0.5f, length * 0.28f, coat);
        if (lies) return;
        int legs = k.Bird ? 2 : 4;
        float swing = MathF.Min(0.22f * back, speed * 0.15f), step = _time * speed / back * 4f + key;
        for (int i = 0; i < legs; i++)
        {
            float x = (i % 2 == 0 ? -0.32f : 0.32f) * wide, z = legs == 2 ? 0f : (i < 2 ? 0.38f : -0.38f) * length, s = swing * MathF.Sin(step + (i is 0 or 3 ? 0f : MathF.PI));
            _boxes.Stick(p.Move(new(x, back - deep, z)), p.Move(new(x, 0f, z + s)), wide * (k.Bird ? 0.12f : 0.24f), k.Bird ? _tones[0] : coat);
        }
    }
}
