using System;

namespace Sapien.Loot
{
    /// <summary>What a player can do with raid kit. Stable order: it travels in the input.</summary>
    public enum RaidOp : byte
    {
        None = 0,
        /// <summary>A = item of the open stash.</summary>
        Take,
        TakeAll,
        Close,
        /// <summary>A = place of anything in reach, B = <see cref="RaidDesk.Spot"/>: into that grid, at that cell.</summary>
        Put,
        /// <summary>A = place in the pouch: out of it; anywhere else: into it.</summary>
        Pouch,
        /// <summary>A = place. Kit from the pack, the Locker or straight out of a container onto the body.</summary>
        Wear,
        /// <summary>A = place on the body, into the pack.</summary>
        TakeOff,
        /// <summary>A = place. Onto the ground, or gone for good outside.</summary>
        Drop,
        /// <summary>A = <see cref="RaidPart"/>: lay the pack or the Locker out again.</summary>
        Repack,
        /// <summary>At a Locker: A = place, wherever it fits.</summary>
        Store,
        /// <summary>At a Locker: everything carried goes in.</summary>
        StoreAll,
        /// <summary>At a Locker: A = place in it, into the pack.</summary>
        Fetch,
        /// <summary>A = 1 to light the lantern one carries, 0 to put it out.</summary>
        Lantern,
        /// <summary>With the giver (PlayerRaid.Tasks): A = task.</summary>
        Accept,
        HandIn,
        /// <summary>A = task. Anywhere outside a run.</summary>
        Abandon,
        /// <summary>With the giver: A = place in <see cref="RaidShop.All"/>. It lands in the Locker.</summary>
        Buy,
        /// <summary>With any giver: A = place, B = <see cref="LootEdit.Mark"/> of the thing.</summary>
        Sell,
        /// <summary>With the boatman: everything worn and packed, for one run.</summary>
        Insure,
        /// <summary>Inside: A = place of a medicine, or <see cref="LootEdit.Anywhere"/> for whatever helps most.</summary>
        Tend,
        /// <summary>Inside: A = place of special rounds (<see cref="RaidRound"/>) to load.</summary>
        Load,
        /// <summary>Inside: hold out a hand to the strangers near by (<see cref="Truces"/>).</summary>
        Truce,
        /// <summary>With the boatman: A = which of his bets (<see cref="Wagers"/>).</summary>
        Wager,
        /// <summary>With the boatman: go down with the smugglers (<see cref="CrewRules"/>).</summary>
        Crew,
        /// <summary>Outside: A = which of the three orders (<see cref="Orders"/>).</summary>
        Order,
        Count,
    }

    /// <summary>The grids things can be put into.</summary>
    public enum RaidPart : byte { Pack, Pouch, Pockets, Locker }

    /// <summary>What the server knows about the player when a raid request arrives.</summary>
    public struct RaidContext
    {
        public bool Inside, AtLocker, AtStash, Alive;
        /// <summary>Down there with the smugglers: the pouch stays shut.</summary>
        public bool Crew;
        public int Rank;
        /// <summary>Locker rows from the player's home or guild house.</summary>
        public int HouseRows;
    }

    /// <summary>
    /// Runs one raid request, all or nothing, server only. Places are numbered through: 0 to 47 pack, 48 to
    /// 59 pouch, 60 to 63 pockets, 64 on the body (<see cref="Body"/>), 128 on the Locker, 256 on the open
    /// container. Kit can be handled inside a dungeon or at a Locker and nowhere else; anyone may look at it
    /// anywhere.
    /// </summary>
    public static class RaidDesk
    {
        /// <summary>First input edit index of raid requests (gear requests use 128 and up).</summary>
        public const int First = 160;
        public const int PackSlots = 48, PouchAt = PackSlots, PocketsAt = PouchAt + RaidRules.PouchSlots, BodyAt = PocketsAt + RaidRules.PocketSlots;
        public const int LockerAt = 128, StashAt = LockerAt + RaidRules.MaxLocker;

        static readonly GearSlot[] BodySlots = { GearSlot.Head, GearSlot.Chest, GearSlot.Bag, GearSlot.MainA, GearSlot.OffA, GearSlot.MainB, GearSlot.OffB };
        public static ReadOnlySpan<GearSlot> Body => BodySlots;

        public static bool IsRaid(byte index) => index > First && index < First + (int)RaidOp.Count;
        public static byte Index(RaidOp op) => (byte)(First + (int)op);
        public static RaidOp Op(byte index) => IsRaid(index) ? (RaidOp)(index - First) : RaidOp.None;
        public static int BodyPlace(GearSlot s) => BodyAt + Array.IndexOf(BodySlots, s);

        /// <summary>A cell of a grid and which way round, in 14 bits.</summary>
        public static int Spot(RaidPart part, int x, int y, bool turned) => (x & 15) | ((y & 127) << 4) | (turned ? 1 << 11 : 0) | ((int)part << 12);

        // ------------------------------------------------------------------ grids

        public static RaidGrid PackGrid(in Item pack)
        {
            RaidPack.Space(in pack, out int w, out int h);
            return new RaidGrid(0, PackSlots, w, h);
        }

        /// <summary>The pouch and the pockets are one row of slots: 12 and 4.</summary>
        public static RaidGrid PouchGrid(int rank)
        {
            RaidRules.PouchSpace(rank, out int w, out int h);
            return new RaidGrid(0, RaidRules.PouchSlots, w, h);
        }

        public static RaidGrid PocketGrid => new RaidGrid(RaidRules.PouchSlots, RaidRules.PocketSlots, RaidRules.PocketSlots, 1, true);
        public static RaidGrid LockerGrid(int rank, int house = 0) => new RaidGrid(0, RaidRules.MaxLocker, RaidRules.LockerWide, RaidRules.LockerRows(rank, house));

        /// <summary>Everything one player owns on the raid side. <see cref="Pouch"/> holds the pockets too.</summary>
        public struct Hands<TKit, TPack, TPouch, TLocker>
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            public TKit Kit;
            public TPack Pack;
            public TPouch Pouch;
            public TLocker Locker;

            internal readonly RaidGrid PackGrid => RaidDesk.PackGrid(Kit.Get((int)GearSlot.Bag));
        }

        /// <summary>
        /// Run a request. <paramref name="dropped"/> is what should appear on the ground. The stash may be
        /// null when none is open. Nothing changes unless the answer is Ok (TakeAll takes what fits).
        /// </summary>
        public static LootResult Run<TKit, TPack, TPouch, TLocker>(RaidOp op, int a, int b, in RaidContext c,
            ref Hands<TKit, TPack, TPouch, TLocker> h, RaidStash stash, out Item dropped)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            dropped = default;
            if (!c.Alive) return LootResult.NotNow;
            if (!c.Inside && !c.AtLocker) return LootResult.NeedsLocker;
            switch (op)
            {
                case RaidOp.Take: return Over(StashAt + a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => Pocket(ref to, it));
                case RaidOp.TakeAll:
                {
                    if (!c.AtStash || stash == null) return LootResult.TooFar;
                    var worst = LootResult.Ok;
                    for (int i = 0; i < stash.Seen; i++)
                    {
                        if (stash.Items[i].IsEmpty) continue;
                        Item found = stash.Items[i];
                        found.Insured = false;
                        LootResult r = Pocket(ref h, found);
                        if (r == LootResult.Ok) stash.Items[i] = default;
                        else worst = r;
                    }
                    return worst;
                }
                case RaidOp.Put: return Put(a, b, in c, ref h, stash);
                case RaidOp.Pouch:
                {
                    if (InPouch(a) || InPockets(a)) return Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => PutInPack(ref to, it));
                    if (c.Crew) return LootResult.WrongSlot;
                    RaidGrid pouch = PouchGrid(c.Rank);
                    return Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => NotInPouch(in it) ? LootResult.WrongSlot : RaidPack.Add(ref to.Pouch, in pouch, it));
                }
                case RaidOp.Wear:
                    return OnBody(a) ? LootResult.WrongSlot : Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => Wear(ref to, it));
                case RaidOp.TakeOff:
                    return !OnBody(a) ? LootResult.WrongSlot : Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => PutInPack(ref to, it));
                case RaidOp.Drop:
                {
                    if (a >= StashAt) return LootResult.WrongSlot;
                    Item it = Peek(in h, a);
                    if (!LootEdit.Marked(it, b)) return LootResult.NothingThere;
                    LootResult r = Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item gone) => LootResult.Ok);
                    it.Insured = false; // left behind on purpose
                    if (r == LootResult.Ok && c.Inside && !it.Loan) dropped = it;
                    return r;
                }
                case RaidOp.Repack:
                    if ((RaidPart)a == RaidPart.Locker)
                    {
                        if (!LockerOpen(in c)) return LootResult.NeedsLocker;
                        return RaidPack.Repack(ref h.Locker, LockerGrid(c.Rank, c.HouseRows)) ? LootResult.Ok : LootResult.NoRoom;
                    }
                    return RaidPack.Repack(ref h.Pack, h.PackGrid) ? LootResult.Ok : LootResult.NoRoom;
                case RaidOp.Store:
                {
                    if (!LockerOpen(in c)) return LootResult.NeedsLocker;
                    if (a >= LockerAt) return LootResult.WrongSlot;
                    RaidGrid locker = LockerGrid(c.Rank, c.HouseRows);
                    return Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) =>
                        RaidPack.Add(ref to.Locker, in locker, it) == LootResult.Ok ? LootResult.Ok : LootResult.LockerFull);
                }
                case RaidOp.StoreAll:
                {
                    if (!LockerOpen(in c)) return LootResult.NeedsLocker;
                    // Pack and pouch first, then what is worn, so a full Locker never strands the pack's contents.
                    int moved = 0;
                    for (int place = 0; place < BodyAt + BodySlots.Length; place++)
                    {
                        if (Peek(in h, place).IsEmpty) continue;
                        LootResult r = Run(RaidOp.Store, place, 0, in c, ref h, stash, out _);
                        if (r != LootResult.Ok) return r;
                        moved++;
                    }
                    return moved > 0 ? LootResult.Ok : LootResult.NothingThere;
                }
                case RaidOp.Fetch:
                    if (!LockerOpen(in c)) return LootResult.NeedsLocker;
                    return !InLocker(a) ? LootResult.WrongSlot : Over(a, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) => PutInPack(ref to, it));
                default: return op > RaidOp.Fetch ? LootResult.WrongSlot : LootResult.Ok; // the givers and tending are PlayerRaid's
            }
        }

        /// <summary>Loans, and what must stay within everybody's reach.</summary>
        static bool NotInPouch(in Item it) => it.Loan || it.Def is ItemCatalog.SaintsHand or ItemCatalog.LeadTag;

        static bool LockerOpen(in RaidContext c) => c.AtLocker && !c.Inside;

        static bool InPack(int place) => (uint)place < PackSlots;
        static bool InPouch(int place) => place >= PouchAt && place < PocketsAt;
        static bool InPockets(int place) => place >= PocketsAt && place < BodyAt;
        internal static bool OnBody(int place) => place >= BodyAt && place < BodyAt + BodySlots.Length;
        static bool InLocker(int place) => place >= LockerAt && place < StashAt;

        delegate LootResult Receiver<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h, Item it)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots;

        /// <summary>
        /// Take one thing from its place and hand it on. It all happens on a copy, which replaces the real
        /// thing only when everything worked out, a smaller pack included.
        /// </summary>
        static LootResult Over<TKit, TPack, TPouch, TLocker>(int place, in RaidContext c, ref Hands<TKit, TPack, TPouch, TLocker> h, RaidStash stash,
            Receiver<TKit, TPack, TPouch, TLocker> to)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            LootResult r = Reach(place, in c, in h, stash, out Item it);
            if (r != LootResult.Ok) return r;
            var after = h;
            Clear(ref after, place);
            r = to(ref after, it);
            if (r != LootResult.Ok) return r;
            if (!StillFits(ref after)) return LootResult.BagTooSmall;
            h = after;
            if (place >= StashAt) stash.Items[place - StashAt] = default;
            return LootResult.Ok;
        }

        /// <summary>The thing at a place, if this player may touch it now.</summary>
        static LootResult Reach<TKit, TPack, TPouch, TLocker>(int place, in RaidContext c, in Hands<TKit, TPack, TPouch, TLocker> h, RaidStash stash, out Item it)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            it = default;
            if (place >= StashAt)
            {
                if (!c.AtStash || stash == null) return LootResult.TooFar;
                // Only what has been searched can be taken, whatever a client asks for.
                if (place - StashAt >= stash.Seen) return LootResult.NothingThere;
                it = stash.Items[place - StashAt];
                it.Insured = false; // whoever takes it has it for good
            }
            else if (InLocker(place) && !LockerOpen(in c)) return LootResult.NeedsLocker;
            else it = Peek(in h, place);
            return it.IsEmpty ? LootResult.NothingThere : LootResult.Ok;
        }

        static LootResult Put<TKit, TPack, TPouch, TLocker>(int place, int spot, in RaidContext c, ref Hands<TKit, TPack, TPouch, TLocker> h, RaidStash stash)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            var part = (RaidPart)((spot >> 12) & 3);
            int x = spot & 15, y = (spot >> 4) & 127, rank = c.Rank, house = c.HouseRows;
            bool turned = (spot & 1 << 11) != 0, crew = c.Crew;
            if (part == RaidPart.Locker && !LockerOpen(in c)) return LootResult.NeedsLocker;
            return Over(place, in c, ref h, stash, (ref Hands<TKit, TPack, TPouch, TLocker> to, Item it) =>
            {
                // Moved inside its own grid a thing keeps its slot, so the client sees it glide and not blink.
                switch (part)
                {
                    case RaidPart.Pack: return RaidPack.Put(ref to.Pack, to.PackGrid, InPack(place) ? place : -1, it, x, y, turned);
                    case RaidPart.Pouch:
                        return crew && !InPouch(place) || NotInPouch(in it) ? LootResult.WrongSlot : RaidPack.Put(ref to.Pouch, PouchGrid(rank), InPouch(place) ? place - PouchAt : -1, it, x, y, turned);
                    case RaidPart.Pockets: return RaidPack.Put(ref to.Pouch, PocketGrid, InPockets(place) ? place - PouchAt : -1, it, x, y, turned);
                    default: return RaidPack.Put(ref to.Locker, LockerGrid(rank, house), InLocker(place) ? place - LockerAt : -1, it, x, y, turned);
                }
            });
        }

        internal static Item Peek<TKit, TPack, TPouch, TLocker>(in Hands<TKit, TPack, TPouch, TLocker> h, int place)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if (InPack(place)) return h.Pack.Get(place);
            if (InPouch(place) || InPockets(place)) return h.Pouch.Get(place - PouchAt);
            if (OnBody(place)) return h.Kit.Get((int)BodySlots[place - BodyAt]);
            return InLocker(place) ? h.Locker.Get(place - LockerAt) : default;
        }

        internal static void Clear<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h, int place)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if (InPack(place)) h.Pack.Set(place, default);
            else if (InPouch(place) || InPockets(place)) h.Pouch.Set(place - PouchAt, default);
            else if (OnBody(place)) h.Kit.Set((int)BodySlots[place - BodyAt], default);
            else if (InLocker(place)) h.Locker.Set(place - LockerAt, default);
        }

        /// <summary>After a pack change: is everything still inside the cells there are? Lays it out again if that helps.</summary>
        static bool StillFits<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            RaidGrid g = h.PackGrid;
            for (int i = 0; i < h.Pack.Length; i++)
            {
                Item it = h.Pack.Get(i);
                if (it.IsEmpty) continue;
                RaidPack.Shape(in it, it.Turned, out int wide, out int high);
                if (it.X + wide > g.Wide || it.Y + high > g.High) return RaidPack.Repack(ref h.Pack, in g);
            }
            return true;
        }

        static LootResult PutInPack<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h, Item it)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if (!StillFits(ref h)) return LootResult.BagTooSmall;
            RaidGrid g = h.PackGrid;
            LootResult r = RaidPack.Add(ref h.Pack, in g, it);
            if (r == LootResult.Ok) return r;
            // Perhaps it fits once the pack is tidy.
            return RaidPack.Repack(ref h.Pack, in g) ? RaidPack.Add(ref h.Pack, in g, it) : r;
        }

        /// <summary>A find goes into the pack; a small one that has no room there goes into a pocket.</summary>
        static LootResult Pocket<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h, Item it)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            var after = h;
            LootResult r = PutInPack(ref after, it);
            if (r == LootResult.Ok) { h = after; return r; }
            return RaidPack.Add(ref h.Pouch, PocketGrid, it) == LootResult.Ok ? LootResult.Ok : r;
        }

        /// <summary>Put on a piece that is in nobody's slot any more; what it replaces goes into the pack, loans go back.</summary>
        static LootResult Wear<TKit, TPack, TPouch, TLocker>(ref Hands<TKit, TPack, TPouch, TLocker> h, Item it)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            GearSlot to = SlotFor(in it, in h.Kit);
            if (to >= GearSlot.Count) return LootResult.WrongSlot;
            Item old = h.Kit.Get((int)to), other = default;
            if (GearRules.IsWeaponSlot(to))
            {
                GearSlot hand = GearRules.OtherHand(to);
                Item held = h.Kit.Get((int)hand);
                if (GearRules.IsMainHand(to) ? GearRules.IsTwoHanded(in it) : GearRules.IsTwoHanded(in held))
                {
                    other = held;
                    h.Kit.Set((int)hand, default);
                }
            }
            it.X = it.Y = 0;
            it.Turned = false;
            h.Kit.Set((int)to, it);
            foreach (Item off in stackalloc Item[] { old, other })
            {
                if (off.IsEmpty || off.Loan) continue;
                LootResult r = PutInPack(ref h, off);
                if (r != LootResult.Ok) return r;
            }
            return LootResult.Ok;
        }

        /// <summary>Where kit goes when it is just clicked: an empty place first, else the weaker one.</summary>
        public static GearSlot SlotFor<TKit>(in Item it, in TKit kit) where TKit : struct, IItemSlots
        {
            GearSlot best = GearSlot.Count;
            int worst = int.MaxValue;
            foreach (GearSlot s in BodySlots)
            {
                if (!RaidRules.Fits(in it, s)) continue;
                if (GearRules.IsOffHand(s) && GearRules.IsTwoHanded(kit.Get((int)GearRules.OtherHand(s)))) continue; // that hand is busy
                Item worn = kit.Get((int)s);
                int rank = worn.IsEmpty ? -1 : 2 * (int)worn.Rarity + (worn.Loan ? 0 : 1);
                if (rank >= worst) continue;
                worst = rank;
                best = s;
            }
            return best;
        }
    }
}
