using System;
using System.IO;
using System.Linq;
using System.Text;
using Sapien.Combat;
using Sapien.Guild;
using Sapien.Loot;

namespace Sapien.Social
{
    // Where a house is held, and where its answers arrive.
    public sealed partial class GuildHall
    {
        /// <summary>A wish has come to a house held here. All of it is done before this returns.</summary>
        bool AtHouse(long house, byte[] words)
        {
            var h = _known[house].Is;
            long now = Now;
            try
            {
                var r = new BinaryReader(new MemoryStream(words), Encoding.UTF8);
                var wish = (Wish)r.ReadByte();
                long account = r.ReadInt64();
                ulong who = r.ReadUInt64();
                string name = r.ReadString();
                if (wish == Wish.CameBack)
                {
                    int falls = r.ReadInt32();
                    var people = new ulong[r.ReadByte()];
                    for (int i = 0; i < people.Length; i++) people[i] = r.ReadUInt64();
                    h.CameBack(people, falls, now);
                    return true;
                }
                // whose hands an account is in can become known later
                var b = h.Member(who) ?? h.Builders.Find(o => !o.Left && o.Through == account);
                if (b != null) (b.Account, b.Through) = (who, account);
                if (wish == Wish.Come)
                {
                    // one person with two accounts is one member
                    var came = b != null ? HouseResult.Ok : h.Join(r.ReadUInt64(), who, name, now);
                    if (came != HouseResult.Ok) { Answer(account, Words(came), name); return true; }
                    h.Member(who).Through = account;
                    Answer(account, Reply.Welcome, w => { w.Write(house); w.Write(h.Name); });
                    if (b == null) Say(house, Told.CameIntoGuild, name);
                    return true;
                }
                if (b == null)
                {
                    // put out while they were away: what they sent goes back
                    if (wish == Wish.Put) { ulong thing = r.ReadUInt64(); Answer(account, Reply.Thing, w => w.Write(thing)); }
                    if (wish == Wish.Played) { int effort = r.ReadInt32(); Answer(account, Reply.Unused, w => w.Write(effort)); }
                    Answer(account, Reply.Farewell, w => { w.Write(house); w.Write(h.Name); });
                    return true;
                }
                var how = HouseResult.Ok;
                switch (wish)
                {
                    case Wish.Go:
                    {
                        string target = r.ReadString();
                        var gone = target == "" ? b : Named(h, target);
                        how = gone == null ? HouseResult.NoSuchPerson : h.Remove(who, gone.Account);
                        if (how != HouseResult.Ok) break;
                        Answer(gone.Through, Reply.Farewell, w => { w.Write(house); w.Write(h.Name); });
                        Say(house, gone == b ? Told.LeftGuild : Told.SentFromGuild, gone.Name);
                        break;
                    }
                    case Wish.Rank:
                    {
                        string target = r.ReadString();
                        var next = Named(h, target);
                        how = next == null ? HouseResult.NoSuchPerson : h.SetRole(who, next.Account, (HouseRole)r.ReadByte());
                        if (how == HouseResult.Ok) Say(house, Told.NewRank, next.Name);
                        break;
                    }
                    case Wish.TakeLead:
                        how = h.TakeLead(who, now);
                        if (how == HouseResult.NotNow) { Answer(account, Told.LeaderNotGone); return true; }
                        if (how == HouseResult.Ok) Say(house, Told.NewRank, b.Name);
                        break;
                    case Wish.Raise: how = h.StartRaising(who, now); break;
                    case Wish.Hand: how = h.Work(who, now); if (how == HouseResult.NotNow) { Answer(account, Told.NoRaising); return true; } break;
                    case Wish.Played:
                    {
                        int effort = Math.Max(0, r.ReadInt32()), used = h.Give(who, effort, now);
                        if (used < effort) Answer(account, Reply.Unused, w => w.Write(effort - used));
                        for (var d = WeekDeed.RunOut; d <= WeekDeed.RaceUnderPar; d++)
                        {
                            int n = r.ReadUInt16();
                            for (int i = 0; i < n; i++) h.Contract.Did(h, who, d, now);
                            if (d == WeekDeed.GiantFelled && n > 0) h.Chronicle.First(HouseRules.Week(now), Entry.FirstGiant, b.Name, n);
                        }
                        break;
                    }
                    case Wish.Vote: how = h.Contract.Vote(h, who, r.ReadByte(), now); break;
                    case Wish.Fetch: if (h.Contract.Fetch(who)) Answer(account, Reply.Chest); else Answer(account, Told.NothingWaits); break;
                    case Wish.Put:
                    {
                        var thing = new Item(r.ReadUInt64());
                        how = SharedLocker.Store(h, who, in thing, now);
                        if (how != HouseResult.Ok) Answer(account, Reply.Thing, w => w.Write(thing.Bits));
                        break;
                    }
                    case Wish.Take:
                    {
                        int at = r.ReadByte();
                        var thing = new Item(r.ReadUInt64());
                        how = SharedLocker.Take(h, who, at, in thing, now);
                        if (how == HouseResult.Ok) Answer(account, Reply.Thing, w => w.Write(thing.Bits));
                        break;
                    }
                    case Wish.Tidy: how = SharedLocker.Tidy(h, who, now); break;
                    case Wish.Named: b.Name = name; break;
                }
                if (how != HouseResult.Ok) Answer(account, Words(how), name);
            }
            // a newer server's letter: nothing here to do with it
            catch (EndOfStreamException) { }
            return true;
        }

        static Builder Named(House h, string name) { foreach (var b in h.Builders) if (!b.Left && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) return b; return null; }

        static Told Words(HouseResult r) => r switch
        {
            HouseResult.NotAllowed => Told.NotYourRank, HouseResult.Full => Told.GuildFull, HouseResult.TooFewBuilders => Told.TooFewBuilders, HouseResult.NothingToRaise => Told.NothingToRaise,
            HouseResult.Finished => Told.HouseFinished, HouseResult.NotNow => Told.OneMoment, HouseResult.GiveMoreShares => Told.GiveMoreFirst, HouseResult.NotAMember => Told.NoGuild,
            HouseResult.TierTooLow => Told.HouseTooSmall, HouseResult.NoRoom => Told.LockerFull, HouseResult.NothingThere => Told.NothingThere, HouseResult.EnoughForToday => Told.EnoughToday,
            HouseResult.NoSuchPerson => Told.NotInGuild, HouseResult.AlreadyIn => Told.HasGuild, _ => Told.OneMoment,
        };

        /// <summary>An answer has come to somebody who plays here. False: not now.</summary>
        bool AtAccount(Body body, byte[] words)
        {
            if (!_here.TryGetValue(body, out var g) || body.Goods is { Unsettled: true }) return false;
            try
            {
                var r = new BinaryReader(new MemoryStream(words), Encoding.UTF8);
                switch ((Reply)r.ReadByte())
                {
                    case Reply.Said: { var what = (Told)r.ReadByte(); _crowd.Tell(g.P, what, r.ReadString()); break; }
                    case Reply.Welcome:
                    {
                        long house = r.ReadInt64();
                        string name = r.ReadString();
                        // they said yes to two: the first one has them
                        if (g.House != 0 && g.House != house) { Ask(g, house, Wish.Go, w => w.Write("")); break; }
                        Belong(g, house);
                        _crowd.Tell(g.P, Told.WelcomeToGuild, name);
                        Turn(g.P, Page.Guild, 0);
                        break;
                    }
                    case Reply.Farewell:
                    {
                        long house = r.ReadInt64();
                        if (g.House != house) break;
                        string name = r.ReadString();
                        Forsake(g);
                        Belong(g, 0);
                        _crowd.Tell(g.P, Told.YouLeftGuild, name);
                        Turn(g.P, Page.Guild, 0);
                        break;
                    }
                    case Reply.Unused: g.Own.AtHome(r.ReadInt32(), Now); g.Dirty = true; break;
                    case Reply.Thing:
                    {
                        var thing = new Item(r.ReadUInt64());
                        if (body.Goods?.Raid is not { } raid) return false;
                        if (raid.LockerTakes(in thing)) break;
                        if (_tick - g.FullAt > 1200) { g.FullAt = _tick; _crowd.Tell(g.P, Told.OwnLockerFull); }
                        return false;
                    }
                    case Reply.Chest:
                        if (body.Dead || body.Goods is not { InRaid: false } goods) return false;
                        goods.Drop(LootSource.Boss, goods.EnemyLevel(goods.Goods.Level), body.Feet, false);
                        break;
                }
            }
            catch (EndOfStreamException) { }
            return true;
        }
    }
}
