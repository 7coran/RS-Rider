using System;
using System.Numerics;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>
    /// A player's raid side on the server: kit, pack, pouch, Locker and rank, and the run they are on. A run starts at the gate: main
    /// gear is stowed, loan kit fills the gaps, everyone fights on equal terms. It ends at an exit, with everything found, or in death,
    /// with only the pouch. Leaving the game inside counts as dying. Rules are in <see cref="RaidRules"/> and <see cref="RaidDesk"/>; this
    /// class knows who stands where. <see cref="Belongings.Step"/> runs it.
    /// </summary>
    public sealed partial class Raider
    {
        /// <summary>Seconds of the fade between two places.</summary>
        public const float RideSeconds = 1.5f;
        const float ExitSlack = 1.25f, NoticeWithin = 25f;
        const int NoticeTicks = 12;

        public readonly Body Body;
        /// <summary>The dungeon behind the gate, or null where there is none.</summary>
        public readonly RaidZone Zone;
        /// <summary>What the owner is sent.</summary>
        public RaidGoods Mine;
        /// <summary>Goes up whenever <see cref="Mine"/> changes.</summary>
        public int Version { get; private set; } = 1;
        internal int Party => Body.Party != 0 ? Body.Party : -Body.Id;
        /// <summary>Way in this run began at, or -1: whoever falls out of the dungeon is put back there and nowhere else.</summary>
        internal int CameBy { get; private set; } = -1;

        Belongings Goods => Body.Goods;
        LootRng _rng;
        int _tick, _openedOn = -1, _viewed = -1, _exit = -1;

        public Raider(Body body, RaidZone zone, ulong seed)
        {
            (Body, Zone, _rng) = (body, zone, new LootRng(seed));
            Mine.BookSeed = (int)(_rng.Next() >> 32);
            Mine.Orders.Seed = (int)(_rng.Next() >> 32);
            zone?.Known.Add(this);
        }

        static int Ticks(float seconds) => (int)MathF.Ceiling(seconds * 60f);
        internal void Changed() => Version++;
        internal void Skip(int ticks) => _enteredTick -= ticks;

        /// <summary>One tick. True when E was meant for something of the raid.</summary>
        internal bool Step(int tick)
        {
            _tick = tick;
            ref var input = ref Body.Seat.Input;
            var at = Body.Feet;
            Travel(tick);
            bool able = !Body.Dead && !Riding && !Goods.Unsettled, used = false;
            at = Body.Feet;
            if (!Goods.Unsettled && RaidDesk.IsRaid(input.EditIndex))
            {
                byte sequence = LootEdit.Sequence(input.EditValue);
                if (sequence != Mine.Ack)       // a repeat of the last request does nothing
                {
                    Mine.Result = Run(RaidDesk.Op(input.EditIndex), LootEdit.A(input.EditValue), LootEdit.B(input.EditValue), at, able);
                    Mine.Ack = sequence;
                    Changed();
                }
            }
            if (Zone == null) return false;
            Returns(tick);
            if (able && input.Interact.IsSet && tick != _openedOn) used = Interact(at, tick);
            KeepHolding(at, tick, able && input.IsHeld(Buttons.Interact));
            if (!Mine.Inside) return used;
            LookThrough(tick, at, able);
            if ((tick + Body.Id) % NoticeTicks == 0) { Notice(at); WatchRoom(at); }
            if (able) Pass(at, tick);
            Weigh(tick, at);
            if (!Body.Dead) Suffer(tick, able);
            return true;
        }

        // ---------------------------------------------------------------- from place to place

        Vector3 _rideTo;
        Action _arrived;
        /// <summary>Between two places: the player is held, and sees nothing.</summary>
        public bool Riding => Mine.RideTick != 0;

        bool RideTo(Vector3 to, float yaw, Action arrived = null)
        {
            if (Riding || Body.Dead) return false;
            (_rideTo, _arrived) = (to, arrived);
            (Mine.RideTick, Mine.RideYaw) = (_tick, yaw);
            Body.Seat.Kit.Dead = true;      // holds still
            Changed();
            return true;
        }

        bool RideOutside(Action arrived = null) => RideTo(Zone.Layout.Outside, Zone.Layout.OutsideYaw, arrived);

        void Travel(int tick)
        {
            if (Riding)
            {
                if (Body.Dead) { Mine.RideTick = 0; Changed(); }
                else if (tick == Mine.RideTick + Ticks(RideSeconds * 0.5f))
                {
                    // in the dark until there is ground to stand on
                    if (!Zone.Fight.Solids.Ready(_rideTo, 40f)) { Mine.RideTick++; Changed(); return; }
                    ref var p = ref Body.Seat.State;
                    p.Position = Player.MotorSimulation.Quantize(_rideTo);
                    p.Motor = Player.MotorState.Initial;
                    p.Motor.FacingYaw = p.Motor.ViewYaw = Mine.RideYaw;
                }
                else if (tick >= Mine.RideTick + Ticks(RideSeconds))
                {
                    Mine.RideTick = 0;
                    Body.Seat.Kit.Dead = false;
                    Changed();
                    var arrived = _arrived;
                    _arrived = null;
                    arrived?.Invoke();
                }
                return;
            }
            if (Zone == null) return;
            var at = Body.Feet;
            if (!Mine.Inside)
            {
                if (!Body.Dead && Zone.Layout.Contains(at)) RideOutside();      // none in but by the gate
                return;
            }
            if (Body.Dead) { EndRun(false, at); return; }
            if (Zone.TimeLeft <= 0f) { EndRun(false, at); RideOutside(); return; }      // the tide spares nobody
            if (Mine.LeaveTick != 0)
            {
                SpeedUp();
                var e = Zone.Layout.Exits[_exit];
                if (Belongings.Distance(at, e.At) > 2.6f + ExitSlack || !Works(InteractKind.RaidExit, _exit)) { Mine.LeaveTick = 0; Changed(); }
                else if (tick >= Mine.LeaveTick)
                {
                    if (e.Fare > 0) AddMarks(-Mine.FareOf(e));
                    PayTogether();
                    if (Mine.HasKey(ItemCatalog.SaintsHand)) Zone.HandAt(_exit, true);
                    EndRun(true, at);
                    RideOutside();
                    return;
                }
            }
            if (!Zone.Layout.Contains(at)) { var (to, yaw, _) = Zone.Layout.WaysIn[Math.Max(0, CameBy)]; RideTo(to, yaw); }     // no way out but the exits
        }

        bool Works(InteractKind kind, int index) => Zone.Layout.WhyNot(new RaidThing { Kind = kind, Index = index }, in Mine, in Zone.Scene, _tick, Zone.Open) == null;

        void Enter(bool crew, RaidSide side)
        {
            if (crew && (Zone.PlayersInside == 0 || !Zone.HasRoom)) { RideOutside(); return; }      // the last of them came out meanwhile
            (Mine.Crew, Mine.Sent) = (crew, false);
            _turned = _guardian = _brokeWord = _shared = false;
            _kills = _offerFrom = 0;
            _helpedAt = -1;
            Zone.Enter(this, _tick);
            Mine.Side = side;
            if (crew) CrewRules.Outfit(ref _rng, ref Mine.Kit, in Goods.Goods.Gear);
            else RaidRules.Lend(ref Mine.Kit, in Goods.Goods.Gear, Mine.Rank);
            RaidRules.LendMedicine(in Mine.Pack, ref Mine.Pouch);
            _enteredTick = _tick;
            _room = -1;
            Mine.RunPoints = 0;
            BeginReturns();
            Mine.Wounds = default;
            StopTending();
            int wanted = ExitsWanted(), told = Zone.Told(side);
            Mine.SeenEmpty = default;
            (Mine.Exits, Mine.OpenExits) = (told | wanted, told | Zone.Promise(this, wanted));
            Mine.Lantern = false;
            Mine.LeaveTick = 0;
            Mine.Inside = true;
            Changed();
            Goods.Refresh(true);
        }

        void EndRun(bool gotOut, Vector3 at)
        {
            Close();
            int points = Mine.RunPoints;
            bool crew = Mine.Crew, real = gotOut ? IsRealWayOut() : IsRealRun(points);
            var wallet = Goods.Goods.Wallet;
            int cores = wallet.Cores;
            var run = EndTasks(gotOut, real, crew);
            int marks = 0;
            Mine.RunTags = 0;
            if (gotOut)
            {
                if (real) points += RaidRules.SurvivePoints;
                Mine.RunTags = TakeTags(ref Mine.Pack) + TakeTags(ref Mine.Pouch);
                marks = RaidShop.Pay(in Mine.Pack) + RaidShop.Pay(in Mine.Pouch);
                RaidShop.EndInsurance(ref Mine.Kit);
                RaidShop.EndInsurance(ref Mine.Pack);
                RaidShop.EndInsurance(ref Mine.Pouch);
                points += RaidRules.HandIn(ref Mine.Pack, ref wallet, Mine.Rank) + RaidRules.HandIn(ref Mine.Pouch, ref wallet, Mine.Rank);
                if (crew)
                {
                    marks = (int)MathF.Round(marks * CrewRules.Share);
                    points = (int)MathF.Round(points * CrewRules.Share);
                    if (real) { CrewRules.Keep(ref Mine.Kit); CrewRules.Keep(ref Mine.Pack); }
                }
                Mine.RunHeld = HoldBack(marks, true, real, crew);
                RaidRules.ReturnLoans(ref Mine.Kit);
                RaidRules.ReturnLoans(ref Mine.Pack);
                RaidRules.ReturnLoans(ref Mine.Pouch);      // a pocket may hold any
                Goods.Goods.Wallet = wallet;
            }
            else
            {
                Mine.RunHeld = HoldBack(0, false, real, crew);
                if (!crew) Remember(CarriedWorth());
                int kept = (int)MathF.Round(points * RaidRules.KeptOnDeath);
                Scatter(at, NewTag(points - kept), this);
                points = kept;
            }
            Mine.RankPoints += points;
            Mine.RunPoints = 0;
            Mine.RunTotal = points;
            Mine.RunCores = wallet.Cores - cores;
            Mine.RunOrder = EndOrder(in run, crew);
            if (gotOut) EndScore(real);
            Mine.Marks += marks + Mine.RunHeld + Mine.RunTags + Mine.RunOrder;
            Mine.RunMarks = marks;
            if (crew) (Mine.CrewRest, Mine.RunWager) = (_tick + Ticks(CrewRules.Rest), 0);
            else Settle(in run);
            if (real && !_brokeWord && Mine.OathDebt > 0) Mine.OathDebt--;
            Mine.Crew = false;
            Mine.Wounds = default;
            StopTending();
            Unload(gotOut);
            Mine.GotOut = gotOut;
            Mine.Runs++;
            Mine.LeaveTick = Mine.HoldEnd = 0;
            Mine.Lantern = Mine.Inside = false;
            _exit = -1;
            Changed();
            if (gotOut && !real && !crew && WaitsForRealRun()) Tell(RaidNote.TooQuick, TaskRules.RealPoints);
            if (gotOut && real) Goods.Did?.Invoke(Guild.Deed.RunOut);
            if (Mine.RunOrder > 0) Goods.Did?.Invoke(Guild.Deed.OrderDone);
            if (real) Zone.RealRun();
            Zone.Leave(this, _tick);
            Goods.Refresh(false);
        }

        /// <summary>The player leaves the game. Doing so inside saves nobody.</summary>
        public void Gone()
        {
            Zone?.Known.Remove(this);
            if (Zone == null || !Mine.Inside) return;
            Scatter(Body.Feet, NewTag((int)MathF.Round(Mine.RunPoints * (1f - RaidRules.KeptOnDeath))), null);     // nobody is left to give anything back to
            Zone.Leave(this, _tick);
            Mine.Inside = false;
            // where they stand when they come back
            ref var p = ref Body.Seat.State;
            p.Position = Player.MotorSimulation.Quantize(Zone.Layout.Outside);
            p.Motor.FacingYaw = p.Motor.ViewYaw = Zone.Layout.OutsideYaw;
        }

        /// <summary>Leaves kit, pack and pockets here, as the rules of dying say.</summary>
        void Scatter(Vector3 at, LeadTags.Tag tag, Raider owner)
        {
            Span<Item> dropped = stackalloc Item[GearSlots.Size + PackSlots.Size + RaidRules.PocketSlots + 1];
            dropped[0] = Zone.Tags.Make(in tag);        // first, so that it is found first
            int n = 1 + RaidRules.Die(ref _rng, ref Mine.Kit, ref Mine.Pack, ref Mine.Pouch, dropped.Slice(1));
            Goods.Passed++;
            Zone.Hoard.Leave(RaidSource.Fallen, dropped.Slice(0, n), at.X, at.Y, at.Z, owner: owner);
        }

        LeadTags.Tag NewTag(int lost) => new LeadTags.Tag { Owner = this, Party = Party, Rank = Mine.Rank, PointsLost = lost, Real = IsRealRun(Mine.RunPoints), Oathbreaker = Mine.Oathbreaker, Who = Who, Price = GivePrice() };

        // ---------------------------------------------------------------- E

        int _holding = -1;
        const float HoldSeconds = 4f;

        bool Interact(Vector3 at, int tick)
        {
            if (Body.Seat.State.Motor.Mode == Player.MotorMode.Beast) return false;     // paws
            if (Mine.OpenStash != 0)
            {
                if (Run(RaidOp.TakeAll, 0, 0, at, true) != LootResult.Ok) { Close(); Mine.Refused++; }
                Changed();
                return true;
            }
            bool found = Zone.Layout.Find(at, in Mine, in Zone.Scene, tick, Zone.Open, out var it, out _);
            ushort loose = Zone.Scene.Nearest(at, RaidSense.PileReach, out float far);
            if (Mine.Inside && loose != 0 && (!found || far <= Belongings.Distance(at, it.At))) { Open(loose); return true; }
            if (!found) return false;
            if (it.Kind == InteractKind.RaidTask && TaskCatalog.FromSpot(it.Index, out var t, out int g) && t.Goals[g].Kind == TaskKind.Place)
            {
                (_holding, Mine.HoldEnd) = (it.Index, tick + Ticks(HoldSeconds));
                Changed();
            }
            else Use(it);
            return true;
        }

        /// <summary>Some things take E held down for a while, beside them.</summary>
        void KeepHolding(Vector3 at, int tick, bool held)
        {
            if (Mine.HoldEnd == 0) return;
            bool goesOn = held && Mine.WantsSpot(_holding) && Zone.Layout.TaskSpot(_holding) is { } spot && Belongings.Distance(at, RaidLayout.V(spot)) < 1.8f + RaidLayout.Slack;
            if (goesOn && tick < Mine.HoldEnd) return;
            Mine.HoldEnd = 0;
            Changed();
            if (goesOn) UseTaskSpot(_holding);
        }

        void Use(in RaidThing it)
        {
            var l = Zone.Layout;
            switch (it.Kind)
            {
                case InteractKind.RaidGate:
                    if (Mine.Inside || !Zone.HasRoom) break;
                    Zone.Expect();
                    CameBy = Zone.PickWayIn(this);
                    var way = l.WaysIn[CameBy];
                    RideTo(way.at, way.yaw, () => Enter(false, way.side));
                    break;
                case InteractKind.RaidExit:
                    if (Mine.LeaveTick != 0) break;
                    if (l.Exits[it.Index].NoPack && Mine.WearsPack) SendAheadNow();
                    else StartLeaving(it.Index);
                    break;
                case InteractKind.RaidStash: Open((ushort)(it.Index + 1)); break;
                case InteractKind.RaidDoor:
                    int key = Mine.Find(l.Doors[it.Index].Key);
                    if (key < 0) break;
                    Mine.PutBack(key, default);     // it breaks in the lock
                    Changed();
                    Zone.OpenDoor(it.Index, _tick);
                    Counted(OrderKind.Door);
                    Heard(Loudness.Door);
                    break;
                case InteractKind.RaidLever:
                    Zone.StartLever(_tick);
                    Counted(OrderKind.Winch);
                    Heard(Loudness.Winch);
                    Zone.ForParty(this, float.MaxValue, p => p.Report(TaskKind.StartWinch, null));
                    break;
                case InteractKind.RaidLamp: Zone.Switch(it.Index); PulledCord(it.Index); break;
                case InteractKind.RaidTask: UseTaskSpot(it.Index); break;
            }
        }

        void Heard(float carries) => Zone.Noise?.Invoke(this, Body.Feet, carries);

        // ---------------------------------------------------------------- searching

        void Open(ushort id)
        {
            var e = Zone.Hoard.Find(id);
            if (e == null || e.Stash.Emptied) return;
            Mine.OpenStash = id;
            _openedOn = _tick;
            _viewed = -1;
            Changed();
            Heard(Loudness.Search);
        }

        void Close()
        {
            if (Mine.OpenStash == 0) return;
            Mine.OpenStash = 0;
            (Mine.Source, Mine.Count, Mine.Seen, Mine.SearchEnd, Mine.SearchLength) = (default, 0, 0, 0, 0);
            Mine.Stash = default;
            Changed();
        }

        /// <summary>See which containers around here somebody has emptied. Those far off stay as they were last seen.</summary>
        void Notice(Vector3 at)
        {
            ref readonly var empty = ref Zone.Hoard.Emptied;
            var now = Mine.SeenEmpty;
            for (int i = 0; i < Zone.Layout.Containers.Length; i++)
            {
                if (now[i] == empty[i]) continue;
                var d = RaidLayout.V(Zone.Layout.Stands(i, Zone.Hoard.Seed)) - at;
                if (MathF.Abs(d.Y) < 6f && d.LengthSquared() < NoticeWithin * NoticeWithin) now[i] = empty[i];
            }
            int exits = Mine.Exits, open = Mine.OpenExits;
            Zone.SeeExits(at, ref exits, ref open);
            if (now.Equals(Mine.SeenEmpty) && exits == Mine.Exits && open == Mine.OpenExits) return;
            (Mine.SeenEmpty, Mine.Exits, Mine.OpenExits) = (now, exits, open);
            Changed();
        }

        /// <summary>The open stash gives up its things one by one while its owner stays with it.</summary>
        void LookThrough(int tick, Vector3 at, bool able)
        {
            if (Mine.OpenStash == 0) return;
            var e = Zone.Hoard.Find(Mine.OpenStash);
            if (e == null || e.Stash.Emptied || !able || Belongings.Distance(at, Zone.PlaceOf(e)) > RaidSense.KeepOpenReach) { Close(); return; }
            Zone.Hoard.Search(e, tick);
            if (e.Version == _viewed) return;
            var s = e.Stash;
            if (_viewed >= 0 && !e.Loose && s.Searched && Mine.Seen < Mine.Count) ReportForParty(TaskKind.Search, Zone.PlaceOf(e));
            if (_viewed >= 0 && s.Seen > Mine.Seen && s.Source != RaidSource.Dropped) Mine.RunPoints += RaidRules.SearchPoints * (s.Seen - Mine.Seen);
            _viewed = e.Version;
            (Mine.Source, Mine.Count, Mine.Seen, Mine.Wide, Mine.High) = (s.Source, (byte)s.Count, (byte)s.Seen, (byte)s.Grid.Wide, (byte)s.Grid.High);
            Mine.SearchEnd = tick + s.TicksLeft;
            Mine.SearchLength = (ushort)(s.Searched ? 0 : RaidLoot.SearchTicks(s.Items[s.Seen]));
            Mine.Stash = default;
            for (int i = 0; i < s.Count; i++) Mine.Stash.Set(i, i < s.Seen ? s.Items[i] : ItemCatalog.Unknown(s.Items[i]));
            Changed();
        }

        // ---------------------------------------------------------------- requests

        LootResult Run(RaidOp op, int a, int b, Vector3 at, bool able)
        {
            if (op == RaidOp.Close) { Close(); return LootResult.Ok; }
            if (op == RaidOp.Lantern)
            {
                if (!Mine.Inside || !able) return LootResult.NotNow;
                Mine.Lantern = a != 0;
                return LootResult.Ok;
            }
            if (op >= RaidOp.Accept) return RunTask(op, a, b, at, able);
            var e = Zone?.Hoard.Find(Mine.OpenStash);
            var c = new RaidContext
            {
                Inside = Mine.Inside, Alive = able, Rank = Mine.Rank, HouseRows = Mine.HouseRows, Crew = Mine.Crew,
                AtLocker = !Mine.Inside && Zone != null && Belongings.Distance(at, Zone.Layout.Locker) <= 2.6f + RaidLayout.LockerSlack,
                AtStash = e != null && Belongings.Distance(at, Zone.PlaceOf(e)) <= RaidSense.KeepOpenReach + 1f,
            };
            var h = new RaidDesk.Hands<GearSlots, PackSlots, PouchSlots, LockerSlots> { Kit = Mine.Kit, Pack = Mine.Pack, Pouch = Mine.Pouch, Locker = Mine.Locker };
            var r = RaidDesk.Run(op, a, b, in c, ref h, e?.Stash, out var dropped);
            if (r != LootResult.Ok && op != RaidOp.TakeAll && op != RaidOp.StoreAll) return r;      // nothing changed
            bool rearmed = !Slots.Same(in h.Kit, in Mine.Kit);
            (Mine.Kit, Mine.Pack, Mine.Pouch, Mine.Locker) = (h.Kit, h.Pack, h.Pouch, h.Locker);
            Changed();
            if (rearmed && Mine.Inside) Goods.Refresh(false);
            if (e != null && (a >= RaidDesk.StashAt || op is RaidOp.Take or RaidOp.TakeAll)) { Zone.Hoard.Touched(e); Goods.Passed++; }
            if (!dropped.IsEmpty) { Zone?.Hoard.PutDown(in dropped, at.X, at.Y, at.Z); Goods.Passed++; }
            return r;
        }

        /// <summary>A kill inside counts towards this run.</summary>
        internal void CountKill(LootSource source, Vector3 at)
        {
            if (!Mine.Inside) return;
            bool boss = source == LootSource.Boss;
            _kills++;
            _guardian |= boss;
            // everybody who helped comes through here: the first of a party reports for all of it
            ReportForParty(boss ? TaskKind.KillGuardian : TaskKind.Kill, at);
            Mine.RunPoints += boss ? RaidRules.GuardianPoints : RaidRules.KillPoints;
            Changed();
        }

        /// <summary>Straight into the pack (rewards, tests). False when it does not fit.</summary>
        public bool Give(Item item)
        {
            if (RaidPack.Add(ref Mine.Pack, RaidDesk.PackGrid(Mine.Kit.Get((int)GearSlot.Bag)), item) != LootResult.Ok) return false;
            Changed();
            return true;
        }

        /// <summary>What the kit in hand multiplies damage and healing by.</summary>
        internal float Damage(int set) => RaidRules.Damage(in Mine.Kit, set);
        /// <summary>Most health inside, with kit and wounds.</summary>
        internal int MostHealth => Mine.Wounds.Ceiling(RaidRules.MaxHealth(in Mine.Kit), _tick);
    }
}
