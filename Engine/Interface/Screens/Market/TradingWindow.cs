using System.Runtime.InteropServices;
using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Interface;

/// <summary>
/// The auction hall and the mailbox: buying, selling, one's own sales and offers, and the post. It reads a <see cref="TradingView"/> and asks
/// through it. A row keeps its place until another page is asked for, so a press never meets another thing. Its look is Look/Market.css.
/// </summary>
public sealed partial class TradingWindow
{
    public enum Tab { Buy, Sell, Own, Post }

    readonly TradingView _hall;
    readonly LootView _loot;
    readonly Element _page;
    readonly Element[] _tabs = new Element[4], _pages = new Element[4];
    readonly Label _purse, _said, _postName;
    readonly Touch _touch = new();
    readonly Dictionary<string, Element> _named = [];
    Tab _tab;
    MarketNews _seen;
    bool _stale = true;
    float _now, _saidUntil;
    int _cores = -1;

    public bool IsOpen { get; private set; }
    /// <summary>For pictures and for the first drawing while the game loads: it stays open wherever its owner stands.</summary>
    public bool Anywhere;
    public bool Typing => IsOpen && (_find.Listening || _price.Listening || _least.Listening);

    public TradingWindow(Element screen, TradingView hall, LootView loot)
    {
        (_hall, _loot) = (hall, loot);
        _hall.Answered = Answer;
        _page = Ui.Box(screen, "market");
        var window = Ui.Window(_page, "market-window", null, out _);
        var head = Ui.Box(window, "company-tabs");
        string[] names = ["Buy", "Sell", "Your sales", "Post"];
        Label post = null!;
        for (int i = 0; i < 4; i++)
        {
            var tab = (Tab)i;
            _tabs[i] = Ui.Box(head, "company-tab");
            post = Ui.Text(_tabs[i], "company-tab-name", names[i]);
            Ui.Box(_tabs[i], "company-tab-line");
            _named[names[i]] = _tabs[i];
            _touch.Add(_tabs[i], () => Turn(tab));
        }
        _postName = post;
        var purse = Ui.Box(head, "market-purse");
        Ui.Box(purse, "market-core").Image = ItemPictures.Square(ItemPictures.Core);
        _purse = Ui.Text(purse, "market-purse-count");
        Ui.Text(head, "market-shut", "Close");
        Ui.Key(head, "Esc");
        Ui.Box(window, "rule");
        for (int i = 0; i < 4; i++) _pages[i] = Ui.Box(window, "market-page gone");
        BuildBuy(_pages[0]); BuildSell(_pages[1]); BuildOwn(_pages[2]); BuildPost(_pages[3]);
        _said = Ui.Text(window, "market-said");
        Show(Tab.Buy);
    }

    /// <param name="post">Only the post, as at the bank.</param>
    public void Open(bool post = false)
    {
        SetOpen(true);
        Turn(post || !_hall.AtHall ? Tab.Post : Tab.Buy);
    }

    public void SetOpen(bool open)
    {
        if (open != IsOpen) Touch.Sound(open ? HudSound.Open : HudSound.Close);
        IsOpen = open;
        if (!open) Anywhere = false;
        Ui.On(_page, "open", open);
        _touch.Release();
        Quiet();
        (_stale, _saidUntil) = (true, 0f);
        Choose(-1);
        ChooseToSell(-1);
    }

    void Quiet() { _find.Listen(false); _price.Listen(false); _least.Listen(false); }

    /// <summary>Only the page, without asking for anything.</summary>
    public void Show(Tab tab)
    {
        _tab = tab;
        for (int i = 0; i < 4; i++) { Ui.On(_tabs[i], "on", i == (int)tab); Ui.On(_pages[i], "gone", i != (int)tab); }
        Quiet();
        _stale = true;
    }

    public void Turn(Tab tab)
    {
        if (tab != Tab.Post && !_hall.AtHall) return;
        Show(tab);
        Choose(-1);
        if (tab == Tab.Buy) Look(0, true); else if (tab == Tab.Own) _hall.Ask(MarketOp.Look, MarketEdit.Own, 0);
    }

    void Say(string words, bool good)
    {
        Ui.Say(_said, words);
        Ui.On(_said, "bad", !good);
        Ui.On(_said, "shown", true);
        _saidUntil = _now + 5f;
    }

    void Answer(MarketOp op, LootResult how)
    {
        if (how == LootResult.Ok)
        {
            switch (op)
            {
                case MarketOp.Offer: Say(_bought ? "Bought. It comes with your post in a moment." : "Your offer stands. If somebody offers more, your cores come back by post.", true); Touch.Sound(HudSound.Upgrade); break;
                case MarketOp.Sell: Say("It is up for sale. The cores will come with your post.", true); Touch.Sound(HudSound.Place); break;
                case MarketOp.Withdraw: Say("It comes back with your post.", true); break;
                case MarketOp.Collect or MarketOp.CollectAll: Touch.Sound(HudSound.Place); break;
            }
            return;
        }
        string? why = how switch
        {
            LootResult.NotEnoughCores => op == MarketOp.Sell ? "Set a price first" : "Not enough Ember Cores",
            LootResult.BagFull => "Your bag is full. The rest waits here.",
            LootResult.NotForTrade => "Worn, upgraded and kept things can't be sold",
            LootResult.NoRoom => "You have too many sales and offers at once",
            LootResult.NothingThere => op == MarketOp.CollectAll ? null : "It is gone",
            LootResult.TooFar => null,
            _ => "That can't be done now",
        };
        if (why == null) return;
        Say(why, false);
        Touch.Sound(HudSound.Refused);
    }

    /// <summary>Once a frame, open or not.</summary>
    /// <param name="next">Tab was pressed: the next page.</param>
    public void Frame(in Hands hands, bool next, float dt)
    {
        _now += dt;
        if (!IsOpen) return;
        if (!_hall.AtMail && !Anywhere || _loot.Dead) { SetOpen(false); return; }
        if (Typing) { if (hands.Escape || hands.Enter) Quiet(); else { if (_find.Keys(in hands, dt)) FindThings(); if (_price.Keys(in hands, dt) | _least.Keys(in hands, dt)) _stale = true; } }
        else if (hands.Escape) { SetOpen(false); return; }
        else if (next) Turn((Tab)(((int)_tab + 1) % 4));
        else if (hands.Use && _tab == Tab.Post) _hall.Ask(MarketOp.CollectAll);
        if (hands.Down && Typing && !(_find.Holds(hands.At) || _price.Holds(hands.At) || _least.Holds(hands.At))) Quiet();
        _touch.Update(in hands);
        if (!IsOpen) return;
        if (_touch.Wheel != 0f && _tab is Tab.Buy or Tab.Own && _pages[(int)_tab].World.Holds(_touch.At) && _touch.Wheel != 0f) Leaf(_touch.Wheel > 0f ? -1 : 1);

        ref readonly MarketNews l = ref _hall.Ledger;
        if (_stale || !Same(in l, in _seen))
        {
            (_seen, _stale) = (l, false);
            Ui.Say(_postName, l.Letters == 0 ? "Post" : "Post  " + l.Letters);
            for (int i = 0; i < 3; i++) Ui.On(_tabs[i], "gone", !_hall.AtHall && !Anywhere);
            switch (_tab)
            {
                case Tab.Buy: ShowBuy(in l); break;
                case Tab.Sell: ShowOthers(in l); break;
                case Tab.Own: ShowOwn(in l); break;
                case Tab.Post: ShowPost(in l); break;
            }
        }
        if (_tab == Tab.Sell) ShowSell(in l);
        if (_tab == Tab.Post) _letters.Frame();
        int cores = _loot.Ledger.Wallet.Cores;
        if (cores != _cores) { Ui.Say(_purse, Ui.Number(_cores = cores)); _stale = true; }
        if (_saidUntil > 0f && _now > _saidUntil) { _saidUntil = 0f; Ui.On(_said, "shown", false); }
    }

    static bool Same(in MarketNews a, in MarketNews b) =>
        MemoryMarshal.AsBytes(new ReadOnlySpan<MarketNews>(in a)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<MarketNews>(in b)));

    // ---------------------------------------------------------------- pieces

    /// <summary>A button known by its words.</summary>
    Element Button(Element parent, string words, Action press, string look = "") { var b = _named[words] = Ui.Button(parent, "company-button " + look, words); _touch.Add(b, press); return b; }

    /// <summary>Middle of something by its name, for a script and for pictures.</summary>
    public bool TryFind(string name, out System.Numerics.Vector2 at)
    {
        at = default;
        if (!_named.TryGetValue(name, out var e) || !e.There) return false;
        at = e.World.Middle;
        return true;
    }

    static string Cores(int n) => n == 1 ? "1 core" : n + " cores";
    static string Time(int minutes) => minutes <= 0 ? "ending" : minutes < 60 ? minutes + " min left" : (minutes + 30) / 60 + " h left";

    /// <summary>A line that listens once it was pressed.</summary>
    sealed class Line
    {
        public readonly NameField Field;
        public bool Listening { get; private set; }
        readonly bool _digits;

        public Line(Element parent, Touch touch, TradingWindow all, string look, string hint, int most, bool digits)
        {
            _digits = digits;
            parent.Add(Field = new NameField("company-field " + look, hint, most));
            touch.Add(Field, () => { all.Quiet(); Listen(true); });
        }

        public string Text => Field.Name;
        public int Value { get => int.TryParse(Field.Name, out int v) ? v : 0; set { if (value != Value || Field.Name == "") Field.Put(value > 0 ? Ui.Number(value) : ""); } }
        public bool Holds(System.Numerics.Vector2 at) => Field.There && Field.World.Holds(at);
        public void Listen(bool on) { Listening = on; Ui.On(Field, "listening", on); }

        public bool Keys(in Hands hands, float dt)
        {
            if (!Listening) return false;
            string was = Field.Name;
            if (!Field.Keys(in hands, dt)) return false;
            if (_digits) foreach (char c in Field.Name) if (!char.IsAsciiDigit(c)) { Field.Put(was); return false; }
            return true;
        }
    }

    /// <summary>One thing for sale.</summary>
    sealed class Row
    {
        public readonly Element Box;
        readonly Element _gains;
        readonly ItemSlot _picture = new("slot-row");
        readonly Label _name, _what, _gain, _price, _bid;
        Item _for;
        int _level = -1;

        public Row(Element parent)
        {
            Box = Ui.Box(parent, "market-row");
            Ui.Box(Box, "pile-light");
            Box.Add(_picture);
            var words = Ui.Box(Box, "market-words");
            _name = Ui.Text(words, "pile-name");
            _what = Ui.Text(words, "market-what");
            _gains = Ui.Box(Box, "market-gains");
            _gain = Ui.Text(_gains, "market-gain");
            Ui.Text(_gains, "market-bid", "item level");
            var side = Ui.Box(Box, "market-side");
            _price = Ui.Text(side, "market-price");
            _bid = Ui.Text(side, "market-bid");
        }

        public void Show(LootView loot, in MarketRow r, int purse)
        {
            bool gone = (r.Marks & MarketMark.Gone) != 0, waits = (r.Marks & MarketMark.Waiting) != 0;
            Ui.SetQuality(Box, (int)r.Thing.Rarity);
            _picture.Show(in r.Thing);
            if (_for != r.Thing || _level != loot.Level)
            {
                (_for, _level) = (r.Thing, loot.Level);
                Ui.Say(_name, ItemCatalog.Name(r.Thing));
            }
            Ui.Say(_what, gone ? "Gone" : waits ? "One moment" : (r.Marks & MarketMark.Mine) != 0 ? "Yours, " + Time(r.Minutes) : (r.Marks & MarketMark.First) != 0 ? "Your offer is the highest, " + Time(r.Minutes) : r.Thing.Rarity + ", " + Time(r.Minutes));
            Ui.On(Box, "faded", gone || waits);
            Ui.On(Box, "first", (r.Marks & MarketMark.First) != 0);
            // against what is worn: the question a buyer has
            int gain = 0;
            bool worn = ItemCatalog.Get(r.Thing).IsGear;
            if (worn)
            {
                GearSlots gear = loot.Gear;
                var slot = GearRules.BestSlot(r.Thing, in gear, loot.ActiveSet);
                if (slot < GearSlot.Count) gain = GearRules.ItemLevel(r.Thing) - GearRules.ItemLevel(gear.Get((int)slot));
            }
            Ui.On(_gains, "hidden", !worn || gain == 0 || purse == int.MaxValue);
            Ui.Say(_gain, !worn || gain == 0 ? "" : (gain > 0 ? "+" : "\u2212") + Math.Abs(gain));
            Ui.On(_gain, "worse", gain < 0);
            Ui.Say(_price, r.Buyout > 0 ? Cores(r.Buyout) : "No set price");
            Ui.On(_price, "dear", r.Buyout > purse);
            Ui.On(_price, "none", r.Buyout == 0);
            bool offers = r.Buyout == 0 || r.Least < r.Buyout;
            Ui.Say(_bid, !offers ? "" : r.Bid > 0 ? "highest offer " + r.Bid : r.Buyout > 0 ? "or offer " + r.Least : "offer " + r.Least + " or more");
        }
    }
}
