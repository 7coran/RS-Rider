namespace Sapien.Loot
{
    /// <summary>Small seeded generator (splitmix64): the same seed always gives the same loot, so rolls can be tested.</summary>
    public struct LootRng
    {
        ulong _state;

        public LootRng(ulong seed) { _state = seed; }

        public ulong Next()
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>0 (included) to 1 (excluded).</summary>
        public float Unit() => (Next() >> 40) * (1f / (1 << 24));
        public bool Chance(float p) => Unit() < p;
        /// <summary>0 to n - 1.</summary>
        public int Below(int n) => n <= 1 ? 0 : (int)(Next() % (ulong)n);
    }
}
