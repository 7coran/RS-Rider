namespace Sapien.Abilities
{
    public enum AbilityEventType : byte
    {
        /// <summary>Accepted: charge spent, animation should start.</summary>
        Started,
        /// <summary>The active moment: spawn the projectile, trace the ray, apply the dash. Fires once per activation.</summary>
        Delivered,
        /// <summary>A Hold ability was released (or hit its limit): recovery begins.</summary>
        Released,
        /// <summary>A hand action finished normally.</summary>
        Ended,
        /// <summary>A hand action was cut short (dash-cancel, Relentless, interrupt).</summary>
        Cancelled,
        /// <summary>A press that could not be used. Reason says why (for UI feedback).</summary>
        Rejected,
        /// <summary>The other weapon set is now in hand (instant; Slot = the new set).</summary>
        SwapCompleted,
        ToggledOn,
        ToggledOff,
        /// <summary>A held Movement/Instant ability (Levitate) ended.</summary>
        SustainEnded,
        /// <summary>A combo key started its chain (Slot = the key).</summary>
        ComboStarted,
        /// <summary>The chain is over: every step started and finished, or a step gave up (Reason).</summary>
        ComboEnded,
    }

    public enum RejectReason : byte
    {
        None,
        EmptySlot,
        NotActivatable,
        Cooldown,
        ChannelBusy,
        NoWeapon,
        NoMana,
        Condition,
        Incapacitated,
        /// <summary>The character's level is below the skill's.</summary>
        LevelTooLow,
        /// <summary>A combo is playing; presses wait until its last step (then the normal buffer applies).</summary>
        ComboRunning,
    }

    public struct AbilityEvent
    {
        public AbilityEventType Type;
        public byte Slot;
        public ushort AbilityId;
        public RejectReason Reason;
        public int Tick;
        /// <summary>For hand actions: the hand it runs on, and whether it uses both.</summary>
        public Hand Hand;
        public bool BothHands;

        public override string ToString() =>
            Reason == RejectReason.None
                ? $"{Tick}:{Type} slot {Slot} id {AbilityId}"
                : $"{Tick}:{Type} slot {Slot} id {AbilityId} ({Reason})";
    }

    /// <summary>
    /// Events produced by one simulation step. Fixed capacity, no allocations.
    /// The simulation produces the same events every time a tick is replayed; the caller decides
    /// whether to act on them (only on the first full prediction of a tick, or always on the server).
    /// </summary>
    public struct AbilityEvents
    {
        public const int Capacity = 16;

        AbilityEvent _e0, _e1, _e2, _e3, _e4, _e5, _e6, _e7, _e8, _e9, _e10, _e11, _e12, _e13, _e14, _e15;
        public int Count;
        /// <summary>Events that did not fit. Should stay 0; a test asserts it.</summary>
        public int Dropped;

        public void Clear()
        {
            Count = 0;
            Dropped = 0;
        }

        public void Add(AbilityEventType type, int slot, ushort id, int tick, RejectReason reason = RejectReason.None,
            Hand hand = Hand.Main, bool bothHands = false)
        {
            var e = new AbilityEvent
            {
                Type = type, Slot = (byte)slot, AbilityId = id, Tick = tick, Reason = reason, Hand = hand, BothHands = bothHands,
            };
            switch (Count)
            {
                case 0: _e0 = e; break;
                case 1: _e1 = e; break;
                case 2: _e2 = e; break;
                case 3: _e3 = e; break;
                case 4: _e4 = e; break;
                case 5: _e5 = e; break;
                case 6: _e6 = e; break;
                case 7: _e7 = e; break;
                case 8: _e8 = e; break;
                case 9: _e9 = e; break;
                case 10: _e10 = e; break;
                case 11: _e11 = e; break;
                case 12: _e12 = e; break;
                case 13: _e13 = e; break;
                case 14: _e14 = e; break;
                case 15: _e15 = e; break;
                default: Dropped++; return;
            }
            Count++;
        }

        public readonly AbilityEvent this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return _e0;
                    case 1: return _e1;
                    case 2: return _e2;
                    case 3: return _e3;
                    case 4: return _e4;
                    case 5: return _e5;
                    case 6: return _e6;
                    case 7: return _e7;
                    case 8: return _e8;
                    case 9: return _e9;
                    case 10: return _e10;
                    case 11: return _e11;
                    case 12: return _e12;
                    case 13: return _e13;
                    case 14: return _e14;
                    case 15: return _e15;
                    default: return default;
                }
            }
        }
    }
}
