using System.Numerics;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Loot;

namespace Sapien.Game;

/// <summary>
/// The map (M) and the compass over the running game: the chart of the city, or of the dungeon while the player is down there, where they are,
/// what is to be found, and a pin of their own. Read from the game ten times a second, so that names and lists cost next to nothing.
/// </summary>
sealed class OwnMap
{
    // what a mark is about: a kind and a number (RaidMap has more)
    const int Plain = 6 << 16, Pin = 7 << 16, Town = 9 << 16, Kinds = 15 << 16;
    const float Every = 0.1f;

    /// <summary>One chart and what the player did with it.</summary>
    sealed class Sheet
    {
        public MapChart Chart = null!;
        public MapMesh[] Floors = [];
        public MapTheme Theme = null!;
        public bool Vellum, Looked;
        /// <summary>Where the chart's zero lies in the world, and how many metres of it the first look shows from top to bottom.</summary>
        public Vector3 Origin;
        public float First;
        public Vector3? Pin;
        public int PinFloor;
    }

    readonly GameView _view;
    readonly Stage _stage;
    readonly MapScreen _map;
    readonly CompassStrip _compass;
    /// <summary>What the city has so far: add a name of its chart (Blender/mapkit/chart.py) here once somebody serves there.</summary>
    static readonly HashSet<string> s_open = ["Auctions", "Bank and lockers", "Upgrades and repairs", "Training and duels", "The Undercroft"];
    readonly MapFinder _finder = new() { Open = s_open };
    readonly RaidMap? _raid;
    readonly Sheet? _city, _deep;
    Sheet? _on;
    float _next;
    string? _room;
    string _where = "", _clock = "";
    int _clockAt = -1;

    public bool IsOpen => _map.IsOpen;

    /// <param name="chart">None for a level without one: then there is only the compass.</param><param name="below">The dungeon's.</param>
    public OwnMap(Stage stage, GameView view, IMapPainter painter, MapChart? chart, MapChart? below)
    {
        (_view, _stage) = (view, stage);
        _map = new(stage.Screen(30, "Map"), painter) { TellMark = Tell, TellRoom = (r, tip) => { if (r.kind == "locked") tip.Kind = "Behind a locked door"; }, Pinned = Put, Clicked = m => _map!.LookAt(m.X, m.Z, m.Floor, 60f) };
        _compass = new(stage.Screen(5, "Map"));
        static Sheet Read(MapChart c, Vector3 origin, bool town)
        {
            var theme = town ? MapTheme.Vellum() : MapTheme.Slate();
            return new() { Chart = c, Floors = [.. c.floors.Select(f => MapMesh.Build(f, theme))], Theme = theme, Vellum = town, Origin = origin, First = town ? 260f : 110f };
        }
        // each is shown once now, so that its shapes lie on the card before anybody goes down
        if (view.Deep != null && below != null) { _raid = new(view.Deep); Turn(_deep = Read(below, DungeonPlace.Origin, false)); }
        if (chart != null) Turn(_city = Read(chart, default, chart.floors.Any(f => f.places.Length > 0)));
    }

    void Turn(Sheet? to)
    {
        if (to == _on) return;
        if (_map.IsOpen) _map.Open(false);
        _on = to;
        _room = null;
        if (to != null) _map.SetChart(to.Chart, to.Floors, to.Theme, to.Vellum);
    }

    Vector3 At => _view.Me.Feet - _on!.Origin;

    public void SetOpen(bool open)
    {
        if (open == IsOpen || open && _on == null) return;
        _map.Open(open);
        if (!open) return;
        Gather();
        if (_on!.Looked) { _map.SetFloor(_map.MyFloor); return; }
        // the first look: where am I, close enough to know the street
        _on.Looked = true;
        var c = _on.Chart;
        _map.View.Bound(c.x0, c.z0, c.x1, c.z1, _stage.Size.X, _stage.Size.Y);
        _map.LookAt(At.X, At.Z, _map.MyFloor, _on.First);
        _map.View.Arrive();
    }

    /// <summary>Once a frame.</summary><param name="cover">Some window lies over the picture.</param>
    public void Frame(in Hands hands, bool cover, float dt)
    {
        if ((_next -= dt) <= 0f)
        {
            _next = Every;
            Turn(_view.Deep is { Below: true } && _deep != null ? _deep : _city);
            _raid?.Follow(_view.Me.State.Position, _view.Me.Tick);
            if (IsOpen) Gather(); else Ahead();
        }
        _compass.Show(!cover);
        if (IsOpen) _map.Frame(in hands, _stage.Size, dt);
        else if (!cover) _compass.Turn(_view.Camera.Yaw);
    }

    void Gather()
    {
        var c = _on!.Chart;
        var at = At;
        int floor = c.FloorAt(at.Y + 0.5f);
        _map.Marks.Clear();
        for (int f = 0; f < c.floors.Length; f++)
            foreach (var r in c.floors[f].rooms)
                if (r.kind == "stair") _map.Marks.Add(new() { X = r.x, Z = r.z, Size = 30f, Tint = MapLooks.White, Group = MapGroup.Places, Floor = (byte)f, About = Plain, Name = r.name, Icon = r.name.StartsWith("Down", StringComparison.Ordinal) ? MapIcon.StairsDown : MapIcon.StairsUp });
                else if (r.kind == "in") _map.Marks.Add(new() { X = r.x, Z = r.z, Size = 26f, From = 3.2f, Tint = MapLooks.Grey, Icon = MapIcon.WayIn, Group = MapGroup.Places, Floor = (byte)f, About = Plain, Name = r.name });
        float left = float.PositiveInfinity;
        if (_on == _deep)
        {
            _raid!.Gather(_map, _view.Me.State.Position, _view.Me.Tick);
            if (_view.Deep!.Goods.Inside) left = _view.Deep.Run.Left(_view.Deep.Layout, _view.Me.Tick);
        }
        else _map.SetExits(_finder.List, _finder.Gather(c, _map.Marks, at.X, at.Z, Town), "Find");
        _view.Senses.OnMap(_map.Marks, c, _on.Origin, _on == _deep, Plain);
        _map.Party = _view.Screens.Windows.Company.Circle.Count > 1;
        if (_on.Pin is { } pin) _map.Marks.Add(new() { X = pin.X, Z = pin.Z, Size = 34f, Tint = MapLooks.Gold, Icon = MapIcon.Pin, Floor = (byte)_on.PinFloor, About = Pin, Name = "Your pin" });
        _map.Marks.Add(new() { X = at.X, Z = at.Z, Size = 46f, Tint = MapLooks.Gold, Icon = MapIcon.You, Floor = (byte)floor, About = -1, Turn = _view.Camera.Yaw });
        string name = (_on == _deep ? _view.Deep!.Layout.RoomName(_view.Deep.Layout.RoomAt(_view.Me.State.Position + Vector3.UnitY * 0.5f)) : c.RoomAt(floor, at.X, at.Z)?.name) ?? c.floors[floor].name;
        if (!ReferenceEquals(name, _room)) (_room, _where) = (name, "You are at: " + name);
        int seconds = float.IsFinite(left) ? Math.Max(0, (int)left) : -1;
        if (seconds != _clockAt) (_clockAt, _clock) = (seconds, seconds < 0 ? "" : "Tide in " + MapLooks.Clock(seconds));
        _map.SetWhere(_where, _clock, floor);
        _map.MarksChanged();
    }

    /// <summary>What the compass points to, and down below the room one is in.</summary>
    void Ahead()
    {
        _compass.Marks.Clear();
        _view.MarkSounds(_compass.Marks);
        string say = _view.Senses.OnCompass(_compass.Marks, _on?.Origin ?? default, _on != null && _on == _deep, out bool warning);
        if (say.Length == 0 && _on != null && _on == _deep) say = _view.Deep!.Layout.RoomName(_view.Deep.Layout.RoomAt(_view.Me.State.Position + Vector3.UnitY * 0.5f)) ?? "";
        _compass.Say(say, warning);
        if (_on == null) return;
        if (_on.Pin is not { } pin) return;
        var way = pin - At;
        _compass.Marks.Add(new() { Way = MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, Tint = MapLooks.Gold, Icon = MapIcon.Pin });
    }

    /// <summary>A pin where there is none; at the one there is, it goes.</summary>
    void Put(float x, float z, bool party)
    {
        float near = 14f / MathF.Max(0.1f, _map.View.Scale);
        if (party) { _view.Senses.Pin(x, z, _map.Floor, _on == _deep, near); _next = 0f; return; }
        bool again = _on!.Pin is { } p && _on.PinFloor == _map.Floor && MathF.Abs(p.X - x) < near && MathF.Abs(p.Z - z) < near;
        (_on.Pin, _on.PinFloor, _next) = (again ? null : new Vector3(x, 0f, z), _map.Floor, 0f);
    }

    void Tell(int about, MapMark m)
    {
        var tip = _map.Tip;
        if ((about & Kinds) == Town) tip.Text = m.Say ?? "";
        else if ((about & Kinds) == Pin) tip.Note = "Right-click it to take it off.";
        else if ((about & Kinds) != Plain) _raid?.Tell(tip, about & Kinds, about & 0xFFFF);
        if (m.Icon is MapIcon.StairsDown or MapIcon.StairsUp) tip.Note = "Click to look at that floor.";
    }
}
