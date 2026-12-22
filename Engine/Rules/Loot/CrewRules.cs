using Sapien.Abilities;

namespace Sapien.Loot
{
    public enum CrewAnswer : byte { Yes, NobodyInside, TooEarly, TooLate, Full, Resting, HandsFull }

    /// <summary>
    /// Going down as one of the smugglers: late, into a run that is under way, with a kit that costs nothing. The
    /// smugglers leave their own alone until one of them is hurt by him. Nothing of one's own is at stake, so nothing
    /// is safe either: the pouch stays shut, tasks and wagers do not count, and the crew keeps its share.
    /// </summary>
    public static class CrewRules
    {
        /// <summary>From when in the run, and how much of it must be left (seconds).</summary>
        public const float From = 300f, LeastLeft = 420f;
        /// <summary>Of them in one run at most.</summary>
        public const int Most = 3;
        /// <summary>Seconds before the same player may go again.</summary>
        public const float Rest = 900f;
        /// <summary>What the player keeps of the marks for what they carried out.</summary>
        public const float Share = 2f / 3f;

        public static CrewAnswer Ask(bool busy, float run, float left, int crew, int inside, int most, float rest, bool handsFull)
        {
            if (!busy) return CrewAnswer.NobodyInside;
            if (rest > 0f) return CrewAnswer.Resting;
            if (run < From) return CrewAnswer.TooEarly;
            if (left < LeastLeft) return CrewAnswer.TooLate;
            if (crew >= Most || most > 0 && inside >= most) return CrewAnswer.Full;
            return handsFull ? CrewAnswer.HandsFull : CrewAnswer.Yes;
        }

        public static string Say(CrewAnswer a) => a switch
        {
            CrewAnswer.Yes => "They need another pair of hands",
            CrewAnswer.NobodyInside => "Nobody is down there tonight",
            CrewAnswer.TooEarly => "Too early. Ask again when the others have been down a while",
            CrewAnswer.TooLate => "The tide is too close",
            CrewAnswer.Full => "They have hands enough",
            CrewAnswer.Resting => "You have only just come up. Rest first",
            _ => "Put your own kit in the Locker first",
        };

        /// <summary>What the crew hands out: the weapons the character knows, the rest as it comes. On loan until its wearer gets out.</summary>
        public static void Outfit<TKit, TGear>(ref LootRng rng, ref TKit kit, in TGear gear) where TKit : struct, IItemSlots where TGear : struct, IItemSlots
        {
            WeaponKind m = GearRules.Weapon(gear.Get((int)GearSlot.MainA)), o = GearRules.Weapon(gear.Get((int)GearSlot.OffA));
            if (m == WeaponKind.Unarmed && o == WeaponKind.Unarmed) m = WeaponKind.Sword;
            if (m != WeaponKind.Unarmed) Hand(ref rng, ref kit, GearSlot.MainA, ItemCatalog.WeaponId(m));
            if (o != WeaponKind.Unarmed) Hand(ref rng, ref kit, GearSlot.OffA, ItemCatalog.WeaponId(o));
            if (rng.Chance(0.6f)) Hand(ref rng, ref kit, GearSlot.Head, ItemCatalog.ArmourId((ArmourSet)rng.Below((int)ArmourSet.Count), GearSlot.Head));
            if (rng.Chance(0.8f)) Hand(ref rng, ref kit, GearSlot.Chest, ItemCatalog.ArmourId((ArmourSet)rng.Below((int)ArmourSet.Count), GearSlot.Chest));
            if (rng.Chance(0.75f)) Hand(ref rng, ref kit, GearSlot.Bag, ItemCatalog.FieldPack);
        }

        static void Hand<TKit>(ref LootRng rng, ref TKit kit, GearSlot slot, ushort def) where TKit : struct, IItemSlots
        {
            float r = rng.Unit();
            Item it = RaidRules.NewKit(def, r < 0.72f ? Rarity.Common : r < 0.96f ? Rarity.Uncommon : Rarity.Rare);
            it.Bound = true;
            kit.Set((int)slot, it);
        }

        /// <summary>Out alive from a real run: what the crew gave is the player's now.</summary>
        public static void Keep<TKit>(ref TKit kit) where TKit : struct, IItemSlots
        {
            for (int i = 0; i < kit.Length; i++)
            {
                Item it = kit.Get(i);
                if (!it.Loan) continue;
                it.Bound = false;
                kit.Set(i, it);
            }
        }
    }
}
