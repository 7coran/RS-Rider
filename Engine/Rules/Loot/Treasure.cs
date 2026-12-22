using System;

namespace Sapien.Loot
{
    /// <summary>
    /// Treasure that is learnt instead of kept: a pattern teaches a trait, so it can be put on main gear at a bench
    /// instead of hoping for it, and a look is a colouring to wear. Extraction dungeons hold most of it. Every pattern
    /// also drops from elites and bosses in the open world, so nobody has to go inside for power; looks are only looks.
    /// </summary>
    public static class Treasure
    {
        /// <summary>Raid rank points for carrying out something already known.</summary>
        public const int KnownPattern = 60, KnownLook = 90;

        public static Item Pattern(Trait trait) => new Item { Def = ItemCatalog.Pattern, Trait = trait, Count = 1, Rarity = Rarity.Epic };
        public static Item Look(int look) => new Item { Def = ItemCatalog.LookId(look), Count = 1, Rarity = Rarity.Epic };

        public static ulong Bit(Trait t) => t == Trait.None ? 0 : 1UL << (int)t;

        /// <summary>Everything a character can put on gear or wear: learnt, and opened by raid rank.</summary>
        public static ulong Patterns(in Wallet w, int rank) => w.Patterns | RankRewards.Patterns(rank);
        public static ulong Looks(in Wallet w, int rank) => w.Looks | RankRewards.Looks(rank);

        /// <summary>Take in a pattern or a look. False when it was known, or is something else.</summary>
        public static bool Learn(ref Wallet w, in Item item)
        {
            ulong known = w.Patterns, looks = w.Looks;
            ref readonly var d = ref ItemCatalog.Get(item);
            if (d.Type == ItemType.Pattern) w.Patterns |= Bit(item.Trait);
            else if (d.Type == ItemType.Look) w.Looks |= LookCatalog.Bit(ItemCatalog.LookOf(item.Def));
            return w.Patterns != known || w.Looks != looks;
        }

        // ------------------------------------------------------------------ where it lies

        static (float pattern, float look) Odds(RaidSource s) => s switch
        {
            RaidSource.Chest => (0.02f, 0.01f),
            RaidSource.Reliquary => (0.08f, 0.04f),
            RaidSource.Guardian => (0.15f, 0.08f),
            _ => (0f, 0f),
        };

        /// <summary>Chance that no treasure (always Epic) lies on top of what a place holds.</summary>
        public static float NoneOdds(RaidSource source, int floor)
        {
            var (pattern, look) = Odds(source);
            float deeper = 1f + 0.5f * floor;
            return (1f - pattern * deeper) * (1f - look * deeper);
        }

        /// <summary>Maybe lay treasure on top of what a place in an extraction dungeon holds. Returns how many things there are now.</summary>
        public static int AddTo(ref LootRng rng, RaidSource source, int floor, Span<Item> loot, int count)
        {
            var (pattern, look) = Odds(source);
            float deeper = 1f + 0.5f * floor;
            if (count < loot.Length && rng.Chance(pattern * deeper)) loot[count++] = Pattern((Trait)Pick(ref rng, TraitCatalog.All));
            if (count < loot.Length && rng.Chance(look * deeper)) loot[count++] = Look(Pick(ref rng, FoundLooks));
            return count;
        }

        /// <summary>A pattern this character doesn't know yet, now and then, from a strong enemy in the open world.</summary>
        public static bool FromEnemy(ref LootRng rng, LootSource source, ulong known, out Item item)
        {
            item = default;
            float chance = source switch { LootSource.Boss => 0.1f, LootSource.Elite => 0.015f, _ => 0f };
            ulong missing = TraitCatalog.All & ~known;
            if (chance == 0f || missing == 0 || !rng.Chance(chance)) return false;
            item = Pattern((Trait)Pick(ref rng, missing));
            return true;
        }

        static readonly ulong FoundLooks = Found();

        static ulong Found()
        {
            ulong m = 0;
            foreach (ref readonly var l in LookCatalog.All) if (l.Found) m |= LookCatalog.Bit(l.Id);
            return m;
        }

        /// <summary>The number of one of the bits, each as likely as the others.</summary>
        static int Pick(ref LootRng rng, ulong of)
        {
            int n = 0;
            for (ulong m = of; m != 0; m &= m - 1) n++;
            n = rng.Below(n);
            for (int i = 0; i < 64; i++) if ((of >> i & 1) != 0 && n-- == 0) return i;
            return 0;
        }
    }
}
