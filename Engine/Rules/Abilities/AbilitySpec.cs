namespace Sapien.Abilities
{
    /// <summary>
    /// Ticks per second of the gameplay simulation (NETWORKING.md: 60 Hz server tick).
    /// Every timer in the ability system is an end tick (int), never a decremented float,
    /// so rollback and replay are exact.
    /// </summary>
    public static class AbilityTime
    {
        public const int TickRate = 60;
        public const float TickSeconds = 1f / TickRate;

        /// <summary>A press is remembered this long and fires on the first tick it becomes legal (~150 ms).</summary>
        public const int InputBufferTicks = 9;

        /// <summary>A combo step that can't start for this long gives up (the chain stops).</summary>
        public const int ComboStepTimeoutTicks = 60;

        public static int ToTicks(float seconds) =>
            seconds <= 0f ? 0 : (int)(seconds * TickRate + 0.5f);

        public static float ToSeconds(int ticks) => ticks * TickSeconds;
    }

    /// <summary>Mana is stored in hundredths so regeneration per tick stays an integer.</summary>
    public static class Mana
    {
        public const int Scale = 100;
        public const int DefaultMax = 100 * Scale;
        /// <summary>Hundredths per tick: 14 × 60 = 8.4 mana per second.</summary>
        public const int DefaultRegenPerTick = 14;

        public static int FromPoints(float points) => points <= 0f ? 0 : (int)(points * Scale + 0.5f);
        public static float ToPoints(int hundredths) => hundredths / (float)Scale;
    }

    /// <summary>
    /// Everything the tick simulation needs to know about one ability, in ticks.
    /// Baked from an AbilityDefinition (Unity) or from the skill catalog (tests).
    /// Blittable and immutable: safe to hold in arrays and read from jobs.
    /// </summary>
    public readonly struct AbilitySpec
    {
        public readonly ushort Id;
        public readonly AbilityKind Kind;
        public readonly ActionChannel Channel;
        public readonly Hand Hand;
        public readonly AbilityFlags Flags;
        /// <summary>Weapon the drawn set must have. None = works with any weapon (almost everything).</summary>
        public readonly WeaponFamily Requires;
        public readonly int WindupTicks;
        public readonly int ActiveTicks;
        public readonly int RecoveryTicks;
        /// <summary>For Hold abilities: the longest the active phase can be held.</summary>
        public readonly int HoldMaxTicks;
        /// <summary>Time for one charge to come back. 0 = no cooldown.</summary>
        public readonly int CooldownTicks;
        public readonly byte MaxCharges;
        /// <summary>Hundredths of a mana point (see <see cref="Mana"/>).</summary>
        public readonly int ManaCost;
        /// <summary>Character level the skill becomes usable at.</summary>
        public readonly byte RequiredLevel;

        public AbilitySpec(ushort id, AbilityKind kind, ActionChannel channel, Hand hand, AbilityFlags flags,
            WeaponFamily requires, int windupTicks, int activeTicks, int recoveryTicks, int holdMaxTicks,
            int cooldownTicks, byte maxCharges, int manaCost, byte requiredLevel = 1)
        {
            Id = id;
            Kind = kind;
            Channel = channel;
            Hand = hand;
            Flags = flags;
            Requires = requires;
            WindupTicks = windupTicks < 0 ? 0 : windupTicks;
            ActiveTicks = activeTicks < 1 ? 1 : activeTicks;
            RecoveryTicks = recoveryTicks < 0 ? 0 : recoveryTicks;
            HoldMaxTicks = holdMaxTicks < 0 ? 0 : holdMaxTicks;
            CooldownTicks = cooldownTicks < 0 ? 0 : cooldownTicks;
            MaxCharges = maxCharges < 1 ? (byte)1 : maxCharges;
            ManaCost = manaCost < 0 ? 0 : manaCost;
            RequiredLevel = requiredLevel < 1 ? (byte)1 : requiredLevel;
        }

        public bool Has(AbilityFlags f) => (Flags & f) != 0;
        public bool IsValid => Id != 0;
        public int TotalTicks => WindupTicks + ActiveTicks + RecoveryTicks;
    }

    /// <summary>Lookup from ability id to spec. Implemented by the AbilityCatalog asset and by tests.</summary>
    public interface IAbilitySpecs
    {
        bool TryGetSpec(ushort id, out AbilitySpec spec);
    }
}
