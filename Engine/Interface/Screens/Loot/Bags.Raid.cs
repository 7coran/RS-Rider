using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// The raid side, laid out like Tarkov's: what is worn on the left, pockets, pack and pouch in the middle, the
// Locker or the open container on the right, all in one size of cell so that anything can be dragged anywhere.
// Readable anywhere; things move only inside a dungeon or at a Locker.
public sealed partial class Bags
{
    // Clickable areas: the places RaidDesk numbers, from here on.
    const int RaidAt = 1000, StashIds = RaidAt + RaidDesk.StashAt;

    const float Cell = 64f;

    RaidView _raid;
    bool _raidTab;
    bool _locker;
    Vector2 _grab;
    bool _turn;
    /// <summary>How far the Locker is scrolled down, in panel units.</summary>
    float _scroll, _scrollMost;

    /// <summary>Open the inventory at a Locker.</summary>
    public void OpenLocker()
    {
        (_bench, _locker) = (false, true);
        SetOpen(true);
        _raidTab = true;
    }

    /// <summary>Open the inventory at the raid side.</summary>
    public void OpenRaid() { SetOpen(true); _raidTab = _raid; }

    static bool IsRaidId(int id) => id >= RaidAt;
    static bool IsPlace(int id, out int place)
    {
        place = id - RaidAt;
        return id >= RaidAt;
    }

    static bool OnBody(int place) => place >= RaidDesk.BodyAt && place < RaidDesk.LockerAt;

    Item RaidItemAt(int id)
    {
        if (!_raid) return default;
        int place = id - RaidAt;
        if (place >= RaidDesk.StashAt) return _raid.Stash.Get(place - RaidDesk.StashAt);
        if (place >= RaidDesk.LockerAt) return _raid.Locker.Get(place - RaidDesk.LockerAt);
        if (place < RaidDesk.PouchAt) return _raid.Pack.Get(place);
        if (place < RaidDesk.BodyAt) return _raid.Pouch.Get(place - RaidDesk.PouchAt);
        var body = RaidDesk.Body;
        return place - RaidDesk.BodyAt < body.Length ? _raid.Kit.Get((int)body[place - RaidDesk.BodyAt]) : default;
    }

    const float CellSize = Cell;

    /// <summary>Kit can be moved about here.</summary>
    bool CanHandle => _raid.Inside || _locker;

    // ================================================================== per frame

    void UpdateRaid()
    {
        if (_locker && (_raid.Inside || !_raid.AtLocker)) SetOpen(false);
        WatchRaid();
    }

    void ScrollLocker(float wheel)
    {
        if (!_raidTab || !_locker || _scrollMost <= 0f) { _scroll = 0f; return; }
        Area view = _lockerGrid.Box.World;
        Vector2 at = _mouse;
        if (view.Holds(at))
        {
            if (wheel != 0f) _scroll -= (wheel > 0f ? 2f : -2f) * Cell;
            // Something held at the edge pulls the grid along.
            if (_dragging && at.Y < view.Y + 34f) _scroll -= 14f * Cell * _dt;
            if (_dragging && at.Y > view.Bottom - 34f) _scroll += 14f * Cell * _dt;
        }
        _scroll = Math.Clamp(_scroll, 0f, _scrollMost);
    }

    byte _lastFound;
    ushort _lastOpen;

    bool _raidSeen;
    byte _lastRuns, _lastRefused;
    PackSlots _lastPack;

    void WatchRaid()
    {
        RaidGoods l = _raid.Ledger;
        PackSlots pack = _raid.Pack;
        if (_raidSeen)
        {
            if (l.Runs != _lastRuns)
            {
                if (l.GotOut) Say("You got out. +" + l.RunTotal + " raid rank points", Gold, 8f);
                else Say("You died. Your kit and pack stay behind. +" + l.RunTotal + " raid rank points", Warn, 8f);
            }
            else if (_raid.Inside)
                for (int i = 0; i < PackSlots.Size; i++)
                {
                    Item it = pack.Get(i);
                    if (it.IsEmpty || it.Def == _lastPack.Get(i).Def || HasDef(in _lastPack, it.Def) >= HasDef(in pack, it.Def)) continue;
                    Say(ItemCatalog.Name(it), LootColors.Of[(int)RaidLoot.RarityOf(it)]);
                }
            if (l.OpenStash != 0 && l.OpenStash == _lastOpen && l.Seen > _lastFound)
                Interface.Touch.Sound(RaidLoot.RarityOf(_raid.Stash.Get(l.Seen - 1)) >= Rarity.Epic ? HudSound.Rare : HudSound.Found);
            if (l.Refused != _lastRefused) { Say("No room in your pack for all of it", Warn, 3f); Interface.Touch.Sound(HudSound.Refused); }
        }
        _raidSeen = true;
        _lastFound = l.Seen;
        _lastOpen = l.OpenStash;
        _lastRuns = l.Runs;
        _lastRefused = l.Refused;
        _lastPack = pack;
    }

    static int HasDef(in PackSlots slots, ushort def)
    {
        int n = 0;
        for (int i = 0; i < PackSlots.Size; i++) if (slots.Get(i).Def == def) n++;
        return n;
    }

    void OnRaidAnswered(RaidOp op, LootResult result)
    {
        Interface.Touch.Sound(result != LootResult.Ok ? HudSound.Refused : op is RaidOp.Wear or RaidOp.TakeOff ? HudSound.Wear : HudSound.Place);
        string why = result switch
        {
            LootResult.NoRoom => "No room for that",
            LootResult.BagTooSmall => "Your things won't fit without that pack",
            LootResult.LockerFull => "Your Locker is full",
            LootResult.NeedsLocker => "Raid kit is only handled at a Locker, or inside",
            LootResult.TooFar => "Too far away",
            LootResult.NotEnoughMarks => "Not enough marks",
            LootResult.NoStanding => "They don't know you well enough for that",
            LootResult.NotNow when op == RaidOp.Crew => "They have gone without you",
            LootResult.NothingToTend => "Nothing you carry would help now",
            _ => null,
        };
        if (why != null) Say(why, Warn, 3f);
    }

    // ================================================================== mouse

    bool Refuse()
    {
        if (CanHandle) return false;
        OnRaidAnswered(RaidOp.None, LootResult.NeedsLocker);
        return true;
    }

    /// <summary>Ctrl-click or double click: to the other side. Locker and pack, pack and pouch, container and pack.</summary>
    void RaidQuickMove(int id)
    {
        Item it = RaidItemAt(id);
        int place = id - RaidAt;
        if (Offer(id)) return;
        if (it.IsEmpty || it.Def == ItemCatalog.UnknownThing) return;
        if (id >= StashIds) { _raid.Ask(RaidOp.Take, id - StashIds); return; }
        if (Refuse()) return;
        if (place >= RaidDesk.LockerAt) _raid.Ask(RaidOp.Fetch, place);
        else if (_locker) _raid.Ask(RaidOp.Store, place);
        else if (OnBody(place)) _raid.Ask(RaidOp.TakeOff, place);
        else _raid.Ask(RaidOp.Pouch, place);
    }

    /// <summary>Right-click or Alt-click: wear it or take it off; what can't be worn moves instead.</summary>
    void RaidUse(int id, in Item it)
    {
        if (it.Def == ItemCatalog.UnknownThing) return;
        int place = id - RaidAt;
        if (_raid.Inside && place < RaidDesk.BodyAt && ItemCatalog.Get(it).Type == ItemType.Medicine) { _raid.Ask(RaidOp.Tend, place); return; }
        if (_raid.Inside && place < RaidDesk.BodyAt && ItemCatalog.Get(it).Type == ItemType.Round) { _raid.Ask(RaidOp.Load, place); return; }
        if (!it.Kit || ItemCatalog.Get(it).Type == ItemType.Medicine) { RaidQuickMove(id); return; }
        if (Refuse()) return;
        _raid.Ask(OnBody(place) ? RaidOp.TakeOff : RaidOp.Wear, place);
    }

    /// <summary>The cell the dragged thing's top left corner is over.</summary>
    bool CellUnder(GridView g, out int x, out int y)
    {
        x = y = 0;
        Vector2 at = _mouse, grab = _grab;
        if (!g.Shown || !g.Box.World.Holds(at)) return false;
        Item held = RaidItemAt(_press);
        RaidPack.Shape(in held, held.Turned ^ _turn, out int w, out int h);
        Area field = g.Field.World;
        x = Math.Clamp((int)MathF.Round((at.X - grab.X - field.X) / Cell), 0, Math.Max(0, g.Cells.Wide - w));
        y = Math.Clamp((int)MathF.Round((at.Y - grab.Y - field.Y) / Cell), 0, Math.Max(0, g.Cells.High - h));
        return true;
    }

    void RaidDrop(int from, int to)
    {
        Item it = RaidItemAt(from);
        int place = from - RaidAt;
        if (it.IsEmpty || from < StashIds && Refuse()) return;
        foreach (GridView g in _grids)
        {
            if (!CellUnder(g, out int x, out int y)) continue;
            int spot = RaidDesk.Spot(g.Part, x, y, it.Turned ^ _turn);
            // Let go where it lay: nothing to ask.
            bool same = !_turn && x == it.X && y == it.Y && g.Part == PartOf(place);
            if (!same) _raid.Ask(RaidOp.Put, place, spot);
            return;
        }
        if (IsPlace(to, out int target) && OnBody(target)) { if (!OnBody(place)) _raid.Ask(RaidOp.Wear, place); return; }
        if (to != Nothing || from >= StashIds) return;
        if (_raid.Inside || _confirm == from && _now < _confirmUntil) { _raid.Ask(RaidOp.Drop, place, LootEdit.Mark(it)); _confirm = Nothing; return; }
        _confirm = from;
        _confirmUntil = _now + 4f;
        Say("Drag it out again to throw it away for good", Warn, 4f);
    }

    static RaidPart? PartOf(int place) => place < RaidDesk.PouchAt ? RaidPart.Pack : place < RaidDesk.PocketsAt ? RaidPart.Pouch : place < RaidDesk.BodyAt ? RaidPart.Pockets
        : place >= RaidDesk.LockerAt && place < RaidDesk.StashAt ? RaidPart.Locker : null;

    static readonly string[] SourceNames = { "Crate", "Chest", "Reliquary", "Remains", "Guardian's hoard", "Fallen player's pack", "Dropped things", "Coffin", "Desk", "Weapon rack", "Barrel", "Tool chest" };
    static readonly string[] SearchWords = Array.ConvertAll(SourceNames, n => n == "Dropped things" ? "Look at what lies here" : "Search the " + n.ToLowerInvariant());
    static string SourceName(int source) => SourceNames[(uint)source < (uint)SourceNames.Length ? source : 0];
}
