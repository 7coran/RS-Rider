using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// The raid side on the panel. Built once; Sync puts in what changed. Its look is Kit/Raid.uss.
public sealed partial class Bags
{
    /// <summary>A grid of cells and the things lying in it, one element for each place, made when first needed.</summary>
    sealed class GridView
    {
        /// <summary>The part on screen, and the whole field of cells (larger when it scrolls).</summary>
        public Element Box, Field, Land;
        public RaidGrid Cells;
        public RaidPart Part;
        public int FirstPlace;
        /// <summary>Things can be put here.</summary>
        public bool Takes;
        public bool Shown;
        public float Size = Cell;
        public readonly List<RaidThing> Things = new();
    }

    Element _raidPage, _rankBox, _lockerPanel, _stashPanel, _ranksPanel, _raidSide, _raidFigure, _lockerBar, _lockerTrack, _stashFloat, _waiting, _carried, _raidTraits, _deskButtons;
    GridView _packGrid, _pocketGrid, _pouchGrid, _lockerGrid, _stashGrid;
    readonly List<GridView> _grids = new();
    readonly RaidThing[] _body = new RaidThing[GearSlots.Size];
    static readonly Vector2[] BodySize = { new(140f, 132f), new(140f, 164f), new(140f, 180f), new(336f, 128f), new(210f, 128f), new(336f, 128f), new(210f, 128f) };
    static readonly string[] BodyNames = { "Helm", "Body armour", "Pack", "Main hand", "Off hand", "Main hand", "Off hand" };
    readonly Element[] _raidSets = new Element[2], _kinds = new Element[KindNames.Length];
    readonly Label[] _raidSetNames = new Label[2];
    Label _rankLabel, _rankNote, _packNote, _lockerNote, _raidHealth, _raidDamage, _raidFind, _stashName, _stashNote, _stashFull, _stashTake, _waitingWords, _bellWords, _timeWords, _lightWords;
    Element _raidFindBox, _raidFindClear, _storeAll;
    Bar _rankBar, _searchBar;
    RaidThing _heldThing;

    GridView Grid(Element parent, RaidPart part, int firstPlace, bool takes, string classes = "cells")
    {
        var g = new GridView { Part = part, FirstPlace = firstPlace, Takes = takes, Box = Reach(Ui.Box(parent, classes), PanelId, 2) };
        g.Field = Ui.Box(g.Box, "cells-field");
        g.Land = Ui.Box(g.Field, "land gone");
        Ui.Box(g.Box, "cells-rim");
        _grids.Add(g);
        return g;
    }

    static Label RaidHead(Element parent, string name)
    {
        Element head = Ui.Box(parent, "raid-head");
        Ui.Text(head, "eyebrow", name);
        return Ui.Text(head, "raid-note");
    }

    void BuildRaid(Element topbar)
    {
        _rankBox = Ui.Box(topbar, "rank gone");
        _rankLabel = Ui.Text(_rankBox, "rank-name");
        _rankBox.Add(_rankBar = new Bar("rank-bar"));
        _rankNote = Ui.Text(_rankBox, "rank-note");

        _raidPage = Ui.Box(_gearPage, "raid gone");
        BuildWorn(Reach(Ui.Window(_raidPage, "worn", null, out _), PanelId, 2));

        Element middle = _carried = Reach(Ui.Window(_raidPage, "carried", null, out _), PanelId, 2);
        RaidHead(middle, "POCKETS");
        _pocketGrid = Grid(middle, RaidPart.Pockets, RaidDesk.PouchAt, true);
        _packNote = RaidHead(middle, "IN YOUR PACK");
        _packGrid = Grid(middle, RaidPart.Pack, 0, true);
        Ui.Say(RaidHead(middle, "POUCH"), "Kept if you die");
        Element low = Ui.Box(middle, "pouch-row");
        _pouchGrid = Grid(low, RaidPart.Pouch, RaidDesk.PouchAt, true);
        _deskButtons = Ui.Box(low, "desk-buttons");
        Reach(Ui.Button(_deskButtons, "button-small", "Tidy up"), TidyPackId, 2);
        _storeAll = Reach(Ui.Button(_deskButtons, "button-small", "Store all"), StoreAllId, 2);

        _raidSide = Ui.Box(_raidPage, "raid-side");
        BuildLocker();
        BuildStash();
        BuildRanks();
        BuildHome();
        _heldThing = new RaidThing("thing-dragged gone");
        _screen.Add(_heldThing);

        _bellWords = Ui.Text(Ui.Box(_screen, "bell"), "bell-words");
        _timeWords = Ui.Text(Ui.Box(_screen, "time-left"), "time-words");
        Ui.Key(_timeWords.Parent!, "L", true);
        _lightWords = Ui.Text(_timeWords.Parent!, "light-words");
        _waiting = Ui.Box(_screen, "waiting-words");
        _waitingWords = Ui.Text(_waiting, "waiting-text");
    }

    // ------------------------------------------------------------------ worn

    void BuildWorn(Element p)
    {
        Element top = Ui.Box(p, "worn-top");
        Element left = Ui.Box(top, "worn-column");
        BodyBox(left, GearSlot.Head);
        BodyBox(left, GearSlot.Chest);
        Ui.Box(top, "worn-light");
        _raidFigure = Ui.Box(top, "worn-figure");
        Element right = Ui.Box(top, "worn-column");
        BodyBox(right, GearSlot.Bag);
        Label Number(string name)
        {
            Ui.Text(right, "worn-word", name);
            return Ui.Text(right, "worn-number");
        }
        _raidHealth = Number("Health");
        _raidDamage = Number("Damage");
        for (int k = 0; k < 2; k++)
        {
            Element set = _raidSets[k] = Ui.Box(p, "worn-set");
            BodyBox(set, k == 0 ? GearSlot.MainA : GearSlot.MainB);
            BodyBox(set, k == 0 ? GearSlot.OffA : GearSlot.OffB);
            _raidSetNames[k] = Ui.Text(set, "worn-hand");
        }
        _raidTraits = Ui.Box(p, "worn-traits");
    }

    void BodyBox(Element parent, GearSlot slot)
    {
        int place = RaidDesk.BodyPlace(slot);
        Element box = Ui.Box(parent, "body-box");
        Ui.Text(box, "eyebrow", BodyNames[place - RaidDesk.BodyAt].ToUpperInvariant());
        box.Add(_body[(int)slot] = Reach(new RaidThing("thing-body"), RaidAt + place, 2));
    }

    void SyncBody(in GearSlots kit)
    {
        foreach (GearSlot slot in RaidDesk.Body)
        {
            Item it = kit.Get((int)slot);
            Vector2 size = BodySize[RaidDesk.BodyPlace(slot) - RaidDesk.BodyAt];
            Item right = GearRules.IsOffHand(slot) ? kit.Get((int)slot - 1) : default;
            int ghost = GearRules.IsTwoHanded(right) ? ItemPictures.Of(in right) : slot == GearSlot.Bag ? ItemPictures.Pack : slot == GearSlot.Head ? (int)ArmourSet.Bone * ItemCatalog.ArmourSlots
                : slot == GearSlot.Chest ? (int)ArmourSet.Bone * ItemCatalog.ArmourSlots + (int)GearSlot.Chest
                : ItemPictures.Weapon + (int)(GearRules.IsMainHand(slot) ? WeaponKind.Rifle : WeaponKind.Dagger) - 1;
            int id = RaidAt + RaidDesk.BodyPlace(slot);
            RaidThing box = _body[(int)slot];
            box.Show(in it, size.X, size.Y, false, RaidMarks(id, in it), it.IsEmpty ? ghost : -1);
            Ui.On(box, "wanted", _dragging && IsRaidId(_press) && _press != id && RaidRules.Fits(RaidItemAt(_press), slot));
        }
        int set = _loot.ActiveSet;
        for (int k = 0; k < 2; k++)
        {
            Ui.On(_raidSets[k], "in-hand", k == set);
            Ui.Say(_raidSetNames[k], k == set ? "In hand" : "Second set");
        }
    }

    GearSlots _totalsKit;
    int _totalsKitSet = -1;

    void SyncRaidTotals(in GearSlots kit, int set)
    {
        bool same = set == _totalsKitSet;
        for (int i = 0; i < GearSlots.Size && same; i++) same = kit.Get(i) == _totalsKit.Get(i);
        if (same) return;
        _totalsKitSet = set;
        _totalsKit = kit;
        Ui.Say(_raidHealth, Ui.Number(RaidRules.MaxHealth(in kit)));
        Ui.Say(_raidDamage, "+" + (int)MathF.Round((RaidRules.Damage(in kit, set) - 1f) * 100f) + "%");
        RaidPack.Space(kit.Get((int)GearSlot.Bag), out int w, out int h);
        Ui.Say(_packNote, w * h + " cells");
        _raidTraits.Clear();
        TraitSet traits = GearRules.Traits(in kit, set);
        for (var t = Trait.Skyborn; t < Trait.Last; t++) if (traits.Has(t)) AddTrait(_raidTraits, t, traits.Value(t));
    }

    // ------------------------------------------------------------------ grids

    ItemSlot.Mark RaidMarks(int id, in Item it)
    {
        var m = ItemSlot.Mark.None;
        if (it.IsEmpty) return m;
        if (it.Def != ItemCatalog.UnknownThing && !Matches(in it)) m |= ItemSlot.Mark.Faded;
        if (_dragging && _press == id || Offered(in it)) m |= ItemSlot.Mark.Held;
        if (_raid.Pending > 0) m |= ItemSlot.Mark.Waiting;
        return m;
    }

    void SyncGrid<T>(GridView g, in RaidGrid cells, in T slots) where T : struct, IItemSlots
    {
        float size = g.Size;
        if (g.Cells.Wide != cells.Wide || g.Cells.High != cells.High || g.Field.Tag is not float was || was != size)
        {
            g.Field.Tag = size;
            g.Field.Width = cells.Wide * size;
            g.Field.Height = cells.High * size;
        }
        g.Cells = cells;
        g.Shown = true;
        for (int i = 0; i < cells.Count; i++)
        {
            int at = cells.First + i;
            Item it = slots.Get(at);
            if (g.Things.Count <= i)
            {
                if (it.IsEmpty) continue; // places are made as they fill up
                while (g.Things.Count <= i)
                {
                    var made = Reach(new RaidThing("thing-cell gone"), RaidAt + g.FirstPlace + cells.First + g.Things.Count, 2, g.Box);
                    g.Field.Add(made);
                    g.Things.Add(made);
                }
            }
            RaidThing t = g.Things[i];
            Ui.On(t, "gone", it.IsEmpty);
            if (it.IsEmpty) continue;
            RaidPack.Shape(in it, it.Turned, out int w, out int h);
            // One pixel short on two sides, so the lines between cells stay visible.
            t.Show(in it, w * size - 1f, h * size - 1f, it.Turned, RaidMarks(RaidAt + g.FirstPlace + at, in it));
            t.Put(it.X * size + 1f, it.Y * size + 1f);
        }
        SyncLand(g, in slots);
    }

    /// <summary>Where the dragged thing would come to lie: green when it fits.</summary>
    void SyncLand<T>(GridView g, in T slots) where T : struct, IItemSlots
    {
        int x = 0, y = 0;
        bool on = g.Takes && CanHandle && _dragging && IsRaidId(_press) && CellUnder(g, out x, out y);
        Ui.On(g.Land, "gone", !on);
        if (!on) return;
        Item d = RaidItemAt(_press);
        int own = _press - RaidAt - g.FirstPlace;
        Span<ushort> rows = stackalloc ushort[RaidPack.MaxHigh];
        RaidPack.Taken(in slots, in g.Cells, rows, own >= g.Cells.First && own < g.Cells.First + g.Cells.Count ? own : -1);
        bool fits = RaidPack.FitsAt(rows, in g.Cells, in d, x, y, d.Turned ^ _turn) && !(g.Part == RaidPart.Pouch && d.Loan);
        RaidPack.Shape(in d, d.Turned ^ _turn, out int w, out int h);
        g.Land.Left = x * Cell;
        g.Land.Top = y * Cell;
        g.Land.Width = Math.Min(w, g.Cells.Wide - x) * Cell;
        g.Land.Height = Math.Min(h, g.Cells.High - y) * Cell;
        Ui.On(g.Land, "bad", !fits);
    }

    // ------------------------------------------------------------------ Locker

    void BuildLocker()
    {
        Element p = _lockerPanel = Ui.Window(_raidSide, "locker", null, out _);
        _lockerNote = RaidHead(p, "LOCKER");
        Element tools = Ui.Box(p, "locker-tools");
        _raidFindBox = Reach(Ui.Box(tools, "find"), FindId, 2);
        Ui.Box(_raidFindBox, "find-lens");
        _raidFind = Ui.Text(_raidFindBox, "find-words");
        _raidFindClear = Reach(Ui.Box(_raidFindBox, "find-clear"), FindClearId, 2);
        for (int i = 0; i < KindNames.Length; i++)
        {
            _kinds[i] = Reach(Ui.Box(tools, "chip"), KindAt + i, 2);
            Ui.Text(_kinds[i], "chip-word", KindNames[i]);
        }
        Reach(Ui.Button(tools, "button-small", "Tidy up"), TidyLockerId, 2);
        Element row = Ui.Box(p, "locker-row");
        _lockerGrid = Grid(row, RaidPart.Locker, RaidDesk.LockerAt, true, "cells locker-cells");
        _lockerTrack = Ui.Box(row, "track");
        _lockerBar = Ui.Box(_lockerTrack, "track-bar");
    }

    int _lockerUsed = -1, _lockerRows = -1, _lockerShown = -1;
    float _lockerDown = -1f;

    void SyncLocker(int rank)
    {
        LockerSlots locker = _raid.Locker;
        RaidGrid cells = RaidDesk.LockerGrid(rank, _raid.HouseRows);
        int used = Inventory.Used(in locker);
        if (used != _lockerUsed || cells.High != _lockerRows)
        {
            _lockerUsed = used;
            _lockerRows = cells.High;
            _lockerShown = -1;
            Ui.Say(_lockerNote, used + " / " + RaidRules.MaxLocker + " things");
        }
        // As many whole rows as the window has room for.
        float room = _raidSide.Height - 132f;
        int shown = Math.Clamp((int)MathF.Floor(room / Cell), 4, cells.High);
        _scrollMost = (cells.High - shown) * Cell;
        float down = Math.Clamp(_scroll, 0f, _scrollMost);
        if (shown != _lockerShown || down != _lockerDown)
        {
            _lockerShown = shown;
            _lockerDown = down;
            _lockerGrid.Box.Height = shown * Cell;
            _lockerTrack.Height = shown * Cell;
            _lockerGrid.Field.Shift = new(0f, -down);
            float part = shown / (float)cells.High;
            _lockerBar.Height = shown * Cell * part;
            _lockerBar.Shift = new(0f, _scrollMost > 0f ? shown * Cell * (1f - part) * down / _scrollMost : 0f);
        }
        SyncGrid(_lockerGrid, in cells, in locker);
        SyncFind(_raidFindBox, _raidFindClear, _raidFind);
        for (int i = 0; i < _kinds.Length; i++) Ui.On(_kinds[i], "on", _kind == i);
    }

    // ------------------------------------------------------------------ looking through a container

    void BuildStash()
    {
        _stashFloat = Ui.Box(_screen, "stash-float");
        _stashPanel = Ui.Window(_raidSide, "stash", "Chest", out _stashName);
        _stashNote = Ui.Text(_stashName.Parent!, "raid-note");
        _stashGrid = Grid(_stashPanel, RaidPart.Pack, RaidDesk.StashAt, false);
        _stashPanel.Add(_searchBar = new Bar("search-bar"));
        Element take = Reach(Ui.Button(_stashPanel, "button-main stash-take", "Take everything", "E"), TakeFoundId, 2);
        _stashTake = (Label)take[1];
        _stashFull = Ui.Text(_stashPanel, "stash-full", "Nothing left in it.");
    }

    bool _stashInside = true;

    void SyncStash(in RaidGoods ledger)
    {
        bool open = ledger.OpenStash != 0, inside = RaidShown;
        if (_stashInside != inside)
        {
            _stashInside = inside;
            (inside ? _raidSide : _stashFloat).Add(_stashPanel);
        }
        Ui.On(_stashFloat, "shown", open && !_open && !Away);
        Ui.On(_stashPanel, "gone", !open || inside && _locker);
        if (!open) return;
        StashSlots stash = _raid.Stash;
        _stashGrid.Size = inside ? Cell : 56f;
        SyncGrid(_stashGrid, new RaidGrid(0, RaidStash.MaxItems, ledger.Wide, ledger.High), in stash);
        bool searching = ledger.Seen < ledger.Count;
        for (int i = 0; i < _stashGrid.Things.Count; i++) _stashGrid.Things[i].Search(searching && i == ledger.Seen, _now * 300f % 360f);
        Ui.Say(_stashName, SourceName((int)ledger.Source));
        Ui.Say(_stashNote, searching ? "Searching" : "Searched");
        float left = ledger.SearchEnd - _raid.Tick;
        _searchBar.Set(searching && ledger.SearchLength > 0 ? 1f - left / ledger.SearchLength : 0f);
        Ui.On(_searchBar, "quiet", !searching);
        int found = 0;
        for (int i = 0; i < ledger.Seen; i++) if (!stash.Get(i).IsEmpty) found++;
        Ui.Say(_stashTake, searching ? "Take what you found" : "Take everything");
        Ui.On(_stashTake.Parent!, "off", found == 0);
        Ui.On(_stashTake.Parent!, "gone", !searching && found == 0);
        Ui.On(_stashFull, "gone", searching || found > 0);
    }

    // ------------------------------------------------------------------ what raid ranks bring

    readonly Element[] _rankRows = new Element[RaidRules.MaxRank + 1];

    void BuildRanks()
    {
        _ranksPanel = Ui.Window(_raidSide, "ranks", null, out _);
        RaidHead(_ranksPanel, "WHAT EACH RAID RANK OPENS");
        var words = new System.Text.StringBuilder();
        for (int r = 1; r <= RaidRules.MaxRank; r++)
        {
            words.Clear();
            RewardKind kind = RewardKind.Locker;
            foreach (ref readonly RankReward w in RankRewards.All)
                if (w.Rank == r) { words.Append(words.Length > 0 ? ". " : "").Append(RankRewards.Describe(in w)); kind = w.Kind; }
            Element row = _rankRows[r] = Ui.Box(_ranksPanel, "rank-row");
            Ui.Text(row, "rank-number", Ui.Number(r));
            Ui.Text(row, "rank-gift", words.ToString());
            Ui.Text(row, "rank-kind", kind switch { RewardKind.Locker or RewardKind.Pouch => "Room", RewardKind.Kit => "Free kit", RewardKind.Pattern => "Trait", RewardKind.Look => "Look", _ => "Title" });
        }
    }

    int _rankPoints = -1, _rankRun = -1, _rankState = -1;

    void SyncRank(in RaidGoods ledger, int rank)
    {
        int state = _raid.Inside ? 1 : _locker ? 2 : 0;
        if (ledger.RankPoints == _rankPoints && ledger.RunPoints == _rankRun && state == _rankState) return;
        _rankPoints = ledger.RankPoints;
        _rankRun = ledger.RunPoints;
        _rankState = state;
        string title = RankRewards.Title(rank);
        Ui.Say(_rankLabel, "Raid rank " + rank + (title != null ? ", " + title : ""));
        _rankBar.Set(RaidRules.RankProgress(ledger.RankPoints));
        Ui.Say(_rankNote, state == 1 ? "This run: " + ledger.RunPoints + " points, half if you die" : state == 2 ? "" : "Kit is changed at a Locker and counts only in extraction dungeons");
        for (int r = 1; r < _rankRows.Length; r++) { Ui.On(_rankRows[r], "have", r <= rank); Ui.On(_rankRows[r], "next", r == rank + 1); }
    }

    // ------------------------------------------------------------------ every frame

    void SyncRaidPage(in RaidGoods ledger)
    {
        GearSlots kit = _raid.Kit;
        PackSlots pack = _raid.Pack;
        PouchSlots pouch = _raid.Pouch;
        int rank = RaidRules.Rank(ledger.RankPoints);
        foreach (GridView g in _grids) g.Shown = false;
        SyncRank(in ledger, rank);
        SyncRaidTotals(in kit, _loot.ActiveSet);
        SyncBody(in kit);
        SyncGrid(_pocketGrid, RaidDesk.PocketGrid, in pouch);
        SyncGrid(_packGrid, RaidDesk.PackGrid(kit.Get((int)GearSlot.Bag)), in pack);
        SyncGrid(_pouchGrid, RaidDesk.PouchGrid(rank), in pouch);
        Ui.On(_deskButtons, "gone", !CanHandle);
        Ui.On(_storeAll, "gone", !_locker);
        Ui.On(_lockerPanel, "gone", !_locker);
        Ui.On(_ranksPanel, "gone", _locker || ledger.OpenStash != 0);
        SyncHome();
        if (_locker) SyncLocker(rank);
    }

    void SyncHeldThing()
    {
        Item it = _dragging && IsRaidId(_press) ? RaidItemAt(_press) : default;
        Ui.On(_heldThing, "gone", it.IsEmpty);
        if (it.IsEmpty) return;
        bool turned = it.Turned ^ _turn;
        RaidPack.Shape(in it, turned, out int w, out int h);
        _heldThing.Show(in it, w * Cell, h * Cell, turned);
        Vector2 at = (_mouse - _grab);
        _heldThing.Shift = new(at.X, at.Y);
    }

    int _leaveShown = -1, _timeShown = -1;
    string _leaveText;

    /// <summary>Raid words over the play screen: what the bell says, the time left, the way out, what to press.</summary>
    /// <summary>Some other window lies over the picture: clock and light step back with the rest.</summary>
    public bool Away;

    void SyncRaidPlay(out string prompt)
    {
        prompt = null;
        bool play = _raid && _raid.Inside && !_open && !Away;
        string bell = play ? _raid.Bell : null, wait = _raid && !_open ? _raid.Waits : null;
        float time = play ? _raid.TimeLeft : float.PositiveInfinity;
        if (play && _raid.LeavingIn > 0f)
        {
            int left = (int)MathF.Ceiling(_raid.LeavingIn);
            if (left != _leaveShown) { _leaveShown = left; _leaveText = "The way out opens in " + left + ". Stay close."; }
            wait = _leaveText;
        }
        else if (play && wait == null && _raid.Ledger.OpenStash == 0 && _raid.CanSearch(out RaidSource source)) prompt = SearchWords[(int)source];
        Ui.On(_bellWords.Parent!, "shown", bell != null);
        if (bell != null) Ui.Say(_bellWords, bell);
        Ui.On(_waiting, "shown", wait != null);
        if (wait != null) Ui.Say(_waitingWords, wait);
        bool timed = time < 3600f;
        Ui.On(_timeWords.Parent!, "shown", timed);
        if (!timed) return;
        // How well one shows, and so how far off the creatures make one out.
        float seen = _raid.Exposure;
        Ui.Say(_lightWords, _raid.Lantern ? "Lantern lit" : seen < RaidLight.Hidden ? "In the dark" : seen < RaidLight.Seen ? "Half light" : "In the light");
        Ui.On(_lightWords, "lit", seen >= RaidLight.Seen);
        int s = Math.Max(0, (int)MathF.Ceiling(time));
        if (s == _timeShown) return;
        _timeShown = s;
        Ui.Say(_timeWords, s / 60 + (s % 60 < 10 ? ":0" : ":") + s % 60);
        Ui.On(_timeWords.Parent!, "late", s <= 120);
    }
}
