using System.Numerics;
using Sapien.Engine;
using Sapien.Loot;
using Sapien.Motion;
using Stream = Sapien.Engine.Stream;

namespace Sapien.Game;

/// <summary>
/// Before the undercroft's gate: the four who give work there, and the player's own Locker. Each of the four is a player's race, some in pieces of
/// players' armour, in clothes of their own (Blender/foes/givers.py makes those and has to be told when a race or a piece here changes). What stands
/// round them is the level undercroft_quay (Blender/envpipe/raid/kit/quay.py).
/// </summary>
sealed class Givers
{
    /// <summary>Their places among the drawn characters.</summary>
    public const int Most = (int)Giver.Count;
    public const string Quay = "levels/undercroft_quay";
    const string Own = "creatures/givers/", Cut = "gear/alchemist/", Locker = "dungeon/quay/locker_";
    const float Reach = 120f, Greets = 5f;

    static readonly (string Race, string[] Gear)[] s_four =
    [
        ("graveling_f", [Own + "sexton"]),
        ("ravenfolk_m", [Cut + "torso", Cut + "arms", Cut + "legs", Own + "boatman"]),
        ("emberdwarf_m", [Cut + "legs", Cut + "boots", "gear/dragonscale/arms", Own + "founder"]),
        ("boneborn_f", [Own + "canon"]),
    ];

    readonly People _people;
    readonly RaidLayout _layout;
    readonly int _first;
    readonly PersonModel[] _models;
    readonly float[] _yaw = new float[Most];
    Stream? _stream;
    int _locker;

    Givers(People people, RaidLayout layout, int first, PersonModel[] models)
    {
        (_people, _layout, _first, _models) = (people, layout, first, models);
        for (int i = 0; i < Most; i++) _yaw[i] = DungeonPlace.GiverYaw(layout, i);
    }

    public static bool Packed(string packs) => s_four.All(g => File.Exists(Path.Combine(packs, g.Gear[^1] + ".pack")) && File.Exists(Path.Combine(packs, "people", g.Race + ".pack")));

    /// <summary>Before <see cref="People.Ready"/>.</summary>
    public static Givers Load(People people, RaidLayout layout, string packs, int first) => new(people, layout, first, [.. s_four.Select(g => people.Race(packs, g.Race, g.Gear))]);

    /// <summary>After it.</summary>
    public void Dress() { for (int i = 0; i < Most; i++) _people.Dress(_first + i, _models[i]); }

    /// <summary>What the stream has to know beforehand: the Locker, shut and open. The kit's things face away from where the engine looks.</summary>
    public static (string Model, Pose At)[] Wanted(RaidLayout layout)
    {
        var at = Pose.Yaw(layout.OutsideYaw + 180f, layout.Locker);
        return [(Locker + "shut", at), (Locker + "open", at)];
    }

    /// <summary>The quay is part <paramref name="level"/> of what is loaded round the camera.</summary>
    public void Stand(Stream stream, int level) => (_stream, _locker) = (stream, stream.FirstMore(level));

    /// <summary>Whether the Locker has a model here.</summary>
    public bool HasLocker => _stream != null;

    /// <param name="feet">This player's.</param>
    /// <param name="open">This player looks into the Locker.</param>
    public void Frame(Vector3 feet, bool open, float dt)
    {
        _stream?.Show(_locker, !open);
        _stream?.Show(_locker + 1, open);
        for (int i = 0; i < Most; i++)
        {
            var at = _layout.Givers[i];
            float far = Vector3.Distance(at, feet);
            if (far > Reach) { _people.Hide(_first + i); continue; }
            // whoever comes close is looked at, as far as one turns without leaving one's work
            float own = DungeonPlace.GiverYaw(_layout, i), to = own;
            if (far < Greets) to += Math.Clamp(Sapien.Maths.AngleBetween(own, MathF.Atan2(feet.X - at.X, feet.Z - at.Z) * 180f / MathF.PI), -70f, 70f);
            _yaw[i] += Math.Clamp(Sapien.Maths.AngleBetween(_yaw[i], to), -140f * dt, 140f * dt);
            _people.Show(_first + i, new State { At = at, Yaw = _yaw[i], Is = Is.Grounded, Health = 1f });
        }
    }

    public void Hide() { for (int i = 0; i < Most; i++) _people.Hide(_first + i); }
}
