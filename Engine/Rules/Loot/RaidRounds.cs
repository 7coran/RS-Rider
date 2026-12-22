using System;

namespace Sapien.Loot
{
    /// <summary>Whom a special round is made for.</summary>
    public enum RoundTarget : byte { Creature, Armoured, Player }

    /// <summary>
    /// Special rounds: found, never needed. Whatever is in hand, a gun, a bow or a blade, always works
    /// without them. One kind is loaded at a time, and one is spent only by a hit on what it is made for, so
    /// the choice is what to be ready for. A trial, off unless the zone turns it on (RaidZone.specialRounds).
    /// </summary>
    public readonly struct RaidRound
    {
        public readonly ushort Def;
        public readonly RoundTarget Against;
        /// <summary>Times the damage.</summary>
        public readonly float Damage;
        /// <summary>The hit always leaves a bleeding wound.</summary>
        public readonly bool Bleeds;
        public readonly int Most;
        public readonly string Says;

        RaidRound(ushort def, RoundTarget against, float damage, bool bleeds, int most, string says)
        { Def = def; Against = against; Damage = damage; Bleeds = bleeds; Most = most; Says = says; }

        public static readonly RaidRound[] All =
        {
            new RaidRound(ItemCatalog.GraveSalt, RoundTarget.Creature, 1.4f, false, 20, "40% more damage to creatures"),
            new RaidRound(ItemCatalog.ArmourersNails, RoundTarget.Armoured, 1.15f, false, 12, "15% more damage to players in rare body armour or better"),
            new RaidRound(ItemCatalog.BarbedRounds, RoundTarget.Player, 1f, true, 8, "Every hit leaves a player bleeding"),
        };

        /// <summary>Containers that hold some, on top of what else is in them.</summary>
        public const float Chance = 0.08f;

        public static bool Find(ushort def, out RaidRound round)
        {
            foreach (var r in All) if (r.Def == def) { round = r; return true; }
            round = default;
            return false;
        }

        public static Item New(ushort def, int count) => Item.Stack(def, count, ItemCatalog.Get(def).Rarity);

        public static Item Roll(ref LootRng rng)
        {
            var r = All[rng.Below(All.Length)];
            return New(r.Def, r.Most / 2 + rng.Below(r.Most / 2 + 1));
        }

        /// <param name="armour">Body armour of a player who is hit.</param>
        public bool Works(bool player, in Item armour) => Against switch
        {
            RoundTarget.Creature => !player,
            RoundTarget.Armoured => player && !armour.IsEmpty && armour.Rarity >= Rarity.Rare,
            _ => player,
        };
    }
}
