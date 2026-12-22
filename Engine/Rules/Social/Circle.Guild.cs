using System.Collections.Generic;
using Sapien.Guild;
using Sapien.Loot;

namespace Sapien.Social
{
    /// <summary>One of the week's three contracts.</summary>
    public sealed class OfferNews
    {
        public string Name = "";
        public int Votes;
        /// <summary>What it asks for and how much of it; done and this member's own part once it is the one that counts.</summary>
        public readonly (WeekDeed deed, int needs, int done, int mine)[] Parts = new (WeekDeed, int, int, int)[Contract.Parts];
    }

    /// <summary>The guild's work of the week.</summary>
    public sealed class WeekNews
    {
        /// <summary>The house is tall enough for one.</summary>
        public bool Open;
        /// <summary>The one that counts, and this member's vote: from 0, -1 = none yet.</summary>
        public int Taken = -1, Vote = -1;
        public bool Done;
        /// <summary>People it is made for, rewards that wait for this member at the house, seconds left of the week.</summary>
        public int People, Waiting, Left;
        public readonly OfferNews[] Offers = { new(), new(), new() };
    }

    public struct LockerLine { public string Name; public Item Thing; public bool Out; public int HoursAgo; }

    /// <summary>The expedition as it gathers. Under way it is told by <see cref="DepthsNews"/>.</summary>
    public struct TripNews
    {
        /// <summary>This member may come along; it has been down this week.</summary>
        public bool Mine, Done;
        public bool Gathering, Under;
        /// <summary>From 0, -1 = not signed up.</summary>
        public int Crew;
        public int[] Sizes;
        /// <summary>By crew and depth.</summary>
        public Chamber[] Asks;
    }

    // The guild's pages: the week, the book, the shared Locker, the expedition; and one's own home.
    public sealed partial class Circle
    {
        public readonly WeekNews Week = new();
        /// <summary>The guild's book, newest first, as far as it has been read (<see cref="MoreBook"/>), and how many lines it has.</summary>
        public readonly List<Line> Book = new();
        public int BookLines { get; private set; }
        public readonly Item[] SharedLocker = new Item[Sapien.Guild.SharedLocker.Slots];
        /// <summary>Rows that may be filled; 0 = the house has none, or it rests.</summary>
        public int SharedRows { get; private set; }
        /// <summary>Who put in or took what, newest first.</summary>
        public readonly List<LockerLine> LockerNotes = new();
        public TripNews Trip = new() { Crew = -1, Sizes = new int[Expedition.Crews], Asks = new Chamber[Expedition.Crews * Expedition.Depth] };
        /// <summary>Effort laid in one's own home, earned this week, and the tier whose benefits are in use: the better of home and guild house.</summary>
        public (int Laid, int ThisWeek, int Tier) Home { get; private set; }

        /// <summary>The next lines of the book, if there are more.</summary>
        public void MoreBook() { if (Book.Count < BookLines) Turn(Page.Book, Book.Count / GuildHall.BookRows); }

        void ReadGuildPage(ref LetterReader r)
        {
            switch (r.About)
            {
                case About.HomeIs: { var h = (r.Int(), r.Int(), r.Byte()); if (!r.Bad && h.Item3 <= HouseRules.Tiers) Home = h; return; }
                case About.WeekIs: ReadWeek(ref r); break;
                case About.BookIs:
                {
                    int i = r.Byte() * GuildHall.BookRows, all = r.Short();
                    if (r.Bad || i > Book.Count) return;
                    if (i == 0 && all != BookLines) Book.Clear();
                    BookLines = all;
                    for (; r.More; i++)
                    {
                        int week = r.Short(); var what = (Entry)r.Byte(); int number = r.Short(); string name = r.Words();
                        if (r.Bad) break;
                        var l = new Line(week, what, name, number);
                        if (i < Book.Count) Book[i] = l; else Book.Add(l);
                    }
                    break;
                }
                case About.LockerIs: ReadLocker(ref r); break;
                case About.TripIs:
                {
                    var t = new TripNews { Mine = r.Byte() == 1, Done = r.Byte() == 1, Sizes = new int[Expedition.Crews], Asks = new Chamber[Expedition.Crews * Expedition.Depth] };
                    int state = r.Byte();
                    (t.Gathering, t.Under, t.Crew) = (state == 1, state == 2, r.Byte() - 1);
                    for (int i = 0; i < t.Sizes.Length; i++) t.Sizes[i] = r.Byte();
                    for (int i = 0; i < t.Asks.Length; i++) t.Asks[i] = (Chamber)r.Byte();
                    if (!r.Bad) Trip = t;
                    break;
                }
            }
            ListVersion++;
        }

        void ReadWeek(ref LetterReader r)
        {
            bool open = r.Byte() == 1; int taken = r.Byte() - 1; bool done = r.Byte() == 1;
            int people = r.Short(), vote = r.Byte() - 1, waiting = r.Byte(), left = r.Int();
            if (r.Bad || taken >= GuildWeek.Offers) return;
            (Week.Open, Week.Taken, Week.Done, Week.People, Week.Vote, Week.Waiting, Week.Left) = (open, taken, done, people, vote, waiting, left);
            foreach (var o in Week.Offers)
            {
                (o.Name, o.Votes) = (r.Words(), r.Byte());
                for (int i = 0; i < o.Parts.Length; i++) o.Parts[i] = ((WeekDeed)r.Byte(), r.Short(), 0, 0);
            }
            if (taken >= 0) for (int i = 0; i < Contract.Parts; i++) { ref var p = ref Week.Offers[taken].Parts[i]; (p.done, p.mine) = (r.Short(), r.Byte()); }
        }

        void ReadLocker(ref LetterReader r)
        {
            int page = r.Byte(), rows = r.Byte(), notes = r.Byte(), things = SharedLocker.Length / GuildHall.LockerSlots;
            if (r.Bad) return;
            SharedRows = rows;
            if (page < things)
            {
                System.Array.Clear(SharedLocker, page * GuildHall.LockerSlots, GuildHall.LockerSlots);
                while (r.More) { int at = r.Byte(); var it = new Item(r.Long()); if (!r.Bad && at < SharedLocker.Length) SharedLocker[at] = it; }
            }
            else
            {
                if (page == things) LockerNotes.Clear();
                while (r.More) { var l = new LockerLine { Name = r.Words(), Thing = new(r.Long()), Out = r.Byte() == 1, HoursAgo = r.Short() }; if (!r.Bad && LockerNotes.Count < Sapien.Guild.SharedLocker.NotesKept) LockerNotes.Add(l); }
            }
            if (page + 1 < things || (page + 1 - things) * GuildHall.NoteRows < notes) Turn(Page.Locker, page + 1);
        }

        /// <param name="offer">From 0.</param>
        public void Vote(int offer) => One(About.Vote, offer);
        public void FetchReward() => One(About.Fetch, 0);
        /// <summary>From one's own Locker into the guild's: the place, and what lies there.</summary>
        public void IntoSharedLocker(int at, Item seen) => Thing(About.LockerIn, at, seen);
        public void OutOfSharedLocker(int at) => Thing(About.LockerOut, at, SharedLocker[at]);
        public void TidySharedLocker() => One(About.LockerTidy, 0);
        void Thing(About about, int at, Item seen) { var w = new LetterWriter(_page, about); w.Byte(at); w.Long(seen.Bits); Write(w.Done); }
        /// <param name="crew">From 0; also from one crew to another.</param>
        public void JoinTrip(int crew) => One(About.TripJoin, crew);
        public void LeaveTrip() => One(About.TripLeave, 0);
        public void StartTrip() => One(About.TripStart, 0);
    }
}
