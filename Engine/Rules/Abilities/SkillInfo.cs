namespace Sapien.Abilities
{
    /// <summary>
    /// Design-time description of one skill: what the catalog says before anyone tunes it.
    /// The id encodes where the skill sits: (class + 1) * 100 + column * 10 + tier.
    /// Example: 101 = Archer, Movement, tier I. 634 = Summoner, Utility, tier IV.
    /// Ids 1-99 are class-less basics (Dash, Attack).
    ///
    /// Descriptions use weapon tokens ({shot}, {shots}, {weapon}; see <see cref="SkillText"/>), so they
    /// read in the words of whatever is equipped.
    /// </summary>
    public sealed class SkillInfo
    {
        public ushort Id;
        public string Name;
        public string Description;
        public AbilityKind Kind;
        public ActionChannel Channel;
        public Hand Hand;
        public AbilityFlags Flags;
        public WeaponFamily Requires;
        public Delivery Delivery;
        public TargetMode Target;
        public float WindupSeconds, ActiveSeconds, RecoverySeconds, HoldMaxSeconds, CooldownSeconds;
        public byte Charges = 1;
        /// <summary>Mana points.</summary>
        public float ManaCost;
        /// <summary>0 = from the tier (see <see cref="TierRules"/>).</summary>
        public byte LevelOverride;

        public bool IsBasic => Id < 100;
        public SkillClass Class => (SkillClass)(Id / 100 - 1);
        public SkillColumn Column => (SkillColumn)(Id / 10 % 10);
        /// <summary>1-4, or 0 for basics.</summary>
        public int Tier => IsBasic ? 0 : Id % 10;
        public int RequiredLevel => LevelOverride > 0 ? LevelOverride : TierRules.RequiredLevel(Tier);

        public static ushort MakeId(SkillClass c, SkillColumn col, int tier) =>
            (ushort)(((int)c + 1) * 100 + (int)col * 10 + tier);

        public AbilitySpec ToSpec() => new AbilitySpec(
            Id, Kind, Channel, Hand, Flags, Requires,
            AbilityTime.ToTicks(WindupSeconds), AbilityTime.ToTicks(ActiveSeconds), AbilityTime.ToTicks(RecoverySeconds),
            AbilityTime.ToTicks(HoldMaxSeconds), AbilityTime.ToTicks(CooldownSeconds), Charges, Sapien.Abilities.Mana.FromPoints(ManaCost),
            (byte)RequiredLevel);

        public override string ToString() => $"{Id} {Name}";
    }
}
