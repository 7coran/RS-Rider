using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// Beside the bags: a trade with another player, the looks you have, and at the bench the traits you know.
public sealed partial class Bags
{
    // ================================================================== trade

    readonly DealView _deal;
    Element _tradePanel, _agree, _theirSide, _mySide;
    readonly ItemSlot[] _offers = new ItemSlot[TradeSide.Slots * 2];
    Label _tradeWords, _myCores, _theirCores, _agreeWord;
    TradeStage _stageSeen;
    byte _tradesDone;
    int _near;
    float _nextLook;

    /// <summary>A trade is open: what is used or dropped goes into the offer.</summary>
    bool Trading => _deal && _deal.Stage == TradeStage.Open;

    void BuildTrade()
    {
        _tradePanel = Ui.Window(_side, "trade gone", "Trade", out _);
        _theirSide = Ui.Box(_tradePanel, "offer");
        Ui.Text(_theirSide, "eyebrow", "THEY GIVE");
        OfferGrid(_theirSide, TradeSide.Slots);
        _theirCores = Cores(_theirSide, false);
        _mySide = Ui.Box(_tradePanel, "offer");
        Ui.Text(_mySide, "eyebrow", "YOU GIVE");
        OfferGrid(_mySide, 0);
        _myCores = Cores(_mySide, true);
        _tradeWords = Ui.Text(_tradePanel, "trade-words");
        _agree = Reach(Ui.Button(_tradePanel, "button-main trade-agree", "Agree"), AgreeId, 0);
        _agreeWord = (Label)_agree[1];
        Reach(Ui.Button(_tradePanel, "trade-leave", "Call it off"), LeaveTradeId, 0);
    }

    void OfferGrid(Element parent, int first)
    {
        Element grid = Ui.Box(parent, "offer-grid");
        for (int i = first; i < first + TradeSide.Slots; i++) grid.Add(_offers[i] = Reach(new ItemSlot("slot-offer"), OfferAt + i, 0));
    }

    Label Cores(Element parent, bool mine)
    {
        Element row = Ui.Box(parent, "offer-cores");
        var picture = new ItemSlot("slot-cost");
        picture.ShowMaterial(ItemPictures.Core, 4);
        row.Add(picture);
        Label l = Ui.Text(row, "offer-core-count");
        Ui.Text(row, "offer-core-name", "Ember Cores");
        if (!mine) return l;
        Reach(Ui.Button(row, "button-step", "-"), CoreLessId, 0);
        Reach(Ui.Button(row, "button-step", "+"), CoreMoreId, 0);
        return l;
    }

    /// <summary>Follow what the server says about the trade: opens the inventory for it and says how it ended.</summary>
    void UpdateTrade(bool use)
    {
        if (!_deal) return;
        TradeStage stage = _deal.Stage;
        if (stage != _stageSeen)
        {
            if (stage == TradeStage.Open)
            {
                _looks = false;
                if (!_open) { SetOpen(true); _raidTab = false; }
            }
            else if (stage == TradeStage.Invited) { Say("Somebody beside you wants to trade", Gold); Interface.Touch.Sound(HudSound.Tick); }
            else if (stage == TradeStage.Asked) Say("Waiting for them to agree to a trade", Gold);
            else if (_stageSeen != TradeStage.None && _deal.Ledger.Done == _tradesDone) Say(_stageSeen == TradeStage.Open ? "The trade was called off" : "No trade", Warn, 3f);
            else if (_deal.Ledger.Done != _tradesDone) { Say("Trade done", Gold); Interface.Touch.Sound(HudSound.Upgrade); }
            _stageSeen = stage;
            _tradesDone = _deal.Ledger.Done;
        }

        // Somebody beside us, when E means nothing else.
        if (_now >= _nextLook) { _nextLook = _now + 0.2f; _near = stage is TradeStage.None or TradeStage.Invited ? _deal.Near(stage == TradeStage.Invited) : 0; }
        if (CanInvite && use) _deal.Ask(TradeOp.Invite, _near);
    }

    bool CanInvite => _near != 0 && !_open && !Away && !(_raid && _raid.Inside) && _loot.Ledger.OpenPile == 0 && !_loot.CanLoot;

    /// <summary>What E would do with somebody beside the player, or null.</summary>
    public string TradePrompt => !CanInvite ? null : _deal.Stage == TradeStage.Invited ? "Trade with them" : "Ask to trade";

    void OnTradeAnswered(TradeOp op, LootResult result)
    {
        if (result == LootResult.Ok) { if (op != TradeOp.Cancel) Interface.Touch.Sound(HudSound.Place); return; }
        Interface.Touch.Sound(HudSound.Refused);
        string why = result switch
        {
            LootResult.NotForTrade => "Worn, upgraded and kept things can't be traded",
            LootResult.NoRoom => "Eight things at a time",
            LootResult.NeedsLocker => "Stand at a Locker to give things from it",
            LootResult.TheyHaveNoRoom => "They have no room for that",
            LootResult.BagFull => "You have no room for that",
            LootResult.LockerFull => "Your Locker is full",
            LootResult.NotEnoughCores => "Not enough Ember Cores",
            LootResult.TooFar => "Too far away",
            LootResult.OffersChanged => "The offers just changed, look again",
            LootResult.NotNow => op == TradeOp.Invite ? "They are busy" : "The offers just changed, look again",
            _ => null,
        };
        if (why != null) Say(why, Warn, 3f);
    }

    /// <summary>Put a thing of the bag or the Locker into the offer.</summary>
    bool Offer(int id)
    {
        if (!Trading) return false;
        int place = InBag(id) ? id : IsRaidId(id) && id < StashIds && id - RaidAt >= RaidDesk.LockerAt ? TradeDeal.LockerAt + id - RaidAt - RaidDesk.LockerAt : Nothing;
        if (place == Nothing) return false;
        Item it = ItemAt(id);
        if (!it.IsEmpty) _deal.Ask(TradeOp.Offer, place, LootEdit.Mark(it));
        return true;
    }

    /// <summary>This thing lies in the player's own offer.</summary>
    bool Offered(in Item it)
    {
        if (!Trading) return false;
        for (int i = 0; i < TradeSide.Slots; i++) if (_deal.Offers.Get(i) == it) return true;
        return false;
    }

    TradeSlots _offersFor;
    TradeNews _tradeFor;
    bool _tradeShown, _tradeWaits;

    void SyncTrade()
    {
        bool on = Trading;
        Ui.On(_tradePanel, "gone", !on);
        // On the raid side it takes the place of the worn kit, so that a Locker stays in reach.
        Element home = RaidShown ? _raidPage[0] : _side;
        if (on && _tradePanel.Parent! != home) home.Add(_tradePanel);
        Ui.On(_raidPage[0], "trading", on && RaidShown);
        if (!on) { _tradeShown = false; return; }
        TradeSlots offers = _deal.Offers;
        TradeNews l = _deal.Ledger;
        bool same = _tradeShown;
        for (int i = 0; i < _offers.Length && same; i++) same = offers.Get(i) == _offersFor.Get(i);
        if (!same) for (int i = 0; i < _offers.Length; i++) { Item it = offers.Get(i); _offers[i].Show(in it); }
        _offersFor = offers;
        _tradeShown = true;
        Ui.Say(_theirCores, Ui.Number(l.TheirCores));
        Ui.Say(_myCores, Ui.Number(l.Cores));
        bool waits = _deal.Tick < l.ReadyAt;
        Ui.On(_theirSide, "agreed", l.TheyAgreed);
        Ui.On(_mySide, "agreed", l.Agreed);
        Ui.On(_agree, "off", waits || l.Agreed);
        Ui.Say(_agreeWord, l.Agreed ? "You agreed" : waits ? "Look again" : "Agree");
        Ui.Say(_tradeWords, l.TheyAgreed ? "They agreed to this." : l.Agreed ? "Waiting for them." : waits ? "The offers changed." : "Click or drag things to give them.");
        Ui.On(_tradeWords, "good", l.TheyAgreed);
    }

    // ================================================================== looks

    Element _looksPanel;
    readonly Element[] _lookPlaces = new Element[(int)LookSlot.Count];
    readonly Element[] _placeDots = new Element[(int)LookSlot.Count];
    Element[] _lookRows;
    Label[] _lookNotes;
    static readonly string[] LookPlaceNames = { "Main hand", "Off hand", "Main hand, second set", "Off hand, second set", "Embers" };
    bool _looks;
    int _lookPlace;
    ulong _looksOwned, _looksWorn;
    int _looksShown = -1;

    void BuildLooks()
    {
        _looksPanel = Ui.Window(_side, "looks gone", "Looks", out _);
        Element places = Ui.Box(_looksPanel, "look-places");
        for (int i = 0; i < _lookPlaces.Length; i++)
        {
            _lookPlaces[i] = Reach(Ui.Box(places, "look-place"), LookPlaceAt + i);
            _placeDots[i] = Ui.Box(_lookPlaces[i], "swatch");
            Ui.Text(_lookPlaces[i], "look-place-name", LookPlaceNames[i]);
        }
        Ui.Box(_looksPanel, "rule-thin");
        ReadOnlySpan<LookInfo> all = LookCatalog.All;
        _lookRows = new Element[all.Length + 1];
        _lookNotes = new Label[all.Length + 1];
        for (int i = 0; i < _lookRows.Length; i++)
        {
            Element row = _lookRows[i] = Reach(Ui.Box(_looksPanel, "look-row"), LookAt + (i == 0 ? 0 : all[i - 1].Id));
            Dye(Ui.Box(row, "swatch"), i == 0 ? 0 : all[i - 1].Id);
            Ui.Text(row, "look-name", i == 0 ? "Its own" : all[i - 1].Name);
            _lookNotes[i] = Ui.Text(row, "look-note");
        }
    }

    static void Dye(Element swatch, int look)
    {
        uint c = LookCatalog.Get(look).Tint;
        swatch.Back = look == 0 ? new Colour(0f, 0f, 0f, 0f) : new Colour((c >> 16) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
    }

    /// <summary>Where a look that is not owned yet comes from.</summary>
    static string LookFrom(in LookInfo l)
    {
        if (l.Found) return "In dungeons";
        foreach (ref readonly RankReward r in RankRewards.All) if (r.Kind == RewardKind.Look && r.Value == l.Id) return "Raid rank " + r.Rank;
        return "From a task";
    }

    void SyncLooks()
    {
        Ui.On(_looksPanel, "gone", !_looks);
        if (!_looks) return;
        LookSet worn = _loot.Looks;
        ulong owned = _loot.OwnedLooks;
        if (owned == _looksOwned && worn.Bits == _looksWorn && _looksShown == _lookPlace) return;
        _looksOwned = owned;
        _looksWorn = worn.Bits;
        _looksShown = _lookPlace;
        for (int i = 0; i < _lookPlaces.Length; i++)
        {
            Ui.On(_lookPlaces[i], "on", i == _lookPlace);
            Dye(_placeDots[i], worn.Get((LookSlot)i));
        }
        ReadOnlySpan<LookInfo> all = LookCatalog.All;
        int now = worn.Get((LookSlot)_lookPlace);
        LookKind kind = LookCatalog.KindOf((LookSlot)_lookPlace);
        for (int i = 0; i < _lookRows.Length; i++)
        {
            int id = i == 0 ? 0 : all[i - 1].Id;
            bool have = id == 0 || (owned & LookCatalog.Bit(id)) != 0;
            Ui.On(_lookRows[i], "gone", id != 0 && all[i - 1].Kind != kind);
            Ui.On(_lookRows[i], "off", !have);
            Ui.On(_lookRows[i], "on", id == now);
            Ui.Say(_lookNotes[i], id == now ? "Worn" : have ? "" : LookFrom(in all[i - 1]));
        }
    }

    // ================================================================== traits at the bench

    const int MostTraits = 12;
    readonly Element[] _traitChips = new Element[MostTraits];
    readonly Label[] _traitNames = new Label[MostTraits];
    readonly Trait[] _traitOf = new Trait[MostTraits];
    Way _imprint;
    Element _traitBox;
    Trait _traitChosen;

    void BuildImprint()
    {
        _imprint = new Way { Box = Ui.Box(_benchBody, "way") };
        Ui.Text(Ui.Box(_imprint.Box, "way-top"), "way-name", "Imprint");
        _imprint.Change = Ui.Box(_imprint.Box, "gone");
        _imprint.From = Ui.Text(_imprint.Change, "way-from");
        _imprint.To = Ui.Text(_imprint.Change, "way-to");
        _traitBox = Ui.Box(_imprint.Box, "trait-chips");
        for (int i = 0; i < MostTraits; i++)
        {
            _traitChips[i] = Reach(Ui.Box(_traitBox, "chip trait-chip gone"), TraitAt + i);
            _traitNames[i] = Ui.Text(_traitChips[i], "chip-word");
        }
        _imprint.Text = Ui.Text(_imprint.Box, "way-text");
        Element pay = Ui.Box(_imprint.Box, "way-pay");
        pay.Add(_imprint.Cost = new ItemSlot("slot-cost"));
        _imprint.CostText = Ui.Text(pay, "way-cost");
        _imprint.Button = Reach(Ui.Button(pay, "button-main way-button", "Imprint"), ImprintId);
    }

    void SyncImprint(in Item it, in Wallet w)
    {
        ulong known = _loot.KnownPatterns;
        bool armour = ItemCatalog.Get(it).Type == ItemType.Armour, rare = it.Rarity >= Rarity.Rare, chosen = false;
        int n = 0;
        for (var t = Trait.Skyborn; t < Trait.Last && n < MostTraits; t++)
        {
            ref readonly var d = ref TraitCatalog.Get(t);
            if (!rare || d.Id == Trait.None || d.OnArmour != armour || t == it.Trait || (known & Treasure.Bit(t)) == 0) continue;
            _traitOf[n] = t;
            chosen |= t == _traitChosen;
            Ui.Say(_traitNames[n], d.Name);
            Ui.On(_traitChips[n++], "gone", false);
        }
        if (!chosen) _traitChosen = n > 0 ? _traitOf[0] : Trait.None;
        for (int i = 0; i < MostTraits; i++) { Ui.On(_traitChips[i], "gone", i >= n); Ui.On(_traitChips[i], "on", i < n && _traitOf[i] == _traitChosen); }
        string says = !rare ? "Rare and better pieces can take a trait you know." : n == 0 ? "You know no other trait for this piece. Patterns teach them." : TraitCatalog.Describe(_traitChosen, TraitCatalog.Get(_traitChosen).Value);
        Fill(_imprint, n > 0, n > 0 && Upgrades.CanImprint(it, _traitChosen, known, w) == LootResult.Ok, 0, 0, says, ItemPictures.Core, 4, w.Cores, Upgrades.ImprintCost(it.Rarity), "Ember Cores");
    }
}
