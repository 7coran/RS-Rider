using System.Numerics;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Motion;

namespace Sapien.Game;

/// <summary>
/// The raiders of open events: players' races in pieces of players' armour, so they move, wear and tear like everybody. Only their weapons and
/// what they carry are their own (Blender/foes/raiders.py makes them, and has to be told when a race or a piece here changes).
/// </summary>
sealed class Raiders
{
    public readonly record struct Kind(string Name, string Race, string[] Gear, Held Main, string Weapon, Held Off, string? OffHand, Sliders Shape);

    const string Own = "creatures/raiders/", Scale = "gear/dragonscale/", Plate = "gear/paladin/";
    static readonly Kind[] s_kinds =
    [
        default,
        new("Door Breaker", "redorc_m", [Scale + "legs", Scale + "boots", Scale + "arms", Own + "breaker"], Held.GreatBlade, Own + "cleaver", Held.Nothing, null, default),
        new("Wall Climber", "bloodmarked_f", [Scale + "torso", Scale + "legs", Scale + "boots", Scale + "arms", Own + "climber"], Held.Dagger, Own + "hook", Held.Dagger, Own + "hook", default),
        new("Shutter Bearer", "bloodmarked_m", [Plate + "torso", Plate + "arms", Plate + "legs", Scale + "boots", Scale + "helm", Own + "boarder"], Held.Blade, Own + "axe", Held.Nothing, null, default),
        // 2.44 m: as tall as the sliders make the tallest race
        new("Raider Captain", "crocguard_m", [Scale + "torso", Scale + "arms", Scale + "legs", Plate + "shoulders", Own + "captain"], Held.GreatBlade, Own + "greataxe", Held.Nothing, null, new(127, 127, 0, 0, 0, 0, 0)),
    ];
    public static ref readonly Kind Of(RaiderLook look) => ref s_kinds[(int)look < s_kinds.Length ? (int)look : 0];

    readonly PersonModel?[] _models = new PersonModel?[s_kinds.Length];

    /// <summary>Before <see cref="People.Ready"/>. Looks whose files are not packed stay empty: such a raider is drawn as anybody.</summary>
    public Raiders(People people, string packs)
    {
        for (int i = 1; i < s_kinds.Length; i++)
        {
            ref readonly var k = ref s_kinds[i];
            if (!File.Exists(Path.Combine(packs, k.Weapon + ".pack")) || !File.Exists(Path.Combine(packs, "people", k.Race + ".pack")) && !File.Exists(Path.Combine(packs, "people", k.Race, k.Race + ".pack"))) continue;
            _models[i] = people.Armed(packs, k.Race, k.Gear, k.Weapon, k.OffHand);
        }
    }

    /// <summary>Dresses and shows one; false when there is no such model.</summary>
    public bool Show(People people, int place, RaiderLook look, State s)
    {
        if ((int)look >= _models.Length || _models[(int)look] is not { } model) return false;
        ref readonly var k = ref Of(look);
        people.Dress(place, model, k.Shape);
        (s.Main, s.Off) = (k.Main, k.Off);
        people.Show(place, s);
        return true;
    }
}
