using System;
using System.Numerics;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Zone;

namespace Sapien.Loot
{
    // During a run: tasks, wounds and tending, noise, and what is at stake. Rules: TaskRules, Wounds, RaidLoad, Wagers, CrewRules, SendAhead.
    public sealed partial class Raider
    {
        const float ShareWithin = 40f, SprintsAbove = 7.5f;
        const int LoadTicks = 30;

        int _room = -1, _enteredTick, _kills, _creditTick = -1;
        bool _guardian, _turned;
        Vector3 _creditAt, _loadAt;
        float _breath;
        ushort _tendDef;

        bool IsRealRun(int points) => TaskRules.RealRun((_tick - _enteredTick) / 60f, points);

        /// <summary>The same for somebody at the way out: the treasure they carry is part of what they did, however quick they were.</summary>
        bool IsRealWayOut() => IsRealRun(Mine.RunPoints + RaidShop.Pay(in Mine.Pack) + RaidShop.Pay(in Mine.Pouch));

        /// <summary>Something waits for a run that counts: a bet, or a task that asks to come out alive.</summary>
        bool WaitsForRealRun()
        {
            if (Mine.Wager != 0) return true;
            foreach (var t in TaskCatalog.All)
                for (int g = 0; g < t.Goals.Length; g++) if (t.Goals[g].Kind == TaskKind.Survive && TaskRules.Wants(in Mine.Tasks, t, g)) return true;
            return false;
        }

        /// <summary>Negative spends; false, and nothing changes, when there is not enough.</summary>
        internal bool AddMarks(int marks)
        {
            if (Mine.Marks + marks < 0) return false;
            Mine.Marks += marks;
            Changed();
            return true;
        }

        void Tell(RaidNote note, int of = 0) { (Mine.Note, Mine.NoteOf) = (note, of); Mine.Notes++; Changed(); }

        // ---------------------------------------------------------------- with the givers

        bool With(Giver g, Vector3 at) => Zone != null && (int)g < Zone.Layout.Givers.Length && Belongings.Distance(at, Zone.Layout.Givers[(int)g]) <= 2.6f + RaidLayout.GiverSlack;

        LootResult RunTask(RaidOp op, int a, int b, Vector3 at, bool able)
        {
            if (op == RaidOp.Tend) return Tend(a, able);
            if (op == RaidOp.Load) return LoadRounds(a, able);
            if (op == RaidOp.Truce) return OfferTruce(at, able);
            if (op == RaidOp.Order) return TakeOrder(a);
            if (!able || Mine.Inside) return LootResult.NotNow;
            switch (op)
            {
                case RaidOp.Wager: return TakeWager(a, at);
                case RaidOp.Crew: return JoinCrew(at);
                case RaidOp.Accept:
                case RaidOp.HandIn:
                    var t = TaskCatalog.Get(a);
                    if (t == null) return LootResult.NothingThere;
                    if (!With(t.Giver, at)) return LootResult.TooFar;
                    return op == RaidOp.HandIn ? HandInTask(t) : TaskRules.Accept(ref Mine.Tasks, t) ? LootResult.Ok : LootResult.NoStanding;
                case RaidOp.Abandon: return TaskRules.Abandon(ref Mine.Tasks, TaskCatalog.Get(a)) ? LootResult.Ok : LootResult.NothingThere;
                case RaidOp.Buy:
                    if ((uint)a >= RaidShop.All.Length) return LootResult.NothingThere;
                    var from = RaidShop.All[a].Giver;
                    return With(from, at) ? RaidShop.Buy(a, from, TaskRules.Standing(in Mine.Tasks, from), Mine.Rank, Mine.HouseRows, ref Mine.Marks, ref Mine.Locker) : LootResult.TooFar;
                case RaidOp.Sell:
                {
                    if (!With(Giver.Sexton, at) && !With(Giver.Boatman, at) && !With(Giver.Founder, at) && !With(Giver.Canon, at)) return LootResult.TooFar;
                    var h = new RaidDesk.Hands<GearSlots, PackSlots, PouchSlots, LockerSlots> { Kit = Mine.Kit, Pack = Mine.Pack, Pouch = Mine.Pouch, Locker = Mine.Locker };
                    var r = RaidShop.Sell(a, b, ref h, ref Mine.Marks);
                    if (r == LootResult.Ok) (Mine.Pack, Mine.Pouch, Mine.Locker) = (h.Pack, h.Pouch, h.Locker);
                    return r;
                }
                case RaidOp.Insure:
                    if (!With(Giver.Boatman, at)) return LootResult.TooFar;
                    int price = RaidShop.InsurePrice(in Mine.Kit) + RaidShop.InsurePrice(in Mine.Pack);
                    if (price == 0) return LootResult.NothingThere;
                    if (!AddMarks(-price)) return LootResult.NotEnoughMarks;
                    RaidShop.Insure(ref Mine.Kit);
                    RaidShop.Insure(ref Mine.Pack);
                    return LootResult.Ok;
                default: return LootResult.NothingThere;
            }
        }

        /// <summary>Everything a task pays, or nothing at all when the Locker has no room for the gifts.</summary>
        LootResult HandInTask(TaskDef t)
        {
            var log = Mine.Tasks;
            if (!TaskRules.HandIn(ref log, t)) return LootResult.NothingThere;
            var locker = Mine.Locker;
            var cells = Mine.LockerCells;
            foreach (var (def, rarity, count) in t.Gifts)
                for (int i = 0; i < count; i++)
                {
                    var gift = ItemCatalog.Get(def).Type == ItemType.Medicine ? Wounds.New(def) : RaidRules.NewKit(def, rarity);
                    if (RaidPack.Add(ref locker, in cells, gift) != LootResult.Ok) return LootResult.LockerFull;
                }
            (Mine.Locker, Mine.Tasks) = (locker, log);
            Mine.Marks += t.Marks;
            Mine.RankPoints += t.Rank;
            Goods.Did?.Invoke(Guild.Deed.Quest);
            if (t.Look != 0) { var look = Treasure.Look(t.Look); if (Treasure.Learn(ref Goods.Goods.Wallet, in look)) Goods.Refresh(false); }
            return LootResult.Ok;
        }

        // ---------------------------------------------------------------- tasks during a run

        internal void Report(TaskKind what, string room)
        {
            if (Mine.Crew || Mine.Tasks.Status == 0) return;        // tasks are done under one's own name
            if (TaskRules.Report(ref Mine.Tasks, what, room)) Changed();
        }

        /// <summary>Something one of a party did: everybody of it close by gets it, once.</summary>
        void ReportForParty(TaskKind what, Vector3 at)
        {
            int tick = _tick;
            if (_creditTick == tick && _creditAt == at) return;     // a mate reported it already
            string room = Zone.Layout.RoomName(Zone.Layout.RoomAt(at));
            Zone.ForParty(this, ShareWithin, p =>
            {
                if (p._creditTick == tick && p._creditAt == at) return;
                (p._creditTick, p._creditAt) = (tick, at);
                p.Report(what, room);
            });
        }

        void UseTaskSpot(int spot)
        {
            if (!Mine.WantsSpot(spot) || !TaskCatalog.FromSpot(spot, out var t, out int g)) return;
            void Do(Raider p) { if (!p.Mine.Crew && TaskRules.UseSpot(ref p.Mine.Tasks, spot)) p.Changed(); }
            if (TaskRules.Shared(t.Goals[g].Kind)) Zone.ForParty(this, ShareWithin, Do); else Do(this);
        }

        void WatchRoom(Vector3 at)
        {
            int room = Zone.Layout.RoomAt(at);
            if (room < 0 || room == _room) return;
            _room = room;
            SawRoom(room);
            Report(TaskKind.Reach, Zone.Layout.RoomName(room));
        }

        /// <summary>Settles the tasks at the end of a run, before treasure changes hands.</summary>
        RunFacts EndTasks(bool gotOut, bool real, bool crew)
        {
            var run = new RunFacts { GotOut = gotOut, Exit = gotOut && _exit >= 0 ? Zone.Layout.Exits[_exit].Name : null, Real = real, Seconds = (_tick - _enteredTick) / 60f, Kills = _kills, Guardian = _guardian };
            if (Mine.Wager != 0 && Wagers.Offer(Mine.BookSeed, Mine.Wager - 1) is { Kind: WagerKind.Door } bet) run.DoorShut = !Zone.Opens(Wagers.Doors[bet.Of].name);
            for (int i = 0; i < RaidDesk.BodyAt; i++) run.Count(Mine.Carried(i));
            _room = -1;
            if (!crew) TaskRules.EndRun(ref Mine.Tasks, in run);
            return run;
        }

        /// <summary>An insured thing nobody took is back.</summary>
        internal void Return(Item it)
        {
            Changed();
            if (RaidPack.Add(ref Mine.Locker, Mine.LockerCells, it) == LootResult.Ok) { Mine.Returned++; return; }
            int marks = RaidShop.InsteadOf(in it);      // full: they sell it for the owner
            Mine.Marks += marks;
            Tell(RaidNote.PaidInstead, marks);
        }

        // ---------------------------------------------------------------- wounds

        /// <summary>A hit landed on this player inside.</summary>
        internal void WasHit(Raider by, int dealt)
        {
            if (!Mine.Inside) return;
            if (by != null) HitByPlayer(by, dealt, Body.Dead);
            if (Body.Dead || !Mine.Wounds.Hit(ref _rng, dealt, RaidRules.MaxHealth(in Mine.Kit), _tick)) return;
            Changed();
            FitHealth();
        }

        /// <summary>A changed ceiling cuts health off above it, it doesn't shrink what is below.</summary>
        void FitHealth()
        {
            if (Body.Dead || Body.MaxHealth == MostHealth) return;
            int was = Body.Health;
            Goods.Refresh(false);
            Body.Health = Math.Max(1, Math.Min(was, Body.MaxHealth));
        }

        void Suffer(int tick, bool able)
        {
            if (Mine.TendEnd != 0) KeepTending(tick, able);
            int lost = Mine.Wounds.Drip(tick);
            if (lost > 0) Body.Health = Math.Max(0, Body.Health - lost);
            FitHealth();        // a draught that wears off, among others
        }

        /// <summary>Place of the medicine that helps most now, or -1.</summary>
        int BestMedicine()
        {
            int full = RaidRules.MaxHealth(in Mine.Kit), best = -1, most = 0;
            for (int place = 0; place < RaidDesk.BodyAt; place++)
            {
                var it = Mine.Carried(place);
                int need = Mine.Wounds.Need(in it, Body.Health, full, _tick);
                if (need > most) (most, best) = (need, place);
            }
            return best;
        }

        LootResult Tend(int place, bool able)
        {
            if (!able || !Mine.Inside) return LootResult.NotNow;
            if (Mine.TendEnd != 0) { StopTending(); return LootResult.Ok; }     // the same key puts it away again
            if (place == LootEdit.Anywhere) place = BestMedicine();
            var it = Mine.Carried(place);
            if (!Wounds.Find(it.Def, out var m) || Mine.Wounds.Need(in it, Body.Health, RaidRules.MaxHealth(in Mine.Kit), _tick) == 0) return LootResult.NothingToTend;
            _tendDef = it.Def;
            Mine.TendPlace = (byte)place;
            Mine.TendLength = (ushort)Ticks(m.Seconds);
            Mine.TendEnd = _tick + Mine.TendLength;
            return LootResult.Ok;
        }

        void StopTending() { (Mine.TendEnd, Mine.TendLength) = (0, 0); Changed(); }

        /// <summary>Moving is fine, using a weapon or a skill breaks it off.</summary>
        void KeepTending(int tick, bool able)
        {
            int place = Mine.TendPlace;
            var it = Mine.Carried(place);
            bool goesOn = able && it.Def == _tendDef && !Body.Seat.State.Skills.HasAction && !Body.Seat.Events.Shot;
            if (goesOn && tick < Mine.TendEnd) return;
            StopTending();
            if (!goesOn) return;
            int heal = Mine.Wounds.Apply(ref it, tick);
            Mine.PutBack(place, it);
            FitHealth();
            Body.Health = Math.Min(Body.MaxHealth, Body.Health + heal);
        }

        // ---------------------------------------------------------------- noise and special rounds

        void Pass(Vector3 at, int tick)
        {
            if ((tick + Body.Id) % 3 != 0 || !Body.Seat.State.Motor.Grounded) return;
            var v = Body.Seat.State.Motor.Velocity;
            Zone.Pass(this, at, MathF.Sqrt(v.X * v.X + v.Z * v.Z), tick);
        }

        /// <summary>A full pack and a long sprint are heard. Twice a second is plenty, nobody hears the difference sooner.</summary>
        void Weigh(int tick, Vector3 at)
        {
            if (tick % LoadTicks != 0) return;
            byte now = 0;
            if (Zone.WeightNoise || Zone.BreathNoise)
            {
                var went = at - _loadAt;
                went.Y = 0f;
                float seconds = LoadTicks * PlayerSim.Dt, speed = went.Length() / seconds;
                _breath = Zone.BreathNoise ? RaidLoad.Breathe(_breath, speed > SprintsAbove && speed < 40f, seconds) : 0f;
                now = (byte)MathF.Round((Zone.WeightNoise ? RaidLoad.Loudness(RaidLoad.Load(in Mine.Kit, in Mine.Pack), _breath) : 1f + RaidLoad.BreathAdds * _breath) * 20f);
            }
            _loadAt = at;
            if (now == Mine.Loud) return;
            Mine.Loud = now;
            Changed();
        }

        /// <summary>Times the usual distance this player's steps carry.</summary>
        public float StepsCarry => Mine.Loud == 0 ? 1f : Mine.Loud * 0.05f;

        /// <summary>The round in this player's weapon meets a target. Spends one if it is made for it.</summary>
        internal bool SpendRound(Raider target, out RaidRound round)
        {
            round = default;
            if (!Mine.Inside || Mine.Rounds == 0 || !RaidRound.Find(Mine.Round, out round) || !round.Works(target != null, target != null ? target.Mine.Kit.Get((int)GearSlot.Chest) : default)) return false;
            if (--Mine.Rounds == 0) Mine.Round = 0;
            Changed();
            return true;
        }

        internal void Bleed() { Mine.Wounds.BleedEnd = _tick + Ticks(Wounds.BleedSeconds); Changed(); }

        /// <summary>Loads the rounds at this place. What was loaded takes their place in the pack.</summary>
        LootResult LoadRounds(int place, bool able)
        {
            if (!able || !Mine.Inside || !Zone.Hoard.Rounds) return LootResult.NotNow;
            var it = Mine.Carried(place);
            if (!RaidRound.Find(it.Def, out var round)) return LootResult.WrongSlot;
            bool same = Mine.Round == it.Def;
            int total = it.Count + (same ? Mine.Rounds : 0), loaded = Math.Min(total, round.Most);
            Item left = same ? RaidRound.New(it.Def, total - loaded) : Mine.Rounds > 0 ? RaidRound.New(Mine.Round, Mine.Rounds) : default;
            if (left.Count == 0) left = default;
            (left.X, left.Y) = (it.X, it.Y);
            Mine.PutBack(place, left);
            (Mine.Round, Mine.Rounds) = (it.Def, (byte)loaded);
            return LootResult.Ok;
        }

        /// <summary>Whoever gets out keeps what is loaded, if the Locker has room.</summary>
        void Unload(bool gotOut)
        {
            if (gotOut && Mine.Rounds > 0) RaidPack.Add(ref Mine.Locker, Mine.LockerCells, RaidRound.New(Mine.Round, Mine.Rounds));
            (Mine.Round, Mine.Rounds, Mine.Loud, _breath) = (0, 0, 0, 0f);
        }

        // ---------------------------------------------------------------- bets, the smugglers' crew, the bone chute

        LootResult TakeWager(int which, Vector3 at)
        {
            if (!With(Giver.Boatman, at)) return LootResult.TooFar;
            if (Mine.Wager != 0 || (uint)which >= Wagers.Offers) return LootResult.NothingThere;
            var w = Wagers.Offer(Mine.BookSeed, which);
            if (!AddMarks(-w.Stake)) return LootResult.NotEnoughMarks;
            Mine.Wager = (byte)(which + 1);
            return LootResult.Ok;
        }

        /// <summary>A real run or a death settles the bet; walking in and out leaves it standing.</summary>
        void Settle(in RunFacts run)
        {
            Mine.RunWager = 0;
            if (run.GotOut && !run.Real) return;
            if (Mine.Wager != 0)
            {
                var w = Wagers.Offer(Mine.BookSeed, Mine.Wager - 1);
                if (Wagers.Stands(in w, in run)) return;
                bool won = Wagers.Won(in w, in run);
                if (won) Mine.Marks += w.Pays;
                Mine.RunWager = won ? w.Pays : -w.Stake;
                Mine.Wager = 0;
            }
            Mine.BookSeed++;
        }

        /// <summary>The exits this player's tasks and bet are about, a bit each. None for one of the crew, whose run settles neither.</summary>
        int ExitsWanted()
        {
            if (Mine.Crew) return 0;
            var bet = Mine.Wager != 0 ? Wagers.Offer(Mine.BookSeed, Mine.Wager - 1) : default;
            int wanted = 0;
            for (int i = 0; i < Zone.Layout.Exits.Length; i++)
            {
                string name = Zone.Layout.Exits[i].Name;
                if (TaskRules.WantsExit(in Mine.Tasks, name) || Mine.Wager != 0 && Wagers.WantsExit(in bet, name)) wanted |= 1 << i;
            }
            return wanted;
        }

        LootResult JoinCrew(Vector3 at)
        {
            if (!With(Giver.Boatman, at)) return LootResult.TooFar;
            if (Zone.AskCrew(in Mine, _tick) != CrewAnswer.Yes || !Zone.HasRoom) return LootResult.NotNow;
            var e = Zone.Layout.Exits[Zone.PickCrewDoor()];
            CameBy = -1;
            var front = e.At + Maths.Turn(e.Yaw, new Vector3(0f, 0.1f, 1.6f));      // in front of a way out, not in it
            return RideTo(front, e.Yaw, () => Enter(true, RaidSide.Any)) ? LootResult.Ok : LootResult.NotNow;
        }

        /// <summary>The smugglers still take this player for one of theirs.</summary>
        public bool PassesForCrew => Mine.Inside && Mine.Crew && !_turned;

        /// <summary>This player hurt one of the smugglers. True when they have just seen what he is.</summary>
        public bool Turns()
        {
            if (!PassesForCrew) return false;
            _turned = true;
            Tell(RaidNote.CrewTurned);
            return true;
        }

        /// <summary>One find goes down the chute ahead of its owner. Heard, so whoever is near knows somebody had something.</summary>
        void SendAheadNow()
        {
            if (Mine.Sent) return;
            int at = SendAhead.Best(in Mine.Pack, Mine.Marks);
            if (at < 0) { Tell(RaidNote.NothingToSend); return; }
            var it = Mine.Pack.Get(at);
            Mine.Pack.Set(at, default);
            Mine.Sent = true;
            if (ItemCatalog.Get(it).Type == ItemType.Relic)
            {
                int worth = (int)MathF.Round(RaidShop.SellPrice(in it) * SendAhead.Arrives * (Mine.Crew ? CrewRules.Share : 1f));
                Mine.Marks += worth;
                Mine.RankPoints += worth;
                Tell(RaidNote.SentTreasure, worth);
            }
            else
            {
                Mine.Marks -= SendAhead.FeeOf(in it);
                it.Insured = false;
                if (RaidPack.Add(ref Mine.Locker, Mine.LockerCells, it) == LootResult.Ok) Tell(RaidNote.SentHome);
                else
                {
                    int marks = RaidShop.InsteadOf(in it);
                    Mine.Marks += marks;
                    Tell(RaidNote.PaidInstead, marks);
                }
            }
            Heard(SendAhead.Heard);
        }
    }
}
