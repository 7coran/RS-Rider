namespace Sapien.Abilities
{
    /// <summary>
    /// The ability rules, as one deterministic step per 60 Hz tick.
    ///
    /// Called from the player's PredictionUpdate on the server and on the owning client (and from the
    /// offline driver). Same state + same input + same tick = same result and same events, so Netcode
    /// can roll back and replay it. No allocations, no Unity APIs, no floats in time.
    ///
    /// Order within a tick:
    ///  1. Mana regenerates, haste expires, charges come back.
    ///  2. Each hand's action advances (windup → Delivered → active/hold → recovery → Ended).
    ///  3. A held Movement/Instant ability (Levitate) ends if released.
    ///  4. A running combo starts its next step if it can.
    ///  5. The buffered press, then new presses, try to activate under the channel rules.
    ///
    /// Channel rules (design doc, "Combat model"):
    ///  * Movement: always allowed. Using one during a hand's recovery cancels that recovery
    ///    (dash-cancel), unless the action is NoCancel. Nothing ever roots the caster.
    ///  * Hand: each hand does one thing at a time; the main (right) and off (left) hand overlap.
    ///    A two-handed weapon makes every hand skill use both. With Relentless, recovery can be
    ///    cancelled straight into another skill on the same hand. Needing the other weapon set
    ///    swaps to it instantly (the animation covers it).
    ///  * Instant: always allowed; only its own charges.
    ///  * Combos: one key plays a player-made chain. Each step starts as soon as it is legal and the
    ///    step before it has been delivered. While a chain plays, other presses are refused, except
    ///    in the last <see cref="AbilityTime.InputBufferTicks"/> ticks of its final action, where the
    ///    normal input buffer applies.
    /// </summary>
    public static class AbilitySimulation
    {
        /// <summary>Attack speed per Haste stack, percent.</summary>
        public const int HastePercentPerStack = 8;
        public const int MaxHasteStacks = 5;

        public static void Step(ref AbilityState s, in AbilityLoadout loadout, in AbilityInput input, int tick,
            IAbilitySpecs specs, ref AbilityEvents ev)
        {
            // 1. resources
            if (s.Mana < loadout.ManaMax)
            {
                int m = s.Mana + loadout.ManaRegenPerTick;
                s.Mana = m > loadout.ManaMax ? loadout.ManaMax : m;
            }
            else if (s.Mana > loadout.ManaMax) s.Mana = loadout.ManaMax;
            if (s.HasteStacks != 0 && tick >= s.HasteEnd) s.HasteStacks = 0;

            for (int p = 0; p < AbilityLoadout.TimerCount; p++)
            {
                ref SlotTimer t = ref AbilityState.Timer(ref s, p);
                if (t.Spent == 0) continue;
                ushort id = loadout.AbilityAt(p);
                if (id == 0 || !specs.TryGetSpec(id, out AbilitySpec spec)) { t = default; continue; }
                Recharge(ref t, spec.CooldownTicks, tick);
            }

            // 2-3. running actions
            AdvanceTrack(ref s.Main, Hand.Main, in input, tick, ref ev, (s.Off.Flags & ActionPhaseFlags.Linked) != 0);
            MirrorLinked(ref s);
            AdvanceTrack(ref s.Off, Hand.Off, in input, tick, ref ev, false);
            AdvanceSustain(ref s, in input, tick, ref ev);

            // 5a. presses (edges of held keys, plus presses latched by the input layer)
            uint pressed = input.Pressed | (input.Held & ~s.PrevHeld);
            s.PrevHeld = input.Held;

            if ((input.Conditions & CasterConditions.Incapacitated) != 0)
            {
                for (int i = 0; i < AbilityLoadout.SlotCount; i++)
                    if ((pressed & (1u << i)) != 0)
                        ev.Add(AbilityEventType.Rejected, i, loadout.AbilityOnSlot(i), tick, RejectReason.Incapacitated);
                s.BufferedSlot = AbilityState.NoSlot;
                if (s.ComboRunning) EndCombo(ref s, tick, ref ev, RejectReason.Incapacitated);
                return;
            }

            // Quick Hands: a swap ends whatever the hands are only finishing.
            if (input.SwapPressed && (loadout.Rules & SimRules.SwapCancelsRecovery) != 0)
            {
                CancelRecovery(ref s, Hand.Main, tick, ref ev);
                CancelRecovery(ref s, Hand.Off, tick, ref ev);
            }
            if (input.SwapPressed && !s.HasAction) Swap(ref s, 1 - s.DrawnSet, tick, ref ev);

            // 4. combo
            AdvanceCombo(ref s, in loadout, in input, tick, specs, ref ev);

            // 5b. the remembered press
            if (s.BufferedSlot != AbilityState.NoSlot)
            {
                int slot = s.BufferedSlot - 1;
                if ((pressed & (1u << slot)) != 0)
                {
                    s.BufferedSlot = AbilityState.NoSlot; // pressed again: handled as a fresh press below
                }
                else if (tick > s.BufferExpire)
                {
                    RejectReason why = Evaluate(in s, in loadout, input.Conditions, loadout.AbilityOnSlot(slot), slot, tick,
                        specs, out _, out _, out _, out _);
                    s.BufferedSlot = AbilityState.NoSlot;
                    ev.Add(AbilityEventType.Rejected, slot, loadout.AbilityOnSlot(slot), tick,
                        why == RejectReason.None ? RejectReason.ChannelBusy : why);
                }
                else
                {
                    Attempt(ref s, in loadout, in input, slot, tick, specs, ref ev, fresh: false);
                }
            }

            // 5c. new presses
            if (pressed == 0) return;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++)
            {
                if ((pressed & (1u << i)) == 0) continue;
                if (loadout.IsCombo(i))
                {
                    if (s.ComboRunning) ev.Add(AbilityEventType.Rejected, i, 0, tick, RejectReason.ComboRunning);
                    else StartCombo(ref s, in loadout, in input, i, tick, specs, ref ev);
                    continue;
                }
                if (s.ComboRunning && !ComboAcceptsBuffer(in s, in loadout, tick))
                {
                    ev.Add(AbilityEventType.Rejected, i, loadout.AbilityOnSlot(i), tick, RejectReason.ComboRunning);
                    continue;
                }
                Attempt(ref s, in loadout, in input, i, tick, specs, ref ev, fresh: true);
            }
        }

        // ------------------------------------------------------------------ queries

        public static ActionPhase GetPhase(in HandTrack t, int tick)
        {
            if (!t.Busy) return ActionPhase.None;
            if (tick < t.Active) return ActionPhase.Windup;
            if (tick < t.Recovery) return ActionPhase.Active;
            if (tick < t.End) return ActionPhase.Recovery;
            return ActionPhase.None;
        }

        /// <summary>0..1 through the track's whole action (for animation).</summary>
        public static float Progress(in HandTrack t, int tick)
        {
            if (!t.Busy || t.End <= t.Start) return 0f;
            float f = (tick - t.Start) / (float)(t.End - t.Start);
            return f < 0f ? 0f : f > 1f ? 1f : f;
        }

        public static int ChargesReady(in AbilityState s, in AbilityLoadout l, ushort id, in AbilitySpec spec)
        {
            int p = l.TimerIndex(id);
            int spent = p < 0 ? 0 : s.GetTimer(p).Spent;
            return spent >= spec.MaxCharges ? 0 : spec.MaxCharges - spent;
        }

        /// <summary>0 = next charge ready (or full), 1 = just started recharging. For HUD sweeps.</summary>
        public static float RechargeFraction(in AbilityState s, in AbilityLoadout l, ushort id, in AbilitySpec spec, int tick)
        {
            int p = l.TimerIndex(id);
            if (p < 0) return 0f;
            SlotTimer t = s.GetTimer(p);
            if (t.Spent == 0 || spec.CooldownTicks <= 0) return 0f;
            int left = t.RechargeEnd - tick;
            if (left <= 0) return 0f;
            return left >= spec.CooldownTicks ? 1f : (float)left / spec.CooldownTicks;
        }

        public static int RechargeTicksLeft(in AbilityState s, in AbilityLoadout l, ushort id, int tick)
        {
            int p = l.TimerIndex(id);
            if (p < 0) return 0;
            SlotTimer t = s.GetTimer(p);
            if (t.Spent == 0) return 0;
            int left = t.RechargeEnd - tick;
            return left > 0 ? left : 0;
        }

        public static bool IsToggleOn(in AbilityState s, int slot) => (s.ToggleMask & (1u << slot)) != 0;

        /// <summary>Haste-scaled duration of a hand phase.</summary>
        public static int Scaled(int ticks, int hasteStacks) =>
            hasteStacks <= 0 || ticks <= 0 ? ticks : ticks * 100 / (100 + HastePercentPerStack * hasteStacks);

        // ------------------------------------------------------------------ server-side changes
        // Call these from server-only code (hits, pickups, buffs). They are ordinary state edits, so
        // they replicate to the owner and get rolled into its prediction like everything else.

        public static void AddMana(ref AbilityState s, in AbilityLoadout l, int hundredths)
        {
            long v = (long)s.Mana + hundredths;
            s.Mana = (int)(v < 0 ? 0 : v > l.ManaMax ? l.ManaMax : v);
        }

        /// <summary>Hailstorm: add a stack (capped) and refresh the timer.</summary>
        public static void AddHaste(ref AbilityState s, int stacks, int endTick)
        {
            int n = s.HasteStacks + stacks;
            s.HasteStacks = (byte)(n < 0 ? 0 : n > MaxHasteStacks ? MaxHasteStacks : n);
            if (endTick > s.HasteEnd) s.HasteEnd = endTick;
        }

        public static void RefreshHaste(ref AbilityState s, int endTick)
        {
            if (s.HasteStacks > 0 && endTick > s.HasteEnd) s.HasteEnd = endTick;
        }

        /// <summary>All charges of an ability back now.</summary>
        public static void ResetCooldown(ref AbilityState s, in AbilityLoadout l, ushort id)
        {
            int p = l.TimerIndex(id);
            if (p >= 0) AbilityState.Timer(ref s, p) = default;
        }

        public static void ReduceCooldown(ref AbilityState s, in AbilityLoadout l, ushort id, int ticks)
        {
            int p = l.TimerIndex(id);
            if (p < 0) return;
            ref SlotTimer t = ref AbilityState.Timer(ref s, p);
            if (t.Spent > 0) t.RechargeEnd -= ticks;
        }

        public static void RefundCharge(ref AbilityState s, in AbilityLoadout l, ushort id)
        {
            int p = l.TimerIndex(id);
            if (p < 0) return;
            ref SlotTimer t = ref AbilityState.Timer(ref s, p);
            if (t.Spent > 0) t.Spent--;
        }

        /// <summary>Stagger, stun, Counterspell: stop both hands, any held ability and any combo.</summary>
        public static void Interrupt(ref AbilityState s, int tick, ref AbilityEvents ev)
        {
            CancelTrack(ref s, Hand.Main, tick, ref ev);
            CancelTrack(ref s, Hand.Off, tick, ref ev);
            if (s.SustainSlot != AbilityState.NoSlot)
            {
                ev.Add(AbilityEventType.SustainEnded, s.SustainSlot - 1, s.SustainAbility, tick);
                s.SustainSlot = AbilityState.NoSlot;
            }
            s.BufferedSlot = AbilityState.NoSlot;
            if (s.ComboRunning) EndCombo(ref s, tick, ref ev, RejectReason.Incapacitated);
        }

        /// <summary>After a loadout change (out of combat only): everything fresh, mana kept.</summary>
        public static void ResetForLoadout(ref AbilityState s, in AbilityLoadout l)
        {
            int mana = s.Mana;
            byte set = s.DrawnSet;
            s = default;
            s.Mana = mana > l.ManaMax ? l.ManaMax : mana;
            s.DrawnSet = set;
        }

        // ------------------------------------------------------------------ internals

        static void Recharge(ref SlotTimer t, int cooldown, int tick)
        {
            if (cooldown <= 0) { t = default; return; }
            while (t.Spent > 0 && tick >= t.RechargeEnd)
            {
                t.Spent--;
                if (t.Spent > 0) t.RechargeEnd += cooldown;
            }
        }

        static void AdvanceTrack(ref HandTrack t, Hand hand, in AbilityInput input, int tick, ref AbilityEvents ev, bool both)
        {
            if (!t.Busy || (t.Flags & ActionPhaseFlags.Linked) != 0) return;
            int slot = t.SlotIndex;

            if ((t.Flags & ActionPhaseFlags.Delivered) == 0 && tick >= t.Active)
            {
                t.Flags |= ActionPhaseFlags.Delivered;
                ev.Add(AbilityEventType.Delivered, slot, t.Ability, tick, RejectReason.None, hand, both);
            }

            if ((t.Flags & (ActionPhaseFlags.Hold | ActionPhaseFlags.Released)) == ActionPhaseFlags.Hold && tick >= t.Active)
            {
                bool limit = tick >= t.Recovery;
                if (limit || !input.IsHeld(slot))
                {
                    if (!limit)
                    {
                        int recovery = t.End - t.Recovery;
                        t.Recovery = tick;
                        t.End = tick + recovery;
                    }
                    t.Flags |= ActionPhaseFlags.Released;
                    ev.Add(AbilityEventType.Released, slot, t.Ability, tick, RejectReason.None, hand, both);
                }
            }

            if (tick >= t.End)
            {
                ev.Add(AbilityEventType.Ended, slot, t.Ability, tick, RejectReason.None, hand, both);
                t = default;
            }
        }

        /// <summary>The off track of a two-handed action follows the main track's timing.</summary>
        static void MirrorLinked(ref AbilityState s)
        {
            if ((s.Off.Flags & ActionPhaseFlags.Linked) == 0) return;
            if (!s.Main.Busy || s.Main.Ability != s.Off.Ability || s.Main.Start != s.Off.Start) { s.Off = default; return; }
            HandTrack m = s.Main;
            m.Flags |= ActionPhaseFlags.Linked;
            s.Off = m;
        }

        static void AdvanceSustain(ref AbilityState s, in AbilityInput input, int tick, ref AbilityEvents ev)
        {
            if (s.SustainSlot == AbilityState.NoSlot) return;
            int slot = s.SustainSlot - 1;
            if (tick > s.SustainEnd || !input.IsHeld(slot))
            {
                ev.Add(AbilityEventType.SustainEnded, slot, s.SustainAbility, tick);
                s.SustainSlot = AbilityState.NoSlot;
            }
        }

        // ---------------- combos ----------------

        static void StartCombo(ref AbilityState s, in AbilityLoadout l, in AbilityInput input, int slot, int tick,
            IAbilitySpecs specs, ref AbilityEvents ev)
        {
            int c = l.ComboOf(slot);
            if (l.ComboLength(c) == 0)
            {
                ev.Add(AbilityEventType.Rejected, slot, 0, tick, RejectReason.EmptySlot);
                return;
            }
            if (s.BufferedSlot != AbilityState.NoSlot)
            {
                // The chain replaces whatever press was waiting.
                ev.Add(AbilityEventType.Rejected, s.BufferedSlot - 1, l.AbilityOnSlot(s.BufferedSlot - 1), tick, RejectReason.ComboRunning);
                s.BufferedSlot = AbilityState.NoSlot;
            }
            s.ComboSlot = (byte)(slot + 1);
            s.ComboStep = 0;
            s.ComboWaitStart = tick;
            s.ComboEnd = 0;
            ev.Add(AbilityEventType.ComboStarted, slot, 0, tick);
            AdvanceCombo(ref s, in l, in input, tick, specs, ref ev);
        }

        static void AdvanceCombo(ref AbilityState s, in AbilityLoadout l, in AbilityInput input, int tick,
            IAbilitySpecs specs, ref AbilityEvents ev)
        {
            if (!s.ComboRunning) return;
            int key = s.ComboSlot - 1;
            int c = l.ComboOf(key);
            int len = c < 0 ? 0 : l.ComboLength(c);
            if (len == 0) { EndCombo(ref s, tick, ref ev, RejectReason.EmptySlot); return; }

            // Start as many steps as are ready this tick (a dash delivers at once, so the swing after it
            // can start on the same tick).
            for (int guard = 0; guard < AbilityLoadout.ComboSteps && s.ComboStep < len; guard++)
            {
                if (ComboStepPending(in s)) return; // the previous step hasn't been delivered yet
                ushort id = l.GetComboStep(c, s.ComboStep);
                RejectReason why = Evaluate(in s, in l, input.Conditions, id, key, tick, specs,
                    out AbilitySpec spec, out int swapTo, out Hand hand, out bool both);
                if (why == RejectReason.None)
                {
                    if (swapTo >= 0) Swap(ref s, swapTo, tick, ref ev);
                    Commit(ref s, in l, in spec, key, tick, hand, both, combo: true, ref ev);
                    s.ComboStep++;
                    s.ComboWaitStart = tick;
                    continue;
                }
                if (IsTransient(why) && tick - s.ComboWaitStart <= AbilityTime.ComboStepTimeoutTicks) return;
                ev.Add(AbilityEventType.Rejected, key, id, tick, why);
                EndCombo(ref s, tick, ref ev, why);
                return;
            }

            if (s.ComboStep >= len)
            {
                int end = ComboActionEnd(in s);
                s.ComboEnd = end;
                if (end <= tick) EndCombo(ref s, tick, ref ev, RejectReason.None);
            }
        }

        /// <summary>A combo-started hand action is still winding up.</summary>
        static bool ComboStepPending(in AbilityState s) =>
            (s.Main.Busy && (s.Main.Flags & (ActionPhaseFlags.Combo | ActionPhaseFlags.Delivered)) == ActionPhaseFlags.Combo) ||
            (s.Off.Busy && (s.Off.Flags & (ActionPhaseFlags.Combo | ActionPhaseFlags.Delivered | ActionPhaseFlags.Linked)) == ActionPhaseFlags.Combo);

        /// <summary>Latest end tick of the hand actions the combo started (0 if none are running).</summary>
        static int ComboActionEnd(in AbilityState s)
        {
            int end = 0;
            if (s.Main.Busy && (s.Main.Flags & ActionPhaseFlags.Combo) != 0 && s.Main.End > end) end = s.Main.End;
            if (s.Off.Busy && (s.Off.Flags & ActionPhaseFlags.Combo) != 0 && s.Off.End > end) end = s.Off.End;
            return end;
        }

        static bool ComboAcceptsBuffer(in AbilityState s, in AbilityLoadout l, int tick)
        {
            int c = l.ComboOf(s.ComboSlot - 1);
            if (c < 0 || s.ComboStep < l.ComboLength(c)) return false;
            return ComboActionEnd(in s) - tick <= AbilityTime.InputBufferTicks;
        }

        static void EndCombo(ref AbilityState s, int tick, ref AbilityEvents ev, RejectReason why)
        {
            ev.Add(AbilityEventType.ComboEnded, s.ComboSlot - 1, 0, tick, why);
            s.ComboSlot = AbilityState.NoSlot;
            s.ComboStep = 0;
        }

        // ---------------- single presses ----------------

        static void Attempt(ref AbilityState s, in AbilityLoadout l, in AbilityInput input, int slot, int tick,
            IAbilitySpecs specs, ref AbilityEvents ev, bool fresh)
        {
            ushort id = l.AbilityOnSlot(slot);
            RejectReason why = Evaluate(in s, in l, input.Conditions, id, slot, tick, specs,
                out AbilitySpec spec, out int swapTo, out Hand hand, out bool both);

            if (why == RejectReason.None)
            {
                if (s.BufferedSlot == slot + 1) s.BufferedSlot = AbilityState.NoSlot;
                if (swapTo >= 0) Swap(ref s, swapTo, tick, ref ev);
                Commit(ref s, in l, in spec, slot, tick, hand, both, combo: false, ref ev);
                return;
            }

            if (IsTransient(why))
            {
                if (fresh || s.BufferedSlot != slot + 1)
                {
                    DropOtherBuffered(ref s, in l, in input, slot, tick, specs, ref ev);
                    s.BufferedSlot = (byte)(slot + 1);
                    s.BufferExpire = tick + AbilityTime.InputBufferTicks;
                }
                return;
            }

            if (s.BufferedSlot == slot + 1) s.BufferedSlot = AbilityState.NoSlot;
            ev.Add(AbilityEventType.Rejected, slot, id, tick, why);
        }

        /// <summary>Only one press is remembered: a newer press replaces the older one, which is rejected visibly.</summary>
        static void DropOtherBuffered(ref AbilityState s, in AbilityLoadout l, in AbilityInput input, int slot,
            int tick, IAbilitySpecs specs, ref AbilityEvents ev)
        {
            if (s.BufferedSlot == AbilityState.NoSlot || s.BufferedSlot == slot + 1) return;
            int old = s.BufferedSlot - 1;
            s.BufferedSlot = AbilityState.NoSlot;
            ushort oldId = l.AbilityOnSlot(old);
            RejectReason why = Evaluate(in s, in l, input.Conditions, oldId, old, tick, specs, out _, out _, out _, out _);
            ev.Add(AbilityEventType.Rejected, old, oldId, tick, why == RejectReason.None ? RejectReason.ChannelBusy : why);
        }

        static bool IsTransient(RejectReason r) =>
            r == RejectReason.Cooldown || r == RejectReason.ChannelBusy || r == RejectReason.Condition;

        /// <summary>
        /// Can this ability start now? swapTo &gt;= 0 means "yes, with that weapon set drawn" (instant).
        /// hand/both say which hand track(s) it would use. Reads only; never changes state.
        /// </summary>
        static RejectReason Evaluate(in AbilityState s, in AbilityLoadout l, CasterConditions cond, ushort id, int slot,
            int tick, IAbilitySpecs specs, out AbilitySpec spec, out int swapTo, out Hand hand, out bool both)
        {
            swapTo = -1;
            hand = Hand.Main;
            both = false;
            spec = default;
            if (id == 0 || !specs.TryGetSpec(id, out spec)) return RejectReason.EmptySlot;
            if (spec.Kind == AbilityKind.Passive) return RejectReason.NotActivatable;
            if ((cond & CasterConditions.Incapacitated) != 0) return RejectReason.Incapacitated;
            if (l.Level < spec.RequiredLevel) return RejectReason.LevelTooLow;

            // Turning a toggle off is always allowed.
            if (spec.Kind == AbilityKind.Toggle && IsToggleOn(in s, slot)) return RejectReason.None;

            int p = l.TimerIndex(id);
            if (p >= 0 && s.GetTimer(p).Spent >= spec.MaxCharges) return RejectReason.Cooldown;
            if (s.Mana < spec.ManaCost) return RejectReason.NoMana;
            if (spec.Has(AbilityFlags.AirborneOnly) && (cond & CasterConditions.Airborne) == 0) return RejectReason.Condition;
            if (spec.Has(AbilityFlags.NeedsMinion) && (cond & CasterConditions.HasMinion) == 0) return RejectReason.Condition;

            if (spec.Channel != ActionChannel.Hand) return RejectReason.None;

            int set = s.DrawnSet;
            if (spec.Requires != WeaponFamily.None && (l.Families(set) & spec.Requires) == 0)
            {
                int other = 1 - set;
                if ((l.Families(other) & spec.Requires) == 0) return RejectReason.NoWeapon;
                if (s.HasAction) return RejectReason.ChannelBusy; // can't swap weapons mid-swing
                swapTo = other;
                set = other;
            }

            hand = spec.Hand;
            both = spec.Has(AbilityFlags.BothHands) || l.HasTwoHander(set);
            bool relentless = (l.Rules & SimRules.RecoveryCancelIntoWeapon) != 0;
            // A gun's rounds come from its own trigger: its Attack is only the pose, and gives way to any other skill.
            bool trigger = id != SkillCatalog.Attack && WeaponCatalog.Family(l.MainWeapon(set)) == WeaponFamily.Gun;
            if (both)
            {
                if (!Free(in s.Main, relentless, trigger, tick) || !Free(in s.Off, relentless, trigger, tick)) return RejectReason.ChannelBusy;
            }
            else if (!Free(s.GetTrack(hand), relentless, trigger, tick)) return RejectReason.ChannelBusy;
            return RejectReason.None;
        }

        static bool Free(in HandTrack t, bool relentless, bool trigger, int tick) =>
            !t.Busy || (trigger && t.Ability == SkillCatalog.Attack) || (relentless && (t.Flags & ActionPhaseFlags.NoCancel) == 0 && GetPhase(in t, tick) == ActionPhase.Recovery);

        static void Commit(ref AbilityState s, in AbilityLoadout l, in AbilitySpec spec, int slot, int tick, Hand hand,
            bool both, bool combo, ref AbilityEvents ev)
        {
            if (spec.Kind == AbilityKind.Toggle && IsToggleOn(in s, slot))
            {
                s.ToggleMask &= ~(1u << slot);
                ev.Add(AbilityEventType.ToggledOff, slot, spec.Id, tick);
                return;
            }

            int p = l.TimerIndex(spec.Id);
            if (p >= 0 && spec.CooldownTicks > 0)
            {
                ref SlotTimer t = ref AbilityState.Timer(ref s, p);
                if (t.Spent == 0) t.RechargeEnd = tick + spec.CooldownTicks;
                t.Spent++;
            }
            s.Mana -= spec.ManaCost;
            if (!spec.Has(AbilityFlags.Stealthy) && spec.Channel == ActionChannel.Hand && s.StealthEnd > tick) s.StealthEnd = tick;

            bool handAction = spec.Channel == ActionChannel.Hand && spec.Kind != AbilityKind.Toggle;
            ev.Add(AbilityEventType.Started, slot, spec.Id, tick, RejectReason.None, hand, handAction && both);

            if (spec.Kind == AbilityKind.Toggle)
            {
                s.ToggleMask |= 1u << slot;
                ev.Add(AbilityEventType.ToggledOn, slot, spec.Id, tick);
                return;
            }

            if (!handAction)
            {
                if (spec.Channel == ActionChannel.Movement)
                {
                    // Dash-cancel: movement cuts the recovery of whatever the hands are doing.
                    CancelRecovery(ref s, Hand.Main, tick, ref ev);
                    CancelRecovery(ref s, Hand.Off, tick, ref ev);
                }
                ev.Add(AbilityEventType.Delivered, slot, spec.Id, tick, RejectReason.None, hand);
                if (spec.Has(AbilityFlags.Hold))
                {
                    if (s.SustainSlot != AbilityState.NoSlot)
                        ev.Add(AbilityEventType.SustainEnded, s.SustainSlot - 1, s.SustainAbility, tick);
                    s.SustainSlot = (byte)(slot + 1);
                    s.SustainAbility = spec.Id;
                    s.SustainEnd = tick + spec.HoldMaxTicks;
                }
                return;
            }

            // Relentless: whatever was recovering on the hands this needs is cancelled into it.
            if (both)
            {
                CancelTrack(ref s, Hand.Main, tick, ref ev);
                CancelTrack(ref s, Hand.Off, tick, ref ev);
            }
            else CancelTrack(ref s, hand, tick, ref ev);

            bool hold = spec.Has(AbilityFlags.Hold) && spec.HoldMaxTicks > 0;
            int haste = s.HasteStacks;
            bool swing = spec.Id == SkillCatalog.Attack && WeaponCatalog.IsMelee(l.WeaponFor(s.DrawnSet, hand));
            var a = new HandTrack
            {
                Slot = (byte)(slot + 1),
                Ability = spec.Id,
                Start = tick,
                Active = tick + Scaled(swing ? WeaponCatalog.SwingWindupTicks : spec.WindupTicks, haste),
            };
            a.Recovery = a.Active + (hold ? spec.HoldMaxTicks : Scaled(swing ? WeaponCatalog.SwingActiveTicks : spec.ActiveTicks, haste));
            a.End = a.Recovery + Scaled(swing ? WeaponCatalog.SwingRecoveryTicks : spec.RecoveryTicks, haste);
            if (spec.Has(AbilityFlags.NoCancel)) a.Flags |= ActionPhaseFlags.NoCancel;
            if (hold) a.Flags |= ActionPhaseFlags.Hold;
            if (combo) a.Flags |= ActionPhaseFlags.Combo;
            if (a.Active == tick)
            {
                a.Flags |= ActionPhaseFlags.Delivered;
                ev.Add(AbilityEventType.Delivered, slot, spec.Id, tick, RejectReason.None, hand, both);
            }

            if (both)
            {
                s.Main = a;
                a.Flags |= ActionPhaseFlags.Linked;
                s.Off = a;
            }
            else AbilityState.Track(ref s, hand) = a;
        }

        static void CancelRecovery(ref AbilityState s, Hand hand, int tick, ref AbilityEvents ev)
        {
            ref HandTrack t = ref AbilityState.Track(ref s, hand);
            if (!t.Busy || (t.Flags & ActionPhaseFlags.NoCancel) != 0 || GetPhase(in t, tick) != ActionPhase.Recovery) return;
            CancelTrack(ref s, hand, tick, ref ev);
        }

        static void CancelTrack(ref AbilityState s, Hand hand, int tick, ref AbilityEvents ev)
        {
            ref HandTrack t = ref AbilityState.Track(ref s, hand);
            if (!t.Busy) return;
            bool linked = (t.Flags & ActionPhaseFlags.Linked) != 0;
            if (hand == Hand.Off && linked)
            {
                if (s.Main.Busy) ev.Add(AbilityEventType.Cancelled, s.Main.SlotIndex, s.Main.Ability, tick, RejectReason.None, Hand.Main, true);
                s.Main = default;
                s.Off = default;
                return;
            }
            bool bothHands = hand == Hand.Main && (s.Off.Flags & ActionPhaseFlags.Linked) != 0;
            ev.Add(AbilityEventType.Cancelled, t.SlotIndex, t.Ability, tick, RejectReason.None, hand, bothHands);
            t = default;
            if (bothHands) s.Off = default; // both hands go together
        }

        static void Swap(ref AbilityState s, int set, int tick, ref AbilityEvents ev)
        {
            if (set == s.DrawnSet || set < 0 || set >= AbilityLoadout.WeaponSets) return;
            s.DrawnSet = (byte)set;
            ev.Add(AbilityEventType.SwapCompleted, set, 0, tick);
        }
    }
}
