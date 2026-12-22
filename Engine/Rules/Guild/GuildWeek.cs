using System;
using System.Collections.Generic;

namespace Sapien.Guild
{
    /// <summary>What the running game already counts and a contract may ask for. Stable order: it is saved.</summary>
    public enum WeekDeed : byte { RunOut, OrderDone, TruceKept, GiantFelled, EventWon, OreWorked, RaceUnderPar }

    /// <summary>A part of a contract: so many of one deed, by whoever likes doing it.</summary>
    public struct ContractPart { public WeekDeed Deed; public int Needs, Done; public bool Full => Done >= Needs; }

    /// <summary>One of the three a guild may take on this week.</summary>
    public readonly struct Contract
    {
        public const int Parts = 4;
        public readonly string Name;
        public readonly WeekDeed[] Deeds;
        public Contract(string name, WeekDeed[] deeds) => (Name, Deeds) = (name, deeds);
    }

    /// <summary>
    /// The weekly bounty of a house of tier 4 and up. The members vote for one of three contracts; each has four parts that ask for different
    /// ways to play, so that raiders, racers and those who only have ten minutes finish it together. It is as big as the guild was at the start
    /// of the week, is done once and then leaves everybody in peace: no second round, no streak, and a week missed costs nothing.
    /// </summary>
    public sealed class GuildWeek
    {
        public const int Offers = 3;
        /// <summary>What a steady member is asked for, all parts together, in minutes of ordinary play.</summary>
        public const int MinutesEach = 90;
        /// <summary>One person can do the work of two in a part and no more: a few cannot do it for a sleeping guild.</summary>
        public const int MostForOne = 2;
        /// <summary>Work that makes the reward yours, in minutes; and how many rewards wait at the house.</summary>
        public const int OwnMinutes = 30, MostOwed = 5;
        const int LeastPeople = 5;

        /// <summary>Minutes one deed takes somebody who knows the way.</summary>
        public static int Minutes(WeekDeed d) => d switch { WeekDeed.RunOut => 12, WeekDeed.OrderDone => 15, WeekDeed.TruceKept => 15, WeekDeed.GiantFelled => 6, WeekDeed.EventWon => 5, WeekDeed.OreWorked => 2, _ => 3 };

        public int Week = -1;
        /// <summary>Steady members when the week began.</summary>
        public int People;
        public int Taken = -1;
        public bool Paid;
        public readonly ContractPart[] Parts = new ContractPart[Contract.Parts];
        /// <summary>By account: the vote (from 1), and what they did of each part.</summary>
        public readonly Dictionary<ulong, (int vote, int[] did)> Members = new();
        /// <summary>Rewards that wait at the house for somebody to fetch them.</summary>
        public readonly Dictionary<ulong, int> Owed = new();

        static readonly string[] Names = { "The long haul", "Bells and chains", "A quiet week", "Every hand", "Roofs and roads", "The deep watch", "Stone and salt", "Open doors" };

        /// <summary>The three of a week: each leans another way, and none of the three has the same four parts.</summary>
        public static Contract Offer(ulong house, int week, int which)
        {
            // the first deed of each is what it is about; the others come after it in turn
            uint h = (uint)(house * 2654435761u) ^ (uint)week * 2246822519u;
            h ^= h >> 15; h *= 3266489917u; h ^= h >> 13;
            int kinds = Enum.GetValues(typeof(WeekDeed)).Length, first = (int)(h % (uint)kinds), step = 1 + (int)(h / 7 % 2);
            var d = new WeekDeed[Contract.Parts];
            for (int i = 0; i < d.Length; i++) d[i] = (WeekDeed)((first + which * 2 + i * step) % kinds);
            return new Contract(Names[(h / 31 + (uint)which * 3) % (uint)Names.Length], d);
        }

        /// <summary>A new week: what was not finished is forgotten.</summary>
        public void Turn(House h, long now)
        {
            int week = HouseRules.Week(now);
            if (week <= Week) return;
            (Week, Taken, Paid) = (week, -1, false);
            Members.Clear();
            Array.Clear(Parts, 0, Parts.Length);
            People = Math.Min(HouseRules.SharesAWeek, Math.Max(LeastPeople, h.Active(now, HouseRules.BuildingBack)));
        }

        /// <summary>A vote counts until work has begun.</summary>
        public HouseResult Vote(House h, ulong account, int offer, long now)
        {
            Turn(h, now);
            if (h.Member(account) == null) return HouseResult.NotAMember;
            if (!new HousePerks(h.Working(now)).Bounty) return HouseResult.TierTooLow;
            if (Taken >= 0) return HouseResult.NotNow;
            if ((uint)offer >= Offers) return HouseResult.NothingThere;
            Members[account] = (offer + 1, new int[Contract.Parts]);
            return HouseResult.Ok;
        }

        /// <summary>The one with most votes; the first of them when there are as many for another, or none at all.</summary>
        void Take(House h)
        {
            var votes = new int[Offers];
            foreach (var m in Members.Values) if (m.vote > 0) votes[m.vote - 1]++;
            Taken = 0;
            for (int i = 1; i < Offers; i++) if (votes[i] > votes[Taken]) Taken = i;
            var c = Offer(h.Id, Week, Taken);
            for (int i = 0; i < Parts.Length; i++) Parts[i] = new ContractPart { Deed = c.Deeds[i], Needs = Needs(c.Deeds[i]) };
        }

        /// <summary>How many of a deed the guild is asked for this week.</summary>
        public int Needs(WeekDeed d) => Math.Max(1, (int)MathF.Ceiling(People * MinutesEach / (float)Contract.Parts / Minutes(d)));
        /// <summary>How many of a deed one person may bring.</summary>
        public static int Most(WeekDeed d) => Math.Max(1, (int)MathF.Ceiling(MostForOne * MinutesEach / (float)Contract.Parts / Minutes(d)));
        /// <summary>Is there something left of a part for this person?</summary>
        public bool Open(ulong account, int part) => !Parts[part].Full && (!Members.TryGetValue(account, out var m) || m.did[part] < Most(Parts[part].Deed));

        /// <summary>Somebody did something out in the world. From Tuesday on the contract stands, whoever has voted. True when that finished it.</summary>
        public bool Did(House h, ulong account, WeekDeed deed, long now)
        {
            Turn(h, now);
            if (h.Member(account) == null || !new HousePerks(h.Working(now)).Bounty) return false;
            if (Taken < 0) { if (now < HouseRules.WeekStart(Week) + 86400) return false; Take(h); }
            if (Paid) return false;
            if (!Members.TryGetValue(account, out var m)) Members[account] = m = (0, new int[Contract.Parts]);
            for (int i = 0; i < Parts.Length; i++)
            {
                if (Parts[i].Deed != deed || !Open(account, i)) continue;
                Parts[i].Done++;
                m.did[i]++;
            }
            foreach (var p in Parts) if (!p.Full) return false;
            Paid = true;
            foreach (var (who, done) in Members)
                if (Worked(done.did) >= OwnMinutes && h.Member(who) != null) Owe(who, 1);
            h.Chronicle.Write(Week, Entry.Contract, Offer(h.Id, Week, Taken).Name, Members.Count);
            return true;
        }

        /// <summary>Minutes of the contract's work somebody did.</summary>
        public int Worked(int[] did)
        {
            int n = 0;
            for (int i = 0; i < Parts.Length; i++) n += did[i] * Minutes(Parts[i].Deed);
            return n;
        }

        public void Owe(ulong who, int n) => Owed[who] = Math.Min(MostOwed, Owed.GetValueOrDefault(who) + n);

        /// <summary>One reward out of the house's hands; the caller gives a chest for it.</summary>
        public bool Fetch(ulong account)
        {
            if (Owed.GetValueOrDefault(account) is not (> 0 and var n)) return false;
            if (n == 1) Owed.Remove(account); else Owed[account] = n - 1;
            return true;
        }
    }
}
