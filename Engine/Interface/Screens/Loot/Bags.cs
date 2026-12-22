using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

/// <summary>
/// Inventory, loot window and upgrade bench for the local player. Main gear looks and works as in WoW
/// (metal frames, a figure between the slots, right-click wears), raid kit as in Tarkov (a dark screen of
/// cell grids, Ctrl-click sends a thing to the other side).
/// E on loot shows what is there, compared with what is worn, without taking the mouse away: E again
/// takes it all and the fight goes on. I or B opens the full screen, where walking still works.
///
/// It only shows replicated state and sends requests (<see cref="LootView.Ask"/>); it never predicts
/// an item move, so what is on screen is always what the server says. Its screens are made of the interface kit
/// (<see cref="MMO.UI.Ui"/>): Bags.Gear.cs, .Side.cs and .News.cs with Kit/Inventory.uss, Bags.RaidPage.cs
/// with Kit/Raid.uss. The mouse is read from the input system and tested here, in the frame it moves. Created by the local player, not placed in scenes.
/// </summary>
public sealed partial class Bags
{
    // ------------------------------------------------------------------ ids of clickable areas
    // 0-127 bag and 128-143 worn (the same places LootEdit uses), 1000 and up the places of RaidDesk, and:
    const int PileAt = 200, SortId = 300, OutgrownId = 301, TakeAllId = 302, TemperId = 303, AscendId = 304, InfuseId = 305, CloseId = 306, PanelId = 307;
    const int GearTabId = 310, RaidTabId = 311, TidyPackId = 312, TidyLockerId = 313, StoreAllId = 314, TakeFoundId = 315, FindId = 316, FindClearId = 317, KindAt = 320, ImprintId = 330, LooksId = 331, AgreeId = 332, LeaveTradeId = 333, CoreLessId = 334, CoreMoreId = 335;
    const int LookPlaceAt = 340, LookAt = 350, TraitAt = 420, OfferAt = 440;
    const int Nothing = -1;
    static readonly Colour Gold = 0xF6E3BC, Warn = 0xF2A659;

    LootView _loot;
    bool _open;
    bool _bench;
    int _selected = Nothing;

    Vector2 _mouse, _pressAt;
    int _hover = Nothing, _press = Nothing;
    bool _dragging, _quick;
    int _clicked = Nothing;
    float _clickedAt;
    int _confirm = Nothing;
    float _confirmUntil;

    /// <summary>Whether the full inventory is on screen.</summary>
    public bool IsOpen => _open;

    // ================================================================== opening and closing

    /// <summary>Open the inventory at an upgrade bench.</summary>
    public void OpenBench()
    {
        (_bench, _locker, _banking, _selected) = (true, false, false, Nothing);
        SetOpen(true);
        _raidTab = false;
    }

    public void SetOpen(bool open)
    {
        if (!open)
        {
            _bench = _locker = _looks = _banking = Anywhere = false;
            if (_open && Trading) _deal.Ask(TradeOp.Cancel);
        }
        if (open && !_open) _raidTab = _raid && _raid.Inside; // the side that counts right now
        if (open != _open) Interface.Touch.Sound(open ? HudSound.Open : HudSound.Close);
        _open = open;
        _press = _confirm = Nothing;
        _cardAt = Nothing;
        _dragging = _typing = false;
        _scroll = 0f;
        if (!open) { _fresh.Clear(); SetFind(""); }
    }

    /// <param name="raid">Null where there is no raid side, and so for <paramref name="deal"/>.</param>
    public Bags(Element screen, LootView loot, RaidView raid = null, DealView deal = null, BankView bank = null)
    {
        (_screen, _loot, _raid, _deal, _bank) = (screen, loot, raid, deal, bank);
        _loot.Answered = OnAnswered;
        if (_raid) _raid.Answered = OnRaidAnswered;
        if (_deal) { _deal.Answered = OnTradeAnswered; (_stageSeen, _tradesDone) = (_deal.Stage, _deal.Ledger.Done); }
        Build();
    }

    // ================================================================== per frame

    /// <summary>A letter goes into the search field: the game's keys are quiet.</summary>
    public bool Typing => _typing;

    /// <summary>Once a frame, with the mouse only while the window is open.</summary>
    public void Frame(in Hands m, float dt)
    {
        _now += dt;
        _dt = dt;
        if (_open && _loot.Dead) SetOpen(false);
        else if (_typing) TypingKeys(in m);
        else if (_open && m.Escape) SetOpen(false);
        if (_bench && !_loot.AtBench || _banking && !_bank.Here && !Anywhere) SetOpen(false);
        if (_open && m.Use && !_typing)
        {
            if (_loot.Ledger.OpenPile != 0) _loot.Ask(LootOp.TakeAll);
            else if (_raid && _raid.Ledger.OpenStash != 0) _raid.Ask(RaidOp.TakeAll);
        }
        if (_raid) UpdateRaid();
        UpdateTrade(m.Use);
        Watch();
        if (_open) Pointer(in m);
        else _hover = Nothing;
        Sync();
    }

    float _now, _dt;

    void Pointer(in Hands m)
    {
        _mouse = m.At;
        _hover = Hit(_mouse, out Area at);
        if (m.Down)
        {
            if (_typing && _hover != FindId) EndTyping();
            _press = _hover;
            _pressAt = _mouse;
            _grab = _mouse - new Vector2(at.X, at.Y);
            _dragging = _turn = false;
        }
        if (_press != Nothing && !_dragging && Movable(_press) && (_mouse - _pressAt).LengthSquared() > 64f)
        {
            _dragging = true;
            Interface.Touch.Sound(HudSound.Pick);
            // Worn things are not drawn at their size in cells: hold those in the middle.
            if (IsPlace(_press, out int body) && OnBody(body)) HoldMiddle();
        }
        if (_dragging && IsRaidId(_press) && (m.Turn || m.Right)) { _turn = !_turn; HoldMiddle(); }
        if (m.Up)
        {
            if (_dragging && IsRaidId(_press)) RaidDrop(_press, _hover);
            else if (_dragging) Drop(_press, _hover);
            else if (_press == _hover) Clicked(_hover, in m);
            _press = Nothing;
            _dragging = false;
        }
        else if (m.Right && !_dragging) RightClick(_hover, m.Shift);
        if ((m.Middle || m.Keep) && !_typing && InBag(_hover) && !ItemAt(_hover).IsEmpty) _loot.Ask(LootOp.ToggleKeep, _hover);
        if (InBag(_hover)) _fresh.Remove(Kind(ItemAt(_hover)));
        ScrollLocker(m.Wheel);
    }

    bool Movable(int id) => !ItemAt(id).IsEmpty && ItemAt(id).Def != ItemCatalog.UnknownThing;

    void HoldMiddle()
    {
        Item it = ItemAt(_press);
        RaidPack.Shape(in it, it.Turned ^ _turn, out int w, out int h);
        _grab = new Vector2(w * CellSize * 0.5f, h * CellSize * 0.5f);
    }

    int Hit(Vector2 p, out Area at)
    {
        return HitPanel(p, out at);
    }

    /// <summary>Middle of a clickable area on screen, y down (scripted checks click it like a hand would).</summary>
    public bool TryFind(int id, out Vector2 centre)
    {
        return FindPanel(id, out centre);
    }

    static bool InBag(int id) => (uint)id < Inventory.MaxSpace;

    Item ItemAt(int id)
    {
        if (id < 0 || !_loot) return default;
        if (IsRaidId(id)) return RaidItemAt(id);
        if (InBag(id)) return _loot.Bag.Get(id);
        if (LootEdit.IsGear(id, out GearSlot slot)) return _loot.Gear.Get((int)slot);
        if (InBank(id)) return _banking ? _bank.Ledger.Things[id - BankAt] : default;
        if (id >= OfferAt && id < OfferAt + TradeSlots.Size) return Trading ? _deal.Offers.Get(id - OfferAt) : default;
        return id >= PileAt && id < PileAt + PileSlots.Size ? _loot.OpenPile.Get(id - PileAt) : default;
    }

    // ================================================================== actions

    /// <summary>The left button came up over what it went down on: a button, a quick move, or half of a double click.</summary>
    void Clicked(int id, in Hands m)
    {
        if (id == Nothing || id == PanelId) return;
        if (id < PileAt || InBank(id) || IsRaidId(id))
        {
            bool twice = _clicked == id && _now - _clickedAt < 0.35f;
            _clicked = twice ? Nothing : id;
            _clickedAt = _now;
            if (_bench && !IsRaidId(id)) { Choose(id); return; }
            if (m.Alt && !twice) Use(id);
            else if (m.Ctrl || twice) QuickMove(id);
            return;
        }
        if (id < PileAt + PileSlots.Size || id >= OfferAt && id < OfferAt + TradeSlots.Size) { Use(id); return; }
        if (!BankPress(id)) Press(id);
    }

    void Press(int id)
    {
        if (id >= KindAt && id < KindAt + KindNames.Length) { _kind = _kind == id - KindAt ? 0 : id - KindAt; _matches.Clear(); Interface.Touch.Sound(HudSound.Tick); return; }
        if (id >= LookPlaceAt && id < LookPlaceAt + (int)LookSlot.Count) { _lookPlace = id - LookPlaceAt; Interface.Touch.Sound(HudSound.Tick); return; }
        if (id >= LookAt && id <= LookAt + LookCatalog.Max) { _loot.Ask(LootOp.Wear, _lookPlace, id - LookAt); return; }
        if (id >= TraitAt && id < TraitAt + MostTraits) { _traitChosen = _traitOf[id - TraitAt]; _benchFor = default; Interface.Touch.Sound(HudSound.Tick); return; }
        Interface.Touch.Sound(HudSound.Tick);
        switch (id)
        {
            case CloseId: SetOpen(false); return;
            case GearTabId:
            case RaidTabId: _raidTab = id == RaidTabId; EndTyping(); SetFind(""); return;
            case FindId: BeginTyping(); return;
            case FindClearId: SetFind(""); return;
            case LooksId: _looks = !_looks; return;
            case AgreeId: _deal.Ask(TradeOp.Accept, _deal.Ledger.Version); return;
            case LeaveTradeId: _deal.Ask(TradeOp.Cancel); return;
            case CoreLessId: _deal.Ask(TradeOp.Cores, 0, Math.Max(0, _deal.Ledger.Cores - 1)); return;
            case CoreMoreId: _deal.Ask(TradeOp.Cores, 0, _deal.Ledger.Cores + 1); return;
            case ImprintId: _loot.Ask(LootOp.Imprint, _selected, (int)_traitChosen); return;
            case TidyPackId: _raid.Ask(RaidOp.Repack, (int)RaidPart.Pack); return;
            case TidyLockerId: _raid.Ask(RaidOp.Repack, (int)RaidPart.Locker); return;
            case StoreAllId: _raid.Ask(RaidOp.StoreAll); return;
            case TakeFoundId: _raid.Ask(RaidOp.TakeAll); return;
            case SortId: _loot.Ask(LootOp.Sort); return;
            case OutgrownId: _loot.Ask(LootOp.SalvageOutgrown, (int)Rarity.Uncommon); return;
            case TakeAllId: _loot.Ask(LootOp.TakeAll); return;
            case TemperId: _loot.Ask(LootOp.Temper, _selected); return;
            case AscendId: _loot.Ask(LootOp.Ascend, _selected); return;
            case InfuseId:
                int food = BestFood(ItemAt(_selected));
                if (food >= 0) _loot.Ask(LootOp.Infuse, _selected, LootEdit.Food(food, ItemAt(food)));
                return;
        }
    }

    void Choose(int id)
    {
        Item item = ItemAt(id);
        _selected = item.IsEmpty || !ItemCatalog.Get(item).IsGear ? Nothing : id;
        Interface.Touch.Sound(HudSound.Pick);
    }

    void RightClick(int id, bool shift)
    {
        if (ItemAt(id).IsEmpty) return;
        if (_bench && !IsRaidId(id) && id < PileAt) Choose(id);
        else if (shift && InBag(id)) BreakDown(id);
        else Use(id);
    }

    /// <summary>What one most likely wants from a thing: wear it, take it off, or take it out of the loot.</summary>
    void Use(int id)
    {
        Item item = ItemAt(id);
        if (item.IsEmpty || Offer(id) || Store(id)) return;
        if (id >= OfferAt && id < OfferAt + TradeSlots.Size) { if (id < OfferAt + TradeSide.Slots) _deal.Ask(TradeOp.TakeBack, id - OfferAt); return; }
        if (IsRaidId(id)) { RaidUse(id, item); return; }
        if (id >= PileAt) { _loot.Ask(LootOp.Take, id - PileAt); return; }
        if (LootEdit.IsGear(id, out GearSlot worn)) { _loot.Ask(LootOp.Unequip, (int)worn, LootEdit.Anywhere); return; }
        GearSlot slot = GearRules.BestSlot(item, _loot.Gear, _loot.ActiveSet);
        if (slot < GearSlot.Count) _loot.Ask(LootOp.Equip, id, (int)slot);
    }

    void QuickMove(int id)
    {
        if (IsRaidId(id)) RaidQuickMove(id);
        else Use(id);
    }

    void Drop(int from, int to)
    {
        if (from == to || to == Nothing || to == PanelId || IsRaidId(to) || BankDrop(from, to)) return;
        if (to >= OfferAt && to < OfferAt + TradeSide.Slots) { Offer(from); return; }
        if (from >= OfferAt) { if (InBag(to) && from < OfferAt + TradeSide.Slots) _deal.Ask(TradeOp.TakeBack, from - OfferAt); return; }
        bool fromGear = LootEdit.IsGear(from, out GearSlot worn), toGear = LootEdit.IsGear(to, out GearSlot slot);
        if (from >= PileAt) { if (to < PileAt) _loot.Ask(LootOp.Take, from - PileAt); return; }
        if (to >= PileAt) return;
        if (fromGear)
        {
            if (toGear) return;
            // Dropped on something that fits the same place: trade the two.
            if (GearRules.Fits(ItemAt(to), worn)) _loot.Ask(LootOp.Equip, to, (int)worn);
            else _loot.Ask(LootOp.Unequip, (int)worn, to);
        }
        else if (toGear) { if (GearRules.Fits(ItemAt(from), slot)) _loot.Ask(LootOp.Equip, from, (int)slot); }
        else _loot.Ask(LootOp.Move, from, to);
    }

    /// <summary>Rare and better pieces need a second click, so nothing good goes by accident.</summary>
    void BreakDown(int at)
    {
        Item it = ItemAt(at);
        if (it.Rarity >= Rarity.Rare && !it.Keep && !(_confirm == at && _now < _confirmUntil))
        {
            _confirm = at;
            _confirmUntil = _now + 3f;
            _cardAt = Nothing;
            Interface.Touch.Sound(HudSound.Tick);
            return;
        }
        _confirm = Nothing;
        _loot.Ask(LootOp.Salvage, at, LootEdit.Mark(it));
    }

    /// <summary>The bag piece that raises the item's level the most; the least valuable one of those.</summary>
    int BestFood(in Item item)
    {
        if (item.IsEmpty) return -1;
        BagSlots bag = _loot.Bag;
        int best = -1;
        for (int i = 0; i < BagSlots.Size; i++)
        {
            Item f = bag.Get(i);
            if (i == _selected || f.BaseLevel > _loot.Level + GearRules.LevelsAhead || Upgrades.CanInfuse(item, f) != LootResult.Ok) continue;
            if (best >= 0)
            {
                Item b = bag.Get(best);
                if (f.BaseLevel < b.BaseLevel || f.BaseLevel == b.BaseLevel && GearRules.ItemLevel(f) >= GearRules.ItemLevel(b)) continue;
            }
            best = i;
        }
        return best;
    }

    // ================================================================== news: what was picked up, what went wrong

    struct News { public string Text; public Colour Colour; public float Until; }
    readonly News[] _feed = new News[8];
    bool _seen;
    int _restored;
    BagSlots _lastBag;
    GearSlots _lastGear;
    Wallet _lastWallet;
    int _lastCount;
    byte _lastFull;
    /// <summary>Found since the inventory was last looked through: these slots shimmer.</summary>
    readonly HashSet<ulong> _fresh = new();

    void Say(string text, Colour color, float seconds = 5f)
    {
        // The same warning again only stays up longer (a key pressed four times out of reach says so once).
        if (color == Warn && _feed[0].Text == text && _now < _feed[0].Until) { _feed[0].Until = _now + seconds; return; }
        for (int i = _feed.Length - 1; i > 0; i--) _feed[i] = _feed[i - 1];
        _feed[0] = new News { Text = text, Colour = color, Until = _now + seconds };
    }

    void OnAnswered(LootOp op, LootResult result)
    {
        PutOn(op, result == LootResult.Ok);
        Interface.Touch.Sound(result != LootResult.Ok ? HudSound.Refused : op switch
        {
            LootOp.Equip or LootOp.Unequip or LootOp.Wear => HudSound.Wear,
            LootOp.Salvage or LootOp.SalvageOutgrown => HudSound.Break,
            LootOp.Temper or LootOp.Ascend or LootOp.Infuse or LootOp.Imprint => HudSound.Upgrade,
            _ => HudSound.Place,
        });
        if (result == LootResult.Ok) return;
        string why = result switch
        {
            LootResult.BagFull => "Your bag is full",
            LootResult.LevelTooLow => "Your level is too low for that",
            LootResult.BagTooSmall => "That bag is too small for what you carry",
            LootResult.Kept => "That piece is marked to keep",
            LootResult.NotEnoughShards => "Not enough shards",
            LootResult.NotEnoughCores => "Not enough Ember Cores",
            LootResult.TooFar => "Too far away",
            LootResult.NotNow => "Not while you are down",
            LootResult.NothingThere => op == LootOp.SalvageOutgrown ? "Nothing outgrown to break down" : null,
            LootResult.Stowed => "Your main gear is stowed until you leave",
            LootResult.WrongSlot => null,
            _ => "That can't be done",
        };
        if (why != null) Say(why, Warn, 3f);
    }

    static ulong Kind(in Item i) => Item.Gear(i.Def, i.BaseLevel, i.Rarity, i.Trait).Bits;

    /// <summary>Announce items and materials that arrived since the last look.</summary>
    void Watch()
    {
        BagSlots bag = _loot.Bag;
        GearSlots gear = _loot.Gear;
        Wallet w = _loot.Ledger.Wallet;
        int count = Inventory.Used(in bag) + Inventory.Used(in gear);
        byte full = _loot.Ledger.Refused;
        if (_seen && _restored == _loot.Restored)
        {
            if (full != _lastFull) { Say("Your bag is full", Warn, 3f); Interface.Touch.Sound(HudSound.Refused); }
            if (count > _lastCount)
                for (int i = 0; i < BagSlots.Size; i++)
                {
                    Item it = bag.Get(i);
                    if (it.IsEmpty || it == _lastBag.Get(i) || Has(in _lastBag, Kind(it)) >= Has(in bag, Kind(it))) continue;
                    if (Has(in _lastGear, Kind(it)) > Has(in gear, Kind(it))) continue; // taken off, not found
                    int level = GearRules.ItemLevel(it);
                    Say(level > 0 ? ItemCatalog.Name(it) + "  " + Number(level) : ItemCatalog.Name(it), LootColors.Of[(int)it.Rarity]);
                    _fresh.Add(Kind(it));
                    if (it.Rarity >= Rarity.Epic) Interface.Touch.Sound(HudSound.Rare);
                }
            for (var r = Rarity.Common; r < Rarity.Count; r++)
                if (w.Shards(r) > _lastWallet.Shards(r)) Say("+" + (w.Shards(r) - _lastWallet.Shards(r)) + " " + r + " shards", LootColors.Of[(int)r], 3f);
            if (w.Cores > _lastWallet.Cores) Say("+" + (w.Cores - _lastWallet.Cores) + " Ember Core", 0xFF9E4D);
        }
        _seen = true;
        _restored = _loot.Restored;
        _lastBag = bag;
        _lastGear = gear;
        _lastWallet = w;
        _lastCount = count;
        _lastFull = full;
    }

    static int Has<T>(in T slots, ulong kind) where T : struct, IItemSlots
    {
        int n = 0;
        for (int i = 0; i < slots.Length; i++) if (Kind(slots.Get(i)) == kind) n++;
        return n;
    }
}
