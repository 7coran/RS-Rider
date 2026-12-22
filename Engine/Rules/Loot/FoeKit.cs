using Sapien.Abilities;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>
    /// What one of the dungeon's enemies visibly carries and wears, so that it can be taken from the body: always as raid kit, never as main gear. Raid kit knows
    /// weapons, helms and chest pieces; gloves and boots are only to be looked at. The models are dressed in Blender/foes/outfits.py: change both together.
    /// </summary>
    public readonly struct FoeKit
    {
        public readonly WeaponKind Weapon;
        public readonly ArmourSet Set;
        public readonly bool Head, Chest;

        FoeKit(WeaponKind weapon, ArmourSet set = ArmourSet.Count, bool head = false, bool chest = false) { Weapon = weapon; Set = set; Head = head; Chest = chest; }

        public bool Armour => Head || Chest;

        public static FoeKit Of(MobKind kind) => kind switch
        {
            MobKind.SmugglerHand => new(WeaponKind.Pistol, ArmourSet.Dragonscale, chest: true),
            MobKind.SmugglerLookout => new(WeaponKind.Rifle, ArmourSet.Alchemist, head: true, chest: true),
            MobKind.SmugglerBruiser => new(WeaponKind.Hammer, ArmourSet.Paladin, chest: true),
            MobKind.Bonewalker => new(WeaponKind.Sword),
            MobKind.Drowned => new(WeaponKind.Unarmed, ArmourSet.Dragonscale, chest: true),
            MobKind.Mourner => new(WeaponKind.Dagger),
            // The ball and chain is no weapon a player can use.
            MobKind.BellWarden => new(WeaponKind.Unarmed, ArmourSet.Paladin, head: true, chest: true),
            _ => default,
        };

        /// <summary>The piece of armour on the body, one of the two if it wears both.</summary>
        public ushort Piece(ref LootRng rng) => ItemCatalog.ArmourId(Set, Head && (!Chest || rng.Chance(0.5f)) ? GearSlot.Head : GearSlot.Chest);
    }
}
