namespace Sapien.Abilities
{
    /// <summary>
    /// Flat id → spec array. O(1), no hashing, no allocations after construction.
    /// Ids are below 1000 by construction (see SkillInfo), so a 1000-entry array is ~40 KB.
    /// </summary>
    public sealed class SpecTable : IAbilitySpecs
    {
        public const int MaxId = 1000;
        readonly AbilitySpec[] _specs = new AbilitySpec[MaxId];

        public void Set(in AbilitySpec spec)
        {
            if (spec.Id == 0 || spec.Id >= MaxId) throw new System.ArgumentOutOfRangeException(nameof(spec), $"ability id {spec.Id}");
            _specs[spec.Id] = spec;
        }

        public bool TryGetSpec(ushort id, out AbilitySpec spec)
        {
            if (id >= MaxId) { spec = default; return false; }
            spec = _specs[id];
            return spec.Id != 0;
        }

        /// <summary>Specs straight from the code catalog (tests, and the fallback before assets exist).</summary>
        public static SpecTable FromCatalog()
        {
            var t = new SpecTable();
            foreach (SkillInfo s in SkillCatalog.All) t.Set(s.ToSpec());
            return t;
        }
    }
}
