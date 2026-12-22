using System;

namespace Sapien.Abilities
{
    /// <summary>
    /// Changes a player may ask for on their own keys, combos and passives, one an input (PlayerInput.EditIndex 1 to 53). The value stands for
    /// itself: the client repeats a wish until the kit the server sends back shows it, and a repeat of what already is does nothing. Weapons
    /// come from the gear and the level from experience, so neither can be asked for here.
    /// </summary>
    public static class LoadoutEdit
    {
        public const byte SlotBase = 1;                                       // the keys
        public const byte ComboBase = SlotBase + AbilityLoadout.SlotCount;    // combo by combo, step by step
        public const byte PassiveBase = ComboBase + AbilityLoadout.ComboCount * AbilityLoadout.ComboSteps;
        public const byte End = PassiveBase + AbilityLoadout.PassiveCount;

        public static bool Is(byte index) => index >= SlotBase && index < End;
        public static byte Slot(int slot) => (byte)(SlotBase + slot);
        public static byte ComboStep(int combo, int step) => (byte)(ComboBase + combo * AbilityLoadout.ComboSteps + step);
        public static byte Passive(int i) => (byte)(PassiveBase + i);

        public static ushort Read(in AbilityLoadout l, byte index) =>
            index < ComboBase ? l.GetSlot(index - SlotBase)
            : index < PassiveBase ? l.GetComboStep((index - ComboBase) / AbilityLoadout.ComboSteps, (index - ComboBase) % AbilityLoadout.ComboSteps)
            : l.GetPassive(index - PassiveBase);

        /// <summary>
        /// Puts it there if the rules allow it, and leaves everything as it was if not. A passive that already has a place moves: the two change
        /// places. Emptying the last step of a combo takes the combo off its keys.
        /// </summary>
        public static LoadoutError Apply(ref AbilityLoadout l, byte index, ushort value)
        {
            if (!Is(index)) return LoadoutError.UnknownSkill;
            var want = l;
            if (index < ComboBase) want.SetSlot(index - SlotBase, value);
            else if (index < PassiveBase)
            {
                int combo = (index - ComboBase) / AbilityLoadout.ComboSteps;
                want.SetComboStep(combo, (index - ComboBase) % AbilityLoadout.ComboSteps, value);
                if (want.ComboLength(combo) == 0)
                    for (int i = 0; i < AbilityLoadout.SlotCount; i++) if (want.ComboOf(i) == combo) want.SetSlot(i, 0);
            }
            else
            {
                int at = index - PassiveBase;
                if (value != 0)
                    for (int i = 0; i < AbilityLoadout.PassiveCount; i++) if (i != at && want.GetPassive(i) == value) want.SetPassive(i, want.GetPassive(at));
                want.SetPassive(at, value);
            }
            var wrong = LoadoutRules.Validate(in want, want.Level, out _);
            if (wrong != LoadoutError.None) return wrong;
            want.Rules = LoadoutRules.ComputeRules(in want);
            l = want;
            return LoadoutError.None;
        }

        /// <summary>On the server, once for every input. What waited to be cast from a place that has changed is dropped.</summary>
        public static void Obey(ref AbilityLoadout l, ref AbilityState s, byte index, uint value)
        {
            if (!Is(index) || value > ushort.MaxValue || Read(in l, index) == value) return;
            if (Apply(ref l, index, (ushort)value) != LoadoutError.None) return;
            if (index < ComboBase) s.ToggleMask &= ~(1u << (index - SlotBase));
            s.ComboSlot = AbilityState.NoSlot;
            s.BufferedSlot = AbilityState.NoSlot;
        }

        public static string Words(LoadoutError e) => e switch
        {
            LoadoutError.None => "",
            LoadoutError.LevelTooLow => "Your level is too low for that yet.",
            LoadoutError.PassiveInActiveSlot => "Passives go in the passive places.",
            LoadoutError.ActiveInPassiveSlot => "Only a passive skill fits there.",
            LoadoutError.PassiveInCombo => "Combos chain active skills.",
            LoadoutError.BadCombo => "That combo is empty. Give it a skill first.",
            _ => "That does not go there.",
        };
    }
}
