using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// The gear side on the panel: numbers and traits, the figure between its slots, bags, and at their left the loot
// or the upgrade bench when there is one. Built once; Sync puts in what changed.
public sealed partial class Bags
{
    readonly Element _screen;
    Element _veil, _numbers, _gearPage, _gearSide, _side, _stage, _figure, _stowed, _bagGrid, _pileRows, _benchPanel, _pilePanel, _purse, _hints;
    Element _tipLayer, _heldPicture, _traitList;
    ItemTip _tipCard, _wornCard;
    Label _levelLabel, _healthLabel, _powerLabel, _gearLabel, _spaceLabel, _findLabel, _noTraits;
    Element _findBox, _findClear, _gearTab, _raidTabBox;
    readonly ItemSlot[] _gearSlots = new ItemSlot[GearSlots.Size];
    readonly Label[] _gearNames = new Label[GearSlots.Size], _gearNotes = new Label[GearSlots.Size];
    readonly List<ItemSlot> _bagSlots = new();
    readonly Label[] _purseLabels = new Label[6], _setNames = new Label[2];
    readonly Element[] _sets = new Element[2];
    /// <summary>What the pointer can find: under which number, on which side (0 both, 1 gear, 2 raid), and the box that cuts it off.</summary>
    readonly List<(Element Element, int Id, int Side, Element Clip)> _touch = new(384);
    static readonly GearSlot[] LeftSlots = { GearSlot.Head, GearSlot.Shoulders, GearSlot.Chest, GearSlot.Arms }, RightSlots = { GearSlot.Legs, GearSlot.Boots, GearSlot.TrinketA, GearSlot.TrinketB };
    static readonly GearSlot[] OwnBags = { GearSlot.Bag, GearSlot.BagB, GearSlot.BagC, GearSlot.BagD };

    static string SlotName(GearSlot s) => SlotNames[(int)s];

    /// <summary>Let the pointer find an element under a number (see the ids in Bags.cs).</summary>
    T Reach<T>(T e, int id, int side = 1, Element clip = null) where T : Element
    {
        _touch.Add((e, id, side, clip));
        return e;
    }

    void Build()
    {
        _gearPage = Ui.Box(_screen, "inventory"); // both sides and the bar they share
        _veil = Ui.Box(_gearPage, "inventory-veil");

        Element bar = Ui.Box(_gearPage, "topbar");
        Element tabs = Ui.Box(bar, "tabs");
        _gearTab = Tab(tabs, "Gear", GearTabId);
        _raidTabBox = Tab(tabs, "Raid kit", RaidTabId);
        BuildRaid(bar);
        Element close = Reach(Ui.Box(bar, "close"), CloseId, 0);
        Ui.Text(close, "close-word", "Close");
        Ui.Key(close, "Esc");

        Element page = _gearSide = Ui.Box(_gearPage, "page");
        BuildNumbers(_numbers = Ui.Window(page, "numbers", null, out _));
        BuildStage(_stage = Ui.Box(page, "stage"));
        _side = Ui.Box(page, "side");
        BuildPile();
        BuildBench();
        BuildLooks();
        BuildTrade();
        BuildBank(page);
        BuildBags(page);
        _hints = Ui.Box(_gearPage, "hints");
        BuildHints();

        _tipLayer = Ui.Box(_screen, "tips");
        _tipLayer.Add(_wornCard = new ItemTip());
        _tipLayer.Add(_tipCard = new ItemTip());
        _heldPicture = Ui.Box(_screen, "held-thing gone");
        BuildNews();
    }

    Element Tab(Element parent, string name, int id)
    {
        Element t = Reach(Ui.Box(parent, "tab"), id, 0);
        Ui.Text(t, "tab-name", name);
        Ui.Box(t, "tab-line");
        return t;
    }

    // ------------------------------------------------------------------ numbers

    void BuildNumbers(Element p)
    {
        Ui.Text(p, "eyebrow", "ITEM LEVEL");
        _gearLabel = Ui.Text(p, "gear-level");
        Ui.Box(p, "rule-thin");
        _levelLabel = Row(p, "Level", "Level");
        _healthLabel = Row(p, "Heart", "Health");
        _powerLabel = Row(p, "Sword", "Power");
        Ui.Text(p, "eyebrow traits-name", "TRAITS");
        Ui.Box(p, "rule-thin");
        _traitList = Ui.Box(p, "traits");
        _noTraits = Ui.Text(p, "trait-text", "None yet. Rare and better gear carries one.");
        Reach(Ui.Button(p, "looks-button", "Looks"), LooksId);
    }

    static Label Row(Element p, string sign, string name)
    {
        Element row = Ui.Box(p, "number-row");
        Ui.Box(row, "sign sign-" + sign.ToLowerInvariant());
        Ui.Text(row, "number-name", name);
        return Ui.Text(row, "number");
    }

    float _totalsAttack = -1f, _totalsArmour = -1f;
    int _totalsLevel = -1;
    ulong _totalsTraits;

    void SyncNumbers(in GearSlots gear)
    {
        GearStats st = _loot.Stats;
        if (st.Attack == _totalsAttack && st.Armour == _totalsArmour && st.Level == _totalsLevel && st.Traits.Any == _totalsTraits) return;
        _totalsAttack = st.Attack;
        _totalsArmour = st.Armour;
        _totalsLevel = st.Level;
        _totalsTraits = st.Traits.Any;
        Ui.Say(_gearLabel, Ui.Number(GearRules.GearLevel(in gear, _loot.ActiveSet)));
        Ui.Say(_levelLabel, Ui.Number(st.Level));
        Ui.Say(_healthLabel, Ui.Number(st.MaxHealth));
        Ui.Say(_powerLabel, Ui.Number((int)MathF.Round((float)WorldScaling.Strength(st.Level, st.Attack) * 100f)));
        _traitList.Clear();
        for (var t = Trait.Skyborn; t < Trait.Last; t++) if (st.Traits.Has(t)) AddTrait(_traitList, t, st.Traits.Value(t));
        Ui.On(_noTraits, "gone", _traitList.Count > 0);
    }

    static void AddTrait(Element list, Trait t, float value)
    {
        Element card = Ui.Box(list, "trait");
        Ui.Text(card, "trait-name", TraitCatalog.Get(t).Name);
        Ui.Text(card, "trait-text", TraitCatalog.Describe(t, value));
    }

    // ------------------------------------------------------------------ the figure and what it wears

    void BuildStage(Element p)
    {
        Ui.Box(p, "spot");
        Ui.Box(p, "floor");
        Element body = Ui.Box(p, "stage-body");
        Element left = Ui.Box(body, "gear-column");
        _figure = Ui.Box(body, "figure");
        Element right = Ui.Box(body, "gear-column gear-column-right");
        foreach (GearSlot s in LeftSlots) GearRow(left, s);
        foreach (GearSlot s in RightSlots) GearRow(right, s);
        _stowed = Ui.Box(p, "stowed");
        Ui.Text(_stowed, "stowed-title", "Stowed until you leave the dungeon");
        Ui.Text(_stowed, "stowed-text", "In here your raid kit counts.");
        Element hands = Ui.Box(p, "hands");
        for (int k = 0; k < 2; k++)
        {
            Element set = _sets[k] = Ui.Box(hands, "hand-set");
            Element pair = Ui.Box(set, "hand-pair");
            for (int h = 0; h < 2; h++)
            {
                GearSlot s = (GearSlot)((int)GearSlot.MainA + k * 2 + h);
                pair.Add(_gearSlots[(int)s] = Reach(new ItemSlot("slot-gear"), LootEdit.InGear(s)));
            }
            Element under = Ui.Box(set, "hand-under");
            _setNames[k] = Ui.Text(under, "hand-name");
            if (k == 1) Ui.Key(under, "X", true);
        }
    }

    void GearRow(Element column, GearSlot s)
    {
        Element row = Ui.Box(column, "gear-row");
        row.Add(_gearSlots[(int)s] = Reach(new ItemSlot("slot-gear"), LootEdit.InGear(s)));
        Element words = Ui.Box(row, "gear-words");
        _gearNames[(int)s] = Ui.Text(words, "gear-name");
        _gearNotes[(int)s] = Ui.Text(words, "gear-note");
    }

    void SyncStage(in GearSlots gear)
    {
        Ui.On(_stowed, "gone", !_loot.InRaid);
        for (int i = 0; i < GearSlots.Size; i++)
        {
            if (_gearSlots[i] == null) continue;
            var slot = (GearSlot)i;
            Item it = gear.Get(i);
            bool bag = GearRules.IsBagSlot(slot);
            _gearSlots[i].Show(in it, GhostOf(slot, in gear), MarksOf(LootEdit.InGear(slot), in it), bag && !it.IsEmpty ? Inventory.BagSpace(it) : -1);
            if (_gearNames[i] == null || _gearNames[i].Tag is Item was && was == it) continue;
            _gearNames[i].Tag = it;
            Ui.Say(_gearNames[i], it.IsEmpty ? SlotNames[i] : ItemCatalog.Name(it));
            Ui.Say(_gearNotes[i], it.IsEmpty ? "Empty" : SlotNames[i]);
            Ui.SetQuality(_gearNames[i].Parent!, it.IsEmpty ? -1 : (int)it.Rarity);
        }
        for (int k = 0; k < 2; k++)
        {
            bool inHand = k == _loot.ActiveSet;
            Ui.On(_sets[k], "in-hand", inHand);
            Ui.Say(_setNames[k], inHand ? "In hand" : "Second set");
        }
    }

    static int GhostOf(GearSlot slot, in GearSlots gear)
    {
        // The left hand is busy while the right holds a two-hander: its picture shows there, faint.
        if (GearRules.IsOffHand(slot) && GearRules.IsTwoHanded(gear.Get((int)slot - 1))) return ItemPictures.Of(gear.Get((int)slot - 1));
        return GearRules.IsArmourSlot(slot) ? (int)ArmourSet.Bone * ItemCatalog.ArmourSlots + (int)slot
            : slot is GearSlot.TrinketA or GearSlot.TrinketB ? ItemPictures.Trinket
            : GearRules.IsBagSlot(slot) ? ItemPictures.Satchel
            : ItemPictures.Weapon + (int)(GearRules.IsMainHand(slot) ? WeaponKind.Sword : WeaponKind.Dagger) - 1;
    }

    ItemSlot.Mark MarksOf(int id, in Item it)
    {
        if (it.IsEmpty) return ItemSlot.Mark.None;
        var m = ItemSlot.Mark.None;
        if (!Matches(in it)) m |= ItemSlot.Mark.Faded;
        if (_dragging && _press == id || InBag(id) && Offered(in it)) m |= ItemSlot.Mark.Held;
        if (_bench && _selected == id) m |= ItemSlot.Mark.Chosen;
        if (_loot.Pending > 0) m |= ItemSlot.Mark.Waiting;
        if (!InBag(id)) return m;
        if (_fresh.Contains(Kind(it))) m |= ItemSlot.Mark.Fresh;
        if (_best[id]) m |= ItemSlot.Mark.Better;
        return m;
    }

    // ------------------------------------------------------------------ the best upgrades carried

    readonly bool[] _best = new bool[BagSlots.Size];
    /// <summary>Something carried beats what is worn.</summary>
    public bool CarriesBetter { get { FindBest(in _loot.Bag, in _loot.Gear); return System.Array.IndexOf(_best, true) >= 0; } }
    readonly int[] _bestFor = new int[GearSlots.Size + 1];
    BagSlots _bestBag;
    GearSlots _bestGear;
    int _bestLevel = -1, _bestSet = -1;

    /// <summary>Marks the one best piece for each slot, not everything that beats what is worn.</summary>
    void FindBest(in BagSlots bag, in GearSlots gear)
    {
        bool same = _bestLevel == _loot.Level && _bestSet == _loot.ActiveSet;
        for (int i = 0; i < BagSlots.Size && same; i++) same = bag.Get(i) == _bestBag.Get(i);
        for (int i = 0; i < GearSlots.Size && same; i++) same = gear.Get(i) == _bestGear.Get(i);
        if (same) return;
        _bestBag = bag;
        _bestGear = gear;
        _bestLevel = _loot.Level;
        _bestSet = _loot.ActiveSet;
        System.Array.Clear(_best, 0, _best.Length);
        for (int i = 0; i < _bestFor.Length; i++) _bestFor[i] = Nothing;
        for (int i = 0; i < BagSlots.Size; i++)
        {
            Item it = bag.Get(i);
            if (it.IsEmpty || !ItemCatalog.Get(it).IsWorn || it.BaseLevel > _loot.Level + GearRules.LevelsAhead || Verdict(_loot, it) <= 0) continue;
            int slot = (int)GearRules.BestSlot(it, in gear, _loot.ActiveSet);
            if (GearRules.IsBagSlot((GearSlot)slot)) slot = (int)GearSlot.Bag;
            if (slot == (int)GearSlot.TrinketB) slot = (int)GearSlot.TrinketA;
            int was = _bestFor[slot];
            if (was != Nothing && Worth(bag.Get(was)) >= Worth(it)) continue;
            if (was != Nothing) _best[was] = false;
            _bestFor[slot] = i;
            _best[i] = true;
        }
    }

    static int Worth(in Item it) => ItemCatalog.Get(it).Type == ItemType.Bag ? Inventory.BagSpace(it) : GearRules.ItemLevel(it);

    // ------------------------------------------------------------------ bags

    void BuildBags(Element page)
    {
        Element p = Ui.Window(page, "bags", "Bags", out Label title);
        _spaceLabel = Ui.Text(title.Parent!, "space");
        Element tools = Ui.Box(p, "bag-tools");
        _findBox = Reach(Ui.Box(tools, "find"), FindId);
        Ui.Box(_findBox, "find-lens");
        _findLabel = Ui.Text(_findBox, "find-words");
        _findClear = Reach(Ui.Box(_findBox, "find-clear"), FindClearId);
        Reach(Ui.Button(tools, "button-small", "Sort"), SortId);
        Reach(Ui.Button(tools, "button-small", "Break down old gear"), OutgrownId);
        _bagGrid = Ui.Box(p, "bag-grid");
        Element own = Ui.Box(p, "own-bags");
        Ui.Text(own, "eyebrow own-name", "BAG SLOTS");
        var pack = new ItemSlot("slot-bag");
        pack.Show(new Item { Def = ItemCatalog.FieldPack, Count = 1 }, number: Inventory.BaseSpace);
        own.Add(pack);
        foreach (GearSlot b in OwnBags) own.Add(_gearSlots[(int)b] = Reach(new ItemSlot("slot-bag"), LootEdit.InGear(b)));
        _purse = Ui.Box(p, "purse");
        for (int k = 0; k < 6; k++)
        {
            Element coin = Ui.Box(_purse, k < 5 ? "coin q" + k : "coin coin-core");
            Element sign = Ui.Box(coin, "coin-picture");
            sign.Image = ItemPictures.Square(k < 5 ? ItemPictures.Shard : ItemPictures.Core);
            Element words = Ui.Box(coin, "coin-words");
            _purseLabels[k] = Ui.Text(words, "coin-count");
            Ui.Text(words, "coin-name", k < 5 ? ((Rarity)k).ToString() : "Cores");
        }
    }

    int _spaceUsed = -1, _spaceAll = -1;

    void SyncBags(in Goods ledger, in GearSlots gear)
    {
        int space = Inventory.Space(in gear);
        BagSlots bag = _loot.Bag;
        FindBest(in bag, in gear);
        while (_bagSlots.Count < space)
        {
            var s = Reach(new ItemSlot(""), _bagSlots.Count);
            _bagSlots.Add(s);
            _bagGrid.Add(s);
        }
        // Slots are as big as lets every one of them show: more bags, smaller slots.
        Ui.On(_bagGrid, "many", space > 64 && space <= 110);
        Ui.On(_bagGrid, "most", space > 110);
        for (int i = 0; i < _bagSlots.Count; i++)
        {
            Ui.On(_bagSlots[i], "gone", i >= space);
            if (i >= space) continue;
            Item it = bag.Get(i);
            _bagSlots[i].Show(in it, -1, MarksOf(i, in it));
        }
        int used = Inventory.Used(in bag);
        if (used != _spaceUsed || space != _spaceAll)
        {
            _spaceUsed = used;
            _spaceAll = space;
            Ui.Say(_spaceLabel, used + " / " + space);
            Ui.On(_spaceLabel, "bad", used >= space);
        }
        Wallet w = ledger.Wallet;
        for (int k = 0; k < 6; k++) Ui.Say(_purseLabels[k], Ui.Number(k < 5 ? w.Shards((Rarity)k) : w.Cores));

        SyncFind(_findBox, _findClear, _findLabel);
    }

    void SyncFind(Element box, Element clear, Label words)
    {
        Ui.On(box, "typing", _typing);
        Ui.On(box, "blank", _find.Length == 0 && !_typing);
        Ui.On(clear, "gone", _find.Length == 0);
        if (_findShown.Length != _find.Length + 1 || !_findShown.StartsWith(_find)) _findShown = _find + "|";
        Ui.Say(words, _typing && _now % 1f < 0.5f ? _findShown : _find.Length > 0 || _typing ? _find : "Search");
    }

    // ------------------------------------------------------------------ what the pointer can do here

    readonly Element[] _hintBoxes = new Element[7];
    readonly Label[] _hintWords = new Label[7];
    enum Hint { Use, Break, Send, Keep, Move, Turn, Take }

    void BuildHints()
    {
        void Make(Hint h, params string[] keys)
        {
            Element b = _hintBoxes[(int)h] = Ui.Box(_hints, "hint gone");
            foreach (string k in keys) Ui.Key(b, k);
            _hintWords[(int)h] = Ui.Text(b, "hint-word");
        }
        Make(Hint.Use, "RMB");
        Make(Hint.Break, "Shift", "RMB");
        Make(Hint.Send, "Ctrl", "LMB");
        Make(Hint.Keep, "F");
        Make(Hint.Move, "LMB");
        Make(Hint.Turn, "R");
        Make(Hint.Take, "E");
    }

    Item _hintsFor;
    int _hintsAt = int.MinValue;
    bool _hintsRaid;

    void SyncHints(in Goods ledger)
    {
        Item it = _dragging ? ItemAt(_press) : ItemAt(_hover);
        bool stash = _raid && _raid.Ledger.OpenStash != 0;
        int key = _hover * 32 + (_banking ? 16 : 0) + (_bench ? 1 : 0) + (ledger.OpenPile != 0 ? 2 : 0) + (stash ? 4 : 0) + (_dragging ? 8 : 0);
        if (key == _hintsAt && it == _hintsFor && _hintsRaid == RaidShown) return;
        _hintsAt = key;
        _hintsFor = it;
        _hintsRaid = RaidShown;
        bool any = !it.IsEmpty, bag = any && InBag(_hover), pile = any && _hover >= PileAt, worn = any && LootEdit.IsGear(_hover, out _);
        ref readonly var d = ref ItemCatalog.Get(it);
        void Set(Hint h, string words)
        {
            Ui.On(_hintBoxes[(int)h], "gone", words == null);
            if (words != null) Ui.Say(_hintWords[(int)h], words);
        }
        Set(Hint.Send, null);
        Set(Hint.Turn, null);
        if (RaidShown)
        {
            RaidHints(in it, out string use, out string send);
            bool own = any && it.Def != ItemCatalog.UnknownThing && (CanHandle || _hover >= StashIds);
            Set(Hint.Use, own && !_dragging ? use : null);
            Set(Hint.Send, own && !_dragging ? send : null);
            Set(Hint.Move, !own ? null : !_dragging ? "Drag to move" : _hover == Nothing ? _raid.Inside ? "Let go to drop it here" : "Let go to throw it away" : "Let go to put it down");
            Set(Hint.Turn, _dragging ? "Turn it" : null);
            Set(Hint.Break, null);
            Set(Hint.Keep, null);
            Set(Hint.Take, stash ? "Take what you found" : null);
            return;
        }
        bool offered = _hover >= OfferAt && _hover < OfferAt + TradeSlots.Size;
        Set(Hint.Use, !any ? null : offered ? _hover < OfferAt + TradeSide.Slots ? "Take it back" : null : Trading && bag ? "Give it" : InBank(_hover) ? "Take to your bags" : _banking && bag ? "Put into the bank" : pile ? "Take" : worn ? "Take off" : d.IsWorn ? "Equip" : null);
        Set(Hint.Break, bag && d.IsGear && !it.Keep ? "Break down for " + Upgrades.SalvageValue(it) + " " + it.Rarity.ToString().ToLowerInvariant() + " shards" : null);
        Set(Hint.Keep, bag ? it.Keep ? "Stop keeping" : "Keep safe" : null);
        Set(Hint.Move, _bench && !pile ? "Choose a piece to improve" : any && (!pile || InBank(_hover)) && !offered ? "Drag to move" : null);
        Set(Hint.Take, ledger.OpenPile != 0 ? "Take everything" : null);
    }

    void RaidHints(in Item it, out string use, out string send)
    {
        ItemType type = ItemCatalog.Get(it).Type;
        int place = _hover - RaidAt;
        use = send = null;
        if (_hover >= StashIds) { use = "Take"; return; }
        use = OnBody(place) ? "Take off" : type == ItemType.Medicine && _raid.Inside ? "Use it" : type == ItemType.Round && _raid.Inside ? "Load it" : it.Kit && type != ItemType.Medicine ? "Equip" : null;
        send = place >= RaidDesk.LockerAt ? "Pack it" : _locker ? "To the Locker" : OnBody(place) ? null : place >= RaidDesk.PouchAt ? "To the pack" : "To the pouch, safe if you die";
    }

    // ------------------------------------------------------------------ cards at the pointer

    void SyncTips()
    {
        SyncHeldThing();
        Item d = _dragging && !IsRaidId(_press) ? ItemAt(_press) : default;
        Ui.On(_heldPicture, "gone", d.IsEmpty);
        if (!d.IsEmpty)
        {
            if (_heldFor != d) { _heldFor = d; _heldPicture.Image = ItemPictures.Square(ItemPictures.Of(in d)); Ui.SetQuality(_heldPicture, (int)RaidLoot.RarityOf(d)); }
            Vector2 at = _mouse;
            _heldPicture.Shift = new(at.X - 34f, at.Y - 34f);
        }
        Item it = _dragging ? default : ItemAt(_hover);
        if (_confirm != Nothing && _now >= _confirmUntil) { _confirm = Nothing; _cardAt = Nothing; }
        bool show = _open && !it.IsEmpty && it.Def != ItemCatalog.UnknownThing;
        Ui.On(_tipLayer, "shown", show);
        Ui.On(_stage, "behind", show && _hover != Nothing && !LootEdit.IsGear(_hover, out _));
        if (!show) { _cardAt = Nothing; return; }
        if (_hover >= OfferAt && !InBank(_hover) && !IsRaidId(_hover) && (it.Kit || !ItemCatalog.Get(it).IsWorn)) { ShowOffered(in it); return; }
        if (IsRaidId(_hover)) { SyncRaidTip(in it); return; }
        bool worn = LootEdit.IsGear(_hover, out _), sure = _confirm == _hover;
        if (_cardAt != _hover || _cardFor != it || _cardSure != sure)
        {
            _cardAt = _hover;
            _cardFor = it;
            _cardSure = sure;
            _tipCard.Show(_loot, in it, worn ? "WORN" : InBag(_hover) ? "IN YOUR BAGS" : InBank(_hover) ? "IN YOUR BANK" : "ON THE GROUND", !worn, sure ? "Shift + right-click again to break it down for good" : null);
            GearSlots gear = _loot.Gear;
            GearSlot slot = worn || !ItemCatalog.Get(it).IsGear ? GearSlot.Count : GearRules.BestSlot(it, in gear, _loot.ActiveSet);
            Item now = slot < GearSlot.Count ? gear.Get((int)slot) : default;
            Ui.On(_wornCard, "gone", now.IsEmpty);
            if (!now.IsEmpty) _wornCard.Show(_loot, in now, "CURRENTLY WORN", false, null);
        }
        PlaceTips();
    }

    /// <summary>A raid thing, pattern or look in a trade.</summary>
    void ShowOffered(in Item it)
    {
        if (_cardAt != _hover || _cardFor != it)
        {
            _cardAt = _hover;
            _cardFor = it;
            _tipCard.ShowKit(_loot, _raid, in it, _hover < OfferAt + TradeSide.Slots ? "YOU GIVE" : "THEY GIVE", true);
            Ui.On(_wornCard, "gone", true);
        }
        PlaceTips();
    }

    void SyncRaidTip(in Item it)
    {
        if (_cardAt != _hover || _cardFor != it)
        {
            _cardAt = _hover;
            _cardFor = it;
            int place = _hover - RaidAt;
            bool worn = OnBody(place);
            string where = worn ? "WORN" : _hover >= StashIds ? "FOUND" : place >= RaidDesk.LockerAt ? "IN YOUR LOCKER" : place < RaidDesk.PouchAt ? "IN YOUR PACK" : place < RaidDesk.PocketsAt ? "IN YOUR POUCH" : "IN YOUR POCKETS";
            _tipCard.ShowKit(_loot, _raid, in it, where, !worn);
            GearSlots kit = _raid.Kit;
            GearSlot slot = worn || !it.Kit ? GearSlot.Count : ItemCatalog.Get(it).Type == ItemType.Pack ? GearSlot.Bag : RaidDesk.SlotFor(in it, in kit);
            Item now = slot < GearSlot.Count ? kit.Get((int)slot) : default;
            Ui.On(_wornCard, "gone", now.IsEmpty);
            if (!now.IsEmpty) _wornCard.ShowKit(_loot, _raid, in now, "WORN NOW", false);
        }
        PlaceTips();
    }

    Item _heldFor, _cardFor;
    int _cardAt = Nothing;
    bool _cardSure;

    /// <summary>Beside the thing pointed at, never over it, its neighbours or the edge of the screen.</summary>
    /// <summary>Cards for a raid thing stand beside its panel, never on the cells it lies in.</summary>
    Area RaidHome(Area thing)
    {
        if (!RaidShown) return thing;
        return _carried.World.Meets(thing) ? _carried.World : _raidSide.World.Meets(thing) ? _raidSide.World : thing;
    }

    void PlaceTips()
    {
        Area thing = default;
        foreach ((Element e, int id, int side, _) in _touch) if (id == _cardAt && Here(side) && e.World.W > 0f) { thing = e.World; break; }
        float w = _tipLayer.Width, h = _tipLayer.Height, wide = _screen.Width, high = _screen.Height;
        if (!(w > 0f)) return; // not laid out yet: stays unseen for this frame
        bool offer = _cardAt >= OfferAt && !IsRaidId(_cardAt), pile = _cardAt >= PileAt && !IsRaidId(_cardAt);
        Area home = InBank(_cardAt) ? _drawers[(_cardAt - BankAt) / Bank.Drawer].World : offer || InBag(_cardAt) && Trading ? _tradePanel.World : InBag(_cardAt) ? _bagGrid.Parent!.World : pile ? _pilePanel.World : IsRaidId(_cardAt) ? RaidHome(thing) : thing;
        bool left = home.X - w - 14f > 0f;
        float x = left ? home.X - w - 14f : Math.Min(home.Right + 14f, wide - w - 8f);
        Ui.On(_tipLayer, "at-right", !left);
        // over the other drawers, not over the bags that things go to
        Ui.On(_tipLayer, "stacked", InBank(_cardAt));
        _tipLayer.Shift = new(MathF.Round(x), MathF.Round(Math.Clamp(thing.Y - 20f, 84f, Math.Max(84f, high - h - 60f))));
    }

    // ------------------------------------------------------------------ every frame


    bool RaidShown => _open && _raidTab && _raid;
    bool GearShown => _open && !RaidShown;

    /// <summary>Where the player should be seen standing, or nothing: the game turns its camera to look them in the face.</summary>
    public Area Figure => GearShown ? _figure.World : RaidShown && !_raidPage[0].Has("trading") ? _raidFigure.World : default;

    void Sync()
    {
        Goods ledger = _loot.Ledger;
        GearSlots gear = _loot.Gear;
        bool raid = RaidShown;
        Ui.On(_gearPage, "open", _open);
        Ui.On(_gearSide, "gone", raid);
        Ui.On(_veil, "clear", !raid);
        Ui.On(_raidPage, "gone", !raid);
        Ui.On(_rankBox, "gone", !raid);
        Ui.On(_raidTabBox, "gone", !_raid);
        Ui.On(_gearTab, "on", !raid);
        Ui.On(_raidTabBox, "on", raid);
        bool pile = ledger.OpenPile != 0;
        SyncPilePlace(pile);
        if (pile) SyncPile();
        if (raid) SyncRaidPage(_raid.Ledger);
        else if (_open)
        {
            SyncNumbers(in gear);
            SyncStage(in gear);
            SyncBags(in ledger, in gear);
            bool deals = Trading, side = pile || _bench || deals || _looks, bank = Banking;
            Ui.On(_side, "gone", !side || bank && !pile);
            Ui.On(_numbers, "gone", bank);
            Ui.On(_stage, "gone", bank);
            SyncBank();
            Ui.On(_stage, "narrow", side);
            Ui.On(_benchPanel, "gone", !_bench || pile || deals);
            if (_bench && !pile) SyncBench(ledger.Wallet);
            if (pile || _bench || deals) _looks = false;
            SyncLooks();
        }
        if (_open) SyncTrade();
        if (_raid) SyncStash(_raid.Ledger);
        if (_open) SyncHints(in ledger);
        SyncTips();
        SyncPointed();
        SyncNews();
    }

    bool Here(int side) => side == 0 || side == (RaidShown ? 2 : 1);

    int _hoverShown = Nothing, _pressShown = Nothing;

    /// <summary>Light up what is pointed at and pressed. Only runs through the page when that changes.</summary>
    void SyncPointed()
    {
        if (_open && _hover != Nothing && _hover != PanelId) Interface.Touch.Hot = true;
        if (_open && Interface.Touch.Asked) foreach ((Element e, int id, int side, Element clip) in _touch) if (id != PanelId && Here(side) && !Off(e) && e.World is { W: > 0f } r && !Hidden(e) && (clip == null || clip.World.Holds(r.Middle))) Interface.Touch.Spots.Add(r.Middle);
        int hover = _open ? _hover : Nothing, press = _press == _hover && !_dragging ? _press : Nothing;
        if (hover == _hoverShown && press == _pressShown) return;
        _hoverShown = hover;
        _pressShown = press;
        foreach ((Element e, int id, _, _) in _touch)
        {
            if (id == PanelId) continue;
            Ui.On(e, "hover", id == hover);
            Ui.On(e, "down", id == press);
        }
    }

    /// <summary>What is under a point of the window, y down.</summary>
    int HitPanel(Vector2 p, out Area at)
    {
        at = default;
        
        for (int i = _touch.Count - 1; i >= 0; i--)
        {
            (Element e, int id, int side, Element clip) = _touch[i];
            if (!Here(side) || Off(e)) continue;
            Area r = e.World;
            if (!(r.W > 0f) || !r.Holds(p) || clip != null && !clip.World.Holds(p) || Hidden(e)) continue;
            at = r;
            return id;
        }
        // Beside everything: on the gear side a drop there does nothing, on the raid side it throws the thing down.
        return RaidShown ? Nothing : PanelId;
    }

    bool FindPanel(int id, out Vector2 centre)
    {
        centre = default;
        if (!_open) return false;
        foreach ((Element e, int its, int side, _) in _touch)
        {
            if (its != id || !Here(side) || Off(e) || Hidden(e)) continue;
            Area r = e.World;
            if (!(r.W > 0f)) continue;
            centre = new Vector2(r.X + r.W * 0.5f, r.Y + r.H * 0.5f);
            return true;
        }
        return false;
    }

    /// <summary>Inside something that is not shown (which may still remember where it was).</summary>
    static bool Hidden(Element e)
    {
        for (Element p = e.Parent!; p != null; p = p.Parent!) if (p.Has("gone")) return true;
        return false;
    }

    static bool Off(Element e) => e.Has("off") || e.Has("gone");
}
