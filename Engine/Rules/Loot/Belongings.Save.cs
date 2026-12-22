using System;
using Sapien.Abilities;
using Sapien.Combat;

namespace Sapien.Loot
{
    // To and from what is kept of a character.
    public sealed partial class Belongings
    {
        /// <summary>
        /// Goes up in every tick in which something passed between this player and somebody else, or the floor where others can take it.
        /// Both sides count up in the same tick; saving stores them together (<see cref="Accounts.Keeper.Exchanged"/>).
        /// </summary>
        public int Passed { get; internal set; }

        /// <summary>On the way to another server: what they own is written there already, so nothing may change here any more.</summary>
        public bool Frozen;

        /// <summary>
        /// Over a border a moment ago, and the store does not have it yet: nothing may pass between them and anybody else, their bank included. What they ask
        /// for meanwhile is not heard, so their game asks again.
        /// </summary>
        public bool Unsettled;

        /// <summary>What there is to keep now. Leaves alone what the save has and this does not know.</summary>
        public void Capture(CharacterSave s)
        {
            s.Xp = Goods.Xp;
            s.Lamps = Lamps;
            (s.TrailsDone, s.Trail, s.TrailStep) = (TrailsDone, Trail, TrailStep);
            s.Galleries = Galleries;
            (s.Wallet, s.Worn) = (Goods.Wallet, Goods.Looks);
            CharacterSave.Take(in Goods.Gear, s.Gear);
            CharacterSave.Take(in Goods.Bag, s.Bag);
            ref readonly var l = ref Body.Seat.Kit.Loadout;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++) s.Skills[i] = l.GetSlot(i);
            for (int i = 0; i < 24; i++) s.Skills[24 + i] = l.GetComboStep(i / AbilityLoadout.ComboSteps, i % AbilityLoadout.ComboSteps);
            for (int i = 0; i < AbilityLoadout.PassiveCount; i++) s.Skills[48 + i] = l.GetPassive(i);
            s.Health = Body.Dead ? 0 : Math.Clamp((int)MathF.Ceiling(Body.Health * 1000f / Math.Max(1, Body.MaxHealth)), 1, 1000);
            Raid?.Capture(s);
        }

        /// <summary>Become the character in a save. Right after joining, with <see cref="Raid"/> in place already.</summary>
        public void Restore(CharacterSave s)
        {
            Goods.Xp = s.Xp;
            Lamps = s.Lamps;
            (TrailsDone, Trail, TrailStep) = (s.TrailsDone, s.Trail, s.TrailStep);
            Galleries = s.Galleries;
            (Goods.Wallet, Goods.Looks) = (s.Wallet, s.Worn);
            CharacterSave.Give(s.Gear, ref Goods.Gear);
            CharacterSave.Give(s.Bag, ref Goods.Bag);
            var l = Body.Seat.Kit.Loadout;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++) l.SetSlot(i, s.Skills[i]);
            for (int i = 0; i < 24; i++) l.SetComboStep(i / AbilityLoadout.ComboSteps, i % AbilityLoadout.ComboSteps, s.Skills[24 + i]);
            for (int i = 0; i < AbilityLoadout.PassiveCount; i++) l.SetPassive(i, s.Skills[48 + i]);
            l.Rules = LoadoutRules.ComputeRules(in l);
            // skills may have changed since: then keep the starting keys rather than some the rules refuse
            if (LoadoutRules.Validate(in l, l.Level, out _) == LoadoutError.None) Body.Seat.Kit.Loadout = l;
            Raid?.Restore(s);
            Refresh(true);
            if (s.Health > 0) Body.Health = Math.Clamp((int)MathF.Round(Body.MaxHealth * (s.Health / 1000f)), 1, Body.MaxHealth);
        }
    }
}
