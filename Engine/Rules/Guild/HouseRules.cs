using System;

namespace Sapien.Guild
{
    /// <summary>What a house does for one player right now.</summary>
    public readonly struct HousePerks
    {
        public readonly int Tier;

        public HousePerks(int tier) { Tier = tier; }

        /// <summary>Rows this adds to the player's own Locker. A home and a guild house don't add up: the better one counts.</summary>
        public int LockerRows => HouseRules.LockerRows(Tier);
        /// <summary>Travel points at the house: home, and from tier 4 one the guild places.</summary>
        public int TravelPoints => Tier >= 4 ? 2 : Tier >= 1 ? 1 : 0;
        public bool UpgradeBench => Tier >= 1;
        public bool TrainingYard => Tier >= 2;
        /// <summary>Choose the weapon in the free raid kit.</summary>
        public bool LoanWeapon => Tier >= 3;
        public bool SharedLocker => Tier >= 4;
        /// <summary>A weekly bounty the group picks.</summary>
        public bool Bounty => Tier >= 4;
        /// <summary>The free raid kit is Uncommon, as it is from raid rank 8. It goes no higher, so a guild is never a head start in a fight.</summary>
        public bool BetterLoan => Tier >= 5;
        /// <summary>Extraction runs without other parties, for the guild's own people.</summary>
        public bool QuietRuns => Tier >= 5;
        public bool Vendor => Tier >= 5;
        /// <summary>The weekly expedition for 30.</summary>
        public bool Expedition => Tier >= 6;

        public static HousePerks Best(HousePerks a, HousePerks b) => a.Tier >= b.Tier ? a : b;
    }

    /// <summary>
    /// The numbers behind houses. The unit is a share: one account's week of play, about six hours. A house rises through
    /// six tiers; the first three can be reached alone, the others need people who are there, week after week.
    /// `dotnet run --project Tests/GuildCore year` plays these rules for groups of every size.
    /// </summary>
    public static class HouseRules
    {
        public const int Tiers = 6;
        /// <summary>A share in seconds of effort.</summary>
        public const int Share = 6 * 3600;
        /// <summary>Shares a house can take in one week, however many people it has.</summary>
        public const int SharesAWeek = 30;
        /// <summary>Shares that can wait in the yard for the next raising.</summary>
        public const int YardShares = 4 * SharesAWeek;
        public const int MaxMembers = 200;

        static readonly string[] Names = { "Plot", "Room", "Workshop", "House", "Lodge", "Hall", "Keep" };
        static readonly int[] Totals = { 0, 2, 12, 40, 150, 500, 1500 };
        static readonly int[] Builders = { 0, 1, 1, 1, 4, 12, 25 };
        static readonly int[] Hands = { 0, 0, 0, 0, 3, 10, 20 };
        static readonly int[] Own = { 0, 0, 0, 0, 2, 4, 8 };
        static readonly int[] Rows = { 0, 2, 3, 4, 6, 8, 11 };
        static readonly int[] Shared = { 0, 0, 0, 0, 20, 40, 72 };

        public static string Name(int tier) => Names[tier];
        /// <summary>Effort laid in all when a tier is finished.</summary>
        public static int Total(int tier) => Totals[tier] * Share;
        /// <summary>People who must have been building lately for this tier to rise, and who must keep coming for it to stay in use.</summary>
        public static int NeedsBuilders(int tier) => Builders[tier];
        /// <summary>How many of them must work side by side at a raising.</summary>
        public static int NeedsHands(int tier) => Hands[tier];
        /// <summary>Shares a member must have given here before a tier's benefits are theirs, so a place in a great house can't be bought.</summary>
        public static int OwnShares(int tier) => Own[tier];
        /// <summary>From this tier on, building takes a raising.</summary>
        public const int FirstRaised = 4;
        /// <summary>Extra rows of a member's own Locker. The best raid rank and the best house together fill <c>RaidPack.MaxHigh</c>.</summary>
        public static int LockerRows(int tier) => Rows[tier];
        public static int SharedRows(int tier) => Shared[tier];

        // A builder gave a full share in two of the last weeks: this many weeks back while building, and a longer time to
        // keep what is built, so holidays cost nobody their house.
        public const int FullWeeks = 2, BuildingBack = 4, KeepingBack = 8;

        const long Monday = 345600; // 5 January 1970, a Monday, midnight UTC
        const int WeekLong = 7 * 86400;

        /// <summary>Number of the week a moment (Unix seconds) falls in.</summary>
        public static int Week(long now) => (int)Math.Max(0, (now - Monday) / WeekLong);
        public static long WeekStart(int week) => Monday + (long)week * WeekLong;

        public static int TierOf(int laid)
        {
            int t = 0;
            while (t < Tiers && laid >= Total(t + 1)) t++;
            return t;
        }
    }
}
