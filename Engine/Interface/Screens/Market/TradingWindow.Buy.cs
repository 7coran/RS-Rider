using Sapien.Abilities;
using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Interface;

// Buying: shelves at the left, or a thing by its name; ten rows; and beside them what the chosen one means and costs.
public sealed partial class TradingWindow
{
    static readonly (string name, int[] shelves)[] Kinds =
    [
        ("ARMOUR", [0, 1, 2, 3, 4, 5]),
        ("WEAPONS", [.. Shelf.All.Where(s => s > 32 && s < 32 + (int)WeaponKind.Count)]),
        ("OTHER", [16, 17, 18]),
    ];
    static string ShelfName(int shelf) => shelf switch
    {
        0 => "Helms", 1 => "Shoulders", 2 => "Chest", 3 => "Gauntlets", 4 => "Legs", 5 => "Boots", 16 => "Trinkets", 17 => "Bags", 18 => "Everything else",
        _ => ItemCatalog.Get(ItemCatalog.WeaponId((WeaponKind)(shelf - 32))).Name + "s",
    };
    static readonly string[] Qualities = ["Any", "Uncommon", "Rare", "Epic", "Legendary"], Sorts = ["Cheapest", "Highest level", "Ending soon"];
    static readonly MarketSort[] SortOf = [MarketSort.Cheapest, MarketSort.BestItem, MarketSort.SoonestEnd];

    Line _find = null!, _price = null!, _least = null!;
    Element _shelves = null!, _hits = null!, _noHits = null!;
    readonly Dictionary<int, Element> _shelfRows = [];
    readonly Element[] _hitRows = new Element[14], _qualityKeys = new Element[5], _sortKeys = new Element[3];
    readonly Label[] _hitNames = new Label[14];
    readonly ushort[] _hitItems = new ushort[14];
    readonly Row[] _rows = new Row[Trafficker.Rows], _ownRows = new Row[Trafficker.Rows];
    Element _wear = null!, _onlyKey = null!;
    Label _onlyWords = null!, _count = null!, _nothing = null!, _ownCount = null!, _ownNothing = null!;
    ItemTip _card = null!;
    Element _deal = null!, _buyKey = null!, _offerKey = null!, _pick = null!;
    Label _dealWords = null!;

    int _shelf, _sort, _quality, _chosen = -1;
    ushort _only;
    bool _wearable, _bought;

    void BuildBuy(Element page)
    {
        var left = Ui.Box(page, "market-left");
        _find = new(left, _touch, this, "market-find", "Search by name", 24, false);
        _named["find"] = _find.Field;
        _shelves = Ui.Box(left, "market-shelves");
        foreach (var (name, shelves) in Kinds)
        {
            Ui.Text(_shelves, "eyebrow market-kind", name);
            foreach (int s in shelves)
            {
                int shelf = s;
                var row = _shelfRows[s] = _named["shelf" + s] = Ui.Box(_shelves, "market-shelf");
                Ui.Text(row, "market-shelf-name", ShelfName(s));
                _touch.Add(row, () => { (_shelf, _only) = (shelf, 0); Look(0, true); });
            }
        }
        _hits = Ui.Box(left, "market-shelves gone");
        for (int i = 0; i < _hitRows.Length; i++)
        {
            int at = i;
            _hitRows[i] = _named["hit" + i] = Ui.Box(_hits, "market-shelf");
            _hitNames[i] = Ui.Text(_hitRows[i], "market-shelf-name");
            _touch.Add(_hitRows[i], () => { _only = _hitItems[at]; _shelf = Shelf.Of(new Item { Def = _only }); _find.Field.Put(""); Quiet(); FindThings(); Look(0, true); });
        }
        _noHits = Ui.Text(_hits, "company-empty", "Nothing is called that.");

        var middle = Ui.Box(page, "market-middle");
        var tools = Ui.Box(middle, "market-tools");
        for (int i = 0; i < 5; i++)
        {
            int q = i;
            _touch.Add(_qualityKeys[i] = _named[Qualities[i]] = Ui.Box(tools, "chip market-chip q" + i), () => { _quality = q; Look(0, true); });
            Ui.Text(_qualityKeys[i], "chip-word", Qualities[i]);
        }
        _touch.Add(_wear = _named["wear"] = Ui.Box(tools, "chip market-chip market-gap"), () => { _wearable = !_wearable; Look(0, true); });
        Ui.Text(_wear, "chip-word", "I can wear it");
        Ui.Box(tools, "market-spring");
        for (int i = 0; i < 3; i++)
        {
            int s = i;
            _touch.Add(_sortKeys[i] = _named[Sorts[i]] = Ui.Box(tools, "chip market-chip"), () => { _sort = s; Look(0); });
            Ui.Text(_sortKeys[i], "chip-word", Sorts[i]);
        }
        _onlyKey = _named["only"] = Ui.Box(middle, "market-only gone");
        _onlyWords = Ui.Text(_onlyKey, "chip-word");
        Ui.Box(_onlyKey, "find-clear");
        _touch.Add(_onlyKey, () => { _only = 0; Look(0, true); });
        var list = Ui.Box(middle, "market-list");
        for (int i = 0; i < _rows.Length; i++) { int at = i; _rows[i] = new(list); _named["row" + i] = _rows[i].Box; _touch.Add(_rows[i].Box, () => Choose(at)); }
        _nothing = Ui.Text(list, "company-empty market-nothing");
        _count = Leaves(middle, "buy");

        var right = Ui.Box(page, "market-right");
        _pick = Ui.Text(right, "company-empty", "Choose something to see what it would change for you.");
        right.Add(_card = new ItemTip());
        _deal = Ui.Box(right, "market-deal");
        _dealWords = Ui.Text(_deal, "company-about");
        _touch.Add(_buyKey = _named["buy"] = Ui.Button(_deal, "button-main market-buy", "Buy"), () => Offer(true));
        _touch.Add(_offerKey = _named["offer"] = Ui.Button(_deal, "company-button market-buy", "Offer"), () => Offer(false));
    }

    /// <summary>The line under a list: how many there are, and the way to the next page.</summary>
    Label Leaves(Element parent, string name)
    {
        var foot = Ui.Box(parent, "market-foot");
        _touch.Add(_named[name + "-before"] = Ui.Button(foot, "button-step", "<"), () => Leaf(-1));
        var words = Ui.Text(foot, "market-count");
        _touch.Add(_named[name + "-next"] = Ui.Button(foot, "button-step", ">"), () => Leaf(1));
        return words;
    }

    /// <summary>Things of the catalogue whose name has what was typed in it. The number of the thing is asked for, words are not sent.</summary>
    void FindThings()
    {
        string typed = _find.Text.Trim();
        Ui.On(_shelves, "gone", typed != "");
        Ui.On(_hits, "gone", typed == "");
        int n = 0;
        if (typed != "")
            for (ushort id = 1; id < 260 && n < _hitRows.Length; id++)
            {
                ItemDef d = ItemCatalog.Get(id);
                if (d.Id != id || !d.IsWorn && d.Type is not (ItemType.Pattern or ItemType.Look)) continue;
                if (!typed.Split(' ').All(w => d.Name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                _hitItems[n] = id;
                Ui.Say(_hitNames[n++], d.Name);
            }
        for (int i = 0; i < _hitRows.Length; i++) Ui.On(_hitRows[i], "gone", i >= n);
        Ui.On(_noHits, "gone", n > 0);
    }

    void Look(int page, bool filter = false)
    {
        Choose(-1);
        if (filter || _hall.Ledger.Serial == 0) _hall.Ask(MarketOp.Filter, _only, _quality + (_wearable ? 8 : 0));
        _hall.Ask(MarketOp.Look, _shelf, page | (int)SortOf[_sort] << 8);
        _stale = true;
    }

    void Leaf(int by)
    {
        ref readonly var l = ref _hall.Ledger;
        int page = l.Page + by;
        if (_hall.Waiting > 0 || l.Loading || page < 0 || page >= l.Pages) return;
        Touch.Sound(HudSound.Tick);
        Choose(-1);
        if (_tab == Tab.Own) _hall.Ask(MarketOp.Look, MarketEdit.Own, page); else Look(page);
    }

    void Choose(int row) { _chosen = row; _stale = true; }

    /// <summary>The row that was chosen, if there is still something to do with it.</summary>
    bool Chosen(in MarketNews l, out MarketRow r)
    {
        r = _chosen >= 0 && !l.Loading ? l.Rows[_chosen] : default;
        return !r.Thing.IsEmpty;
    }

    void Offer(bool all)
    {
        ref readonly var l = ref _hall.Ledger;
        if (!Chosen(in l, out var r)) return;
        _bought = all;
        _hall.Ask(MarketOp.Offer, MarketEdit.Row(_chosen, l.Serial), all ? r.Buyout : r.Least);
    }

    void ShowRows(in MarketNews l, Row[] rows, Label count, Label nothing, string empty, string before)
    {
        // on the page of one's own sales nothing is too dear, and nobody asks what a thing would change
        int purse = rows == _ownRows ? int.MaxValue : _loot.Ledger.Wallet.Cores, shown = 0;
        bool known = !l.Loading && _hall.Waiting == 0 || l.Rows[0].Thing.Def != 0;
        for (int i = 0; i < rows.Length; i++)
        {
            bool any = known && !l.Rows[i].Thing.IsEmpty;
            Ui.On(rows[i].Box, "gone", !any);
            if (!any) continue;
            shown++;
            rows[i].Show(_loot, in l.Rows[i], purse);
            Ui.On(rows[i].Box, "chosen", i == _chosen);
        }
        Ui.Say(nothing, l.Loading ? "One moment, the clerk is looking." : empty);
        Ui.On(nothing, "gone", shown > 0);
        Ui.Say(count, l.Total == 0 || l.Loading ? "" : l.Pages > 1 ? "Page " + (l.Page + 1) + " of " + l.Pages + ", " + l.Total + " items" : l.Total == 1 ? "1 item" : l.Total + " items");
        Ui.On(_named[before + "-before"], "off", l.Page == 0);
        Ui.On(_named[before + "-next"], "off", l.Page + 1 >= l.Pages);
    }

    void ShowBuy(in MarketNews l)
    {
        foreach (var (s, row) in _shelfRows) Ui.On(row, "on", s == _shelf);
        for (int i = 0; i < 5; i++) Ui.On(_qualityKeys[i], "on", i == _quality);
        for (int i = 0; i < 3; i++) Ui.On(_sortKeys[i], "on", i == _sort);
        Ui.On(_wear, "on", _wearable);
        Ui.On(_onlyKey, "gone", _only == 0);
        if (_only != 0) Ui.Say(_onlyWords, "Only " + ItemCatalog.Get(_only).Name);
        // the page of one's own sales may still be the one that came last
        bool other = l.Shelf != _shelf;
        MarketNews none = default;
        none.Loading = true;
        ShowRows(in other ? ref none : ref l, _rows, _count, _nothing, "Nobody sells anything like that now.", "buy");
        bool any = !other && Chosen(in l, out _);
        Ui.On(_pick, "gone", any);
        Ui.On(_card, "gone", !any);
        Ui.On(_deal, "gone", !any);
        if (!any) return;
        Chosen(in l, out var r);
        _card.Show(_loot, in r.Thing, "FOR SALE", true, null);
        int purse = _loot.Ledger.Wallet.Cores;
        bool mine = (r.Marks & MarketMark.Mine) != 0, first = (r.Marks & MarketMark.First) != 0, shut = (r.Marks & (MarketMark.Gone | MarketMark.Waiting | MarketMark.Mine)) != 0;
        bool offers = r.Buyout == 0 || r.Least < r.Buyout;
        Ui.On(_buyKey, "gone", r.Buyout == 0 || mine);
        Ui.On(_buyKey, "off", shut || purse < r.Buyout);
        Ui.Say((Label)_buyKey[1], "Buy for " + Cores(r.Buyout));
        Ui.On(_offerKey, "gone", !offers || mine);
        Ui.On(_offerKey, "off", shut || first || purse < r.Least);
        Ui.Say((Label)_offerKey[1], "Offer " + Cores(r.Least));
        Ui.Say(_dealWords, (r.Marks & MarketMark.Gone) != 0 ? "Somebody was faster. It is gone." : (r.Marks & MarketMark.Waiting) != 0 ? "One moment, the hall is answering." : mine ? "This is yours. Look under Your sales to take it back."
            : first ? "Your offer is the highest. " + Time(r.Minutes) + "." : purse < r.Least ? "You have " + Cores(purse) + "." : r.Buyout > 0 && r.Buyout <= purse ? "You keep " + Cores(purse - r.Buyout) + " if you buy it." : "");
        Ui.On(_dealWords, "bad", !first && !mine && purse < r.Least);
    }
}
