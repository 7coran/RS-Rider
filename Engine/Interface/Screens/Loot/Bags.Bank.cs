using System.Numerics;
using Sapien.Abilities;
using Sapien.Loot;

namespace Sapien.Interface;

// The account's bank beside the bags: four drawers of things and a heap of cores. While it is open a thing used in the bags goes in, and one
// used in here comes out. It takes the place of the figure, because nobody dresses at a counter.
public sealed partial class Bags
{
    const int BankAt = 500, DrawerAt = 640, BankSortId = 650, CoresInId = 651, CoresOutId = 652, CoresAllInId = 653, CoresAllOutId = 654, BankPostId = 655;
    /// <summary>Cores moved by one press.</summary>
    const int CoreStep = 10;

    readonly BankView _bank;
    bool _banking;
    /// <summary>For pictures and for the first drawing while the game loads: the bank stays open wherever its owner stands.</summary>
    public bool Anywhere;
    Element _bankPanel;
    readonly ItemSlot[] _bankSlots = new ItemSlot[BankSlots.Size];
    readonly Element[] _drawers = new Element[Bank.MostDrawers], _drawerKeys = new Element[Bank.MostDrawers];
    readonly Label[] _drawerNames = new Label[Bank.MostDrawers];
    Label _bankSpace, _bankCores, _bankWaits;
    Element _bankBody, _bankPost;
    /// <summary>What waits in the mailbox, which is emptied here too, and the way to it.</summary>
    public int Letters;
    public Action Post = () => { };
    int _lettersShown = -1;
    readonly Element[] _bankCoreKeys = new Element[4];

    /// <summary>The bank is open: what is used goes there.</summary>
    bool Banking => _banking && _open && !RaidShown;

    static bool InBank(int id) => id >= BankAt && id < BankAt + BankSlots.Size;

    /// <summary>Opens the inventory at the bank's counter.</summary>
    public void OpenBank()
    {
        if (!_bank) return;
        (_bench, _locker, _looks, _selected) = (false, false, false, Nothing);
        SetOpen(true);
        (_raidTab, _banking) = (false, true);
    }

    void BuildBank(Element page)
    {
        _bankPanel = Ui.Window(page, "bank gone", "Bank", out Label title);
        _bankSpace = Ui.Text(title.Parent!, "space");
        Reach(Ui.Button(title.Parent!, "button-small bank-sort", "Sort"), BankSortId);
        _bankPost = Reach(Ui.Button(title.Parent!, "button-small bank-post gone", "Post"), BankPostId);
        _bankWaits = Ui.Text(_bankPanel, "bank-waits", "The clerk is looking for your things.");
        _bankBody = Ui.Box(_bankPanel, "bank-body");
        Element room = Ui.Box(_bankBody, "drawers");
        for (int d = 0; d < _drawers.Length; d++)
        {
            Element drawer = _drawers[d] = Ui.Box(room, "drawer");
            Element head = Ui.Box(drawer, "drawer-head");
            Ui.Text(head, "eyebrow drawer-name", "DRAWER " + (d + 1));
            Element grid = Ui.Box(drawer, "drawer-grid");
            for (int i = d * Bank.Drawer; i < (d + 1) * Bank.Drawer; i++) grid.Add(_bankSlots[i] = Reach(new ItemSlot(""), BankAt + i));
            if (d == 0) continue;
            _drawerKeys[d] = Ui.Box(drawer, "drawer-shut");
            _drawerNames[d] = Ui.Text(_drawerKeys[d], "drawer-words");
            Reach(Ui.Button(_drawerKeys[d], "drawer-buy", "Open for " + Bank.Price(d) + " cores"), DrawerAt + d);
        }
        Element foot = Ui.Box(_bankBody, "bank-foot");
        var picture = new ItemSlot("slot-cost");
        picture.ShowMaterial(ItemPictures.Core, 4);
        foot.Add(picture);
        _bankCores = Ui.Text(foot, "offer-core-count");
        Ui.Text(foot, "offer-core-name", "Ember Cores in the bank");
        _bankCoreKeys[0] = Reach(Ui.Button(foot, "button-small", "Put in " + CoreStep + " cores"), CoresInId);
        _bankCoreKeys[1] = Reach(Ui.Button(foot, "button-small", "Put in all cores"), CoresAllInId);
        _bankCoreKeys[2] = Reach(Ui.Button(foot, "button-small", "Take " + CoreStep + " cores"), CoresOutId);
        _bankCoreKeys[3] = Reach(Ui.Button(foot, "button-small", "Take all cores"), CoresAllOutId);
        if (_bank) _bank.Answered = OnBankAnswered;
    }

    /// <summary>Between the bags and the bank, whichever side a thing lies on.</summary>
    bool Store(int id)
    {
        Item it = ItemAt(id);
        if (it.IsEmpty) return false;
        if (InBank(id)) _bank.Ask(BankOp.Take, id - BankAt, LootEdit.Mark(it));
        else if (Banking && InBag(id)) _bank.Ask(BankOp.Put, id, LootEdit.Mark(it));
        else return false;
        return true;
    }

    /// <summary>A thing let go over the bank, or taken from it.</summary>
    bool BankDrop(int from, int to)
    {
        if (!InBank(from) && !InBank(to)) return false;
        if (InBank(from) && InBank(to)) { if (to - BankAt < _bank.Ledger.Drawers * Bank.Drawer) _bank.Ask(BankOp.Move, from - BankAt, to - BankAt); }
        else if (InBank(to) ? InBag(from) : InBag(to)) Store(from);
        return true;
    }

    bool BankPress(int id)
    {
        if (id < DrawerAt || id > BankPostId) return false;
        Interface.Touch.Sound(HudSound.Tick);
        ref readonly BankNews l = ref _bank.Ledger;
        int own = _loot.Ledger.Wallet.Cores;
        if (id < DrawerAt + Bank.MostDrawers) { if (id - DrawerAt == l.Drawers) _bank.Ask(BankOp.Buy, l.Drawers); return true; }
        switch (id)
        {
            case BankPostId: SetOpen(false); Post(); break;
            case BankSortId: _bank.Ask(BankOp.Sort); break;
            // a request carries at most 65,535, which is also the most a character can hold
            case CoresInId: Cores(true, Math.Min(CoreStep, own)); break;
            case CoresAllInId: Cores(true, own); break;
            case CoresOutId: Cores(false, Math.Min(CoreStep, l.Cores)); break;
            case CoresAllOutId: Cores(false, Math.Min(l.Cores, ushort.MaxValue - own)); break;
        }
        return true;
        void Cores(bool put, int n) { if (n > 0) _bank.Ask(BankOp.Cores, put ? 1 : 0, n); }
    }

    void OnBankAnswered(BankOp op, LootResult result)
    {
        Interface.Touch.Sound(result != LootResult.Ok ? HudSound.Refused : op == BankOp.Buy ? HudSound.Upgrade : HudSound.Place);
        string why = result switch
        {
            LootResult.NoRoom => op == BankOp.Cores ? "No room for more cores" : "Your bank is full",
            LootResult.BagFull => "Your bag is full",
            LootResult.NotEnoughCores => "Not enough Ember Cores",
            LootResult.TooFar => "Too far away",
            LootResult.WrongSlot => "The bank does not take that",
            LootResult.NotNow when op != BankOp.Buy => "Not now",
            _ => null,
        };
        if (why != null) Say(why, Warn, 3f);
    }

    int _bankUsed = -1, _bankRoom = -1, _drawersShown = -1;

    void SyncBank()
    {
        bool on = Banking;
        Ui.On(_bankPanel, "gone", !on);
        if (!on) return;
        bool known = _bank.Known;
        Ui.On(_bankWaits, "gone", known);
        Ui.On(_bankBody, "gone", !known);
        if (!known) return;
        ref readonly BankNews l = ref _bank.Ledger;
        int room = l.Drawers * Bank.Drawer, used = 0;
        for (int i = 0; i < room; i++)
        {
            Item it = l.Things[i];
            if (!it.IsEmpty) used++;
            var m = ItemSlot.Mark.None;
            if (!it.IsEmpty && !Matches(in it)) m |= ItemSlot.Mark.Faded;
            if (_dragging && _press == BankAt + i) m |= ItemSlot.Mark.Held;
            if (!it.IsEmpty && _bank.Waiting > 0) m |= ItemSlot.Mark.Waiting;
            _bankSlots[i].Show(in it, -1, m);
        }
        if (Letters != _lettersShown)
        {
            _lettersShown = Letters;
            Ui.On(_bankPost, "gone", Letters == 0);
            Ui.Say((Label)_bankPost[1], Letters == 1 ? "1 thing in your post" : Letters + " things in your post");
        }
        int own = _loot.Ledger.Wallet.Cores;
        if (_drawersShown != l.Drawers)
        {
            _drawersShown = l.Drawers;
            for (int d = 1; d < _drawers.Length; d++)
            {
                Ui.On(_drawerKeys[d], "gone", d < l.Drawers);
                Ui.On(_drawers[d], "shut", d >= l.Drawers);
                Ui.Say(_drawerNames[d], d == l.Drawers ? "32 more places, for all your characters" : Bank.Price(d) + " cores, after drawer " + d);
                Ui.On(_drawerKeys[d][1], "gone", d != l.Drawers);
            }
        }
        if (l.Drawers < _drawers.Length) Ui.On(_drawerKeys[l.Drawers][1], "off", own < Bank.Price(l.Drawers));
        if (used != _bankUsed || room != _bankRoom)
        {
            (_bankUsed, _bankRoom) = (used, room);
            Ui.Say(_bankSpace, used + " / " + room);
            Ui.On(_bankSpace, "bad", used >= room);
        }
        Ui.Say(_bankCores, Ui.Number(l.Cores));
        Ui.On(_bankCoreKeys[0], "off", own == 0);
        Ui.On(_bankCoreKeys[1], "off", own == 0);
        Ui.On(_bankCoreKeys[2], "off", l.Cores == 0);
        Ui.On(_bankCoreKeys[3], "off", l.Cores == 0);
    }
}
