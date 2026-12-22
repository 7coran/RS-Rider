using System;
using System.Collections.Generic;
using Sapien.Guild;
using Sapien.Loot;

namespace Sapien.Social
{
    // What a player clicks, and what their windows show of the guild.
    public sealed partial class GuildHall
    {
        internal const int FolkRows = 12, BookRows = 8, NoteRows = 8, LockerSlots = 64;

        internal void Hear(Person p, ref LetterReader r)
        {
            if (Of(p) is not { } g) { _crowd.Tell(p, Told.NoGuild); return; }
            if (r.About == About.Found)
            {
                string name = TalkRules.Clean(r.Words());
                if (!r.Bad) Found(g, name);
                return;
            }
            if (g.House == 0) { _crowd.Tell(p, Told.NoGuild); return; }
            if (See(g.House) is not { } house) { _crowd.Tell(p, Told.OneMoment); return; }
            switch (r.About)
            {
                case About.AskGuild:
                {
                    int id = r.Int(); string name = r.Words();
                    if (r.Bad) return;
                    var who = _crowd.Anybody(id, name);
                    // what only the server knows where they stand is asked there
                    bool far = who is { Body: null };
                    if (who == null || !far && Of(who) == null) _crowd.Tell(p, Told.NobodyThere, name);
                    else if (who == p) _crowd.Tell(p, Told.Yourself);
                    else if (house.Member(g.Who)?.Role is not >= HouseRole.Officer) _crowd.Tell(p, Told.NotYourRank);
                    else if (!far && Of(who).House != 0) _crowd.Tell(p, Told.HasGuild, who.Name);
                    else if (house.Members >= HouseRules.MaxMembers) _crowd.Tell(p, Told.GuildFull);
                    else if (far) _crowd.InviteFar(p, who, house.Name, house.Members, g.House, g.Who);
                    else if (who.AskedBy != null) _crowd.Tell(p, Told.Busy, who.Name);
                    else _crowd.Invite(p, who, house.Name, house.Members, g.House, g.Who);
                    break;
                }
                case About.SendHome:
                {
                    string name = r.Words();
                    if (r.Bad) return;
                    if (string.Equals(name, p.Name, StringComparison.OrdinalIgnoreCase)) { Tell(g); name = ""; }
                    Ask(g, Wish.Go, w => w.Write(name));
                    break;
                }
                case About.Rank: { string name = r.Words(); int role = r.Byte(); if (!r.Bad) Ask(g, Wish.Rank, w => { w.Write(name); w.Write((byte)role); }); break; }
                case About.TakeLead: Ask(g, Wish.TakeLead); break;
                case About.Raise: Ask(g, Wish.Raise); break;
                case About.Work:
                    if (!house.Raising(Now)) _crowd.Tell(p, Told.NoRaising);
                    else if (!AtSite(p.Body)) _crowd.Tell(p, Told.AtTheHouse);
                    else if (house.Member(g.Who) is { } b && b.FullSince(HouseRules.Week(Now), HouseRules.BuildingBack) < HouseRules.FullWeeks) _crowd.Tell(p, Told.GiveMoreFirst);
                    else
                    {
                        int before = g.Hands.Of(house);
                        if (g.Hands.Stroke(house, _tick)) Ask(g, Wish.Hand);
                        if (g.Hands.Of(house) != before) State(p, g, See(g.House));
                    }
                    break;
                case About.Vote: { int which = r.Byte(); if (!r.Bad) Ask(g, Wish.Vote, w => w.Write((byte)which)); break; }
                case About.Fetch: if (AtSite(p.Body)) Ask(g, Wish.Fetch); else _crowd.Tell(p, Told.AtTheHouse); break;
                case About.LockerIn:
                {
                    int at = r.Byte(); var seen = new Item(r.Long());
                    if (r.Bad) return;
                    if (!AtSite(p.Body)) _crowd.Tell(p, Told.AtTheHouse);
                    // asked before it leaves their hands, so that it seldom has to come back
                    else if (HouseRules.SharedRows(house.Working(Now)) == 0) _crowd.Tell(p, Told.HouseTooSmall);
                    // just come over from another server: nothing passes from hand to hand yet
                    else if (p.Body.Goods is { Unsettled: true }) _crowd.Tell(p, Told.OneMoment);
                    else if (p.Body.Goods?.Raid?.LockerGives(at, in seen) == true) Ask(g, Wish.Put, w => w.Write(seen.Bits));
                    else _crowd.Tell(p, Told.NothingThere);
                    break;
                }
                case About.LockerOut:
                {
                    int at = r.Byte(); ulong seen = r.Long();
                    if (r.Bad) return;
                    if (AtSite(p.Body)) Ask(g, Wish.Take, w => { w.Write((byte)at); w.Write(seen); }); else _crowd.Tell(p, Told.AtTheHouse);
                    break;
                }
                case About.LockerTidy: Ask(g, Wish.Tidy); break;
                case About.TripJoin: { int crew = r.Byte(); if (!r.Bad) Join(g, crew); break; }
                case About.TripLeave: Forsake(g); break;
                case About.TripStart: Start(g); break;
            }
        }

        void Found(Guest g, string name)
        {
            if (g.House != 0) { _crowd.Tell(g.P, Told.HasGuild, g.P.Name); return; }
            if (!House.GoodName(name)) { _crowd.Tell(g.P, Told.BadGuildName, name); return; }
            Books.Found(g.P.Body, name, number =>
            {
                if (number == 0 || g.House != 0) { _crowd.Tell(g.P, Told.GuildNameTaken, name); return; }
                House.Found((ulong)number, g.Who, g.P.Name, name, Now, out var house);
                house.Builders[0].Through = g.Account;
                _known[number].Is = house;
                Belong(g, number);
                Books.Changed(number);
                _crowd.Tell(g.P, Told.GuildFounded, name);
                Turn(g.P, Page.Guild, 0);
            });
        }

        /// <summary>Why somebody who stands here can't be asked in, or null.</summary>
        internal Told? NotToAsk(Person who) => Of(who) is not { } g ? Told.NobodyThere : g.House != 0 ? Told.HasGuild : null;

        /// <summary>Somebody has said yes to an invitation.</summary>
        /// <param name="by">Who asked, as the house knows them: they need not be on this server, nor in the game. The house looks whether they still may.</param>
        internal void Into(long house, ulong by, Person p)
        {
            if (house == 0 || Of(p) is not { } g) return;
            if (g.House != 0) { _crowd.Tell(p, Told.HasGuild, p.Name); return; }
            Ask(g, house, Wish.Come, w => w.Write(by));
        }

        // ---------------------------------------------------------------- windows

        internal void Turn(Person p, Page page, int at)
        {
            var g = Of(p);
            var h = g == null ? null : See(g.House, true);
            if (page == Page.Guild && at == 0) State(p, g, h);
            if (h == null) return;
            var w = new LetterWriter(_crowd.Paper, page switch { Page.Guild => About.GuildFolk, Page.Week => About.WeekIs, Page.Book => About.BookIs, Page.Locker => About.LockerIs, _ => About.TripIs });
            switch (page)
            {
                case Page.Guild: Folk(ref w, h, at); break;
                case Page.Week: Week(ref w, g, h); break;
                case Page.Book:
                    w.Byte(at); w.Short(h.Chronicle.Lines.Count);
                    for (int i = h.Chronicle.Lines.Count - 1 - at * BookRows, n = 0; i >= 0 && n < BookRows; i--, n++) { var l = h.Chronicle.Lines[i]; w.Short(l.Week); w.Byte((int)l.What); w.Short(l.Number); w.Words(l.Name); }
                    break;
                case Page.Locker: Locker(ref w, h, at); break;
                case Page.Trip: Trip(ref w, g, h); break;
            }
            _crowd.Write(p.Body, w.Done);
        }

        void State(Person p, Guest g, House house)
        {
            var w = new LetterWriter(_crowd.Paper, About.GuildIs);
            var me = house?.Member(g.Who);
            w.Words(me == null ? "" : house.Name);
            if (me != null)
            {
                long now = Now;
                int next = Math.Min(house.Tier + 1, HouseRules.Tiers), week = HouseRules.Week(now);
                w.Byte((int)me.Role); w.Byte(house.Tier); w.Byte(house.Working(now)); w.Byte(house.Perks(g.Who, now).Tier);
                w.Int(house.Laid); w.Int(house.Yard); w.Int(house.Week == week ? house.InWeek : 0);
                w.Short(house.Active(now, HouseRules.BuildingBack)); w.Short(house.Raising(now) ? (int)house.RaisingLeft(now) : 0); w.Byte(house.HandsReady); w.Byte(house.HasWorked(g.Who) ? HandWork.Whole : g.Hands.Of(house));
                w.Byte(next); w.Int(me.Given + g.Pending); w.Int((me.Week == week ? me.InWeek : 0) + g.Pending); w.Short(house.Members);
            }
            _crowd.Write(p.Body, w.Done);
        }

        void Folk(ref LetterWriter w, House h, int at)
        {
            w.Byte(at);
            int n = 0, week = HouseRules.Week(Now);
            foreach (var b in h.Builders)
            {
                if (b.Left || n++ < at * FolkRows) continue;
                if (n > (at + 1) * FolkRows) break;
                Person here = null;
                foreach (var o in _here.Values) if (o.Who == b.Account) { here = o.P; break; }
                w.Words(b.Name); w.Byte((int)b.Role); w.Short(Math.Min(32767, b.Shares)); w.Byte(b.Week == week ? Math.Min(255, b.InWeek * 100 / HouseRules.Share) : 0); w.Byte(b.FullSince(week, HouseRules.BuildingBack));
                w.Byte(here == null ? 0 : here.Body.Goods?.Goods.Level ?? 1); w.Byte(here?.Class ?? 0);
            }
        }

        /// <summary>The three contracts with their votes, the one that was taken and how far it is, and this member's own part.</summary>
        void Week(ref LetterWriter w, Guest g, House h)
        {
            var c = h.Contract;
            c.Members.TryGetValue(g.Who, out var mine);
            w.Byte(new HousePerks(h.Working(Now)).Bounty ? 1 : 0); w.Byte(c.Taken + 1); w.Byte(c.Paid ? 1 : 0); w.Short(c.People); w.Byte(mine.vote); w.Byte(c.Owed.GetValueOrDefault(g.Who));
            w.Int((int)Math.Max(0, HouseRules.WeekStart(c.Week + 1) - Now));
            for (int i = 0; i < GuildWeek.Offers; i++)
            {
                var offer = GuildWeek.Offer(h.Id, c.Week, i);
                int votes = 0;
                foreach (var m in c.Members.Values) if (m.vote == i + 1) votes++;
                w.Words(offer.Name); w.Byte(votes);
                foreach (var d in offer.Deeds) { w.Byte((int)d); w.Short(c.Needs(d)); }
            }
            if (c.Taken >= 0) for (int i = 0; i < Contract.Parts; i++) { w.Short(c.Parts[i].Done); w.Byte(mine.did?[i] ?? 0); }
        }

        /// <summary>Its things on the first two pages, then what went in and out, newest first.</summary>
        void Locker(ref LetterWriter w, House h, int at)
        {
            w.Byte(at); w.Byte(HouseRules.SharedRows(h.Working(Now))); w.Byte(h.Locker.Notes.Count);
            if (at < SharedLocker.Slots / LockerSlots)
            {
                for (int i = at * LockerSlots; i < (at + 1) * LockerSlots; i++) if (!h.Locker[i].IsEmpty) { w.Byte(i); w.Long(h.Locker[i].Bits); }
                return;
            }
            int from = h.Locker.Notes.Count - 1 - (at - SharedLocker.Slots / LockerSlots) * NoteRows;
            for (int i = from; i >= 0 && i > from - NoteRows; i--)
            {
                var n = h.Locker.Notes[i];
                w.Words(h.Find(n.Account)?.Name ?? ""); w.Long(n.Item.Bits); w.Byte(n.Out ? 1 : 0); w.Short((int)Math.Clamp((Now - n.At) / 3600, 0, 32767));
            }
        }

        void Trip(ref LetterWriter w, Guest g, House h)
        {
            int week = HouseRules.Week(Now);
            _trips.TryGetValue(g.House, out var trip);
            w.Byte(h.Perks(g.Who, Now).Expedition ? 1 : 0); w.Byte(h.TripWeek >= week ? 1 : 0); w.Byte(trip == null ? 0 : trip.State == Expedition.Stand.Gathering ? 1 : 2);
            w.Byte(trip == null ? 0 : trip.CrewOf(g.Who) + 1);
            for (int c = 0; c < Expedition.Crews; c++) w.Byte(trip?.Size(c) ?? 0);
            var way = trip ?? new Expedition(h.Id, week);
            for (int c = 0; c < Expedition.Crews; c++) for (int d = 0; d < Expedition.Depth; d++) w.Byte((int)way.At(c, d));
        }

        /// <summary>Somebody's own home, when it has changed.</summary>
        void Home(Guest g, HousePerks perks)
        {
            var now = (g.Own.Home.Laid, g.Own.EarnedThisWeek(Now), perks.Tier);
            if (now == g.HomeTold) return;
            g.HomeTold = now;
            var w = new LetterWriter(_crowd.Paper, About.HomeIs);
            w.Int(now.Laid); w.Int(now.Item2); w.Byte(now.Tier);
            _crowd.Write(g.P.Body, w.Done);
        }
    }
}
