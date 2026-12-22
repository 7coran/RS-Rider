namespace Sapien.Abilities
{
    /// <summary>
    /// Skills are gated by character level only: at level 20 you can use every skill of level 20 or
    /// below, from any class. No class mastery, no skill points. A skill isn't at full strength the
    /// moment it opens: its potency grows over the next levels (small gatekeeping, not a wall).
    /// </summary>
    public static class TierRules
    {
        public const int MaxTier = 4;
        /// <summary>Levels after unlocking until a skill reaches full potency.</summary>
        public const int PotencyRampLevels = 10;
        /// <summary>Potency on the level a skill opens.</summary>
        public const float StartingPotency = 0.7f;

        public static int RequiredLevel(int tier) => tier switch { 1 => 1, 2 => 15, 3 => 30, 4 => 50, _ => 1 };

        /// <summary>0.7 on the unlock level, rising linearly to 1 ten levels later.</summary>
        public static float Potency(int requiredLevel, int level)
        {
            if (level < requiredLevel) return 0f;
            float t = (level - requiredLevel) / (float)PotencyRampLevels;
            return StartingPotency + (1f - StartingPotency) * (t > 1f ? 1f : t);
        }
    }

    public enum LoadoutError : byte
    {
        None,
        UnknownSkill,
        LevelTooLow,
        PassiveInActiveSlot,
        ActiveInPassiveSlot,
        PassiveInCombo,
        DuplicatePassive,
        BadCombo,
        BadWeapon,
    }

    public static class LoadoutRules
    {
        public const ushort RelentlessId = 334;

        /// <summary>
        /// Checks a requested loadout. Equipping is free, any class on any key, the same skill on
        /// several keys or in combos. Only passives must be distinct.
        /// </summary>
        public static LoadoutError Validate(in AbilityLoadout l, int level, out int badIndex)
        {
            badIndex = -1;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++)
            {
                badIndex = i;
                ushort v = l.GetSlot(i);
                if (v == 0) continue;
                if (l.IsCombo(i))
                {
                    int c = l.ComboOf(i);
                    if (c >= AbilityLoadout.ComboCount || l.ComboLength(c) == 0) return LoadoutError.BadCombo;
                    continue;
                }
                LoadoutError e = CheckActive(v, level);
                if (e != LoadoutError.None) return e;
            }
            for (int c = 0; c < AbilityLoadout.ComboCount; c++)
            for (int k = 0; k < AbilityLoadout.ComboSteps; k++)
            {
                badIndex = AbilityLoadout.SlotCount + c * AbilityLoadout.ComboSteps + k;
                ushort id = l.GetComboStep(c, k);
                if (id == 0) continue;
                LoadoutError e = CheckActive(id, level);
                if (e == LoadoutError.PassiveInActiveSlot) return LoadoutError.PassiveInCombo;
                if (e != LoadoutError.None) return e;
            }
            for (int i = 0; i < AbilityLoadout.PassiveCount; i++)
            {
                badIndex = AbilityLoadout.TimerCount + i;
                ushort id = l.GetPassive(i);
                if (id == 0) continue;
                if (!SkillCatalog.TryGet(id, out SkillInfo info)) return LoadoutError.UnknownSkill;
                if (info.Kind != AbilityKind.Passive) return LoadoutError.ActiveInPassiveSlot;
                if (level < info.RequiredLevel) return LoadoutError.LevelTooLow;
                for (int j = 0; j < i; j++) if (l.GetPassive(j) == id) return LoadoutError.DuplicatePassive;
            }
            for (int set = 0; set < AbilityLoadout.WeaponSets; set++)
            {
                badIndex = -2 - set;
                WeaponKind off = l.OffWeapon(set);
                if ((int)l.MainWeapon(set) >= (int)WeaponKind.Count || (int)off >= (int)WeaponKind.Count) return LoadoutError.BadWeapon;
                if (off != WeaponKind.Unarmed && (!WeaponCatalog.Get(off).OffHand || l.HasTwoHander(set))) return LoadoutError.BadWeapon;
            }
            badIndex = -1;
            return LoadoutError.None;
        }

        static LoadoutError CheckActive(ushort id, int level)
        {
            if (!SkillCatalog.TryGet(id, out SkillInfo info)) return LoadoutError.UnknownSkill;
            if (info.Kind == AbilityKind.Passive) return LoadoutError.PassiveInActiveSlot;
            if (level < info.RequiredLevel) return LoadoutError.LevelTooLow;
            return LoadoutError.None;
        }

        /// <summary>Rules that slotted passives add to the simulation itself.</summary>
        public static SimRules ComputeRules(in AbilityLoadout l)
        {
            SimRules r = SimRules.None;
            if (l.HasPassive(RelentlessId)) r |= SimRules.RecoveryCancelIntoWeapon;
            if (l.HasPassive(SkillIds.QuickHands)) r |= SimRules.SwapCancelsRecovery;
            return r;
        }
    }
}
