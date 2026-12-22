using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// Loot on the ground (over the fight, or in the inventory beside the bags) and the upgrade bench.
public sealed partial class Bags
{
    readonly Element[] _rows = new Element[PileSlots.Size];
    readonly ItemSlot[] _rowSlots = new ItemSlot[PileSlots.Size];
    readonly Label[] _rowNames = new Label[PileSlots.Size], _rowNotes = new Label[PileSlots.Size];
    Element _floating;
    bool _pileInside;
    /// <summary>In the skins made for it one card says what lies here, instead of a list.</summary>
    FindCard _card;

    /// <summary>What lies here can be put on with one key, while playing.</summary>
    public bool CanTakeUp => _card is { CanTakeUp: true } && _loot.Pending == 0;
    /// <summary>And it beats what is worn.</summary>
    public void FindAt(Vector2 at) => _card?.At(at);
    /// <summary>What lies at one's feet beats what is worn.</summary>
    public bool FindIsBetter => _card is { Place: >= 0 } && Verdict(_loot, _card.Thing) > 0;
    Item _takingUp;

    /// <summary>Takes the best thing here and puts it on: first into the bag, and from there as soon as it is in it.</summary>
    public void TakeUp()
    {
        if (!CanTakeUp) return;
        _takingUp = _card.Thing;
        _loot.Ask(LootOp.Take, _card.Place);
    }

    /// <summary>A request went through: is it the thing that should be put on?</summary>
    void PutOn(LootOp op, bool well)
    {
        if (_takingUp.IsEmpty || op is not (LootOp.Take or LootOp.Equip)) return;
        if (!well) { _takingUp = default; return; }
        if (op == LootOp.Equip) { _card.Done(in _takingUp, _now); _takingUp = default; return; }
        BagSlots bag = _loot.Bag;
        for (int i = BagSlots.Size - 1; i >= 0; i--)
        {
            Item it = bag.Get(i);
            if (it.IsEmpty || Kind(it) != Kind(_takingUp)) continue;
            GearSlot slot = GearRules.BestSlot(it, _loot.Gear, _loot.ActiveSet);
            if (slot < GearSlot.Count) { _loot.Ask(LootOp.Equip, i, (int)slot); return; }
        }
        _takingUp = default;
    }

    void BuildPile()
    {
        _floating = Ui.Box(_screen, "floating");
        if (Art.Steel || Art.Plain) _card = new FindCard(_screen);
        _pilePanel = Ui.Window(_floating, "pile", "Loot", out _);
        _pileRows = Ui.Box(_pilePanel, "pile-rows");
        for (int i = 0; i < PileSlots.Size; i++)
        {
            Element row = _rows[i] = Reach(Ui.Box(_pileRows, "pile-row gone"), PileAt + i);
            Ui.Box(row, "pile-light");
            row.Add(_rowSlots[i] = new ItemSlot("slot-row"));
            Element words = Ui.Box(row, "pile-words");
            _rowNames[i] = Ui.Text(words, "pile-name");
            _rowNotes[i] = Ui.Text(words, "pile-note");
        }
        Reach(Ui.Button(_pilePanel, "button-main pile-all", "Take everything", "E"), TakeAllId);
    }

    /// <summary>The same panel stands beside the bags while the inventory is open, and by the crosshair while it is not.</summary>
    void SyncPilePlace(bool any)
    {
        if (_pileInside != GearShown)
        {
            _pileInside = GearShown;
            (GearShown ? _side : _floating).Add(_pilePanel);
        }
        Ui.On(_pilePanel, "gone", !any || RaidShown);
        bool over = any && !_open && !Away;
        Ui.On(_floating, "shown", over && _card == null);
        _card?.Show(_loot, over, _now);
    }

    PileSlots _rowsFor;
    GearSlots _rowsGear;
    int _rowsLevel = -1, _rowsSet = -1;

    void SyncPile()
    {
        PileSlots pile = _loot.OpenPile;
        GearSlots gear = _loot.Gear;
        bool same = _rowsLevel == _loot.Level && _rowsSet == _loot.ActiveSet;
        for (int i = 0; i < PileSlots.Size && same; i++) same = pile.Get(i) == _rowsFor.Get(i);
        for (int i = 0; i < GearSlots.Size && same; i++) same = gear.Get(i) == _rowsGear.Get(i);
        if (same) return;
        _rowsFor = pile;
        _rowsGear = gear;
        _rowsLevel = _loot.Level;
        _rowsSet = _loot.ActiveSet;
        for (int i = 0; i < PileSlots.Size; i++)
        {
            Item it = pile.Get(i);
            Ui.On(_rows[i], "gone", it.IsEmpty);
            if (it.IsEmpty) continue;
            Ui.SetQuality(_rows[i], (int)it.Rarity);
            bool better = ItemCatalog.Get(it).IsWorn && it.BaseLevel <= _loot.Level + GearRules.LevelsAhead && Verdict(_loot, it) > 0;
            _rowSlots[i].Show(in it, -1, better ? ItemSlot.Mark.Better : ItemSlot.Mark.None);
            Ui.Say(_rowNames[i], ItemCatalog.Name(it));
            _sb.Clear();
            Compare(_sb, _loot, it, "   ");
            Ui.Say(_rowNotes[i], _sb.Length > 0 ? _sb.ToString().Trim() : "Upgrade material");
        }
    }

    // ------------------------------------------------------------------ upgrade bench

    ItemSlot _benchSlot;
    Label _benchTitle, _benchLevelLabel;
    Element _benchBody, _benchEmpty;
    readonly Way[] _ways = new Way[3];

    /// <summary>One way to improve a piece: what it does, what it costs, and the button.</summary>
    sealed class Way
    {
        public Element Box, Button;
        public Label From, To, Text;
        public Element Change;
        public ItemSlot Cost;
        public Label CostText;
    }

    void BuildBench()
    {
        _benchPanel = Ui.Window(_side, "bench", "Upgrade bench", out _);
        _benchEmpty = Ui.Text(_benchPanel, "bench-empty", "Click a piece you wear or carry.");
        _benchBody = Ui.Box(_benchPanel, "bench-body");
        Element head = Ui.Box(_benchBody, "bench-head");
        head.Add(_benchSlot = new ItemSlot("slot-gear"));
        Element words = Ui.Box(head, "bench-words");
        _benchTitle = Ui.Text(words, "bench-title");
        _benchLevelLabel = Ui.Text(words, "bench-level");
        string[] names = { "Temper", "Ascend", "Infuse" };
        int[] ids = { TemperId, AscendId, InfuseId };
        for (int i = 0; i < 3; i++)
        {
            Way w = _ways[i] = new Way { Box = Ui.Box(_benchBody, "way") };
            Element top = Ui.Box(w.Box, "way-top");
            Ui.Text(top, "way-name", names[i]);
            w.Change = Ui.Box(top, "way-change");
            w.From = Ui.Text(w.Change, "way-from");
            Ui.Box(w.Change, "way-arrow");
            w.To = Ui.Text(w.Change, "way-to");
            w.Text = Ui.Text(w.Box, "way-text");
            Element pay = Ui.Box(w.Box, "way-pay");
            pay.Add(w.Cost = new ItemSlot("slot-cost"));
            w.CostText = Ui.Text(pay, "way-cost");
            w.Button = Reach(Ui.Button(pay, "button-main way-button", names[i]), ids[i]);
        }
        BuildImprint();
    }

    Item _benchFor;
    Wallet _benchWallet;
    int _benchFood = -2;
    ulong _benchKnown;

    void SyncBench(in Wallet w)
    {
        Item it = ItemAt(_selected);
        bool any = !it.IsEmpty && ItemCatalog.Get(it).IsGear;
        Ui.On(_benchBody, "gone", !any);
        Ui.On(_benchEmpty, "gone", any);
        if (!any) return;
        int food = BestFood(it);
        if (it == _benchFor && food == _benchFood && w.Equals(_benchWallet) && _loot.KnownPatterns == _benchKnown) return;
        _benchKnown = _loot.KnownPatterns;
        SyncImprint(in it, in w);
        _benchFor = it;
        _benchFood = food;
        _benchWallet = w;
        int level = GearRules.ItemLevel(it);
        Ui.SetQuality(_benchPanel, (int)it.Rarity);
        _benchSlot.Show(in it);
        Ui.Say(_benchTitle, ItemCatalog.Name(it));
        Ui.Say(_benchLevelLabel, "Item level " + level);

        bool full = it.Step >= GearRules.MaxStep;
        Fill(_ways[0], !full, Upgrades.CanTemper(it, w) == LootResult.Ok, level, level + GearRules.PerStep,
            full ? "Fully tempered." : "Step " + (it.Step + 1) + " of " + GearRules.MaxStep + ".",
            ItemPictures.Shard, (int)it.Rarity, w.Shards(it.Rarity), Upgrades.TemperCost, it.Rarity + " shards");

        bool top = it.Rarity >= Rarity.Legendary;
        string trait = it.Rarity + 1 == Rarity.Rare && it.Trait == Trait.None ? " and gains a trait" : it.Rarity + 1 == Rarity.Legendary ? " and its trait grows stronger" : "";
        Fill(_ways[1], !top, Upgrades.CanAscend(it, w) == LootResult.Ok, 0, 0,
            top ? "Nothing is above Legendary." : "Becomes " + (it.Rarity + 1) + trait + "." + (full ? "" : " Temper it fully first."),
            ItemPictures.Core, 4, w.Cores, top ? 0 : Upgrades.AscendCost(it.Rarity), top || Upgrades.AscendCost(it.Rarity) != 1 ? "Ember Cores" : "Ember Core");

        Item f = food >= 0 ? _loot.Bag.Get(food) : default;
        Fill(_ways[2], food >= 0, food >= 0, level, food >= 0 ? level + (f.BaseLevel - it.BaseLevel) * GearRules.PerLevel : 0,
            food >= 0 ? "Destroys the piece below." : "Feeds a higher-level piece for the same slot to this one. Nothing in your bags fits.", -1, 0, 0, 0, null);
        if (food < 0) return;
        _ways[2].Cost.Show(in f);
        Ui.Say(_ways[2].CostText, ItemCatalog.Name(f));
        Ui.On(_ways[2].CostText, "bad", false);
    }

    static void Fill(Way w, bool open, bool can, int from, int to, string text, int picture, int quality, int have, int cost, string what)
    {
        Ui.On(w.Box, "shut", !open);
        Ui.On(w.Change, "gone", !open || to == 0);
        Ui.Say(w.From, Ui.Number(from));
        Ui.Say(w.To, Ui.Number(to));
        Ui.Say(w.Text, text);
        Ui.On(w.Button, "off", !can);
        Ui.On(w.Cost.Parent!, "gone", !open);
        if (what == null) return;
        w.Cost.ShowMaterial(picture, quality);
        Ui.Say(w.CostText, cost + " " + what + "\nYou have " + have);
        Ui.On(w.CostText, "bad", have < cost);
    }
}
