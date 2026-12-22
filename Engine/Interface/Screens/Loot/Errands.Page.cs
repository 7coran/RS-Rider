using System.Numerics;
using Sapien.Loot;
using TaskStatus = Sapien.Loot.TaskStatus;

namespace Sapien.Interface;

// The window: who they are at the left, their tasks, goods or what you can sell in the middle, the chosen one
// at the right with one button. Lists are written again only when something behind them changed. Look: Kit/Tasks.uss.
public sealed partial class Errands
{
    enum Tab { Tasks, Buy, Sell }

    /// <summary>One line of the list. What: a task's id, a place in the shop, or a place in the raid things.</summary>
    sealed class Row
    {
        public Element Box;
        public int What, Price;
        public Item Thing;
        /// <summary>Can be done now, apart from the marks.</summary>
        public bool Can = true;
    }

    /// <summary>Lines of the list that are deals and not goods. Bets go down from the last.</summary>
    const int Insurance = -2, None = -1, WithCrew = -3, Bet = -4;
    static readonly string[] TabNames = { "Tasks", "Buy", "Sell" };

    readonly Element _screen;
    Element _page, _list, _listBox, _track, _trackBar, _detail, _goals, _gifts, _main, _cardBox;
    readonly Element[] _tabs = new Element[3];
    Element[] _pips = Array.Empty<Element>();
    Element _pipBox;
    Element _face, _pay;
    Label _name, _trade, _standing, _marksText, _title, _offer, _oneRun, _payName, _payMarks, _payRank, _mainWord, _empty, _listNote, _mainNote;
    ItemTip _card;
    readonly Touch _touch = new(), _rowTouch = new();
    readonly List<Row> _rows = new();
    Tab _tab;
    Row _chosen;
    bool _listOld = true, _sure;
    float _scroll, _scrollMost, _scrollShown = -1f;
    int _marksShown = -1, _pendingShown = -1;
    long _handsShown;
    CrewAnswer? _crewShown;
    int _bookShown;

    void Turn(Tab tab)
    {
        _tab = tab;
        _chosen = null;
        _scroll = 0f;
        _listOld = true;
        _sure = false;
    }

    void BuildPage()
    {
        _page = Ui.Box(_screen, "inventory");
        Ui.Box(_page, "inventory-veil");
        Element bar = Ui.Box(_page, "topbar"), tabs = Ui.Box(bar, "tabs");
        for (int i = 0; i < 3; i++)
        {
            var tab = (Tab)i;
            Element t = _tabs[i] = Ui.Box(tabs, "tab");
            Ui.Text(t, "tab-name", TabNames[i]);
            Ui.Box(t, "tab-line");
            _touch.Add(t, () => Turn(tab));
        }
        Element close = Ui.Box(bar, "close");
        Ui.Text(close, "close-word", "Leave");
        Ui.Key(close, "Esc");
        _touch.Add(close, () => SetOpen(false));

        Element body = Ui.Box(_page, "giver-page");
        Element who = Ui.Window(body, "giver", null, out _);
        Element frame = Ui.Box(who, "giver-frame");
        _face = Ui.Box(frame, "giver-face");
        Ui.Box(frame, "giver-rim");
        _name = Ui.Text(who, "giver-name");
        _trade = Ui.Text(who, "giver-trade");
        Ui.Box(who, "rule");
        _standing = Ui.Text(who, "giver-word");
        _pipBox = Ui.Box(who, "giver-pips");
        Ui.Text(who, "giver-word giver-marks-word", "Your marks");
        _marksText = Ui.Coins(who, "giver-marks");

        Element middle = Ui.Window(body, "work", null, out _);
        Element view = Ui.Box(middle, "work-view");
        _listBox = Ui.Box(view, "work-box");
        _list = Ui.Box(_listBox, "work-list");
        _track = Ui.Box(view, "track");
        _trackBar = Ui.Box(_track, "track-bar");
        _empty = Ui.Text(middle, "work-empty");
        _listNote = Ui.Text(middle, "work-note");

        Element right = Ui.Box(body, "chosen");
        _detail = Ui.Window(right, "task", "", out _title);
        _oneRun = Ui.Text(_detail, "task-one", "All in one run");
        _offer = Ui.Text(_detail, "task-offer");
        _goals = Ui.Box(_detail, "task-goals");
        _payName = Ui.Text(_detail, "eyebrow task-pay-name", "YOU GET");
        _pay = Ui.Box(_detail, "task-pays");
        _payMarks = Ui.Coins(_pay, "task-pay");
        Ui.Text(_payMarks.Parent!, "pay-word", "marks");
        _payRank = Ui.Coins(_pay, "task-pay rank-pay");
        Ui.Text(_payRank.Parent!, "pay-word", "raid rank");
        _gifts = Ui.Box(_detail, "task-gifts");
        _cardBox = Ui.Box(right, "chosen-card");
        _cardBox.Add(_card = new ItemTip());
        _main = Ui.Button(right, "button-main chosen-button", "", "E");
        _mainWord = (Label)_main[1];
        _touch.Add(_main, Do);
        _mainNote = Ui.Text(right, "chosen-note");
    }

    // ------------------------------------------------------------------ the list

    Row Add(int what, string classes, Action clear = null)
    {
        var row = new Row { What = what, Box = Ui.Box(_list, "row " + classes) };
        _rows.Add(row);
        Touch.Spot spot = _rowTouch.Add(row.Box, () => Choose(row), clear == null ? null : () => { Choose(row); clear(); });
        spot.Clip = _listBox;
        return row;
    }

    void Choose(Row row)
    {
        if (_chosen != null) Ui.On(_chosen.Box, "on", false);
        _chosen = row;
        _sure = false;
        if (row != null) Ui.On(row.Box, "on", true);
        ShowChosen();
    }

    void WriteList()
    {
        _listOld = false;
        int was = _chosen?.What ?? None;
        _chosen = null;
        _rows.Clear();
        _rowTouch.Clear();
        _list.Clear();
        TaskLog log = _raid.Ledger.Tasks;
        int standing = TaskRules.Standing(in log, _giver), all = 0;
        foreach (TaskDef t in TaskCatalog.All) if (t.Giver == _giver) all++;
        Ui.Say(_name, TaskCatalog.NameOf(_giver));
        _face.Image = Art.Giver(_giver);
        Ui.Say(_trade, TaskCatalog.TradeOf(_giver));
        Ui.Say(_standing, "Standing " + standing);
        if (_pips.Length != all)
        {
            _pipBox.Clear();
            _pips = new Element[all];
            for (int i = 0; i < all; i++) _pips[i] = Ui.Box(_pipBox, "tip-stud");
        }
        for (int i = 0; i < all; i++) Ui.On(_pips[i], "lit", i < standing);

        Ui.Say(_empty, "");
        Ui.Say(_listNote, "");
        if (_tab == Tab.Tasks) WriteTasks(in log);
        else if (_tab == Tab.Buy) WriteGoods(standing);
        else WriteSelling();

        Row again = null;
        foreach (Row r in _rows) if (r.What == was) again = r;
        Choose(again ?? (_rows.Count > 0 ? _rows[0] : null));
    }

    void WriteTasks(in TaskLog log)
    {
        bool later = false;
        // Those to hand in first, then new ones, then those under way.
        for (int pass = 0; pass < 3; pass++)
            foreach (TaskDef t in TaskCatalog.All)
            {
                if (t.Giver != _giver) continue;
                TaskStatus status = log.Get(t.Id);
                bool ready = TaskRules.Ready(in log, t), offered = TaskRules.Offered(in log, t);
                if (pass == 0 && status == TaskStatus.Open && !offered) later = true;
                if (!(pass == 0 ? ready : pass == 1 ? offered : status == TaskStatus.Active && !ready)) continue;
                Row row = Add(t.Id, pass == 2 ? "row-task going" : "row-task");
                Ui.Text(row.Box, pass == 2 ? "row-mark row-mark-going" : "row-mark", pass == 1 ? "!" : "?");
                Element words = Ui.Box(row.Box, "row-words");
                Ui.Text(words, "row-name", t.Title);
                int met = 0;
                for (int g = 0; g < t.Goals.Length; g++) if (TaskRules.Met(in log, t, g)) met++;
                Ui.Text(words, "row-note", pass == 0 ? "Done, hand it in" : pass == 1 ? "New" : met + " of " + t.Goals.Length + " done");
                Ui.Coins(row.Box, "row-price", Ui.Number(t.Marks));
            }
        if (_rows.Count == 0) Ui.Say(_empty, later ? "Nothing for you right now." : "You have done all they asked.");
        if (later) Ui.Say(_listNote, "Higher standing brings more tasks.");
    }

    Element ThingRow(Row row, in Item it, string note)
    {
        row.Thing = it;
        Ui.Box(row.Box, "pile-light");
        var slot = new ItemSlot("slot-row");
        row.Box.Add(slot);
        slot.Show(in it);
        Ui.SetQuality(row.Box, (int)RaidLoot.RarityOf(it));
        Element words = Ui.Box(row.Box, "row-words");
        Ui.Text(words, "row-name row-thing", ItemCatalog.Name(it));
        Ui.Text(words, "row-note", note);
        return words;
    }

    void WriteGoods(int standing)
    {
        if (_giver == Giver.Boatman) WriteDeals();
        ReadOnlySpan<RaidShop.Offer> all = RaidShop.All;
        for (int i = 0; i < all.Length; i++)
        {
            RaidShop.Offer o = all[i];
            if (o.Giver != _giver) continue;
            Item it = o.Make();
            Row row = Add(i, "row-item", Do);
            row.Price = o.Price;
            row.Can = standing >= o.Standing;
            ThingRow(row, in it, row.Can ? NoteOf(in it) : "Sold from standing " + o.Standing);
            Ui.On(row.Box, "shut", !row.Can);
            Price(row);
        }
    }

    void WriteDeals()
    {
        int insure = RaidShop.InsurePrice(_raid.Kit) + RaidShop.InsurePrice(_raid.Pack);
        Deal(Insurance, "Insurance for one run", insure > 0 ? "What you wear and carry" : "Nothing on you to insure", insure, insure > 0);
        _crewShown = _raid.Crew;
        if (_crewShown is { } crew)
            Deal(WithCrew, "Go down with the smugglers", CrewRules.Say(crew), 0, crew == CrewAnswer.Yes);
        ref readonly RaidGoods ledger = ref _raid.Ledger;
        for (int i = 0; i < Wagers.Offers; i++)
        {
            if (ledger.Wager != 0 && ledger.Wager != i + 1) continue;
            Wager w = Wagers.Offer(ledger.BookSeed, i);
            Deal(Bet - i, w.Text, ledger.Wager != 0 ? "Your bet. It pays " + w.Pays + " marks" : "A bet on your next run. It pays " + w.Pays + " marks", ledger.Wager != 0 ? 0 : w.Stake, ledger.Wager == 0);
        }
    }

    void Deal(int what, string name, string note, int price, bool can)
    {
        Row row = Add(what, "row-task", Do);
        row.Price = price;
        row.Can = can;
        Ui.Box(row.Box, what == Insurance ? "deal deal-keep" : what == WithCrew ? "deal deal-crew" : "deal deal-bet");
        Element words = Ui.Box(row.Box, "row-words");
        Ui.Text(words, "row-name", name);
        Ui.Text(words, "row-note", note);
        Price(row);
    }

    void Price(Row row)
    {
        if (row.Price == 0) return;
        Label l = Ui.Coins(row.Box, "row-price", Ui.Number(row.Price));
        Ui.On(l, "bad", _tab == Tab.Buy && row.Price > _raid.Ledger.Marks);
    }

    /// <summary>What a thing for sale does, in its line of the list.</summary>
    static string NoteOf(in Item it) => Wounds.Find(it.Def, out Medicine m) ? m.Says : RaidRound.Find(it.Def, out RaidRound r) ? r.Says : KindOf(in it);

    static string KindOf(in Item it)
    {
        ref readonly var d = ref ItemCatalog.Get(it);
        string what = d.Type switch { ItemType.Medicine => "Medicine", ItemType.Round => "Rounds", ItemType.Pack => "pack", ItemType.Key => "Key", ItemType.Tag => "Lead tag", ItemType.Relic => "Treasure", ItemType.Weapon => "weapon", _ => "armour" };
        return d.Type is ItemType.Pack or ItemType.Weapon or ItemType.Armour ? it.Rarity + " " + what : what;
    }

    void WriteSelling()
    {
        PackSlots pack = _raid.Pack;
        PouchSlots pouch = _raid.Pouch;
        LockerSlots locker = _raid.Locker;
        SellRows(in pack, 0);
        SellRows(in pouch, RaidDesk.PouchAt);
        SellRows(in locker, RaidDesk.LockerAt);
        if (_rows.Count == 0) Ui.Say(_empty, "Nothing in your pack or your Locker that they would pay for.");
    }

    void SellRows<T>(in T slots, int first) where T : struct, IItemSlots
    {
        for (int i = 0; i < slots.Length; i++)
        {
            Item it = slots.Get(i);
            int price = RaidShop.SellPrice(in it);
            if (price <= 0) continue;
            int place = first + i;
            Row row = Add(place, "row-item", Do);
            row.Price = price;
            ThingRow(row, in it, place >= RaidDesk.LockerAt ? "In your Locker" : place < RaidDesk.PouchAt ? "In your pack" : place < RaidDesk.PocketsAt ? "In your pouch" : "In your pockets");
            Price(row);
        }
    }

    // ------------------------------------------------------------------ the chosen one

    void ShowChosen()
    {
        Row row = _chosen;
        bool task = row != null && (_tab == Tab.Tasks || row.What <= Insurance), thing = row != null && !task;
        Ui.On(_detail, "gone", !task);
        Ui.On(_cardBox, "gone", !thing);
        Ui.On(_main, "gone", row == null);
        Ui.Say(_mainNote, "");
        if (row == null) return;
        if (thing)
        {
            _card.ShowKit(_loot, _raid, in row.Thing, _tab == Tab.Buy ? "FOR SALE" : "YOURS", true);
            Ui.Say(_mainWord, (_tab == Tab.Buy ? "Buy for " : "Sell for ") + row.Price + " marks");
            if (_tab == Tab.Buy) Ui.Say(_mainNote, !row.Can ? "They only sell this to people they know better" : row.Price > _raid.Ledger.Marks ? "You are " + (row.Price - _raid.Ledger.Marks) + " marks short" : "It goes to your Locker");
        }
        else if (row.What <= Insurance)
        {
            SayDeal(row);
            Ui.On(_oneRun, "gone", true);
            Ui.On(_goals, "gone", true);
            Ui.On(_pay, "gone", true);
            Ui.On(_gifts, "gone", true);
            Ui.On(_payName, "gone", true);
        }
        else ShowTask(row.What);
        SyncMain();
    }

    void SayDeal(Row row)
    {
        if (row.What == Insurance)
        {
            Ui.Say(_title, "Insurance for one run");
            Ui.Say(_offer, "Fall, and the kit of yours that nobody takes is brought back to your Locker, less what was ruined.");
            Ui.Say(_mainWord, row.Price == 0 ? "Nothing to insure" : "Insure for " + row.Price + " marks");
        }
        else if (row.What == WithCrew)
        {
            Ui.Say(_title, "Go down with the smugglers");
            Ui.Say(_offer, "You join a run that is under way, by one of the ways out, in kit they lend you. Get out and it is yours. They leave you alone until you hurt one of them. Your pouch stays shut, tasks and bets do not count, and they keep a third of what you earn.");
            Ui.Say(_mainWord, row.Can ? "Go down now" : "Not now");
        }
        else
        {
            Wager w = Wagers.Offer(_raid.Ledger.BookSeed, Bet - row.What);
            Ui.Say(_title, "A bet with the boatman");
            Ui.Say(_offer, w.Text + ". Your next run settles it: win and he pays " + w.Pays + " marks, fall or fail and the stake is his. Walking straight out again does not count.");
            Ui.Say(_mainWord, row.Can ? "Bet " + w.Stake + " marks" : "Your bet stands");
        }
    }

    void ShowTask(int id)
    {
        TaskDef t = null;
        foreach (TaskDef each in TaskCatalog.All) if (each.Id == id) t = each;
        TaskLog log = _raid.Ledger.Tasks;
        bool ready = TaskRules.Ready(in log, t);
        Ui.Say(_title, t.Title);
        Ui.On(_oneRun, "gone", !t.OneRun);
        Ui.Say(_offer, ready ? t.Thanks : t.Offer);
        Ui.On(_goals, "gone", false);
        _goals.Clear();
        WriteGoals(_goals, in log, t);
        Ui.On(_pay, "gone", false);
        Ui.On(_payName, "gone", false);
        Ui.Say(_payMarks, Ui.Number(t.Marks));
        Ui.Say(_payRank, Ui.Number(t.Rank));
        _gifts.Clear();
        Ui.On(_gifts, "gone", t.Gifts.Length == 0 && t.Look == 0);
        foreach ((ushort def, Rarity rarity, int count) in t.Gifts)
            ShowGift(new Item { Def = def, Rarity = rarity, Count = (byte)count });
        if (t.Look != 0) ShowGift(Treasure.Look(t.Look));
        Ui.Say(_mainWord, ready ? "Hand it in" : log.Get(id) == TaskStatus.Active ? _sure ? "Yes, give it up" : "Give up" : "Take it on");
        Ui.Say(_mainNote, _sure ? "What you have done for it so far is lost" : "");
    }

    void ShowGift(Item it)
    {
        Element gift = Ui.Box(_gifts, "gift");
        var slot = new ItemSlot("slot-row");
        gift.Add(slot);
        slot.Show(in it);
        Ui.SetQuality(gift, (int)RaidLoot.RarityOf(it));
        Ui.Text(gift, "gift-name", ItemCatalog.Get(it.Def).Name);
    }

    bool Allowed => _chosen != null && _raid.Pending == 0 && (_tab != Tab.Buy || _chosen.Can && _chosen.Price <= _raid.Ledger.Marks);

    void SyncMain()
    {
        Ui.On(_main, "off", !Allowed);
        TaskLog log = _raid.Ledger.Tasks;
        // Giving up is not what the page is for: a quiet button, and no key.
        bool quiet = _tab == Tab.Tasks && _chosen != null && log.Get(_chosen.What) == TaskStatus.Active && !TaskRules.ReadyId(in log, _chosen.What);
        Ui.On(_main, "button-main", !quiet);
        Ui.On(_main[2], "gone", quiet);
    }

    void Do()
    {
        if (!Allowed) return;
        int what = _chosen.What;
        if (_tab == Tab.Tasks)
        {
            TaskLog log = _raid.Ledger.Tasks;
            if (TaskRules.ReadyId(in log, what)) _raid.Ask(RaidOp.HandIn, what);
            else if (log.Get(what) == TaskStatus.Open) _raid.Ask(RaidOp.Accept, what);
            else if (_sure) _raid.Ask(RaidOp.Abandon, what);
            else { _sure = true; ShowChosen(); return; }
            _sure = false;
        }
        else if (_tab == Tab.Sell) _raid.Ask(RaidOp.Sell, what, LootEdit.Mark(_chosen.Thing));
        else if (what == Insurance) _raid.Ask(RaidOp.Insure);
        else if (what == WithCrew) { _raid.Ask(RaidOp.Crew); SetOpen(false); }
        else if (what <= Bet) _raid.Ask(RaidOp.Wager, Bet - what);
        else _raid.Ask(RaidOp.Buy, what);
    }

    // ------------------------------------------------------------------ every frame

    /// <summary>Changes when anything that can be sold or insured does.</summary>
    long Mine()
    {
        static long Mix<T>(long h, in T slots) where T : struct, IItemSlots { for (int i = 0; i < slots.Length; i++) h = h * 31 + slots.Get(i).GetHashCode(); return h; }
        return Mix(Mix(Mix(Mix(17, in _raid.Kit), in _raid.Pack), in _raid.Pouch), in _raid.Locker);
    }

    void SyncPage(in Hands hands)
    {
        Ui.On(_page, "open", true);
        for (int i = 0; i < 3; i++) Ui.On(_tabs[i], "on", i == (int)_tab);
        if (_raid.Ledger.Marks != _marksShown) { _marksShown = _raid.Ledger.Marks; Ui.Say(_marksText, _marksShown.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture)); _listOld = true; }
        if (_tab != Tab.Tasks)
        {
            long mine = Mine();
            if (mine != _handsShown) { _handsShown = mine; _listOld = true; }
        }
        if (_tab == Tab.Buy && _giver == Giver.Boatman)
        {
            int book = _raid.Ledger.BookSeed * 31 + _raid.Ledger.Wager;
            if (book != _bookShown) { _bookShown = book; _listOld = true; }
            if (_raid.Crew != _crewShown) _listOld = true;
        }
        if (_listOld) WriteList();
        if (_raid.Pending != _pendingShown) { _pendingShown = _raid.Pending; SyncMain(); }

        _touch.Update(in hands);
        if (!_open) return; // the click closed it
        _rowTouch.Update(in hands);
        if (hands.Use && !_main[2].Has("gone") && _openFor > 0.2f) Do();
        Scroll();
    }

    void Scroll()
    {
        float high = _listBox.Height, full = _list.Height;
        _scrollMost = high > 0f ? Math.Max(0f, full - high) : 0f;
        _scroll = Math.Clamp(_scroll - _rowTouch.Wheel * 146f, 0f, _scrollMost);
        Ui.On(_track, "gone", _scrollMost <= 0f);
        if (_scroll == _scrollShown) return;
        _scrollShown = _scroll;
        _list.Shift = new(0f, -_scroll);
        if (_scrollMost <= 0f) return;
        _trackBar.Height = high * high / full;
        _trackBar.Shift = new(0f, high * _scroll / full);
    }
}
