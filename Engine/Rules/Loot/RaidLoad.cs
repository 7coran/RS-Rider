using System;

namespace Sapien.Loot
{
    /// <summary>
    /// How loud somebody is in an extraction dungeon: a full pack rattles, and a long sprint leaves them
    /// breathing hard. Neither ever changes how a player moves. Both are trials, off unless the zone turns
    /// them on (RaidZone.weightNoise, RaidZone.breathNoise).
    /// </summary>
    public static class RaidLoad
    {
        /// <summary>Times the usual distance a step carries: with nothing on, and with as much as anybody carries.</summary>
        public const float Quietest = 0.8f, Loudest = 1.5f;
        /// <summary>Load at which it gets no louder. About a large pack full of kit.</summary>
        public const float FullLoad = 48f;
        /// <summary>Added when out of breath, the seconds of sprinting until then, and the seconds to get it back.</summary>
        public const float BreathAdds = 0.35f, BreathSeconds = 12f, RestSeconds = 6f;

        /// <summary>What a thing weighs: its cells, times how solid it is.</summary>
        public static float Weight(in Item it)
        {
            if (it.IsEmpty) return 0f;
            ref readonly var d = ref ItemCatalog.Get(in it);
            float solid = d.Type switch
            {
                ItemType.Armour => 1.5f, ItemType.Weapon => 1.2f, ItemType.Relic => 1f, ItemType.Core => 1f,
                ItemType.Medicine => 0.5f, ItemType.Pack => 0.25f, _ => 0.2f,
            };
            return d.Wide * d.High * solid;
        }

        public static float Weight<T>(in T slots) where T : struct, IItemSlots
        {
            float sum = 0f;
            for (int i = 0; i < slots.Length; i++) sum += Weight(slots.Get(i));
            return sum;
        }

        /// <summary>Worn things sit tight: they count half.</summary>
        public static float Load<TKit, TPack>(in TKit kit, in TPack pack) where TKit : struct, IItemSlots where TPack : struct, IItemSlots =>
            0.5f * Weight(in kit) + Weight(in pack);

        public static float Loudness(float load, float breath) =>
            Quietest + (Loudest - Quietest) * Math.Clamp(load / FullLoad, 0f, 1f) + BreathAdds * Math.Clamp(breath, 0f, 1f);

        /// <summary>Breath spent (0 to 1) after so many seconds more of sprinting or not.</summary>
        public static float Breathe(float spent, bool sprinting, float seconds) =>
            Math.Clamp(spent + (sprinting ? seconds / BreathSeconds : -seconds / RestSeconds), 0f, 1f);
    }
}
