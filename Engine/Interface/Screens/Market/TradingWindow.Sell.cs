using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Interface;

// Selling: a thing out of the bags and its price; then what is up for sale, and the post.
public sealed partial class TradingWindow
{
    static readonly int[] Lengths = [12, 24, 48];

    readonly List<ItemSlot> _bagSlots = [];
    Element _bagGrid = null!, _form = null!, _formEmpty = null!, _offers = null!, _offersBox = null!, _sellKey = null!, _ownKey = null!, _ownDeal = null!;
    readonly Element[] _lengthKeys = new Element[3];
    Label _going = null!, _get = null!, _ownWords = null!;
    ItemTip _sellCard = null!, _ownCard = null!;
    Roll<Letter> _letters = null!;
    Element _takeAll = null!;
    /// <summary>What others ask for the same thing.</summary>
    readonly Row[] _otherRows = new Row[5];
    Element _others = null!;
    Label _othersName = null!;
    int _othersShelf;
    int _selling = -1, _length = 1, _goingSeen = int.MinValue, _priceSeen = -1, _leastSeen = -1;
    bool _open, _asked;
    Item _sellFor;

    void BuildSell(Element page)
    {
        var left = Ui.Box(page, "market-bags");
        Ui.Text(left, "eyebrow market-kind", "CHOOSE WHAT TO SELL");
        _bagGrid = Ui.Box(left, "market-grid");
        var side = Ui.Box(page, "market-sell");
        var right = Ui.Box(side, "market-sell-top");
        _formEmpty = Ui.Text(right, "company-empty", "Choose a thing from your bags. Worn, upgraded and kept things stay with you.");
        _form = Ui.Box(right, "market-form gone");
        _form.Add(_sellCard = new ItemTip());
        var ask = Ui.Box(_form, "market-ask");
        _going = Ui.Text(ask, "company-about");
        _price = Amount(ask, "YOUR PRICE", "price");
        _offers = _named["offers"] = Ui.Box(ask, "market-offers");
        Ui.Text(_offers, "toggle-word", "Take lower offers too");
        Ui.Box(Ui.Box(_offers, "toggle"), "toggle-knob");
        _touch.Add(_offers, () => { _open = !_open; if (_open && _least.Value == 0) _least.Value = Math.Max(1, _price.Value / 2); _priceSeen = -1; });
        _offersBox = Ui.Box(ask, "gone");
        _least = Amount(_offersBox, "LOWEST OFFER YOU TAKE", "least");
        Ui.Text(ask, "eyebrow market-kind", "HOW LONG");
        var lengths = Ui.Box(ask, "market-lengths");
        for (int i = 0; i < 3; i++)
        {
            int at = i;
            _touch.Add(_lengthKeys[i] = _named[Lengths[i] + " h"] = Ui.Box(lengths, "chip market-chip"), () => _length = at);
            Ui.Text(_lengthKeys[i], "chip-word", Lengths[i] + " hours");
        }
        _get = Ui.Text(ask, "company-note");
        _touch.Add(_sellKey = _named["sell"] = Ui.Button(ask, "button-main market-buy", "Put it up for sale"), Sell);
        _others = Ui.Box(side, "market-others gone");
        _othersName = Ui.Text(_others, "eyebrow market-kind");
        for (int i = 0; i < _otherRows.Length; i++) _otherRows[i] = new(_others);
    }

    /// <summary>A price: typed, or pressed up and down.</summary>
    Line Amount(Element parent, string title, string name)
    {
        Ui.Text(parent, "eyebrow market-kind", title);
        var row = Ui.Box(parent, "market-amount");
        Line line = null!;
        void By(int n) { line.Value = Math.Clamp(line.Value + n, 1, Shelf.MostPrice); _priceSeen = -1; }
        _touch.Add(_named[name + "-10"] = Ui.Button(row, "button-step market-step", "\u221210"), () => By(-10));
        _touch.Add(_named[name + "-1"] = Ui.Button(row, "button-step market-step", "\u22121"), () => By(-1));
        line = new(row, _touch, this, "market-number", "0", 5, true);
        _named[name] = line.Field;
        _touch.Add(_named[name + "+1"] = Ui.Button(row, "button-step market-step", "+1"), () => By(1));
        _touch.Add(_named[name + "+10"] = Ui.Button(row, "button-step market-step", "+10"), () => By(10));
        return line;
    }

    void ChooseToSell(int at)
    {
        _selling = at;
        _sellFor = at < 0 ? default : _loot.Bag.Get(at);
        _price.Value = 0; _least.Value = 0;
        (_open, _goingSeen, _asked) = (false, int.MinValue, false);
        _stale = true;
        if (at < 0) return;
        _hall.Ask(MarketOp.Price, at);
        _asked = true;
        // and what others have up for sale of the kind, cheapest first
        _hall.Ask(MarketOp.Filter, _sellFor.Def, 0);
        _hall.Ask(MarketOp.Look, _othersShelf = Shelf.Of(in _sellFor), (int)MarketSort.Cheapest << 8);
    }

    void Sell()
    {
        int price = Math.Min(_price.Value, Shelf.MostPrice), least = _open ? Math.Min(_least.Value, price) : price;
        if (_selling < 0 || price <= 0 || least <= 0) return;
        _hall.Ask(MarketOp.Start, 0, least);
        _hall.Ask(MarketOp.Buyout, 0, price);
        _hall.Ask(MarketOp.Hours, Lengths[_length]);
        _hall.Ask(MarketOp.Sell, _selling, LootEdit.Mark(in _sellFor));
        ChooseToSell(-1);
    }

    /// <summary>Every frame, because the bags change by themselves; only what is new is drawn.</summary>
    void ShowSell(in MarketNews l)
    {
        GearSlots gear = _loot.Gear;
        int space = Inventory.Space(in gear);
        while (_bagSlots.Count < space)
        {
            int at = _bagSlots.Count;
            var s = new ItemSlot("");
            _bagSlots.Add(s);
            _bagGrid.Add(s);
            _named["bag" + at] = s;
            _touch.Add(s, () => { if (TradeDeal.CanTrade(_loot.Bag.Get(at)) && !_loot.Bag.Get(at).Kit) ChooseToSell(at); else if (!_loot.Bag.Get(at).IsEmpty) Answer(MarketOp.Sell, LootResult.NotForTrade); });
        }
        Ui.On(_bagGrid, "many", space > 80);
        for (int i = 0; i < _bagSlots.Count; i++)
        {
            Ui.On(_bagSlots[i], "gone", i >= space);
            if (i >= space) continue;
            Item it = _loot.Bag.Get(i);
            _bagSlots[i].Show(in it, -1, it.IsEmpty ? ItemSlot.Mark.None : (TradeDeal.CanTrade(in it) ? 0 : ItemSlot.Mark.Faded) | (i == _selling ? ItemSlot.Mark.Chosen : 0));
        }
        // it was moved, worn or broken down meanwhile
        if (_selling >= 0 && _loot.Bag.Get(_selling) != _sellFor) ChooseToSell(-1);
        bool any = _selling >= 0;
        Ui.On(_form, "gone", !any);
        Ui.On(_formEmpty, "gone", any);
        if (!any) return;
        int going = _asked && _hall.Waiting > 0 ? -1 : l.Going;
        if (going != _goingSeen)
        {
            _goingSeen = going;
            _sellCard.Show(_loot, in _sellFor, "SELLING", false, null);
            Ui.Say(_going, going < 0 ? "Looking up what others ask." : going == 0 ? "Nobody sells one like it. The price is yours to make." : "The cheapest " + ItemCatalog.Get(_sellFor).Name + " as good as yours costs " + Cores(going) + ".");
            // just under the cheapest one, which is what most would type
            if (going >= 0) { _asked = false; if (_price.Value == 0) _price.Value = going > 1 ? going - 1 : 5 * (1 + (int)_sellFor.Rarity); _priceSeen = -1; }
        }
        Ui.On(_offers[1], "on", _open);
        Ui.On(_offersBox, "gone", !_open);
        for (int i = 0; i < 3; i++) Ui.On(_lengthKeys[i], "on", i == _length);
        int price = _price.Value, least = _least.Value;
        if (price == _priceSeen && least == _leastSeen) return;
        (_priceSeen, _leastSeen) = (price, least);
        bool wrong = _open && least > price;
        Ui.Say(_get, price > Shelf.MostPrice ? "At most " + Shelf.MostPrice + " cores." : wrong ? "Offers cannot begin above the price." : price > 0 ? "You get " + (_open && least < price ? least - Shelf.Fee(least) + " to " : "") + Cores(price - Shelf.Fee(price)) + (Shelf.Fee(price) > 0 ? ". The hall keeps a twentieth." : ".") : "");
        Ui.On(_sellKey, "off", price <= 0 || price > Shelf.MostPrice || wrong || _open && least <= 0);
    }

    void ShowOthers(in MarketNews l)
    {
        bool here = _selling >= 0 && !l.Loading && l.Shelf == _othersShelf && l.OnlyItem == _sellFor.Def && l.Total > 0;
        Ui.On(_others, "gone", !here);
        if (!here) return;
        Ui.Say(_othersName, "ON SALE NOW: " + ItemCatalog.Get(_sellFor).Name.ToUpperInvariant());
        for (int i = 0; i < _otherRows.Length; i++)
        {
            bool any = !l.Rows[i].Thing.IsEmpty;
            Ui.On(_otherRows[i].Box, "gone", !any);
            if (any) _otherRows[i].Show(_loot, in l.Rows[i], int.MaxValue);
        }
    }

    // ---------------------------------------------------------------- one's own sales and offers

    void BuildOwn(Element page)
    {
        var middle = Ui.Box(page, "market-middle market-wide");
        var list = Ui.Box(middle, "market-list");
        for (int i = 0; i < _ownRows.Length; i++) { int at = i; _ownRows[i] = new(list); _named["own" + i] = _ownRows[i].Box; _touch.Add(_ownRows[i].Box, () => Choose(at)); }
        _ownNothing = Ui.Text(list, "company-empty market-nothing");
        _ownCount = Leaves(middle, "own");
        var right = Ui.Box(page, "market-right");
        right.Add(_ownCard = new ItemTip());
        _ownDeal = Ui.Box(right, "market-deal");
        _ownWords = Ui.Text(_ownDeal, "company-about");
        _touch.Add(_ownKey = _named["back"] = Ui.Button(_ownDeal, "company-button market-buy", "Take it back"), () => _hall.Ask(MarketOp.Withdraw, MarketEdit.Row(_chosen, _hall.Ledger.Serial)));
    }

    void ShowOwn(in MarketNews l)
    {
        bool other = l.Shelf != MarketEdit.Own;
        MarketNews none = default;
        none.Loading = true;
        ShowRows(in other ? ref none : ref l, _ownRows, _ownCount, _ownNothing, "You sell nothing, and no offer of yours is open.", "own");
        MarketRow r = default;
        bool any = !other && Chosen(in l, out r);
        Ui.On(_ownCard, "gone", !any);
        Ui.On(_ownDeal, "gone", !any);
        if (!any) return;
        bool mine = (r.Marks & MarketMark.Mine) != 0, waits = (r.Marks & (MarketMark.Waiting | MarketMark.Gone)) != 0;
        _ownCard.Show(_loot, in r.Thing, mine ? "SELLING" : "YOU WANT", !mine, null);
        Ui.On(_ownKey, "gone", !mine);
        Ui.On(_ownKey, "off", waits || r.Bid > 0);
        // a row that is gone says no more whose it was
        bool gone = (r.Marks & MarketMark.Gone) != 0;
        Ui.On(_ownCard, "gone", gone);
        if (gone) { Ui.Say(_ownWords, "This is over. What comes of it is in your post."); return; }
        Ui.Say(_ownWords, waits ? "One moment, the hall is answering." : !mine ? (r.Marks & MarketMark.First) != 0 ? "Your offer of " + Cores(r.Bid) + " is the highest. " + Time(r.Minutes) + "." : "Somebody offered more. Your cores come back with your post."
            : r.Bid > 0 ? "Somebody offered " + Cores(r.Bid) + ", so it stays until the end. " + Time(r.Minutes) + "." : "Nobody has offered anything yet. " + Time(r.Minutes) + ".");
    }

    // ---------------------------------------------------------------- the post

    /// <summary>What came, on one line.</summary>
    sealed class Letter
    {
        public Element Box = null!;
        public ItemSlot Picture = null!;
        public Label What = null!, Why = null!, Cores = null!;
        public int Mark;
    }

    void BuildPost(Element page)
    {
        var middle = Ui.Box(page, "market-middle market-wide");
        _letters = new("market-letters", _touch, (box, i) =>
        {
            box.Set("market-row", true);
            var l = new Letter { Box = box };
            Ui.Box(box, "pile-light");
            box.Add(l.Picture = new ItemSlot("slot-row"));
            var words = Ui.Box(box, "market-words");
            l.What = Ui.Text(words, "pile-name");
            l.Why = Ui.Text(words, "market-what");
            l.Cores = Ui.Text(box, "market-price market-came");
            _named["letter" + i] = box;
            _letters.Reach(box, () => _hall.Ask(MarketOp.Collect, i, l.Mark));
            return l;
        }, "No post. Things you buy and cores for what you sell come here.");
        middle.Add(_letters);
        var right = Ui.Box(page, "market-right");
        Ui.Text(right, "company-about", "Your post waits for you here and at the bank, for all your characters. Press a line to take it.");
        _touch.Add(_takeAll = _named["all"] = Ui.Button(right, "button-main market-buy", "Take everything", "E"), () => _hall.Ask(MarketOp.CollectAll));
    }

    static string Why(MailKind kind) => kind switch
    {
        MailKind.Bought => "You bought it", MailKind.Outbid => "Somebody offered more, your cores are back", MailKind.TooLate => "It was gone, your cores are back", MailKind.Sold => "Sold",
        MailKind.Unsold => "Nobody wanted it", MailKind.Withdrawn => "You took it back", MailKind.NoShelf => "The shelf was full", MailKind.Guild => "From your guild", MailKind.Game => "A present", _ => "",
    };

    void ShowPost(in MarketNews l)
    {
        int n = Math.Min(l.Letters, Mailbox.Most);
        _letters.Set(n);
        for (int i = 0; i < n; i++)
        {
            var mail = l.Mail[i];
            var row = _letters[i];
            Item thing = mail.Thing.IsEmpty ? mail.About : mail.Thing;
            row.Mark = Mailbox.Mark(in mail);
            Ui.SetQuality(row.Box, thing.IsEmpty ? -1 : (int)thing.Rarity);
            if (thing.IsEmpty) row.Picture.ShowMaterial(ItemPictures.Core, 4); else row.Picture.Show(in thing, -1, mail.Thing.IsEmpty ? ItemSlot.Mark.Faded : ItemSlot.Mark.None);
            Ui.Say(row.What, thing.IsEmpty ? "Ember Cores" : ItemCatalog.Name(thing));
            Ui.Say(row.Why, Why(mail.Kind));
            Ui.Say(row.Cores, mail.Cores > 0 ? "+" + Cores(mail.Cores) : "");
        }
        Ui.On(_takeAll, "off", n == 0);
    }
}
