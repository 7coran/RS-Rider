using System;

namespace Sapien.Loot
{
    /// <summary>What one use of a medicine does.</summary>
    public readonly struct Medicine
    {
        public readonly ushort Id;
        public readonly bool Bleeding, Deep;
        public readonly int Heal;
        public readonly float Seconds, NumbSeconds;
        /// <summary>Uses in a new one, and how many closing a deep wound takes.</summary>
        public readonly int Uses, DeepUses;
        public readonly string Says;

        public Medicine(ushort id, float seconds, int uses, string says, bool bleeding = false, bool deep = false, int heal = 0, float numb = 0f, int deepUses = 1)
        {
            Id = id; Seconds = seconds; Uses = uses; Says = says; Bleeding = bleeding; Deep = deep; Heal = heal; NumbSeconds = numb; DeepUses = deepUses;
        }
    }

    /// <summary>
    /// Wounds of a run. Inside, health does not come back by itself. A hard hit may open a bleeding, which
    /// drains until it is bandaged or stops by itself; a very hard one leaves a deep wound, which holds
    /// maximum health down until it is stitched. Healing skills give health back but close nothing. No wound
    /// ever slows anybody: movement is not up for sale.
    /// </summary>
    public struct Wounds
    {
        /// <summary>Tick the bleeding stops by itself (0 = not bleeding).</summary>
        public int BleedEnd;
        public bool Deep;
        /// <summary>Until this tick a deep wound is not felt.</summary>
        public int NumbEnd;

        public const int TicksPerSecond = 60;
        public const float BleedSeconds = 30f, BleedHit = 0.12f, BleedChance = 0.25f, DeepHit = 0.25f, DeepChance = 0.35f;
        /// <summary>Share of maximum health left with a deep wound.</summary>
        public const float DeepHealth = 0.7f;
        /// <summary>Points lost with every second of bleeding.</summary>
        public const int BleedPerSecond = 1;

        public readonly bool Bleeding(int tick) => BleedEnd != 0 && tick < BleedEnd;
        public readonly bool Numb(int tick) => NumbEnd != 0 && tick < NumbEnd;
        public readonly bool Any(int tick) => Deep || Bleeding(tick);

        /// <summary>A hit took this many points. True when it left a wound.</summary>
        public bool Hit(ref LootRng rng, int damage, int fullHealth, int tick)
        {
            bool hurt = false;
            if (damage >= fullHealth * BleedHit && rng.Chance(BleedChance))
            {
                BleedEnd = tick + (int)(BleedSeconds * TicksPerSecond); // another cut starts it afresh, it never bleeds double
                hurt = true;
            }
            if (!Deep && damage >= fullHealth * DeepHit && rng.Chance(DeepChance)) Deep = hurt = true;
            return hurt;
        }

        /// <summary>Points the bleeding takes in this tick.</summary>
        public readonly int Drip(int tick) => Bleeding(tick) && (BleedEnd - tick) % TicksPerSecond == 0 ? BleedPerSecond : 0;

        /// <summary>Maximum health with these wounds.</summary>
        public readonly int Ceiling(int fullHealth, int tick) => Deep && !Numb(tick) ? Math.Max(1, (int)Math.Round(fullHealth * DeepHealth)) : fullHealth;

        // ------------------------------------------------------------------ medicines

        static readonly Medicine[] All =
        {
            new Medicine(ItemCatalog.Bandage, 2.5f, 2, "Stops bleeding", bleeding: true),
            new Medicine(ItemCatalog.Salve, 4f, 3, "Gives back 35 health", heal: 35),
            new Medicine(ItemCatalog.SurgeonsRoll, 8f, 2, "Closes a deep wound", deep: true),
            new Medicine(ItemCatalog.PhysicsChest, 5f, 8, "Does everything: stops bleeding, gives back 40 health, closes a deep wound for three uses", bleeding: true, deep: true, heal: 40, deepUses: 3),
            new Medicine(ItemCatalog.NumbingDraught, 1.5f, 1, "A deep wound is not felt for 90 seconds", numb: 90f),
        };
        public static ReadOnlySpan<Medicine> Medicines => All;

        public static bool Find(ushort def, out Medicine m)
        {
            foreach (var x in All) if (x.Id == def) { m = x; return true; }
            m = default;
            return false;
        }

        /// <summary>A new one. The count of a medicine is the uses left in it.</summary>
        public static Item New(ushort def, int uses = 0) =>
            Find(def, out var m) ? new Item { Def = def, Rarity = ItemCatalog.Get(def).Rarity, Kit = true, Count = uses > 0 ? Math.Min(uses, m.Uses) : m.Uses } : default;

        /// <summary>
        /// How much this thing is wanted now, 0 when it would be wasted. Bleeding comes first, then low health,
        /// then a deep wound, then the rest; of two that both serve, the smaller one is used up first.
        /// </summary>
        public readonly int Need(in Item it, int health, int fullHealth, int tick)
        {
            if (it.IsEmpty || !Find(it.Def, out var m)) return 0;
            int missing = Ceiling(fullHealth, tick) - health, small = 9 - m.Uses;
            if (m.Bleeding && Bleeding(tick)) return 400 + small;
            if (m.Heal > 0 && missing > 0 && health < fullHealth * 0.4f) return 300 + small;
            if (m.Deep && Deep && it.Count >= m.DeepUses) return 200 + small;
            if (m.Heal > 0 && missing >= 10) return 100 + small;
            if (m.NumbSeconds > 0f && Deep && !Numb(tick)) return 50;
            return 0;
        }

        /// <summary>The tending is done: use the medicine up and take its effect. Returns the health to give back.</summary>
        public int Apply(ref Item it, int tick)
        {
            if (it.IsEmpty || !Find(it.Def, out var m)) return 0;
            int cost = 1;
            if (m.Bleeding) BleedEnd = 0;
            if (m.Deep && Deep && it.Count >= m.DeepUses)
            {
                Deep = false;
                cost = m.DeepUses;
            }
            if (m.NumbSeconds > 0f) NumbEnd = tick + (int)(m.NumbSeconds * TicksPerSecond);
            if (it.Count > cost) it.Count -= cost;
            else it = default;
            return m.Heal;
        }
    }
}
