using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Loot;

namespace Sapien.Market
{
    /// <summary>What a player asks for at the auction hall and its mailbox. Stable order: it is sent.</summary>
    public enum MarketOp : byte
    {
        None,
        /// <summary>A = shelf (<see cref="Shelf.Of"/>, or <see cref="MarketEdit.Own"/>), B = page, and the <see cref="MarketSort"/> from bit 8 on.</summary>
        Look,
        /// <summary>B = the lowest offer, B = the price to have it at once (0 = none), and A = hours, for the next <see cref="Sell"/>.</summary>
        Start, Buyout, Hours,
        /// <summary>A = bag slot, B = <see cref="LootEdit.Mark"/> of the thing.</summary>
        Sell,
        /// <summary>A = <see cref="MarketEdit.Row"/>, B = cores. As many as its price: it is bought.</summary>
        Offer,
        /// <summary>A = row.</summary>
        Withdraw,
        /// <summary>A = place in the mailbox, B = <see cref="Mailbox.Mark"/>.</summary>
        Collect,
        /// <summary>All of it, as far as there is room.</summary>
        CollectAll,
        /// <summary>For the next <see cref="Look"/>: A = only this item of the catalogue (0 = all), B = the least <see cref="Rarity"/>, plus 8 for only what they can wear now.</summary>
        Filter,
        /// <summary>A = bag slot: what the cheapest thing like it costs (<see cref="MarketNews.Going"/>).</summary>
        Price,
        Count,
    }

    public enum MarketSort : byte { SoonestEnd, Cheapest, BestItem, Count }

    /// <summary>Requests to the hall, in the input's edit fields like those for items.</summary>
    public static class MarketEdit
    {
        public const int First = 210;
        /// <summary>The shelf that shows a player's own sales and offers.</summary>
        public const int Own = 255;
        public static bool IsMarket(byte index) => index > First && index < First + (int)MarketOp.Count;
        public static byte Index(MarketOp op) => (byte)(First + (int)op);
        public static MarketOp Op(byte index) => IsMarket(index) ? (MarketOp)(index - First) : MarketOp.None;
        /// <summary>A row of the page the player had before them; on any other page the request does nothing.</summary>
        public static int Row(int row, int serial) => row | (serial & 63) << 4;
    }

    /// <summary>A line on a page of the hall.</summary>
    public struct MarketRow
    {
        public Item Thing;
        /// <summary>The highest offer so far, the least to offer now, and the price to have it at once (0 = none).</summary>
        public int Bid, Least, Buyout;
        public short Minutes;
        public MarketMark Marks;
    }

    [Flags]
    public enum MarketMark : byte
    {
        None = 0,
        /// <summary>They sell it.</summary>
        Mine = 1,
        /// <summary>Theirs is the highest offer.</summary>
        First = 2,
        /// <summary>On its way to the hall: one moment.</summary>
        Waiting = 4,
        /// <summary>Not for sale any more.</summary>
        Gone = 8,
    }

    [InlineArray(Trafficker.Rows)] public struct MarketRows { MarketRow _first; }

    /// <summary>The page a player looks at, and their mailbox: what its owner is sent.</summary>
    public struct MarketNews
    {
        public byte Ack; public LootResult Result;
        public byte Shelf, Page, Pages;
        /// <summary>Another one for every page that was asked for.</summary>
        public byte Serial;
        public MarketSort Sort;
        /// <summary>The hall is being asked: one moment.</summary>
        public bool Loading;
        /// <summary>Things on this shelf.</summary>
        public int Total;
        /// <summary>For the next sale.</summary>
        public int Start, Buyout, Hours;
        /// <summary>The lowest price asked for the same item of at least the quality of the one in question; 0 = nobody sells one, -1 = being looked up.</summary>
        public int Going;
        public ushort OnlyItem; public Rarity AtLeast; public bool Wearable;
        public MarketRows Rows;
        /// <summary>Things in the mailbox, newest last.</summary>
        public int Letters;
        public MailSlots Mail;
    }

    /// <summary>One player at the auction hall and at their mailbox. Server only.</summary>
    public sealed class Trafficker
    {
        public const int Rows = 10;
        const float Reach = 3f;

        readonly Belongings _goods;
        readonly Mailbox _box;
        readonly AuctionHall _hall;
        readonly long _account;
        public MarketNews Mine;
        /// <summary>Goes up whenever <see cref="Mine"/> changes; 0 until there is something to tell.</summary>
        public int Version { get; private set; }
        /// <summary>Goes up when something went between the character, the account and the hall.</summary>
        public int Passed { get; private set; }
        int _boxSeen, _watched;
        /// <summary>The auctions in the rows, which stay in their places until another page is asked for.</summary>
        readonly long[] _ids = new long[Rows];
        readonly byte[] _shelf = new byte[Rows];
        bool _open;
        Item _priced;
        /// <summary>For the length of one call; the game's thread has one.</summary>
        [ThreadStatic] static List<Listing> s_things;
        static List<Listing> s_all => s_things ??= new List<Listing>();

        internal Trafficker(Belongings goods, Mailbox box, AuctionHall hall, long account)
        {
            (_goods, _box, _hall, _account) = (goods, box, hall, account);
            Mine.Hours = 24;
        }

        internal void Step(int tick, ILootPlaces places, Vector3 at)
        {
            if (_boxSeen != _box.Version)
            {
                bool had = _boxSeen != 0 || _box.Here.Count > 0;
                _boxSeen = _box.Version;
                ShowBox();
                if (had) Version++;
            }
            ref var input = ref _goods.Body.Seat.Input;
            if (MarketEdit.IsMarket(input.EditIndex) && LootEdit.Sequence(input.EditValue) is var sequence && sequence != Mine.Ack)     // a repeat of the last request does nothing
            {
                Mine.Ack = sequence;
                Mine.Result = Run(MarketEdit.Op(input.EditIndex), LootEdit.A(input.EditValue), LootEdit.B(input.EditValue), places, at);
                _watched = tick;
                Version++;
            }
            if (Mine.Going < 0 && _hall.Look(Shelf.Of(in _priced), s_all)) { Mine.Going = Cheapest(s_all, in _priced); Version++; }
            // a page is kept up to date for as long as somebody may be looking at it
            if (_open && Mine.Loading) { if (Fill()) Version++; }
            else if (_open && tick % 30 == 0) { if (tick - _watched > 60 * 60) _open = false; else if (Renew()) Version++; }
        }

        LootResult Run(MarketOp op, int a, int b, ILootPlaces places, Vector3 at)
        {
            if (_goods.InRaid || _goods.Body.Dead) return LootResult.NotNow;
            bool hall = places?.AuctionHall(at, Reach) == true;
            if (!hall && !(op is MarketOp.Collect or MarketOp.CollectAll && places?.Bank(at, Reach) == true)) return LootResult.TooFar;
            ref var g = ref _goods.Goods;
            switch (op)
            {
                case MarketOp.Look:
                    if (a != MarketEdit.Own && Array.IndexOf(Shelf.All, a) < 0) return LootResult.WrongSlot;
                    (Mine.Shelf, Mine.Page, Mine.Sort) = ((byte)a, (byte)b, (MarketSort)Math.Min(b >> 8, (int)MarketSort.Count - 1));
                    Mine.Serial = (byte)(Mine.Serial + 1 & 63);
                    (_open, Mine.Loading, Mine.Rows) = (true, true, default);
                    Array.Clear(_ids);
                    return LootResult.Ok;
                case MarketOp.Filter:
                    (Mine.OnlyItem, Mine.AtLeast, Mine.Wearable) = ((ushort)a, (Rarity)(b & 7), (b & 8) != 0);
                    return LootResult.Ok;
                case MarketOp.Price:
                    if ((uint)a >= BagSlots.Size || g.Bag[a].IsEmpty) return LootResult.NothingThere;
                    (_priced, Mine.Going) = (g.Bag[a], -1);
                    return LootResult.Ok;
                case MarketOp.Start: Mine.Start = Math.Min(b, Shelf.MostPrice); return LootResult.Ok;
                case MarketOp.Buyout: Mine.Buyout = Math.Min(b, Shelf.MostPrice); return LootResult.Ok;
                case MarketOp.Hours: Mine.Hours = Math.Clamp(a, 1, 48); return LootResult.Ok;
                case MarketOp.Sell:
                {
                    if ((uint)a >= BagSlots.Size) return LootResult.WrongSlot;
                    Item it = g.Bag[a];
                    if (it.IsEmpty || !LootEdit.Marked(in it, b)) return LootResult.NothingThere;
                    if (it.Kit || !TradeDeal.CanTrade(in it)) return LootResult.NotForTrade;
                    if (Mine.Start <= 0 || Mine.Buyout != 0 && Mine.Buyout < Mine.Start) return LootResult.NotEnoughCores;
                    if (_box.Deals.Count >= Mailbox.MostDeals) return LootResult.NoRoom;
                    int shelf = Shelf.Of(in it);
                    g.Bag[a] = default;
                    long id = _hall.List(shelf, _account, it, Mine.Start, Mine.Buyout, _hall.Now + Mine.Hours * 3600L);
                    _box.Deals.Add(new Deal { Id = id, Shelf = (byte)shelf, Selling = true, Thing = it, Start = Mine.Start, Buyout = Mine.Buyout });
                    Pass();
                    return LootResult.Ok;
                }
                case MarketOp.Offer:
                {
                    int row = Row(a);
                    if (row < 0 || (Mine.Rows[row].Marks & MarketMark.Gone) != 0) return LootResult.NothingThere;
                    ref var r = ref Mine.Rows[row];
                    if ((r.Marks & (MarketMark.Mine | MarketMark.Waiting)) != 0) return LootResult.NotNow;
                    if (r.Buyout > 0) b = Math.Min(b, r.Buyout);
                    if (b < r.Least || b > g.Wallet.Cores || b <= 0) return LootResult.NotEnoughCores;
                    if (_box.Deals.Count >= Mailbox.MostDeals) return LootResult.NoRoom;
                    g.Wallet.AddCores(-b);
                    _hall.Offer(_shelf[row], _account, _ids[row], r.Thing, b);
                    _box.Deals.Add(new Deal { Id = _ids[row], Shelf = _shelf[row], Thing = r.Thing, Start = b });
                    r.Marks |= MarketMark.Waiting;
                    Pass();
                    return LootResult.Ok;
                }
                case MarketOp.Withdraw:
                {
                    int row = Row(a);
                    if (row < 0 || (Mine.Rows[row].Marks & MarketMark.Mine) == 0) return LootResult.NothingThere;
                    if (Mine.Rows[row].Bid > 0) return LootResult.NotNow;
                    _hall.Withdraw(_shelf[row], _account, _ids[row], Mine.Rows[row].Thing);
                    return LootResult.Ok;
                }
                case MarketOp.Collect:
                {
                    var r = _box.Collect(a, b, ref g.Bag, ref g.Wallet, Inventory.Space(in g.Gear));
                    if (r == LootResult.Ok) Pass();
                    return r;
                }
                case MarketOp.CollectAll:
                {
                    var r = LootResult.NothingThere;
                    bool any = false;
                    for (int i = 0; i < _box.Here.Count;)
                    {
                        var one = _box.Collect(i, 0, ref g.Bag, ref g.Wallet, Inventory.Space(in g.Gear));
                        if (one == LootResult.Ok) any = true; else i++;
                        if (r is LootResult.NothingThere or LootResult.Ok) r = one;
                    }
                    if (any) Pass();
                    return r;
                }
                default: return LootResult.NotNow;
            }
        }

        void Pass()
        {
            _box.Changed();
            Passed++;
            _goods.Traded();
        }

        int Row(int a) => a >> 4 == Mine.Serial && (a & 15) < Rows && _ids[a & 15] != 0 ? a & 15 : -1;

        void ShowBox()
        {
            Mine.Letters = _box.Here.Count;
            Mine.Mail = default;
            for (int i = 0; i < _box.Here.Count; i++) Mine.Mail[i] = _box.Here[i];
        }

        // ---------------------------------------------------------------- the page

        static int Cheapest(List<Listing> shelf, in Item like)
        {
            int least = 0;
            foreach (Listing l in shelf)
                if (l.Thing.Def == like.Def && l.Thing.Rarity >= like.Rarity && l.Buyout > 0 && (least == 0 || l.Buyout < least)) least = l.Buyout;
            return least;
        }

        bool Wanted(in Listing l) =>
            l.Ends > _hall.Now && (Mine.OnlyItem == 0 || l.Thing.Def == Mine.OnlyItem) && l.Thing.Rarity >= Mine.AtLeast && (!Mine.Wearable || l.Thing.BaseLevel <= _goods.Goods.Level + GearRules.LevelsAhead);

        /// <summary>True once the page is there.</summary>
        bool Fill()
        {
            var found = new List<(Listing l, byte shelf)>();
            if (Mine.Shelf == MarketEdit.Own)
            {
                foreach (Deal d in _box.Deals)
                {
                    if (found.Exists(f => f.l.Id == d.Id)) continue;
                    bool there = _hall.Find(d.Shelf, in d.Thing, d.Id, out var l, out bool known);
                    if (!known) return false;
                    // not there yet, or not any more and the letter about it is still on its way
                    found.Add((there ? l : new Listing { Id = d.Id, Thing = d.Thing, Start = d.Start, Buyout = d.Buyout, Seller = d.Selling ? _account : 0 }, d.Shelf));
                }
            }
            else
            {
                if (!_hall.Look(Mine.Shelf, s_all)) return false;
                foreach (Listing l in s_all) if (Wanted(in l)) found.Add((l, Mine.Shelf));
                found.Sort((x, y) => Mine.Sort switch
                {
                    MarketSort.Cheapest => (x.l.Buyout > 0 ? x.l.Buyout : x.l.Next).CompareTo(y.l.Buyout > 0 ? y.l.Buyout : y.l.Next),
                    MarketSort.BestItem => GearRules.ItemLevel(y.l.Thing).CompareTo(GearRules.ItemLevel(x.l.Thing)),
                    _ => x.l.Ends.CompareTo(y.l.Ends),
                } is var c && c != 0 ? c : x.l.Id.CompareTo(y.l.Id));
            }
            Mine.Total = found.Count;
            Mine.Pages = (byte)Math.Min(255, (found.Count + Rows - 1) / Rows);
            Mine.Page = (byte)Math.Min(Mine.Page, Math.Max(0, Mine.Pages - 1));
            for (int i = 0; i < Rows; i++)
            {
                int k = Mine.Page * Rows + i;
                (_ids[i], _shelf[i], Mine.Rows[i]) = k < found.Count ? (found[k].l.Id, found[k].shelf, Shown(found[k].l)) : default;
            }
            Mine.Loading = false;
            return true;
        }

        /// <summary>The same rows as they are now. True when something changed.</summary>
        bool Renew()
        {
            bool any = false;
            for (int i = 0; i < Rows; i++)
            {
                long id = _ids[i];
                MarketRow old = Mine.Rows[i], now = old;
                if (id == 0) continue;
                bool there = _hall.Find(_shelf[i], in old.Thing, id, out var l, out bool known);
                if (!known) continue;
                if (there) now = Shown(l);
                else if (_box.Deals.Exists(d => d.Id == id)) now.Marks |= MarketMark.Waiting;
                else now.Marks = MarketMark.Gone;
                if (now.Bid == old.Bid && now.Least == old.Least && now.Minutes == old.Minutes && now.Marks == old.Marks) continue;
                Mine.Rows[i] = now;
                any = true;
            }
            return any;
        }

        MarketRow Shown(Listing l)
        {
            var r = new MarketRow { Thing = l.Thing, Bid = l.Bid, Least = l.Least, Buyout = l.Buyout, Minutes = (short)Math.Clamp((l.Ends - _hall.Now + 59) / 60, 0, 32000) };
            if (l.Seller == _account) r.Marks |= MarketMark.Mine;
            if (l.Bidder == _account && l.Bid > 0) r.Marks |= MarketMark.First;
            // a sale that has not reached the shelf, or an offer the shelf does not know of
            if (l.Ends == 0 || _box.Deals.Exists(d => d.Id == l.Id && !d.Selling && !(l.Bidder == _account && l.Bid == d.Start))) r.Marks |= MarketMark.Waiting;
            return r;
        }
    }
}
