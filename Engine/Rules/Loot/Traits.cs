namespace Sapien.Loot
{
    /// <summary>
    /// The one special thing a Rare or better item does. Each changes how you play rather than adding a
    /// percentage to everything. Two copies of a trait never stack. Ids are stable (stored in items).
    /// </summary>
    public enum Trait : byte
    {
        None = 0,
        // Weapons and trinkets
        Skyborn = 1,
        Slipstream = 2,
        Opening = 3,
        Riposte = 4,
        FollowThrough = 5,
        Vengeful = 6,
        Deadeye = 7,
        Weaving = 8,
        // Armour
        Reaping = 20,
        SecondWind = 21,
        Feathered = 22,
        Braced = 23,
        Quickening = 24,
        Undying = 25,
        Last = 63,
    }

    public readonly struct TraitInfo
    {
        public readonly Trait Id;
        public readonly string Name;
        /// <summary>{0} is the strength as a whole percentage.</summary>
        public readonly string Text;
        /// <summary>Strength on a Rare or Epic item, and on a Legendary one (fractions).</summary>
        public readonly float Value, Legendary;
        public readonly bool OnArmour;

        public TraitInfo(Trait id, string name, bool armour, float value, float legendary, string text)
        {
            Id = id; Name = name; OnArmour = armour; Value = value; Legendary = legendary; Text = text;
        }
    }

    public static class TraitCatalog
    {
        static readonly TraitInfo[] Table =
        {
            new TraitInfo(Trait.Skyborn, "Skyborn", false, 0.12f, 0.20f, "Hits land {0}% harder while you are off the ground."),
            new TraitInfo(Trait.Slipstream, "Slipstream", false, 0.12f, 0.20f, "Hits land {0}% harder while you move faster than a sprint."),
            new TraitInfo(Trait.Opening, "Opening", false, 0.35f, 0.60f, "The first hit on an unhurt enemy lands {0}% harder."),
            new TraitInfo(Trait.Riposte, "Riposte", false, 0.25f, 0.40f, "Hits land {0}% harder on an enemy winding up an attack."),
            new TraitInfo(Trait.FollowThrough, "Unbroken", false, 0.40f, 0.70f, "After a kill, your next hit within 4 seconds lands {0}% harder."),
            new TraitInfo(Trait.Vengeful, "Vengeful", false, 0.30f, 0.50f, "After you are hurt, your next hit within 3 seconds lands {0}% harder."),
            new TraitInfo(Trait.Deadeye, "Deadeye", false, 0.03f, 0.05f, "Hits to the head restore {0}% of your mana."),
            new TraitInfo(Trait.Weaving, "Weaving", false, 0.03f, 0.05f, "A hit from a different skill than your last one restores {0}% of your mana."),
            new TraitInfo(Trait.Reaping, "Reaping", true, 0.10f, 0.18f, "A kill heals you for {0}% of your health."),
            new TraitInfo(Trait.SecondWind, "Second Wind", true, 0.20f, 0.32f, "Below a third of your health you take {0}% less damage."),
            new TraitInfo(Trait.Feathered, "Feathered", true, 0.15f, 0.25f, "You take {0}% less damage while off the ground."),
            new TraitInfo(Trait.Braced, "Braced", true, 0.40f, 0.65f, "The first hit you take in a fight does {0}% less damage."),
            new TraitInfo(Trait.Quickening, "Quickening", true, 0.10f, 0.18f, "A kill restores {0}% of your mana."),
            new TraitInfo(Trait.Undying, "Undying", true, 0.15f, 0.30f, "Once every 3 minutes a killing blow leaves you at {0}% health instead."),
        };

        static readonly TraitInfo[] ById = Index();

        static TraitInfo[] Index()
        {
            var t = new TraitInfo[(int)Trait.Last + 1];
            foreach (var i in Table) t[(int)i.Id] = i;
            return t;
        }

        /// <summary>A bit for every trait there is.</summary>
        public static readonly ulong All = Every();

        static ulong Every()
        {
            ulong m = 0;
            foreach (var i in Table) m |= 1UL << (int)i.Id;
            return m;
        }

        public static ref readonly TraitInfo Get(Trait t) => ref ById[(int)t <= (int)Trait.Last ? (int)t : 0];

        /// <summary>A random trait that suits armour, or weapons and trinkets.</summary>
        public static Trait Roll(ref LootRng rng, bool armour)
        {
            int n = 0;
            foreach (var i in Table) if (i.OnArmour == armour) n++;
            int pick = rng.Below(n);
            foreach (var i in Table) if (i.OnArmour == armour && pick-- == 0) return i.Id;
            return Trait.None;
        }

        /// <summary>The sentence shown on an item. Allocates.</summary>
        public static string Describe(in Item item)
        {
            ref readonly var t = ref Get(item.Trait);
            return Describe(item.Trait, item.Rarity >= Rarity.Legendary ? t.Legendary : t.Value);
        }

        public static string Describe(Trait trait, float v)
        {
            if (trait == Trait.None) return "";
            ref readonly var t = ref Get(trait);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, t.Text, (int)System.Math.Round(v * 100f));
        }
    }

    /// <summary>The traits a character is wearing: one bit each, and a second bit for the Legendary form.</summary>
    public struct TraitSet
    {
        public ulong Any, Strong;

        public void Add(in Item item)
        {
            if (item.Trait == Trait.None) return;
            ulong bit = 1UL << (int)item.Trait;
            Any |= bit;
            if (item.Rarity >= Rarity.Legendary) Strong |= bit;
        }

        public readonly bool Has(Trait t) => (Any & (1UL << (int)t)) != 0;

        /// <summary>Strength of a worn trait (0 when not worn).</summary>
        public readonly float Value(Trait t)
        {
            if (!Has(t)) return 0f;
            ref readonly var i = ref TraitCatalog.Get(t);
            return (Strong & (1UL << (int)t)) != 0 ? i.Legendary : i.Value;
        }
    }

    /// <summary>What was going on when a hit landed, as far as traits care. Filled in by the server.</summary>
    public struct HitMoment
    {
        public bool AttackerAirborne, AttackerFast, AttackerRecentKill, AttackerRecentlyHurt;
        public bool TargetUnhurt, TargetWindingUp;
        public bool VictimAirborne, VictimLow, VictimFirstHit;
    }

    public static class TraitMath
    {
        /// <summary>Most extra damage traits can add to one hit, however many line up.</summary>
        public const float MaxBonus = 0.75f;
        /// <summary>Most damage traits can take off one hit.</summary>
        public const float MaxGuard = 0.6f;

        /// <summary>Multiplier on a hit from the attacker's traits (at least 1).</summary>
        public static float Damage(in TraitSet t, in HitMoment m)
        {
            if (t.Any == 0) return 1f;
            float b = 0f;
            if (m.AttackerAirborne) b += t.Value(Trait.Skyborn);
            if (m.AttackerFast) b += t.Value(Trait.Slipstream);
            if (m.TargetUnhurt) b += t.Value(Trait.Opening);
            if (m.TargetWindingUp) b += t.Value(Trait.Riposte);
            if (m.AttackerRecentKill) b += t.Value(Trait.FollowThrough);
            if (m.AttackerRecentlyHurt) b += t.Value(Trait.Vengeful);
            return 1f + (b > MaxBonus ? MaxBonus : b);
        }

        /// <summary>Multiplier on a hit from the victim's traits (at most 1).</summary>
        public static float Guard(in TraitSet t, in HitMoment m)
        {
            if (t.Any == 0) return 1f;
            float left = 1f;
            if (m.VictimLow) left *= 1f - t.Value(Trait.SecondWind);
            if (m.VictimAirborne) left *= 1f - t.Value(Trait.Feathered);
            if (m.VictimFirstHit) left *= 1f - t.Value(Trait.Braced);
            return left < 1f - MaxGuard ? 1f - MaxGuard : left;
        }
    }
}
