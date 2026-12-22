namespace Sapien.Abilities
{
    // Generated layout (Tests/AbilityCore/gen_state.py): Netcode GhostFields need plain fields, so the
    // fixed-size arrays are spelled out and reached through the switch accessors below.

    /// <summary>
    /// What a character has equipped, as the tick simulation sees it. Server-written (from the player's
    /// saved loadout), replicated to the owner, read-only inside the simulation.
    ///
    /// Slots are keys: any number of them (up to <see cref="SlotCount"/>), any skill on any key, every
    /// key rebindable. A slot holds an ability id, or a combo: a player-made chain of up to
    /// <see cref="ComboSteps"/> skills that one key plays in order.
    /// </summary>
    public struct AbilityLoadout
    {
        public const int SlotCount = 24;
        public const int ComboCount = 6;
        public const int ComboSteps = 4;
        public const int PassiveCount = 4;
        public const int WeaponSets = 2;
        /// <summary>Cooldown timers: one per position an ability can sit in (slots, then combo steps).</summary>
        public const int TimerCount = SlotCount + ComboCount * ComboSteps;
        /// <summary>Slot value bit marking a combo reference (low bits = combo index).</summary>
        public const ushort ComboFlag = 0x8000;

        public ushort S0, S1, S2, S3, S4, S5, S6, S7, S8, S9, S10, S11, S12, S13, S14, S15, S16, S17, S18, S19, S20, S21, S22, S23;
        public ushort C0, C1, C2, C3, C4, C5, C6, C7, C8, C9, C10, C11, C12, C13, C14, C15, C16, C17, C18, C19, C20, C21, C22, C23;
        public ushort P0, P1, P2, P3;
        /// <summary>Weapon kinds per set: main (right) and off (left) hand.</summary>
        public WeaponKind W0Main, W0Off, W1Main, W1Off;
        public SimRules Rules;
        /// <summary>Character level: skills above it are refused.</summary>
        public byte Level;
        /// <summary>Hundredths (see <see cref="Mana"/>).</summary>
        public int ManaMax;
        public short ManaRegenPerTick;

        public static AbilityLoadout Empty => new AbilityLoadout
        {
            Level = 1, ManaMax = Mana.DefaultMax, ManaRegenPerTick = Mana.DefaultRegenPerTick,
        };

        public readonly ushort GetSlot(int i)
        {
            switch (i)
            {
            case 0: return S0;
            case 1: return S1;
            case 2: return S2;
            case 3: return S3;
            case 4: return S4;
            case 5: return S5;
            case 6: return S6;
            case 7: return S7;
            case 8: return S8;
            case 9: return S9;
            case 10: return S10;
            case 11: return S11;
            case 12: return S12;
            case 13: return S13;
            case 14: return S14;
            case 15: return S15;
            case 16: return S16;
            case 17: return S17;
            case 18: return S18;
            case 19: return S19;
            case 20: return S20;
            case 21: return S21;
            case 22: return S22;
            case 23: return S23;
                default: return 0;
            }
        }

        public void SetSlot(int i, ushort value)
        {
            switch (i)
            {
            case 0: S0 = value; break;
            case 1: S1 = value; break;
            case 2: S2 = value; break;
            case 3: S3 = value; break;
            case 4: S4 = value; break;
            case 5: S5 = value; break;
            case 6: S6 = value; break;
            case 7: S7 = value; break;
            case 8: S8 = value; break;
            case 9: S9 = value; break;
            case 10: S10 = value; break;
            case 11: S11 = value; break;
            case 12: S12 = value; break;
            case 13: S13 = value; break;
            case 14: S14 = value; break;
            case 15: S15 = value; break;
            case 16: S16 = value; break;
            case 17: S17 = value; break;
            case 18: S18 = value; break;
            case 19: S19 = value; break;
            case 20: S20 = value; break;
            case 21: S21 = value; break;
            case 22: S22 = value; break;
            case 23: S23 = value; break;
            }
        }

        public readonly bool IsCombo(int slot) => (GetSlot(slot) & ComboFlag) != 0;
        public readonly int ComboOf(int slot) => IsCombo(slot) ? GetSlot(slot) & 0xFF : -1;
        /// <summary>Ability on a plain slot; 0 for empty or combo slots.</summary>
        public readonly ushort AbilityOnSlot(int slot) => IsCombo(slot) ? (ushort)0 : GetSlot(slot);

        public readonly ushort GetComboStep(int combo, int step) =>
            combo < 0 || combo >= ComboCount || step < 0 || step >= ComboSteps ? (ushort)0 : GetC(combo * ComboSteps + step);

        public void SetComboStep(int combo, int step, ushort id)
        {
            if (combo < 0 || combo >= ComboCount || step < 0 || step >= ComboSteps) return;
            SetC(combo * ComboSteps + step, id);
        }

        /// <summary>Steps until the first empty one.</summary>
        public readonly int ComboLength(int combo)
        {
            int n = 0;
            while (n < ComboSteps && GetComboStep(combo, n) != 0) n++;
            return n;
        }

        public void SetCombo(int slot, int combo) => SetSlot(slot, (ushort)(ComboFlag | combo));

        /// <summary>The ability at a timer position (slot or combo step).</summary>
        public readonly ushort AbilityAt(int position) =>
            position < SlotCount ? AbilityOnSlot(position) : GetC(position - SlotCount);

        /// <summary>
        /// The timer an ability uses: its first position. The same skill on two keys, or in a combo,
        /// shares one cooldown. -1 if the ability isn't equipped.
        /// </summary>
        public readonly int TimerIndex(ushort id)
        {
            if (id == 0) return -1;
            for (int p = 0; p < TimerCount; p++) if (AbilityAt(p) == id) return p;
            return -1;
        }

        readonly ushort GetC(int i)
        {
            switch (i)
            {
            case 0: return C0;
            case 1: return C1;
            case 2: return C2;
            case 3: return C3;
            case 4: return C4;
            case 5: return C5;
            case 6: return C6;
            case 7: return C7;
            case 8: return C8;
            case 9: return C9;
            case 10: return C10;
            case 11: return C11;
            case 12: return C12;
            case 13: return C13;
            case 14: return C14;
            case 15: return C15;
            case 16: return C16;
            case 17: return C17;
            case 18: return C18;
            case 19: return C19;
            case 20: return C20;
            case 21: return C21;
            case 22: return C22;
            case 23: return C23;
                default: return 0;
            }
        }

        void SetC(int i, ushort value)
        {
            switch (i)
            {
            case 0: C0 = value; break;
            case 1: C1 = value; break;
            case 2: C2 = value; break;
            case 3: C3 = value; break;
            case 4: C4 = value; break;
            case 5: C5 = value; break;
            case 6: C6 = value; break;
            case 7: C7 = value; break;
            case 8: C8 = value; break;
            case 9: C9 = value; break;
            case 10: C10 = value; break;
            case 11: C11 = value; break;
            case 12: C12 = value; break;
            case 13: C13 = value; break;
            case 14: C14 = value; break;
            case 15: C15 = value; break;
            case 16: C16 = value; break;
            case 17: C17 = value; break;
            case 18: C18 = value; break;
            case 19: C19 = value; break;
            case 20: C20 = value; break;
            case 21: C21 = value; break;
            case 22: C22 = value; break;
            case 23: C23 = value; break;
            }
        }

        public readonly ushort GetPassive(int i)
        {
            switch (i)
            {
                case 0: return P0;
                case 1: return P1;
                case 2: return P2;
                case 3: return P3;
                default: return 0;
            }
        }

        public void SetPassive(int i, ushort id)
        {
            switch (i)
            {
                case 0: P0 = id; break;
                case 1: P1 = id; break;
                case 2: P2 = id; break;
                case 3: P3 = id; break;
            }
        }

        public readonly bool HasPassive(ushort id) => id != 0 && (P0 == id || P1 == id || P2 == id || P3 == id);

        public readonly WeaponKind MainWeapon(int set) => set == 1 ? W1Main : W0Main;
        public readonly WeaponKind OffWeapon(int set) => set == 1 ? W1Off : W0Off;

        public void SetWeapons(int set, WeaponKind main, WeaponKind off)
        {
            if (WeaponCatalog.IsTwoHanded(main)) off = WeaponKind.Unarmed;
            if (set == 1) { W1Main = main; W1Off = off; }
            else { W0Main = main; W0Off = off; }
        }

        public readonly bool HasTwoHander(int set) => WeaponCatalog.IsTwoHanded(MainWeapon(set));

        /// <summary>Everything the set can do.</summary>
        public readonly WeaponFamily Families(int set) =>
            WeaponCatalog.Family(MainWeapon(set)) | WeaponCatalog.Family(OffWeapon(set));

        /// <summary>The weapon a skill uses: the one in its hand, or the main weapon if that hand is empty.</summary>
        public readonly WeaponKind WeaponFor(int set, Hand hand)
        {
            WeaponKind main = MainWeapon(set), off = OffWeapon(set);
            if (hand == Hand.Off && off != WeaponKind.Unarmed) return off;
            if (hand == Hand.Off && main != WeaponKind.Unarmed && WeaponCatalog.IsTwoHanded(main)) return main;
            if (hand == Hand.Off) return WeaponKind.Unarmed;
            return main;
        }
    }

    /// <summary>Per-ability charge state. Charges recharge one at a time.</summary>
    public struct SlotTimer
    {
        /// <summary>Charges in use (0 = all ready).</summary>
        public byte Spent;
        /// <summary>Tick the next charge comes back (valid while Spent &gt; 0).</summary>
        public int RechargeEnd;
    }

    /// <summary>One hand's current action. Both tracks carry a two-handed action (the off track is Linked).</summary>
    public struct HandTrack
    {
        /// <summary>0 = idle, else key slot + 1.</summary>
        public byte Slot;
        public ushort Ability;
        public ActionPhaseFlags Flags;
        public int Start;
        /// <summary>Delivered at this tick (end of windup).</summary>
        public int Active;
        /// <summary>Recovery starts (end of active / hold).</summary>
        public int Recovery;
        public int End;

        public readonly bool Busy => Slot != 0;
        public readonly int SlotIndex => Slot - 1;
    }

    /// <summary>
    /// Everything about a caster's abilities that survives from one tick to the next. Replicated as a
    /// GhostField so Netcode rolls it back and replays it. Only ints, bytes and enums; timers are end ticks.
    /// </summary>
    public struct AbilityState
    {
        public const byte NoSlot = 0;

        public SlotTimer T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15, T16, T17, T18, T19, T20, T21, T22, T23, T24, T25, T26, T27, T28, T29, T30, T31, T32, T33, T34, T35, T36, T37, T38, T39, T40, T41, T42, T43, T44, T45, T46, T47;

        public HandTrack Main, Off;

        /// <summary>Weapon set in hand (0 or 1). Swapping is instant: the animations hide it.</summary>
        public byte DrawnSet;

        /// <summary>A held Movement/Instant ability (Levitate). Slot + 1, 0 = none.</summary>
        public byte SustainSlot;
        public ushort SustainAbility;
        public int SustainEnd;

        /// <summary>Toggles that are on, one bit per slot.</summary>
        public uint ToggleMask;

        /// <summary>Remembered press: slot + 1, fires the first tick it becomes legal, until BufferExpire.</summary>
        public byte BufferedSlot;
        public int BufferExpire;

        /// <summary>Running combo: key slot + 1 (0 = none), next step to start, when that step began waiting.</summary>
        public byte ComboSlot;
        public byte ComboStep;
        public int ComboWaitStart;
        /// <summary>After the last step started: the tick the chain is over (its last action ends).</summary>
        public int ComboEnd;

        /// <summary>Held keys of the previous tick, for press edges.</summary>
        public uint PrevHeld;

        /// <summary>Hundredths. Spending is predicted; server-only gains (Retrieval) are state edits.</summary>
        public int Mana;

        /// <summary>Attack speed stacks (Hailstorm Flask): hand actions run faster until HasteEnd.</summary>
        public byte HasteStacks;
        public int HasteEnd;

        /// <summary>Invisible until this tick (Decoy Cloak). Any hand skill without Stealthy ends it.</summary>
        public int StealthEnd;

        public static ref SlotTimer Timer(ref AbilityState s, int i)
        {
            switch (i)
            {
                case 0: return ref s.T0;
                case 1: return ref s.T1;
                case 2: return ref s.T2;
                case 3: return ref s.T3;
                case 4: return ref s.T4;
                case 5: return ref s.T5;
                case 6: return ref s.T6;
                case 7: return ref s.T7;
                case 8: return ref s.T8;
                case 9: return ref s.T9;
                case 10: return ref s.T10;
                case 11: return ref s.T11;
                case 12: return ref s.T12;
                case 13: return ref s.T13;
                case 14: return ref s.T14;
                case 15: return ref s.T15;
                case 16: return ref s.T16;
                case 17: return ref s.T17;
                case 18: return ref s.T18;
                case 19: return ref s.T19;
                case 20: return ref s.T20;
                case 21: return ref s.T21;
                case 22: return ref s.T22;
                case 23: return ref s.T23;
                case 24: return ref s.T24;
                case 25: return ref s.T25;
                case 26: return ref s.T26;
                case 27: return ref s.T27;
                case 28: return ref s.T28;
                case 29: return ref s.T29;
                case 30: return ref s.T30;
                case 31: return ref s.T31;
                case 32: return ref s.T32;
                case 33: return ref s.T33;
                case 34: return ref s.T34;
                case 35: return ref s.T35;
                case 36: return ref s.T36;
                case 37: return ref s.T37;
                case 38: return ref s.T38;
                case 39: return ref s.T39;
                case 40: return ref s.T40;
                case 41: return ref s.T41;
                case 42: return ref s.T42;
                case 43: return ref s.T43;
                case 44: return ref s.T44;
                case 45: return ref s.T45;
                case 46: return ref s.T46;
                case 47: return ref s.T47;
                default: return ref s.T0;
            }
        }

        public readonly SlotTimer GetTimer(int i)
        {
            switch (i)
            {
                case 0: return T0;
                case 1: return T1;
                case 2: return T2;
                case 3: return T3;
                case 4: return T4;
                case 5: return T5;
                case 6: return T6;
                case 7: return T7;
                case 8: return T8;
                case 9: return T9;
                case 10: return T10;
                case 11: return T11;
                case 12: return T12;
                case 13: return T13;
                case 14: return T14;
                case 15: return T15;
                case 16: return T16;
                case 17: return T17;
                case 18: return T18;
                case 19: return T19;
                case 20: return T20;
                case 21: return T21;
                case 22: return T22;
                case 23: return T23;
                case 24: return T24;
                case 25: return T25;
                case 26: return T26;
                case 27: return T27;
                case 28: return T28;
                case 29: return T29;
                case 30: return T30;
                case 31: return T31;
                case 32: return T32;
                case 33: return T33;
                case 34: return T34;
                case 35: return T35;
                case 36: return T36;
                case 37: return T37;
                case 38: return T38;
                case 39: return T39;
                case 40: return T40;
                case 41: return T41;
                case 42: return T42;
                case 43: return T43;
                case 44: return T44;
                case 45: return T45;
                case 46: return T46;
                case 47: return T47;
                default: return default;
            }
        }

        public static ref HandTrack Track(ref AbilityState s, Hand hand)
        {
            if (hand == Hand.Off) return ref s.Off;
            return ref s.Main;
        }

        public readonly HandTrack GetTrack(Hand hand) => hand == Hand.Off ? Off : Main;
        public readonly bool HasAction => Main.Busy || Off.Busy;
        public readonly bool ComboRunning => ComboSlot != NoSlot;
        public readonly bool IsStealthed(int tick) => tick < StealthEnd;
    }

    [System.Flags]
    public enum ActionPhaseFlags : byte
    {
        None = 0,
        Delivered = 1 << 0,
        Hold = 1 << 1,
        Released = 1 << 2,
        NoCancel = 1 << 3,
        /// <summary>Off track mirroring a two-handed action on the main track (no events of its own).</summary>
        Linked = 1 << 4,
        /// <summary>Started by a combo step.</summary>
        Combo = 1 << 5,
    }

    public enum ActionPhase : byte { None, Windup, Active, Recovery }

    /// <summary>What the simulation reads from input for one tick. Bits are key slots.</summary>
    public struct AbilityInput
    {
        /// <summary>Slots pressed this tick (in addition to the edges of Held).</summary>
        public uint Pressed;
        /// <summary>Slots held this tick.</summary>
        public uint Held;
        public bool SwapPressed;
        public CasterConditions Conditions;

        public readonly bool IsPressed(int slot) => (Pressed & (1u << slot)) != 0;
        public readonly bool IsHeld(int slot) => (Held & (1u << slot)) != 0;
    }
}
