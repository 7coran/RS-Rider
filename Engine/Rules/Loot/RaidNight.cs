namespace Sapien.Loot
{
    /// <summary>What kind of night it is down there. Stable order: it is sent.</summary>
    public enum RaidNight : byte { Still, Dark, Restless, Shipment, SpringTide, Count }

    /// <summary>
    /// A night changes what the dungeon already does: its lamps, who walks, how rich it is, when the tide comes. It is
    /// told at the gate, so the choice is whether to go in and with what. It stays until somebody has made a real run
    /// of it, so walking in and out does not turn it, and it follows no clock: nobody has to be there at an hour.
    /// </summary>
    public sealed class NightRules
    {
        public string Name;
        /// <summary>What can be told at the gate.</summary>
        public string Sign;
        /// <summary>Every room's lamps are out at the start. Anybody can light them again.</summary>
        public bool LampsOut;
        /// <summary>Times the usual time before the tide.</summary>
        public float Time = 1f;
        /// <summary>Times the usual luck, everywhere, in what belongs to the dead, and in what the smugglers store.</summary>
        public float Luck = 1f, Graves = 1f, Stores = 1f;
        /// <summary>Times the usual chance that smugglers hold a room or walk a round, and that the dead stir.</summary>
        public float Smugglers = 1f, Dead = 1f;
        /// <summary>Times the usual wait for the next group of smugglers.</summary>
        public float Wait = 1f;

        public float LuckOf(RaidSource source) => Luck * source switch
        {
            RaidSource.Coffin or RaidSource.Reliquary => Graves,
            RaidSource.Crate or RaidSource.Barrel or RaidSource.Rack or RaidSource.Tools or RaidSource.Chest => Stores,
            _ => 1f,
        };

        static readonly NightRules[] All =
        {
            new NightRules { Name = "Still night", Sign = "A still night. Nothing out of the ordinary." },
            new NightRules { Name = "Dark night", Sign = "No light comes up the stair. Somebody has put out every lamp, and the finds are better for it.", LampsOut = true, Luck = 1.25f },
            new NightRules { Name = "Restless night", Sign = "Scratching behind the gate. The dead are up, the smugglers have stayed away, and the graves stand open.", Dead = 1.8f, Smugglers = 0.4f, Graves = 1.6f },
            new NightRules { Name = "Shipment night", Sign = "Fresh cart tracks and many boots. The smugglers have a shipment in and guard it well.", Smugglers = 1.35f, Stores = 1.5f, Wait = 0.7f },
            new NightRules { Name = "Spring tide", Sign = "The sea is loud tonight. The tide comes in half the time, and has washed old things loose.", Time = 0.5f, Luck = 1.35f },
        };

        public static NightRules Of(RaidNight night) => All[(int)night < All.Length ? (int)night : 0];

        /// <summary>Nearly half of all nights are still ones; the others never come twice running.</summary>
        public const float StillShare = 0.45f;

        public static RaidNight Next(ref LootRng rng, RaidNight last)
        {
            if (rng.Chance(StillShare)) return RaidNight.Still;
            int others = (int)RaidNight.Count - 1, pick = 1 + rng.Below(last == RaidNight.Still ? others : others - 1);
            if (last != RaidNight.Still && pick >= (int)last) pick++;
            return (RaidNight)pick;
        }
    }
}
