using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Combat;
using Sapien.Twists;
using Sapien.World;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>
    /// An extraction dungeon on the server: who is inside, what lies where, which exits are open tonight, what kind of night it is.
    /// The loot is shared, first come first served, and laid out afresh when somebody enters an empty dungeon. Raid rules hold for a
    /// player from the moment they come through the gate until they use an exit or die (<see cref="Raider"/>).
    /// Call <see cref="Step"/> once a tick after the players.
    /// </summary>
    public sealed class RaidZone
    {
        /// <summary>Seconds after the last player left before the next run is laid out: nobody is there to see it.</summary>
        const float SettleSeconds = 3f, DoorSeconds = 0.5f, ExitSeenWithin = 30f, ArrivalHeardWithin = 90f;
        const int HandTicks = 30;

        public readonly RaidLayout Layout;
        public readonly RaidHoard Hoard;
        public readonly Fight Fight;
        /// <summary>What everybody inside is told, and how often it has changed.</summary>
        public RaidScene Scene;
        public int Version { get; private set; } = 1;
        internal readonly List<Raider> Inside = new();
        public int PlayersInside => Inside.Count;
        /// <summary>Everybody on a run in here.</summary>
        public IReadOnlyList<Raider> Raiders => Inside;

        /// <summary>The night changes between runs; the saint's hand lies somewhere deep; latecomers may join the smugglers; special rounds, heavy packs and short breath count.</summary>
        public bool Nights = true, SaintsHandLies = true, LateCrew = true, WeightNoise, BreathNoise;

        /// <summary>Somebody has come into the empty dungeon: creatures start afresh.</summary>
        public Action Began;
        /// <summary>The rooms were rearranged, one number from 1 for each of <see cref="RaidLayout.Rooms"/>. Whatever is solid has to follow before anybody comes in.</summary>
        public Action<int[]> Arranged;
        /// <summary>Something in here made a noise that carries so far: by whom, and where.</summary>
        public Action<Raider, Vector3, float> Noise;

        internal readonly Truces Truces = new();
        internal readonly LeadTags Tags = new();
        internal readonly FirstBlows Blows = new();
        /// <summary>Everybody on this server who may go in, inside or not.</summary>
        internal readonly List<Raider> Known = new();
        /// <summary>Seconds since 1970, for what comes once a day.</summary>
        public Func<long> Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        readonly SaintsHand _hand = new();
        readonly int[] _quietFrom;
        LootRng _rng;
        RaidWays _ways;
        RaidNight _night;
        bool _stale, _hadRealRun;
        int _staleTick, _shown = -1, _handLooked, _tick;

        public RaidZone(RaidLayout layout, Fight fight, ulong seed, bool nights = true, bool rounds = false)
        {
            (Layout, Fight, _rng, Nights) = (layout, fight, new LootRng(seed), nights);
            _quietFrom = new int[layout.Startles.Length];
            _harm = new float[layout.Breakables.Length];
            var spots = new RaidSpot[layout.Containers.Length];
            for (int i = 0; i < spots.Length; i++) spots[i] = layout.Containers[i].Spot;
            var keys = new ushort[layout.Doors.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = layout.Doors[i].Key;
            Hoard = new RaidHoard(spots) { Hidden = keys, Rounds = rounds, Hand = true };
            Scene.Night = _night = nights ? NightRules.Next(ref _rng, RaidNight.Still) : RaidNight.Still;
            Freshen();
        }

        static int Ticks(float seconds) => (int)MathF.Ceiling(seconds * 60f);

        /// <summary>Exits that are open in this run, a bit each.</summary>
        public int Open => _ways.Open;
        internal bool HasRoom => Layout.MostPlayers <= 0 || Inside.Count < Layout.MostPlayers;
        internal float TimeLeft => Scene.Left(Layout, _tick);
        internal void Changed() => Version++;

        // ---------------------------------------------------------------- a fresh dungeon

        /// <summary>Lay it all out anew: loot, arrangements, exits, and the creatures' knowledge of that.</summary>
        void Freshen()
        {
            _stale = false;
            Hoard.Night = _night;
            Hoard.Hand = SaintsHandLies;
            Hoard.Restock(ref _rng);
            Span<ExitOdds> odds = stackalloc ExitOdds[Layout.Exits.Length];
            for (int i = 0; i < odds.Length; i++) odds[i] = Layout.Exits[i].Odds;
            _ways = RaidRoll.Exits(ref _rng, odds, in _ways);
            Scene.Seed = Hoard.Seed;
            Scene.Broken = default;
            Array.Clear(_harm);
            Changed();
            Arranged?.Invoke(Arrangement());
        }

        /// <summary>How every room is arranged now.</summary>
        public int[] Arrangement()
        {
            var n = new int[Layout.Rooms.Length];
            for (int i = 0; i < n.Length; i++) n[i] = Layout.ArrangementOf(Hoard.Seed, i);
            return n;
        }

        /// <summary>The night of the next run (scripted runs).</summary>
        public void SetNight(RaidNight night)
        {
            if (Hoard.Night != night) _stale = true;    // its loot depends on the night
            Scene.Night = _night = night;
            Changed();
        }

        /// <summary>Only these exits work in this run, a bit each (scripted runs).</summary>
        public void SetExits(int open) { _ways = new RaidWays { Open = open }; foreach (var p in Inside) { p.Mine.Exits = p.Mine.OpenExits = 0; p.Changed(); } }

        /// <summary>The run is so many seconds older, for everybody inside (scripted runs).</summary>
        public void Skip(float seconds)
        {
            Scene.StartTick -= Ticks(seconds);
            if (Scene.StartTick == 0) Scene.StartTick = -1;
            foreach (var p in Inside) p.Skip(Ticks(seconds));
            Changed();
        }

        // ---------------------------------------------------------------- coming and going

        /// <summary>
        /// Where a player who comes in now should start: the way in whose nearest other player is furthest off; any of them when the
        /// dungeon is empty. Friends inside share theirs.
        /// </summary>
        internal int PickWayIn(Raider who)
        {
            foreach (var p in Inside) if (p != who && p.Party == who.Party && p.CameBy >= 0) return p.CameBy;
            int n = Layout.WaysIn.Length, best = 0, first = _rng.Below(n);
            float bestFar = -1f;
            for (int k = 0; k < n; k++)
            {
                int i = (first + k) % n;
                float near = Nearest(Layout.WaysIn[i].at);
                if (near > bestFar) (bestFar, best) = (near, i);
            }
            return best;
        }

        /// <summary>The way out that is furthest from everybody inside: smugglers come in where others leave.</summary>
        internal int PickCrewDoor()
        {
            int best = 0;
            float bestFar = -1f;
            for (int i = 0; i < Layout.Exits.Length; i++)
            {
                if (Layout.Exits[i].Windows.Length > 0) continue;   // the boat is not always there
                float near = Nearest(Layout.Exits[i].At);
                if (near > bestFar) (bestFar, best) = (near, i);
            }
            return best;
        }

        float Nearest(Vector3 at)
        {
            float near = float.MaxValue;
            foreach (var p in Inside) near = MathF.Min(near, Vector3.DistanceSquared(p.Body.Feet, at));
            return near;
        }

        /// <summary>Somebody is on their way in: what nobody has seen yet is laid out now, so that it stands when they arrive.</summary>
        internal void Expect() { if (_stale && Inside.Count == 0) Freshen(); }

        internal void Enter(Raider who, int tick)
        {
            _tick = tick;
            if (Inside.Count == 0)
            {
                if (_stale) Freshen();
                Truces.Clear();
                Tags.Clear();
                Blows.Clear();
                _hand.Reset();
                _hadRealRun = false;
                Array.Clear(_quietFrom);
                (Scene.StartTick, Scene.LeverUntil, Scene.Opened, Scene.RungTick, Scene.StartledTick, Scene.HandTick, Scene.HandWord) = (tick, 0, 0, 0, 0, 0, HandWord.None);
                Scene.Night = _night;
                Scene.Out = NightRules.Of(_night).LampsOut ? ulong.MaxValue : 0;
                Began?.Invoke();
            }
            if (!Inside.Contains(who)) Inside.Add(who);
            CountIn();
        }

        internal void Leave(Raider who, int tick)
        {
            if (!Inside.Remove(who)) return;
            if (Inside.Count == 0)
            {
                (_stale, _staleTick) = (true, tick);
                Tags.ReturnPrices();
                Hoard.ReturnInsured((owner, it) => (owner as Raider)?.Return(it));      // nobody is left to take it
                if (Nights && _hadRealRun) SetNight(NightRules.Next(ref _rng, _night));
                _hadRealRun = false;
            }
            CountIn();
        }

        internal void CountIn()
        {
            int crew = 0;
            foreach (var p in Inside) if (p.Mine.Crew) crew++;
            Scene.Busy = Inside.Count > 0;
            Scene.CrewFull = crew >= CrewRules.Most || !HasRoom;
            Changed();
        }

        /// <summary>Somebody made a real run of it, so the next night is another one.</summary>
        internal void RealRun() => _hadRealRun = true;

        /// <summary>Whether the smugglers would take this player now.</summary>
        public CrewAnswer AskCrew(in RaidGoods who, int tick) => !LateCrew ? CrewAnswer.NobodyInside :
            CrewRules.Ask(Scene.Busy, Scene.Run(tick), Scene.Left(Layout, tick), Scene.CrewFull ? CrewRules.Most : 0, 0, 0, (who.CrewRest - tick) / 60f, who.CarriesOwn);

        // ---------------------------------------------------------------- a tick

        public void Step(int tick)
        {
            _tick = tick;
            if (_stale && Inside.Count == 0 && tick - _staleTick > Ticks(SettleSeconds)) Freshen();
            WatchHand(tick);
            if (tick % 60 == 0) WriteBoard();
            if (Hoard.Revision == _shown) return;
            _shown = Hoard.Revision;
            for (int i = 0; i < RaidHoard.MaxLoose; i++)
                Scene.Loose[i] = Hoard.GetLoose(i) is { } e ? new LooseMark { Id = e.Id, Source = e.Stash.Source, At = new Vector3(e.X, e.Y, e.Z) } : default;
            Changed();
        }

        /// <summary>The highest prices among those who are about, and whether they are down there: never where.</summary>
        void WriteBoard()
        {
            var board = new WantedBoard();
            if (Fight.Twists.Has(Twist.Wanted))
                for (int n = 0, under = int.MaxValue; n < WantedBoard.Size; n++)
                {
                    Raider best = null;
                    foreach (var p in Known) if (p.Mine.Price >= BloodPrice.Posted && Rank(p) < under && (best == null || Rank(p) > Rank(best))) best = p;
                    if (best == null) break;
                    under = Rank(best);
                    board[n] = new WantedName { Name = Courses.ShortText.Of(best.Name), Price = best.Mine.Price, Below = best.Mine.Inside };
                }
            for (int i = 0; i < WantedBoard.Size; i++)
                if (board[i].Price != Scene.Wanted[i].Price || board[i].Below != Scene.Wanted[i].Below || !board[i].Name.Is(in Scene.Wanted[i].Name)) { Scene.Wanted = board; Changed(); return; }
            // two with the same price: the one who came first
            int Rank(Raider p) => p.Mine.Price * 1024 - Known.IndexOf(p);
        }

        /// <summary>Who has the saint's hand, and whether it is time to say so.</summary>
        void WatchHand(int tick)
        {
            if (!SaintsHandLies || Inside.Count == 0 || Hoard.HandIn < 0 || _hand.Over || tick - _handLooked < HandTicks) return;
            _handLooked = tick;
            var bearer = Inside.Find(p => p.Mine.HasKey(ItemCatalog.SaintsHand));
            Vector3 at;
            if (bearer != null) at = bearer.Body.Feet;
            else if (Hoard.FindHand(out var e)) at = PlaceOf(e);
            else { _hand.Leave(); return; }     // gone with somebody who was not let out
            var word = _hand.Step(Scene.Run(tick), bearer != null);
            if (word == HandWord.None) return;
            (Scene.HandWord, Scene.HandPlace, Scene.HandTick) = (word, Layout.RoomAt(at), tick);
            Changed();
            if (bearer != null) Noise?.Invoke(bearer, at, SaintsHand.Carries);
        }

        /// <summary>Its bearer has started to leave, or is out.</summary>
        internal void HandAt(int exit, bool gone)
        {
            if (gone) _hand.Leave();
            (Scene.HandWord, Scene.HandPlace, Scene.HandTick) = (gone ? HandWord.Gone : HandWord.Leaving, exit, _tick);
            Changed();
        }

        internal Vector3 PlaceOf(RaidHoard.Entry e) => e.Loose ? new Vector3(e.X, e.Y, e.Z) : RaidLayout.V(Layout.Stands(e.Id - 1, Hoard.Seed));

        // ---------------------------------------------------------------- things used

        internal void OpenDoor(int door, int tick)
        {
            (Scene.LastDoor, Scene.LastDoorTick) = (door, tick + Ticks(DoorSeconds));
            Scene.Opened |= 1 << door;
            Changed();
        }

        internal void StartLever(int tick) { Scene.LeverUntil = tick + Ticks(Layout.LeverSeconds); Changed(); }
        internal void Ring(int exit, int tick) { (Scene.RungExit, Scene.RungTick) = (exit, tick); Changed(); }
        internal void Switch(int cord) { Scene.Out ^= 1UL << cord; Changed(); }

        /// <summary>What a player running here sets off.</summary>
        internal void Pass(Raider who, Vector3 at, float speed, int tick)
        {
            if (speed <= RaidLight.QuietSpeed) return;
            for (int i = 0; i < Layout.Startles.Length; i++)
            {
                ref readonly var s = ref Layout.Startles[i];
                var d = s.At - at;
                if (tick < _quietFrom[i] || MathF.Abs(d.Y) > 5f) continue;      // a floor above or below
                d.Y = 0f;
                if (!RaidLight.SetsOff(speed, d.Length(), s.Reach)) continue;
                _quietFrom[i] = tick + Ticks(s.Rest);
                (Scene.Startled, Scene.StartledTick) = (i, tick);
                Changed();
                Noise?.Invoke(who, s.At, RaidLight.Carries(s.What));
                return;     // one at a time: the scene holds the last
            }
        }

        /// <summary>One in so many crates and barrels has something in it.</summary>
        const int Hollow = 8;
        /// <summary>What every breakable thing has taken so far.</summary>
        readonly float[] _harm;

        /// <summary>
        /// Harm along a line met the world here. Whatever stands there and may break takes it; what breaks is heard, as if whoever did
        /// it had shouted from there, and a crate now and then holds something.
        /// </summary>
        public void Struck(Raider by, Vector3 a, Vector3 b, float radius, float damage)
        {
            if (!Layout.Contains(a) && !Layout.Contains(b)) return;
            var middle = (a + b) / 2f;
            float reach = (b - a).Length() / 2f + radius;
            for (int i = 0; i < _harm.Length; i++)
            {
                ref readonly var t = ref Layout.Breakables[i];
                var low = t.Low - new Vector3(reach) - middle;
                var high = t.High + new Vector3(reach) - middle;
                if (low.X > 0f || low.Y > 0f || low.Z > 0f || high.X < 0f || high.Y < 0f || high.Z < 0f || Scene.Broken.Has(i) || !Layout.Stands(in t, Scene.Seed)) continue;
                var from = CapsuleMath.ClosestPointOnSegment(t.Middle, a, b);
                var near = Vector3.Clamp(from, t.Low, t.High);
                var to = near - from;
                float far = to.Length();
                if (far > radius) continue;
                // a blast does not reach round a corner
                if (far > 0.3f && !Fight.Clear(from, near - to / far * 0.1f)) continue;
                if ((_harm[i] += damage) < t.Tough) continue;
                Scene.Broken.Add(i);
                Changed();
                if (by != null) Noise?.Invoke(by, t.Middle, t.Of == RaidLayout.Stuff.Wood ? Loudness.Splintered : Loudness.Shattered);
                if (t.Holds && _rng.Below(Hollow) == 0) Drop(RaidSource.Crate, t.Middle with { Y = t.Low.Y });
            }
        }

        /// <summary>Loot for everybody where something fell.</summary>
        public void Drop(RaidSource source, Vector3 at, MobKind of = MobKind.None)
        {
            if (!Layout.Contains(at)) return;
            Span<Item> items = stackalloc Item[RaidStash.MaxItems];
            int n = RaidLoot.Roll(ref _rng, SpotAt(source, at), items, of: of);
            if (n > 0) Hoard.Leave(source, items.Slice(0, n), at.X, at.Y, at.Z);
        }

        /// <summary>What the nearest container says of a place: how deep it is and which part of the dungeon.</summary>
        RaidSpot SpotAt(RaidSource source, Vector3 at)
        {
            float best = float.MaxValue;
            var spot = new RaidSpot(source);
            foreach (var c in Layout.Containers)
            {
                if (c.Spot.Locked) continue;
                var d = RaidLayout.V(c.Poses[0]) - at;
                d.Y *= 4f;      // the floor above is further than the next room
                if (d.LengthSquared() >= best) continue;
                best = d.LengthSquared();
                spot = new RaidSpot(source, c.Spot.Place, c.Spot.Floor);
            }
            return spot;
        }

        // ---------------------------------------------------------------- exits

        /// <summary>The exits a player who comes in at this end is told are open.</summary>
        internal int Told(RaidSide side) => _ways.Told(side);

        /// <summary>What somebody standing here learns about the exits: by eye when they are near, by its bell when the boat lands.</summary>
        internal void SeeExits(Vector3 from, ref int known, ref int open)
        {
            float run = Scene.Run(_tick);
            for (int i = 0; i < Layout.Exits.Length; i++)
            {
                if ((known >> i & 1) != 0) continue;
                var e = Layout.Exits[i];
                bool there = (_ways.Open >> i & 1) != 0, comes = e.Windows.Length > 0;
                if (comes && !e.InTime(run)) continue;
                var d = e.At - from;
                float reach = comes && there ? ArrivalHeardWithin : ExitSeenWithin;
                if (d.LengthSquared() > reach * reach || !(comes && there) && MathF.Abs(d.Y) > 6f) continue;
                known |= 1 << i;
                if (there) open |= 1 << i;
            }
        }

        /// <summary>
        /// Somebody comes in with a task or a bet on certain exits. Those open for the run, unless a player inside has already seen one of
        /// them shut. Returns the ones that are open: the boatman has told where to go.
        /// </summary>
        internal int Promise(Raider to, int wanted)
        {
            if (wanted == 0) return 0;
            int seen = 0;
            foreach (var p in Inside) if (p != to) seen |= p.Mine.Exits;
            return RaidRoll.Promise(ref _ways, wanted, seen);
        }

        internal bool Opens(string exit)
        {
            for (int i = 0; i < Layout.Exits.Length; i++) if (Layout.Exits[i].Name == exit) return (_ways.Open >> i & 1) != 0;
            return false;
        }

        /// <summary>Everybody of a party who is inside does something, within so many metres of one of them.</summary>
        internal void ForParty(Raider of, float within, Action<Raider> act)
        {
            for (int i = Inside.Count - 1; i >= 0; i--)
            {
                var p = Inside[i];
                if (p == of || p.Party == of.Party && Vector3.DistanceSquared(p.Body.Feet, of.Body.Feet) <= within * within) act(p);
            }
        }
    }
}
