using System.Numerics;

namespace Sapien.Interface;

/// <summary>Draws the paper, the floor and the icons under everything the interface shows (Draw/MapPainter.cs).</summary>
public interface IMapPainter
{
    /// <summary>Whether the map lies over the picture.</summary>
    bool Shown { set; }
    void SetTheme(MapTheme theme);
    void SetFloors(MapMesh[] floors);
    void SetMarks(List<MapMark> marks, int floor, uint hidden);
    void Paint(MapView view, int floor);
}

/// <summary>One way out, as the list on the right tells it.</summary>
public struct MapExit
{
    public string Name, State;
    /// <summary>One more line for its tip, or null.</summary>
    public string Note;
    /// <summary>-1 = no matter, 0 = open to you, 1 = will be, 2 = not for you.</summary>
    public int Shut;
    public float X, Z;
    public int Floor;
    public MapIcon Icon;
}

/// <summary>
/// The map on the screen: the picture, names over it, floors, what is shown, the ways out and the tip. Knows
/// nothing of the game, which hands it marks and words. Measures are panel units.
/// </summary>
public sealed class MapScreen
{
    const int MostNames = 56, MostFloors = 6, MostExits = 12;
    static readonly (MapGroup group, string name, MapIcon icon)[] Groups =
    {
        (MapGroup.Loot, "Loot spots", MapIcon.Chest), (MapGroup.Exits, "Ways out", MapIcon.Exit), (MapGroup.Locks, "Locked doors", MapIcon.Lock),
        (MapGroup.Quests, "Tasks", MapIcon.Quest), (MapGroup.Places, "Places and stairs", MapIcon.StairsDown),
    };
    static readonly string[] QualityNames = { "Common", "Uncommon", "Rare", "Epic", "Legendary" };

    public readonly MapView View = new();
    public readonly List<MapMark> Marks = new();
    public readonly MapTip Tip = new();
    /// <summary>Fills <see cref="Tip"/> for a mark (its About), or for a room.</summary>
    public Action<int, MapMark> TellMark;
    public Action<MapChart.Room, MapTip> TellRoom;
    /// <summary>There are others to mark a place for.</summary>
    public bool Party { set => Ui.On(_party, "gone", !value); }
    /// <summary>A place was marked: x, z, for the party.</summary>
    public Action<float, float, bool> Pinned;
    /// <summary>A mark was clicked. Stairs are followed here and not reported.</summary>
    public Action<MapMark> Clicked;

    readonly Element _root, _names, _side, _out, _keys, _party, _floorKey, _tip, _outList, _bars;
    readonly Label _floorHead, _groupHead, _outTitle, _title, _where, _clock, _tipTitle, _tipKind, _tipText, _tipNote;
    readonly Element[] _name = new Element[MostNames], _floor = new Element[MostFloors], _group = new Element[Groups.Length], _exit = new Element[MostExits];
    readonly Label[] _nameWord = new Label[MostNames], _nameSay = new Label[MostNames], _floorWord = new Label[MostFloors], _groupCount = new Label[Groups.Length];
    readonly Label[] _exitWord = new Label[MostExits], _exitState = new Label[MostExits], _barWord = new Label[5];
    readonly Element[] _exitIcon = new Element[MostExits], _bar = new Element[5], _floorMe = new Element[MostFloors];
    readonly MapNames _lay = new();
    readonly IMapPainter _painter;
    MapExit[] _exits = Array.Empty<MapExit>();
    int _exitCount;

    MapChart _chart;
    bool _dirty = true, _marksDirty = true, _dragging, _pressed;
    Vector2 _last, _from;
    int _hover = -1, _namesUsed;
    MapChart.Room _room;

    public int Floor { get; private set; }
    /// <summary>The floor the player stands on (-1 = not known).</summary>
    public int MyFloor { get; private set; } = -1;
    /// <summary>Groups switched off, one bit each.</summary>
    public uint Hidden { get; private set; }
    public bool IsOpen { get; private set; }
    public MapChart Chart => _chart;

    public MapScreen(Screen root, IMapPainter painter)
    {
        _painter = painter;
        _root = Ui.Box(root, "map");
        _names = Ui.Box(_root, "map-names");
        for (int i = 0; i < MostNames; i++)
        {
            _name[i] = Ui.Box(_names, "name gone");
            _nameWord[i] = Ui.Text(_name[i], "name-word");
            _nameSay[i] = Ui.Text(_name[i], "name-say");
        }

        _side = Ui.Window(_root, "map-side", "", out _title);
        _where = Ui.Text(_side, "map-where");
        _clock = Ui.Text(_side, "map-clock");
        _floorHead = Ui.Text(_side, "eyebrow map-gap", "Floors");
        for (int i = 0; i < MostFloors; i++)
        {
            _floor[i] = Ui.Box(_side, "line gone");
            Ui.Box(_floor[i], "line-ground");
            _floorWord[i] = Ui.Text(_floor[i], "line-word");
            _floorMe[i] = Icon(Ui.Box(_floor[i], "line-icon line-me"), MapIcon.You);
        }
        _groupHead = Ui.Text(_side, "eyebrow map-gap", "Shown");
        for (int i = 0; i < Groups.Length; i++)
        {
            _group[i] = Ui.Box(_side, "line");
            Ui.Box(_group[i], "line-ground");
            Icon(Ui.Box(_group[i], "line-icon"), Groups[i].icon);
            Ui.Text(_group[i], "line-word", Groups[i].name);
            _groupCount[i] = Ui.Text(_group[i], "line-count");
        }

        _out = Ui.Window(_root, "map-out", "Ways out", out _outTitle);
        _outList = Ui.Box(_out, "map-out-list");
        for (int i = 0; i < MostExits; i++)
        {
            _exit[i] = Ui.Box(_outList, "exit gone");
            Ui.Box(_exit[i], "line-ground");
            _exitIcon[i] = Ui.Box(_exit[i], "line-icon");
            Element words = Ui.Box(_exit[i], "exit-words");
            _exitWord[i] = Ui.Text(words, "exit-word");
            _exitState[i] = Ui.Text(words, "exit-state");
        }

        Element keys = _keys = Ui.Box(_root, "map-keys");
        Hint(keys, "LMB", "Move");
        Hint(keys, "Wheel", "Zoom");
        Hint(keys, "RMB", "Pin");
        _party = Hint(keys, "Shift", "Pin for the party", "RMB");
        Ui.On(_party, "gone", true);
        _floorKey = Hint(keys, "Q", "Floor", "E");
        Hint(keys, "F", "Find me");
        Hint(keys, "M", "Close");

        _tip = Ui.Box(_root, "panel map-tip gone");
        _tipKind = Ui.Text(_tip, "eyebrow");
        _tipTitle = Ui.Text(_tip, "map-tip-title");
        _tipText = Ui.Text(_tip, "map-tip-text");
        _bars = Ui.Box(_tip, "odds-list");
        for (int i = 0; i < 5; i++)
        {
            Element row = Ui.Box(_bars, "odds q" + i);
            Ui.Text(row, "odds-name", QualityNames[i]);
            _bar[i] = Ui.Box(Ui.Box(row, "odds-ground"), "odds-fill");
            _barWord[i] = Ui.Text(row, "odds-word");
        }
        _tipNote = Ui.Text(_tip, "map-tip-note");
    }

    static Element Icon(Element e, MapIcon icon)
    {
        e.Image = Art.Map(icon);
        return e;
    }

    static Element Hint(Element parent, string key, string word, string key2 = null)
    {
        Element h = Ui.Box(parent, "map-key");
        Ui.Key(h, key);
        if (key2 != null) Ui.Key(h, key2);
        Ui.Text(h, "map-key-word", word);
        return h;
    }

    // ------------------------------------------------------------------ what it shows

    public void SetChart(MapChart chart, MapMesh[] floors, MapTheme theme, bool paperLight, float near = MapView.Closest)
    {
        View.Near = near;
        _chart = chart;
        _painter.SetTheme(theme);
        _painter.SetFloors(floors);
        Ui.On(_root, "vellum", paperLight);
        Ui.Say(_title, chart.name);
        Ui.On(_floorHead, "gone", chart.floors.Length < 2);
        Ui.On(_floorKey, "gone", chart.floors.Length < 2);
        for (int i = 0; i < MostFloors; i++)
        {
            Ui.On(_floor[i], "gone", i >= chart.floors.Length || chart.floors.Length < 2);
            if (i < chart.floors.Length) Ui.Say(_floorWord[i], chart.floors[i].name);
        }
        Floor = 0;
        View.X = View.ToX = (chart.x0 + chart.x1) * 0.5f;
        View.Z = View.ToZ = (chart.z0 + chart.z1) * 0.5f;
        _dirty = _marksDirty = true;
        _bound = false;
    }

    public void SetWhere(string where, string clock, int myFloor)
    {
        Ui.Say(_where, where);
        Ui.Say(_clock, clock);
        Ui.On(_clock, "gone", clock.Length == 0);
        if (myFloor == MyFloor) return;
        MyFloor = myFloor;
        _dirty = true;
    }

    public void SetExits(MapExit[] exits, int count, string title = "Ways out")
    {
        Ui.Say(_outTitle, title);
        _exits = exits;
        _exitCount = Math.Min(count, MostExits);
        Ui.On(_out, "gone", _exitCount == 0);
        for (int i = 0; i < MostExits; i++)
        {
            Ui.On(_exit[i], "gone", i >= _exitCount);
            if (i >= _exitCount) continue;
            if (_exit[i].Tag is not MapIcon had || had != exits[i].Icon) { Icon(_exitIcon[i], exits[i].Icon); _exit[i].Tag = exits[i].Icon; }
            Ui.Say(_exitWord[i], exits[i].Name);
            Ui.Say(_exitState[i], exits[i].State);
            Ui.On(_exit[i], "open", exits[i].Shut == 0);
            Ui.On(_exit[i], "later", exits[i].Shut == 1);
            Ui.On(_exit[i], "shut", exits[i].Shut == 2);
        }
    }

    /// <summary>Call after changing <see cref="Marks"/>.</summary>
    public void MarksChanged() => _marksDirty = true;

    public void Open(bool on)
    {
        if (on != IsOpen) Touch.Sound(on ? HudSound.Open : HudSound.Close);
        IsOpen = _painter.Shown = on;
        Ui.On(_root, "open", on);
        _dragging = _pressed = false;
        _hover = -1;
        _room = null;
        _dirty = _marksDirty = true;
    }

    public void SetFloor(int floor)
    {
        if (_chart == null) return;
        floor = Math.Clamp(floor, 0, _chart.floors.Length - 1);
        if (floor == Floor) return;
        Floor = floor;
        _dirty = _marksDirty = true;
    }

    /// <summary>Look at a place close enough to know where it is.</summary>
    public void LookAt(float x, float z, int floor, float metresHigh = 90f)
    {
        SetFloor(floor);
        View.LookAt(x, z, Math.Max(View.High / metresHigh, View.ToScale));
    }

    // ------------------------------------------------------------------ one frame

    /// <summary>Once a frame, open or not.</summary>
    public void Frame(in Hands hands, Vector2 size, float dt)
    {
        if (!IsOpen || _chart == null) return;
        if (hands.Escape) { Open(false); return; }
        if (View.Wide != size.X || View.High != size.Y || !_bound)
        {
            _bound = true;
            View.Bound(_chart.x0, _chart.z0, _chart.x1, _chart.z1, size.X, size.Y);
            _dirty = true;
        }
        bool over = Pointer(in hands);
        if (View.Step(dt)) _dirty = true;
        Point(over ? hands.At : new Vector2(-1f, -1f));
        if (_marksDirty)
        {
            _painter.SetMarks(Marks, Floor, Hidden);
            Count();
            _marksDirty = false;
            _dirty = true;
        }
        if (!_dirty) return;
        _dirty = false;
        _painter.Paint(View, Floor);
        Names();
        for (int i = 0; i < _chart.floors.Length && i < MostFloors; i++)
        {
            Ui.On(_floor[i], "on", i == Floor);
            Ui.On(_floorMe[i], "gone", i != MyFloor);
        }
    }
    bool _bound;

    /// <summary>Clicks, drags and the wheel. True when the pointer is over the paper and not over a panel.</summary>
    bool Pointer(in Hands h)
    {
        var at = h.At;
        bool panel = !_dragging && (_side.World.Holds(at) || _exitCount > 0 && _out.World.Holds(at));
        Lit(at);
        if (h.Keep && _me >= 0) LookAt(Marks[_me].X, Marks[_me].Z, Marks[_me].Floor);
        if (h.Before) SetFloor(Floor - 1);
        if (h.Use) SetFloor(Floor + 1);
        if (h.Wheel != 0f && !panel) View.Zoom(Math.Clamp(h.Wheel, -3f, 3f), at.X, at.Y);
        if (h.Down)
        {
            _pressed = true;
            _from = _last = at;
            if (panel) PanelClicked(at);
            _onPanel = panel;
        }
        if (_pressed && !_onPanel)
        {
            if (!_dragging && Vector2.DistanceSquared(at, _from) > 36f) _dragging = true;
            if (_dragging && at != _last) { View.Drag(at.X - _last.X, at.Y - _last.Y); _dirty = true; }
            _last = at;
        }
        if (h.Up)
        {
            if (_pressed && !_dragging && !_onPanel && _hover >= 0) MarkClicked(Marks[_hover]);
            _pressed = _dragging = false;
        }
        if (h.Right && !panel) Pinned?.Invoke(View.GroundX(at.X), View.GroundZ(at.Y), h.Shift);
        return !panel;
    }
    bool _onPanel;
    int _me = -1;

    void Lit(Vector2 at)
    {
        for (int i = 0; i < MostFloors; i++) Ui.On(_floor[i], "hover", _floor[i].World.Holds(at));
        for (int i = 0; i < Groups.Length; i++) Ui.On(_group[i], "hover", _group[i].World.Holds(at));
        for (int i = 0; i < _exitCount; i++) Ui.On(_exit[i], "hover", _exit[i].World.Holds(at));
    }

    void PanelClicked(Vector2 at)
    {
        for (int i = 0; i < _chart.floors.Length && i < MostFloors; i++) if (_floor[i].World.Holds(at)) { SetFloor(i); return; }
        for (int i = 0; i < Groups.Length; i++)
        {
            if (!_group[i].World.Holds(at)) continue;
            Hidden ^= 1u << (int)Groups[i].group;
            _marksDirty = true;
            return;
        }
        for (int i = 0; i < _exitCount; i++) if (_exit[i].World.Holds(at)) { LookAt(_exits[i].X, _exits[i].Z, _exits[i].Floor); return; }
    }

    void MarkClicked(in MapMark m)
    {
        if (m.Icon == MapIcon.StairsDown) SetFloor(Floor + 1);
        else if (m.Icon == MapIcon.StairsUp) SetFloor(Floor - 1);
        else Clicked?.Invoke(m);
    }

    void Count()
    {
        Span<int> n = stackalloc int[(int)MapGroup.Count];
        n.Clear();
        uint any = 0;
        _me = -1;
        for (int i = 0; i < Marks.Count; i++)
        {
            MapMark m = Marks[i];
            if (m.Icon == MapIcon.You) _me = i;
            any |= 1u << (int)m.Group;
            if (m.Floor == Floor && m.Icon != MapIcon.Dot) n[(int)m.Group]++;
        }
        Ui.On(_groupHead, "gone", (any & ~1u) == 0);
        for (int i = 0; i < Groups.Length; i++)
        {
            Ui.On(_group[i], "gone", (any & (1u << (int)Groups[i].group)) == 0);
            int k = n[(int)Groups[i].group];
            Ui.Say(_groupCount[i], k == 0 ? "" : Ui.Number(k));
            Ui.On(_group[i], "off", (Hidden & (1u << (int)Groups[i].group)) != 0);
        }
    }

    static float NameWide(string name, bool big) => name.Length * (big ? 15.5f : 9.4f);

    void Keep(Element e)
    {
        Area r = e.World;
        if (r.W > 0f) _lay.Keep.Add((r.X, r.Y, r.Right, r.Bottom));
    }

    void Names()
    {
        _lay.Keep.Clear();
        Keep(_side);
        if (_exitCount > 0) Keep(_out);
        Keep(_keys);
        _lay.Busy.Clear();
        foreach (MapMark m in Marks)
        {
            if (m.Size < 30f && m.Icon is not (MapIcon.You or MapIcon.Ally) || m.Floor != Floor || (Hidden & (1u << (int)m.Group)) != 0 || !m.ShownAt(View.Scale)) continue;
            float x = View.ScreenX(m.X), y = View.ScreenY(m.Z), half = m.Size * 0.42f;
            _lay.Busy.Add((x - half, y - half, x + half, y + half));
        }
        _lay.Lay(_chart.floors[Floor], View, MostNames, NameWide);
        int n = _lay.Shown.Count;
        for (int i = 0; i < Math.Max(n, _namesUsed); i++)
        {
            Ui.On(_name[i], "gone", i >= n);
            if (i >= n) continue;
            MapNames.Placed p = _lay.Shown[i];
            MapChart.Room r = _chart.floors[Floor].rooms[p.Room];
            Ui.Say(_nameWord[i], r.name);
            Ui.Say(_nameSay[i], p.Told ? r.say : "");
            Ui.On(_nameSay[i], "gone", !p.Told);
            Ui.On(_name[i], "big", p.Big);
            Ui.On(_name[i], "gold", r.kind is "hot" or "vault" or "landmark" or "raid");
            Ui.On(_name[i], "red", r.kind == "locked");
            _name[i].Shift = new(MathF.Round(p.X) - 200f, MathF.Round(p.Y) - (p.Big ? 17f : 12f));
        }
        _namesUsed = n;
    }

    // ------------------------------------------------------------------ the tip

    void Point(Vector2 at)
    {
        int was = _hover;
        MapChart.Room wasIn = _room;
        _hover = at.X < 0f || _dragging ? -1 : MapMarks.At(Marks, View, Floor, Hidden, at.X, at.Y);
        _room = _hover >= 0 || at.X < 0f || _dragging ? null : _chart.RoomAt(Floor, View.GroundX(at.X), View.GroundZ(at.Y));
        bool any = _hover >= 0 || _room != null;
        if (_hover != was || _room != wasIn || _hover >= 0)
        {
            Tip.Clear();
            if (_hover >= 0)
            {
                Tip.Title = Marks[_hover].Name ?? "";
                TellMark?.Invoke(Marks[_hover].About, Marks[_hover]);
            }
            else if (_room != null)
            {
                Tip.Title = _room.name;
                Tip.Text = _room.say ?? "";
                TellRoom?.Invoke(_room, Tip);
            }
            ShowTip();
        }
        Ui.On(_tip, "gone", !any || Tip.Title.Length == 0);
        if (!any) return;
        // Beside the pointer, on the side with room.
        float x = at.X, y = at.Y, w = View.Wide, h = View.High, high = Math.Max(60f, _tip.Height);
        _tip.Shift = new(MathF.Round(x + 26f + 330f > w ? x - 26f - 330f : x + 26f), MathF.Round(Math.Clamp(y + 14f, 12f, Math.Max(12f, h - high - 12f))));
    }

    void ShowTip()
    {
        Ui.Say(_tipTitle, Tip.Title);
        Ui.SetQuality(_tip, Tip.Quality);
        Put(_tipKind, Tip.Kind);
        Put(_tipText, Tip.Text);
        Put(_tipNote, Tip.Note);
        Ui.On(_bars, "gone", !Tip.HasChances);
        if (!Tip.HasChances) return;
        for (int i = 0; i < 5; i++)
        {
            float c = Maths.Clamp01(Tip.Chances[i]);
            _bar[i].WidthPart = c;
            Ui.Say(_barWord[i], Percent(c));
        }
    }

    static void Put(Label l, string text)
    {
        Ui.Say(l, text);
        Ui.On(l, "gone", text.Length == 0);
    }

    static readonly string[] Percents = new string[101];
    static string Percent(float c)
    {
        if (c > 0f && c < 0.01f) return "<1%";
        int p = (int)MathF.Round(c * 100f);
        return Percents[p] ??= p + "%";
    }
}
