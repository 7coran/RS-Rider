using System;
using System.Collections.Generic;

namespace Sapien.Guild
{
    public enum HouseRole : byte { Member, Officer, Leader }

    /// <summary>Why a house request did nothing. Stable order: it will be replicated.</summary>
    public enum HouseResult : byte
    {
        Ok = 0, NotAMember, AlreadyIn, NotAllowed, Full, BadName, NotNow, NoSuchPerson,
        /// <summary>Too few members have been building lately.</summary>
        TooFewBuilders,
        NothingToRaise, Finished, TierTooLow,
        /// <summary>Members' own shares here don't open this yet.</summary>
        GiveMoreShares,
        NothingThere, NoRoom, EnoughForToday, LockerNotEmpty,
    }

    /// <summary>Somebody who builds, or once built, a house.</summary>
    public sealed class Builder
    {
        public ulong Account;
        /// <summary>The account they last played with: letters for them go there. <see cref="Account"/> is the person, whichever account that is.</summary>
        public long Through;
        public string Name;
        public HouseRole Role;
        /// <summary>Left the guild. The name stays on the wall, and coming back picks up where they were.</summary>
        public bool Left;
        /// <summary>Effort given here in all.</summary>
        public int Given;
        /// <summary>The last week written down, what was given in it, and a bit for each full week (bit 0 = <see cref="Week"/>).</summary>
        public int Week, InWeek;
        public uint Full;
        /// <summary>The day and number of the last things taken from the shared Locker.</summary>
        public int TakeDay, Taken;

        internal void Turn(int week)
        {
            if (week <= Week) return;
            int by = week - Week;
            Full = by > 31 ? 0 : Full << by;
            Week = week;
            InWeek = 0;
        }

        /// <summary>Full shares given this week and in the <paramref name="back"/> weeks before it.</summary>
        public int FullSince(int week, int back)
        {
            int age = Math.Max(0, week - Week), n = 0;
            for (int i = age; i <= back; i++) if ((Full >> (i - age) & 1) != 0) n++;
            return n;
        }

        public int Shares => Given / HouseRules.Share;
    }

    /// <summary>One person's work at a raising: a stroke now and then, and they are a pair of hands. Counted where they stand, by their own server.</summary>
    public struct HandWork
    {
        /// <summary>Strokes that make a pair of hands, and the least ticks between two.</summary>
        public const int Whole = 20, Every = 180;
        long _raising;
        int _last;
        public int Strokes { get; private set; }

        /// <summary>True when this was the last one it took.</summary>
        public bool Stroke(House h, int tick)
        {
            if (_raising != h.RaisingEnds) (_raising, Strokes) = (h.RaisingEnds, 0);
            if (Strokes >= Whole || Strokes > 0 && tick - _last < Every) return false;
            _last = tick;
            return ++Strokes == Whole;
        }
        public readonly int Of(House h) => _raising == h.RaisingEnds ? Strokes : 0;
    }

    /// <summary>
    /// A house that grows: one player's home, or a guild's. Lives on the server, which passes the time in; nothing here reads a
    /// clock. Effort is laid straight away for the first three tiers. After that it waits in the yard until enough of the
    /// builders come together for a raising, which one person with many accounts cannot do.
    /// </summary>
    public sealed class House
    {
        public const int RaisingLasts = 600;
        /// <summary>Weeks without anything given by the leader before an officer may take over.</summary>
        public const int LeaderGone = 8;

        public ulong Id;
        /// <summary>A home belongs to one account and has no guild.</summary>
        public bool Home;
        public string Name = "";
        /// <summary>The plot in the city it calls its own.</summary>
        public byte Address;
        /// <summary>Effort built in, and effort waiting in the yard.</summary>
        public int Laid, Yard;
        /// <summary>The week being counted, and what was taken in during it.</summary>
        public int Week, InWeek;
        public readonly List<Builder> Builders = new List<Builder>();
        public readonly SharedLocker Locker = new SharedLocker();
        /// <summary>The contract of the week, from tier 4, and the book of all the weeks.</summary>
        public readonly GuildWeek Contract = new GuildWeek();
        public readonly Chronicle Chronicle = new Chronicle();

        /// <summary>The raising under way or the last one: when it ends, who called it, and who has done their part.</summary>
        public long RaisingEnds { get; internal set; }
        public string RaisingBy { get; internal set; } = "";
        internal readonly HashSet<ulong> Hands = new HashSet<ulong>();
        /// <summary>The week of the last expedition that came back.</summary>
        public int TripWeek = -1;

        public int Tier => HouseRules.TierOf(Laid);
        public bool Finished => Laid >= HouseRules.Total(HouseRules.Tiers);

        public static House ForPlayer(ulong id, ulong account, string name, long now) => Make(id, account, name, name, true, now);

        public static HouseResult Found(ulong id, ulong account, string founder, string name, long now, out House house)
        {
            house = null;
            if (!GoodName(name)) return HouseResult.BadName;
            house = Make(id, account, founder, name, false, now);
            return HouseResult.Ok;
        }

        static House Make(ulong id, ulong account, string founder, string name, bool home, long now)
        {
            var h = new House { Id = id, Name = name, Home = home, Week = HouseRules.Week(now) };
            h.Builders.Add(new Builder { Account = account, Name = founder, Role = HouseRole.Leader, Week = h.Week });
            if (!home) h.Chronicle.Write(h.Week, Entry.Founded, founder, 1);
            return h;
        }

        /// <summary>3 to 24 letters, with single spaces, hyphens and apostrophes between them.</summary>
        public static bool GoodName(string s)
        {
            if (s == null || s.Length < 3 || s.Length > 24) return false;
            bool gap = true;
            foreach (char c in s)
            {
                if (char.IsLetter(c)) gap = false;
                else if (gap || c != ' ' && c != '\'' && c != '-') return false;
                else gap = true;
            }
            return !gap && !Accounts.RudeNames.Is(s);
        }

        // ------------------------------------------------------------------ people

        public Builder Find(ulong account)
        {
            foreach (Builder b in Builders) if (b.Account == account) return b;
            return null;
        }

        public Builder Member(ulong account)
        {
            Builder b = Find(account);
            return b == null || b.Left ? null : b;
        }

        public int Members
        {
            get
            {
                int n = 0;
                foreach (Builder b in Builders) if (!b.Left) n++;
                return n;
            }
        }

        /// <summary>
        /// Take somebody in. The invited person has said yes; that they are in no other guild is for the caller to know. An empty
        /// house has nobody to ask: anyone whose name is on its wall may walk back in and lead it.
        /// </summary>
        public HouseResult Join(ulong by, ulong account, string name, long now)
        {
            if (Home) return HouseResult.NotAllowed;
            Builder b = Find(account);
            if (b != null && !b.Left) return HouseResult.AlreadyIn;
            int members = Members;
            if (members >= HouseRules.MaxMembers) return HouseResult.Full;
            if (members == 0 ? b == null : !Leads(by)) return HouseResult.NotAllowed;
            if (b == null) Builders.Add(b = new Builder { Account = account, Week = HouseRules.Week(now) });
            b.Name = name;
            b.Left = false;
            b.Role = members == 0 ? HouseRole.Leader : HouseRole.Member;
            return HouseResult.Ok;
        }

        bool Leads(ulong account) => Member(account)?.Role >= HouseRole.Officer;

        /// <summary>Leave, or be put out by somebody of higher rank. What they gave stays, and so does their name.</summary>
        public HouseResult Remove(ulong by, ulong account)
        {
            if (Home) return HouseResult.NotAllowed;
            Builder b = Member(account), me = Member(by);
            if (b == null || me == null) return HouseResult.NotAMember;
            if (b != me && me.Role <= b.Role) return HouseResult.NotAllowed;
            bool led = b.Role == HouseRole.Leader;
            b.Left = true;
            b.Role = HouseRole.Member;
            Hands.Remove(account);
            if (b.Shares == 0) Builders.Remove(b);
            if (led && Heir() is Builder next) next.Role = HouseRole.Leader;
            return HouseResult.Ok;
        }

        // The highest rank, then whoever gave most.
        Builder Heir()
        {
            Builder best = null;
            foreach (Builder b in Builders)
                if (!b.Left && (best == null || b.Role > best.Role || b.Role == best.Role && b.Given > best.Given)) best = b;
            return best;
        }

        public HouseResult SetRole(ulong by, ulong account, HouseRole role)
        {
            Builder b = Member(account), me = Member(by);
            if (b == null || me == null) return HouseResult.NotAMember;
            if (me.Role != HouseRole.Leader || b == me || role > HouseRole.Leader) return HouseResult.NotAllowed;
            if (role == HouseRole.Leader) me.Role = HouseRole.Officer; // handing over
            b.Role = role;
            return HouseResult.Ok;
        }

        /// <summary>An officer takes over from a leader who has given nothing for <see cref="LeaderGone"/> weeks.</summary>
        public HouseResult TakeLead(ulong by, long now)
        {
            Builder me = Member(by);
            if (me == null) return HouseResult.NotAMember;
            if (me.Role != HouseRole.Officer) return HouseResult.NotAllowed;
            foreach (Builder b in Builders)
            {
                if (b.Left || b.Role != HouseRole.Leader) continue;
                if (HouseRules.Week(now) - b.Week <= LeaderGone) return HouseResult.NotNow;
                b.Role = HouseRole.Officer;
            }
            me.Role = HouseRole.Leader;
            return HouseResult.Ok;
        }

        /// <summary>Members who gave a full share in at least two of the last weeks.</summary>
        public int Active(long now, int back)
        {
            int n = 0, week = HouseRules.Week(now);
            foreach (Builder b in Builders) if (!b.Left && b.FullSince(week, back) >= HouseRules.FullWeeks) n++;
            return n;
        }

        // ------------------------------------------------------------------ building

        /// <summary>
        /// Give effort. It always counts for the giver being active. Returns what the house could use; the rest (its week or yard
        /// is full, or it is finished) goes to the giver's own home, so nobody's play is wasted.
        /// </summary>
        public int Give(ulong account, int effort, long now)
        {
            Builder b = Member(account);
            if (b == null || effort <= 0) return 0;
            int week = HouseRules.Week(now);
            if (week > Week) { Week = week; InWeek = 0; }
            b.Turn(week);
            effort = Math.Min(effort, HouseRules.Share - b.InWeek);
            if (effort <= 0) return 0;
            b.InWeek += effort;
            b.Given += effort;
            if (b.InWeek >= HouseRules.Share) b.Full |= 1;

            int used = Math.Min(effort, HouseRules.SharesAWeek * HouseRules.Share - InWeek);
            used = Math.Min(used, Math.Min(HouseRules.YardShares * HouseRules.Share - Yard, HouseRules.Total(HouseRules.Tiers) - Laid - Yard));
            if (Home) used = Math.Min(used, HouseRules.Total(HouseRules.FirstRaised - 1) - Laid - Yard);
            used = Math.Max(0, used);
            InWeek += used;
            Yard += used;
            Lay(0, now);
            return used;
        }

        /// <summary>Build with what is in the yard, as far as the people allow.</summary>
        void Lay(int hands, long now)
        {
            while (Yard > 0 && Tier < HouseRules.Tiers)
            {
                int next = Tier + 1;
                if (next >= HouseRules.FirstRaised && (Home || hands < HouseRules.NeedsHands(next) || Active(now, HouseRules.BuildingBack) < HouseRules.NeedsBuilders(next))) return;
                int n = Math.Min(Yard, HouseRules.Total(next) - Laid);
                Yard -= n;
                Laid += n;
                if (!Home && Tier == next) Chronicle.Write(HouseRules.Week(now), Entry.Raised, HouseRules.Name(next), Math.Max(1, hands));
            }
        }

        public bool Raising(long now) => now < RaisingEnds;
        /// <summary>Seconds until the raising ends.</summary>
        public long RaisingLeft(long now) => Math.Max(0, RaisingEnds - now);
        public bool HasWorked(ulong account) => Hands.Contains(account);

        /// <summary>Call the builders together. Nothing is used up if too few come; try again any time.</summary>
        public HouseResult StartRaising(ulong by, long now)
        {
            if (!Leads(by)) return HouseResult.NotAllowed;
            if (Raising(now)) return HouseResult.NotNow;
            if (Finished) return HouseResult.Finished;
            if (Yard == 0) return HouseResult.NothingToRaise;
            if (Active(now, HouseRules.BuildingBack) < HouseRules.NeedsBuilders(Tier + 1)) return HouseResult.TooFewBuilders;
            RaisingEnds = now + RaisingLasts;
            RaisingBy = Member(by).Name;
            Hands.Clear();
            return HouseResult.Ok;
        }

        /// <summary>Somebody has done their part at the raising (<see cref="HandWork"/>, at the site).</summary>
        public HouseResult Work(ulong account, long now)
        {
            if (!Raising(now)) return HouseResult.NotNow;
            Builder b = Member(account);
            if (b == null) return HouseResult.NotAMember;
            if (b.FullSince(HouseRules.Week(now), HouseRules.BuildingBack) < HouseRules.FullWeeks) return HouseResult.GiveMoreShares;
            if (Hands.Add(account)) Lay(HandsReady, now);
            return HouseResult.Ok;
        }

        /// <summary>People who have done their part at this raising.</summary>
        public int HandsReady => Hands.Count;

        /// <summary>An expedition came back whole. The first time in a week everybody who was there has <see cref="Expedition.Rewards"/> waiting at the house.</summary>
        public void CameBack(IReadOnlyCollection<ulong> people, int falls, long now)
        {
            int week = HouseRules.Week(now);
            if (!Chronicle.First(week, Entry.FirstExpedition, "", people.Count)) Chronicle.Write(week, Entry.Expedition, "", people.Count);
            Chronicle.Record(week, "Fewest falls on an expedition", falls);
            if (TripWeek >= week) return;
            TripWeek = week;
            foreach (ulong who in people) if (Member(who) != null) Contract.Owe(who, Expedition.Rewards);
        }

        // ------------------------------------------------------------------ what it gives

        /// <summary>
        /// The tier in use. A house keeps its walls for good, but a tier's benefits rest while too few people keep it up, so a
        /// great house sold to a handful serves them like the house a handful could build.
        /// </summary>
        public int Working(long now)
        {
            int t = Tier;
            if (t < HouseRules.FirstRaised) return t;
            int active = Active(now, HouseRules.KeepingBack);
            while (t >= HouseRules.FirstRaised && active < HouseRules.NeedsBuilders(t)) t--;
            return t;
        }

        public HousePerks Perks(ulong account, long now)
        {
            Builder b = Member(account);
            if (b == null) return default;
            int t = Working(now);
            while (t > 0 && b.Shares < HouseRules.OwnShares(t)) t--;
            return new HousePerks(t);
        }
    }
}
