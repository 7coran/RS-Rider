using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Player;
using Sapien.World;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>What the server tells one player in passing. Stable order: it is sent.</summary>
    public enum RaidNote : byte
    {
        None,
        /// <summary>A hand held out, and somebody else's near by.</summary>
        Offered, SeesOffer, SeesOathbreaker,
        Truce, YouBroke, TheyBroke,
        /// <summary>Of = marks.</summary>
        LeftTogether, SentTreasure, SentHome, NothingToSend, PaidInstead,
        /// <summary>Of = rank points.</summary>
        TagHome,
        CrewTurned,
        /// <summary>Of = marks: a price is on this player's head, came back, was earned; a score opened, and was settled.</summary>
        PriceSet, PriceBack, PricePaid, ScoreOpen, ScoreSettled,
        /// <summary>Out again too soon and with too little for tasks and bets. Of = the points that would have done.</summary>
        TooQuick,
    }

    [InlineArray(RaidStash.MaxItems)] public struct StashSlots : IItemSlots { Item _first; public readonly int Length => RaidStash.MaxItems; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>
    /// A player's raid side as one block: kit, pack, pouch, Locker, rank, tasks and the run they are on. The owner is sent it; others
    /// see <see cref="Kit"/> (inside, it is what is worn) and <see cref="Lantern"/>.
    /// </summary>
    public struct RaidGoods
    {
        public GearSlots Kit;
        public PackSlots Pack;
        /// <summary>The pouch, 12 places, and the pockets, 4.</summary>
        public PouchSlots Pouch;
        public LockerSlots Locker;
        /// <summary>What has been made out of the stash that is open.</summary>
        public StashSlots Stash;
        public TaskLog Tasks;
        /// <summary>Containers this player has been near since somebody emptied them.</summary>
        public RaidMask SeenEmpty;
        /// <summary>Exits this player knows about, a bit each, and which of those are open tonight.</summary>
        public int Exits, OpenExits;

        /// <summary>On a run: raid rules hold and main gear is stowed.</summary>
        public bool Inside;
        /// <summary>Carries a lit lantern: sees, and is seen by everybody.</summary>
        public bool Lantern;
        public RaidSide Side;
        /// <summary>How far this player's steps carry, in steps of 5% (0 = as usual).</summary>
        public byte Loud;
        /// <summary>Tick an exit lets this player out (0 = not leaving), and the one something held down is done.</summary>
        public int LeaveTick, HoldEnd;
        /// <summary>A fade from one place to another began at this tick (0 = none) and leaves the player facing this way.</summary>
        public int RideTick;
        public float RideYaw;

        /// <summary>The last request the server ran, and how it went.</summary>
        public byte Ack; public LootResult Result;
        /// <summary>Id of the stash being looked through (0 = none), what it is, the things in it at first and how many have been made out, and its cells.</summary>
        public ushort OpenStash;
        public RaidSource Source;
        public byte Count, Seen, Wide, High;
        /// <summary>The next thing comes to light at this tick, after so many ticks of looking.</summary>
        public int SearchEnd; public ushort SearchLength;
        /// <summary>Goes up when E could not take everything.</summary>
        public byte Refused;

        /// <summary>Raid rank points, for good, and those of this run so far. Raid money.</summary>
        public int RankPoints, RunPoints, Marks;
        /// <summary>Goes up when a run ends; the rest says how.</summary>
        public byte Runs;
        public bool GotOut;
        public int RunCores, RunTotal, RunMarks, RunWager, RunTags, RunHeld, RunOrder;
        /// <summary>Goes up with every insured thing that came back.</summary>
        public byte Returned;
        public Wounds Wounds;
        /// <summary>Tending until this tick with the thing at this place (0 = not), after so many ticks in all.</summary>
        public int TendEnd; public byte TendPlace; public ushort TendLength;
        /// <summary>Special rounds loaded, and how many.</summary>
        public ushort Round; public byte Rounds;
        /// <summary>Real runs until a broken truce is forgotten.</summary>
        public int OathDebt;
        /// <summary>The boatman's offers follow from this; the one taken (from 1, 0 = none).</summary>
        public int BookSeed; public byte Wager;
        /// <summary>Orders for the undercroft, the price on this player's head with the quiet runs until it comes back, and a score to settle.</summary>
        public OrderBook Orders; public int Price; public byte PriceRuns; public Score Score;
        /// <summary>One thing went down the chute already.</summary>
        public bool Sent;
        /// <summary>On this run as one of the smugglers, and the tick from which they would take the player again.</summary>
        public bool Crew; public int CrewRest;
        /// <summary>Something to tell in passing, a number for it, and how many there have been.</summary>
        public RaidNote Note; public int NoteOf; public byte Notes;
        /// <summary>Locker rows from the player's home or guild house.</summary>
        public int HouseRows;

        public readonly int Rank => RaidRules.Rank(RankPoints);
        public readonly RaidGrid LockerCells => RaidDesk.LockerGrid(Rank, HouseRows);
        public readonly bool WearsPack => !Kit.Get((int)GearSlot.Bag).IsEmpty;
        public readonly bool Oathbreaker => OathDebt > 0;
        /// <summary>What an exit costs this player: the boatman does not like a broken word.</summary>
        public readonly int FareOf(RaidExit e) => Oathbreaker ? e.Fare * 2 : e.Fare;
        /// <summary>The player knows whether this exit is open in this run, and that it is.</summary>
        public readonly bool KnowsExit(int exit) => (Exits >> exit & 1) != 0;
        public readonly bool IsExitOpen(int exit) => (OpenExits >> exit & 1) != 0;
        /// <summary>This player's tasks still need the spot.</summary>
        public readonly bool WantsSpot(int spot) => Inside && !Crew && TaskCatalog.FromSpot(spot, out var t, out int g) && TaskRules.Wants(in Tasks, t, g);

        /// <summary>What lies at a place of the pack, the pouch or the pockets, as <see cref="RaidDesk"/> numbers them.</summary>
        public readonly Item Carried(int place) =>
            (uint)place < RaidDesk.PackSlots ? Pack.Get(place) : place >= RaidDesk.PouchAt && place < RaidDesk.BodyAt ? Pouch.Get(place - RaidDesk.PouchAt) : default;

        internal void PutBack(int place, Item it) { if (place < RaidDesk.PackSlots) Pack.Set(place, it); else Pouch.Set(place - RaidDesk.PouchAt, it); }

        /// <summary>Where this thing is carried, or -1.</summary>
        public readonly int Find(ushort id)
        {
            for (int i = 0; i < RaidDesk.BodyAt; i++) if (Carried(i).Def == id) return i;
            return -1;
        }
        public readonly bool HasKey(ushort id) => Find(id) >= 0;

        /// <summary>Has kit, a pack or something in the pockets: the smugglers only take empty hands.</summary>
        public readonly bool CarriesOwn
        {
            get
            {
                for (int i = 0; i < GearSlots.Size; i++) if (!Kit.Get(i).IsEmpty) return true;
                for (int i = 0; i < PackSlots.Size; i++) if (!Pack.Get(i).IsEmpty) return true;
                for (int i = RaidRules.PouchSlots; i < PouchSlots.Size; i++) if (!Pouch.Get(i).IsEmpty) return true;
                return false;
            }
        }
    }

    /// <summary>Something loose on the dungeon's floor. Id 0 = nothing.</summary>
    public struct LooseMark { public Vector3 At; public ushort Id; public RaidSource Source; }
    [InlineArray(RaidHoard.MaxLoose)] public struct LooseMarks { LooseMark _first; }

    /// <summary>What is broken in this run, a bit each.</summary>
    [InlineArray(Words)]
    public struct BrokenBits
    {
        public const int Words = 8, Most = Words * 64;
        ulong _first;
        public readonly bool Has(int i) => (this[i >> 6] >> (i & 63) & 1) != 0;
        public void Add(int i) => this[i >> 6] |= 1ul << (i & 63);
    }

    /// <summary>What everybody inside a dungeon, or in front of it, is told of it.</summary>
    public struct RaidScene
    {
        public LooseMarks Loose;
        /// <summary>Tick this run began (0 = nobody has come in yet), and the one at which the machine runs down.</summary>
        public int StartTick, LeverUntil;
        /// <summary>Locked doors that have been opened, a bit each; the last one opens at its tick, known beforehand.</summary>
        public int Opened, LastDoor, LastDoorTick;
        /// <summary>When somebody last started to leave by a loud exit, and which one; what was startled last, and when.</summary>
        public int RungTick, RungExit, StartledTick, Startled;
        /// <summary>Which containers stand there in this run and how the rooms are arranged.</summary>
        public int Seed;
        /// <summary>Lamps somebody has put out, a bit for each cord.</summary>
        public ulong Out;
        public BrokenBits Broken;
        public RaidNight Night;
        /// <summary>What was last told of the saint's hand, where and when.</summary>
        public HandWord HandWord; public int HandPlace, HandTick;
        /// <summary>The highest prices on the heads of those about, for the board at the gate.</summary>
        public WantedBoard Wanted;
        /// <summary>Somebody is inside. The smugglers take nobody else now.</summary>
        public bool Busy, CrewFull;

        /// <summary>Seconds this run has lasted.</summary>
        public readonly float Run(int tick) => StartTick == 0 ? 0f : (tick - StartTick) * PlayerSim.Dt;
        public readonly bool LeverRuns(int tick) => tick < LeverUntil;
        public readonly bool IsOpen(int door, int tick) => (Opened >> door & 1) != 0 && (door != LastDoor || tick >= LastDoorTick);
        public readonly bool IsOut(int cord) => cord >= 0 && (Out >> cord & 1) != 0;
        /// <summary>Seconds left before the tide, or infinity.</summary>
        public readonly float Left(RaidLayout l, int tick) => l.Seconds > 0f ? l.Seconds * NightRules.Of(Night).Time - Run(tick) : float.PositiveInfinity;

        /// <summary>Nearest loose pile within reach: its id, or 0.</summary>
        public readonly ushort Nearest(Vector3 from, float reach, out float far)
        {
            ushort best = 0;
            far = float.PositiveInfinity;
            for (int i = 0; i < RaidHoard.MaxLoose; i++)
            {
                if (Loose[i].Id == 0) continue;
                float d = Belongings.Distance(from, Loose[i].At);
                if (d <= reach && d < far) (far, best) = (d, Loose[i].Id);
            }
            return best;
        }
    }

    /// <summary>What E does where, how well one is seen, and why something does nothing. Asked by the server and by the player's own game alike.</summary>
    public static class RaidSense
    {
        /// <summary>How close loose things must be to look through them, and how far one may step back while searching.</summary>
        public const float PileReach = 2.6f, KeepOpenReach = 3.8f;
        const float Gate = 3.6f, Stash = 2.2f, Thing = 2.6f, Small = 1.8f;

        /// <summary>
        /// The nearest thing E works on for this player here; false when there is none. <paramref name="why"/> then says why the nearest
        /// one that would do something else does nothing now, or is null.
        /// </summary>
        /// <param name="open">Exits that are open, a bit each: on the server all of them, in a player's game what they know.</param>
        public static bool Find(this RaidLayout l, Vector3 at, in RaidGoods me, in RaidScene s, int tick, int open, out RaidThing thing, out string why)
        {
            thing = default;
            why = null;
            float best = float.PositiveInfinity, shut = float.PositiveInfinity;
            if (!me.Inside)
            {
                Try(l, new RaidThing { Kind = InteractKind.RaidGate, At = l.Gate, Radius = Gate }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
                return best < float.PositiveInfinity;
            }
            for (int i = 0; i < l.Containers.Length; i++)
            {
                var c = l.Stands(i, s.Seed);
                if (MathF.Abs(c.X - at.X) > 5f || MathF.Abs(c.Z - at.Z) > 5f || me.SeenEmpty[i] || !l.IsThere(i, s.Seed)) continue;
                Try(l, new RaidThing { Kind = InteractKind.RaidStash, Index = i, At = RaidLayout.V(c), Yaw = c.W, Radius = Stash }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
            }
            for (int i = 0; i < l.Exits.Length; i++)
                Try(l, new RaidThing { Kind = InteractKind.RaidExit, Index = i, At = l.Exits[i].At, Yaw = l.Exits[i].Yaw, Radius = Thing }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
            for (int i = 0; i < l.Doors.Length; i++)
                if (!s.IsOpen(i, tick)) Try(l, new RaidThing { Kind = InteractKind.RaidDoor, Index = i, At = l.Doors[i].At, Radius = Thing }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
            if (l.Lever is { } lever) Try(l, new RaidThing { Kind = InteractKind.RaidLever, At = lever, Radius = Thing }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
            for (int i = 0; i < l.Cords.Length; i++)
                Try(l, new RaidThing { Kind = InteractKind.RaidLamp, Index = i, At = l.Cords[i].at, Yaw = l.Cords[i].yaw, Radius = Small }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
            foreach (var t in TaskCatalog.All)
                for (int g = 0; g < t.Goals.Length; g++)
                {
                    int spot = TaskCatalog.Spot(t.Id, g);
                    if (t.Goals[g].HasSpot && me.WantsSpot(spot) && l.TaskSpot(spot) is { } where)
                        Try(l, new RaidThing { Kind = InteractKind.RaidTask, Index = spot, At = RaidLayout.V(where), Yaw = where.W, Radius = Small }, at, in me, in s, tick, open, ref thing, ref best, ref why, ref shut);
                }
            return best < float.PositiveInfinity;
        }

        static void Try(RaidLayout l, in RaidThing t, Vector3 at, in RaidGoods me, in RaidScene s, int tick, int open, ref RaidThing thing, ref float best, ref string why, ref float shut)
        {
            float d = Belongings.Distance(at, t.At);
            if (d > t.Radius + RaidLayout.Slack || d >= best && d >= shut) return;
            string not = l.WhyNot(in t, in me, in s, tick, open);
            if (not == null) { if (d < best) (best, thing) = (d, t); }
            else if (d < shut && d <= t.Radius) (shut, why) = (d, not);
        }

        /// <summary>Why this does nothing for this player now, or null when it works.</summary>
        public static string WhyNot(this RaidLayout l, in RaidThing t, in RaidGoods me, in RaidScene s, int tick, int open)
        {
            switch (t.Kind)
            {
                case InteractKind.RaidGate:
                    return l.JoinSeconds > 0f && s.Busy && s.Run(tick) > l.JoinSeconds ? "The tide is turning and the gate is barred. Wait for the others to come out." : null;
                case InteractKind.RaidExit: return l.WhyShut(t.Index, in me, in s, tick, open);
                case InteractKind.RaidDoor: return me.HasKey(l.Doors[t.Index].Key) ? null : Needs(l.Doors[t.Index].Key);
                case InteractKind.RaidLever: return s.LeverRuns(tick) ? "The winch is running." : null;
                default: return null;
            }
        }

        static string WhyShut(this RaidLayout l, int exit, in RaidGoods me, in RaidScene s, int tick, int open)
        {
            var e = l.Exits[exit];
            if (e.Side != RaidSide.Any && me.Side != RaidSide.Any && e.Side != me.Side)
                return e.Side == RaidSide.Sea ? "Barred. It opens only for those who came in from the sea." : "Barred. It opens only for those who came in from the church.";
            bool comes = e.Windows.Length > 0, now = e.InTime(s.Run(tick));
            if ((open >> exit & 1) == 0 && !(comes && !now))      // until its hour nobody can tell
                return comes ? "No boat tonight. Find another way out." : e.NeedsLever ? "The chain is off its wheel. No lift tonight." : "Barred from the other side tonight. Find another way out.";
            if (e.NoPack && me.WearsPack && me.Sent) return "Too narrow with a pack on. Put it down to leave this way.";
            if (e.NeedsLever && !s.LeverRuns(tick)) return "Nothing moves. The winch has to run first.";
            if (!now) return "No boat. It comes twice in a night, if it comes, and does not wait.";
            if (e.Fare > 0 && me.FareOf(e) > me.Marks) return me.Oathbreaker ? "The boatman has heard that your word is worth nothing. He wants twice the fare, and you don't have it." : "The boatman wants his fare, and you don't have it.";
            return null;
        }

        static readonly Dictionary<ushort, string> Wants = Keys();
        static Dictionary<ushort, string> Keys()
        {
            var all = new Dictionary<ushort, string>();
            for (int i = 0; i < ItemCatalog.KeyCount; i++) all[ItemCatalog.KeyId(i)] = $"Locked. It takes the {ItemCatalog.Get(ItemCatalog.KeyId(i)).Name}.";
            return all;
        }
        static string Needs(ushort key) => Wants.TryGetValue(key, out var s) ? s : "Locked.";

        /// <summary>What to call the place a word about the saint's hand speaks of, or null.</summary>
        public static string PlaceName(this RaidLayout l, HandWord word, int place) =>
            word is HandWord.Leaving or HandWord.Gone ? (uint)place < (uint)l.Exits.Length ? l.Exits[place].Name : "one of the ways out" : l.RoomName(place);

        // ---------------------------------------------------------------- light

        /// <summary>How well somebody standing here can be seen, 0 to 1 (<see cref="RaidLight"/>). Stone throws shadows.</summary>
        /// <param name="lanterns">Feet of everybody who carries a lit one.</param>
        public static float Exposure(this RaidLayout l, Vector3 feet, in RaidScene s, ReadOnlySpan<Vector3> lanterns, ISolids solids)
        {
            Vector3 at = feet + Vector3.UnitY * RaidLight.Chest;
            float sum = 0f;
            foreach (var who in lanterns)
            {
                if (Vector3.DistanceSquared(who, feet) < 0.01f) return 1f;
                Lit(who + Vector3.UnitY * RaidLight.Chest, at, RaidLight.LanternReach, solids, ref sum);
            }
            foreach (ref readonly var lamp in l.Lamps.AsSpan())
            {
                if (sum >= 1f) return 1f;
                if (s.IsOut(lamp.Cord) || lamp.Number > 0 && l.ArrangementOf(s.Seed, lamp.Room) != lamp.Number) continue;
                Lit(lamp.At, at, lamp.Reach, solids, ref sum);
            }
            return MathF.Min(sum, 1f);
        }

        static void Lit(Vector3 from, Vector3 at, float reach, ISolids solids, ref float sum)
        {
            var d = at - from;
            float glow = RaidLight.Glow(d.LengthSquared(), reach), far = d.Length();
            if (glow > 0.01f && (far < 0.05f || !solids.Ray(from, d / far, far, out _))) sum += glow;
        }
    }
}
