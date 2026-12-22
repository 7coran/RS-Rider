using System.Runtime.InteropServices;
using Sapien.Abilities;
using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Interface;

/// <summary>An auction hall with other people's things in it, on the game's own shelves and mailbox but without a server: what its screens are tested and photographed with.</summary>
public sealed class StandHall : TradingView
{
    const long Me = 1;
    readonly Stand _stand;
    readonly Dictionary<int, Shelf> _shelves = Shelf.All.ToDictionary(s => s, _ => new Shelf());
    readonly Queue<(MarketOp op, int a, int b)> _line = [];
    readonly long[] _ids = new long[Trafficker.Rows];
    public readonly Mailbox Box = new();
    MarketNews _news;
    long _next = 1, _now = 100_000;
    int _wait;
    public bool Bank, Away;

    public StandHall(Stand stand)
    {
        _stand = stand;
        Hours = 24;
        var dice = new Random(4);
        foreach (int s in Shelf.All)
            for (int i = 0; i < (s == 18 ? 0 : s == 1 ? 34 : 13); i++)
            {
                ushort def = s < 6 ? ItemCatalog.ArmourId((ArmourSet)dice.Next(5), (GearSlot)s) : s >= 32 ? ItemCatalog.WeaponId((WeaponKind)(s - 32)) : s == 16 ? ItemCatalog.TrinketId(dice.Next(ItemCatalog.TrinketCount)) : ItemCatalog.Satchel;
                var rarity = (Rarity)Math.Min(4, dice.Next(9) / 2);
                int price = (3 + dice.Next(20)) * (1 + (int)rarity * (int)rarity);
                bool offers = dice.Next(3) == 0;
                _shelves[s].Add(new() { Id = _next++, Seller = 5, Thing = Item.Gear(def, 14 + dice.Next(14), rarity, rarity >= Rarity.Rare ? (Trait)(1 + dice.Next(4)) : Trait.None), Start = offers ? Math.Max(1, price / 2) : price, Buyout = dice.Next(9) == 0 ? 0 : price, Ends = _now + dice.Next(5, 2880) * 60 }, _now);
            }
        foreach (var shelf in _shelves.Values) if (shelf.Things.Count > 3) shelf.Offer(shelf.Things[3].Id, default, 7, shelf.Things[3].Start, _now);
        Post(MailKind.Sold, default, Item.Gear(ItemCatalog.ArmourId(ArmourSet.Dragonscale, GearSlot.Chest), 21, Rarity.Epic), 133);
        Post(MailKind.Unsold, Item.Gear(ItemCatalog.WeaponId(WeaponKind.Hammer), 17, Rarity.Uncommon), default, 0);
        Post(MailKind.Outbid, default, Item.Gear(ItemCatalog.WeaponId(WeaponKind.Longbow), 25, Rarity.Legendary), 210);
        ShowBox();
    }

    int Hours { set => _news.Hours = value; }
    void Post(MailKind kind, Item thing, Item about, int cores) => Box.Put(new() { Kind = kind, Thing = thing, About = about, Cores = cores, At = _now, Deal = _next++ });

    public override bool AtHall => !Bank && !Away;
    public override bool AtMail => !Away;
    public override ref readonly MarketNews Ledger => ref _news;
    public override int Waiting => _line.Count;
    public override void Ask(MarketOp op, int a = 0, int b = 0) => _line.Enqueue((op, a, b));

    /// <summary>A sixtieth of a second: a request is answered after four of them.</summary>
    public void Step()
    {
        if (_line.Count == 0 || ++_wait < 4) return;
        _wait = 0;
        var (op, a, b) = _line.Dequeue();
        _news.Ack++;
        _news.Result = Run(op, a, b);
        Send();
        Fill();
        ShowBox();
        Answered?.Invoke(op, _news.Result);
    }

    LootResult Run(MarketOp op, int a, int b)
    {
        ref var g = ref _stand.Player.Goods.Goods;
        int row = op is MarketOp.Offer or MarketOp.Withdraw ? a & 15 : 0;
        if (op is MarketOp.Offer or MarketOp.Withdraw && (a >> 4 != _news.Serial || _ids[row] == 0)) return LootResult.NothingThere;
        ref var r = ref _news.Rows[row];
        switch (op)
        {
            case MarketOp.Look:
                (_news.Shelf, _news.Page, _news.Sort, _news.Serial) = ((byte)a, (byte)b, (MarketSort)(b >> 8), (byte)(_news.Serial + 1 & 63));
                Array.Clear(_ids);
                break;
            case MarketOp.Filter: (_news.OnlyItem, _news.AtLeast, _news.Wearable) = ((ushort)a, (Rarity)(b & 7), (b & 8) != 0); break;
            case MarketOp.Price:
                Item like = g.Bag[a];
                _news.Going = _shelves[Shelf.Of(in like)].Things.Where(l => l.Thing.Def == like.Def && l.Thing.Rarity >= like.Rarity && l.Buyout > 0).Select(l => l.Buyout).DefaultIfEmpty(0).Min();
                break;
            case MarketOp.Start: _news.Start = b; break;
            case MarketOp.Buyout: _news.Buyout = b; break;
            case MarketOp.Hours: _news.Hours = a; break;
            case MarketOp.Sell:
                Item it = g.Bag[a];
                if (it.IsEmpty || !LootEdit.Marked(in it, b)) return LootResult.NothingThere;
                if (!TradeDeal.CanTrade(in it)) return LootResult.NotForTrade;
                g.Bag[a] = default;
                _shelves[Shelf.Of(in it)].Add(new() { Id = _next++, Seller = Me, Thing = it, Start = _news.Start, Buyout = _news.Buyout, Ends = _now + _news.Hours * 3600 }, _now);
                break;
            case MarketOp.Offer:
                if (b < r.Least || b > g.Wallet.Cores) return LootResult.NotEnoughCores;
                g.Wallet.AddCores(-b);
                _shelves[Shelf.Of(in r.Thing)].Offer(_ids[row], r.Thing, Me, b, _now);
                break;
            case MarketOp.Withdraw: _shelves[Shelf.Of(in r.Thing)].Withdraw(_ids[row], Me, _now); break;
            case MarketOp.Collect: return Box.Collect(a, b, ref g.Bag, ref g.Wallet, Inventory.Space(in g.Gear));
            case MarketOp.CollectAll:
                var how = LootResult.NothingThere;
                while (Box.Here.Count > 0 && (how = Box.Collect(0, 0, ref g.Bag, ref g.Wallet, Inventory.Space(in g.Gear))) == LootResult.Ok) { }
                return how;
        }
        return LootResult.Ok;
    }

    void Send()
    {
        foreach (var shelf in _shelves.Values) { foreach (var (account, mail) in shelf.Out) if (account == Me) Box.Put(in mail); shelf.Out.Clear(); }
    }

    void Fill()
    {
        bool fresh = Array.TrueForAll(_ids, i => i == 0);
        var all = _news.Shelf == MarketEdit.Own ? _shelves.Values.SelectMany(s => s.Things).Where(l => l.Seller == Me || l.Bidder == Me)
            : _shelves[_news.Shelf].Things.Where(l => (_news.OnlyItem == 0 || l.Thing.Def == _news.OnlyItem) && l.Thing.Rarity >= _news.AtLeast && (!_news.Wearable || l.Thing.BaseLevel <= _stand.Player.Goods.Goods.Level + GearRules.LevelsAhead));
        var found = all.OrderBy(l => _news.Sort switch { MarketSort.Cheapest => l.Buyout > 0 ? l.Buyout : l.Next, MarketSort.BestItem => -GearRules.ItemLevel(l.Thing), _ => l.Ends }).ToList();
        if (fresh) (_news.Total, _news.Pages) = (found.Count, (byte)((found.Count + 9) / 10));
        for (int i = 0; i < _ids.Length; i++)
        {
            int k = _news.Page * 10 + i;
            if (fresh) (_ids[i], _news.Rows[i]) = k < found.Count ? (found[k].Id, Shown(found[k])) : default;
            else if (_ids[i] != 0) { int at = found.FindIndex(l => l.Id == _ids[i]); if (at < 0) _news.Rows[i].Marks = MarketMark.Gone; else _news.Rows[i] = Shown(found[at]); }
        }
    }

    MarketRow Shown(Listing l) => new() { Thing = l.Thing, Bid = l.Bid, Least = l.Least, Buyout = l.Buyout, Minutes = (short)((l.Ends - _now) / 60), Marks = l.Seller == Me ? MarketMark.Mine : l.Bidder == Me && l.Bid > 0 ? MarketMark.First : MarketMark.None };

    void ShowBox()
    {
        (_news.Letters, _news.Mail) = (Box.Here.Count, default);
        CollectionsMarshal.AsSpan(Box.Here).CopyTo(((Span<Mail>)_news.Mail));
    }
}
