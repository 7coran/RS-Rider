namespace Sapien.Loot
{
    public enum RewardKind : byte { Locker, Pouch, Kit, Pattern, Look, Title }

    /// <summary>One thing a raid rank opens.</summary>
    public readonly struct RankReward
    {
        public readonly byte Rank;
        public readonly RewardKind Kind;
        /// <summary>Locker: rows. Pattern: the <see cref="Trait"/>. Look: its number.</summary>
        public readonly int Value;
        /// <summary>Title: its words.</summary>
        public readonly string Name;

        public RankReward(int rank, RewardKind kind, int value = 0, string name = null) { Rank = (byte)rank; Kind = kind; Value = value; Name = name; }
    }

    /// <summary>
    /// What raid rank gives: room, a better free kit, choice and looks. Never damage or health, so a veteran is richer and
    /// not stronger. Everything here follows from the rank alone; nothing is handed out, so nothing can be missed.
    /// Every rank also adds a row to the Locker.
    /// </summary>
    public static class RankRewards
    {
        static readonly RankReward[] Table =
        {
            new RankReward(1, RewardKind.Look, LookCatalog.Ashen),
            new RankReward(2, RewardKind.Title, name: "Delver"),
            new RankReward(3, RewardKind.Pattern, (int)Trait.Skyborn),
            new RankReward(3, RewardKind.Pattern, (int)Trait.Feathered),
            new RankReward(4, RewardKind.Locker, 3),
            new RankReward(5, RewardKind.Pouch),
            new RankReward(6, RewardKind.Look, LookCatalog.Verdigris),
            new RankReward(7, RewardKind.Title, name: "Gravewalker"),
            new RankReward(8, RewardKind.Kit, (int)Rarity.Uncommon),
            new RankReward(9, RewardKind.Pattern, (int)Trait.Deadeye),
            new RankReward(9, RewardKind.Pattern, (int)Trait.Weaving),
            new RankReward(10, RewardKind.Pouch),
            new RankReward(11, RewardKind.Look, LookCatalog.Bloodquench),
            new RankReward(12, RewardKind.Pattern, (int)Trait.Reaping),
            new RankReward(12, RewardKind.Pattern, (int)Trait.Quickening),
            new RankReward(13, RewardKind.Title, name: "Lampbearer"),
            new RankReward(14, RewardKind.Look, LookCatalog.Coldfire),
            new RankReward(15, RewardKind.Locker, 5),
            new RankReward(16, RewardKind.Pouch),
            new RankReward(17, RewardKind.Look, LookCatalog.Moonsilver),
            new RankReward(18, RewardKind.Title, name: "Warden of the Deep"),
            new RankReward(19, RewardKind.Locker, 5),
            new RankReward(20, RewardKind.Look, LookCatalog.SleepersGold),
            new RankReward(20, RewardKind.Title, name: "Sleeper's Bane"),
        };

        /// <summary>Everything there is, by rank.</summary>
        public static System.ReadOnlySpan<RankReward> All => Table;

        public static int ExtraRows(int rank)
        {
            int n = 0;
            foreach (var r in Table) if (r.Kind == RewardKind.Locker && r.Rank <= rank) n += r.Value;
            return n;
        }

        public static ulong Patterns(int rank)
        {
            ulong m = 0;
            foreach (var r in Table) if (r.Kind == RewardKind.Pattern && r.Rank <= rank) m |= Treasure.Bit((Trait)r.Value);
            return m;
        }

        public static ulong Looks(int rank)
        {
            ulong m = 0;
            foreach (var r in Table) if (r.Kind == RewardKind.Look && r.Rank <= rank) m |= LookCatalog.Bit(r.Value);
            return m;
        }

        /// <summary>The newest title, or null.</summary>
        public static string Title(int rank)
        {
            string t = null;
            foreach (var r in Table) if (r.Kind == RewardKind.Title && r.Rank <= rank) t = r.Name;
            return t;
        }

        /// <summary>What a reward is, in words. Allocates.</summary>
        public static string Describe(in RankReward r)
        {
            switch (r.Kind)
            {
                case RewardKind.Locker: return $"{r.Value} more Locker rows";
                case RewardKind.Pouch:
                    RaidRules.PouchSpace(r.Rank, out int w, out int h);
                    return $"Pouch grows to {w} by {h}";
                case RewardKind.Kit: return $"Free kit is {(Rarity)r.Value}";
                case RewardKind.Pattern: return $"{TraitCatalog.Get((Trait)r.Value).Name} pattern";
                case RewardKind.Look: return $"{LookCatalog.Get(r.Value).Name} {(LookCatalog.Get(r.Value).Kind == LookKind.Weapon ? "weapons" : "embers")}";
                default: return $"Title: {r.Name}";
            }
        }
    }
}
