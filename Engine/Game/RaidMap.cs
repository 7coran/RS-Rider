using System.Numerics;
using Sapien.Interface;
using Sapien.Loot;
using TaskStatus = Sapien.Loot.TaskStatus;

namespace Sapien.Game;

/// <summary>
/// What a dungeon's map shows beside the land. Known to everybody: ways out and what they ask for, locked doors and their keys, and where something
/// may lie with the odds for it. To be found: which doors stand open, how a room is arranged and what is empty. Those show once the player has been there,
/// so the map never says beforehand what a run rolled.
/// </summary>
sealed class RaidMap
{
    public const int Container = 1 << 16, Exit = 2 << 16, Door = 3 << 16, Goal = 5 << 16, Lever = 8 << 16;
    /// <summary>A door is known to be open once the player has seen it so; metres a second along corridors, as the crow flies.</summary>
    const float DoorSeen = 30f, Pace = 5f;

    readonly DungeonView _deep;
    readonly bool[] _seen;
    readonly MapExit[] _exits, _list;
    readonly (int shut, int metres, string say)[] _said;
    readonly (float order, int i)[] _order;
    readonly float[][] _from, _stays;
    readonly string[] _notes;
    readonly List<(string room, Vector3 at, string text)> _goals = [];
    TaskLog _tasks;
    uint _doors;
    int _run, _sorted = -1;
    bool _read;

    public RaidMap(DungeonView deep)
    {
        _deep = deep;
        var exits = deep.Layout.Exits;
        _seen = new bool[deep.Layout.Rooms.Length];
        (_exits, _list, _said, _order) = (new MapExit[exits.Length], new MapExit[exits.Length], new (int, int, string)[exits.Length], new (float, int)[exits.Length]);
        _from = [.. exits.Select(e => e.Windows.Select(w => w.from).ToArray())];
        _stays = [.. exits.Select(e => e.Windows.Select(w => w.stays).ToArray())];
        _notes = [.. exits.Select(e => $"It works in about {MapLooks.Tenths(e.Chance)} of 10 runs. " + (e.Windows.Length > 0 ? "You hear its bell when it lands." : "You see it once you are near."))];
    }

    static Vector3 Here(Vector3 world) => world - DungeonPlace.Origin;

    /// <summary>What the player comes to know on the way, ten times a second, whether the map is open or not.</summary>
    public void Follow(Vector3 feet, int tick)
    {
        // a new run locks every door and arranges every room anew
        int run = _deep.Goods.Inside ? _deep.Run.Seed : 0;
        if (run != _run) { _run = run; _doors = 0; Array.Clear(_seen); }
        if (!_deep.Goods.Inside) return;
        var doors = _deep.Layout.Doors;
        for (int i = 0; i < doors.Length; i++) if (_deep.Run.IsOpen(i, tick) && Vector3.DistanceSquared(doors[i].At, feet) < DoorSeen * DoorSeen) _doors |= 1u << i;
        int room = _deep.Layout.RoomAt(feet + Vector3.UnitY * 0.5f);
        if (room >= 0) _seen[room] = true;
    }

    public void Gather(MapScreen map, Vector3 feet, int tick)
    {
        var l = _deep.Layout;
        var chart = map.Chart;
        ref readonly var me = ref _deep.Goods;
        ref readonly var run = ref _deep.Run;
        for (int i = 0; i < l.Containers.Length; i++)
        {
            var c = l.Containers[i];
            // where the player has not been it may stand in any of its places, and the odds are shared between them
            bool known = c.Spot.Room >= 0 && _seen[c.Spot.Room];
            int poses = known ? 1 : c.Poses.Length;
            var spot = Spot(i, poses);
            for (int p = 0; p < poses; p++)
            {
                var at = Here(RaidLayout.V(known ? l.Stands(i, run.Seed) : c.Poses[p]));
                MapLooks.Loot(map.Marks, in spot, at.X, at.Z, chart.FloorAt(at.Y + 0.5f), Container | i, me.SeenEmpty[i]);
            }
        }
        for (int i = 0; i < l.Doors.Length; i++)
        {
            bool open = (_doors >> i & 1) != 0;
            Add(map, l.Doors[i].At, open ? MapIcon.Open : MapIcon.Lock, MapGroup.Locks, 34f, open || me.HasKey(l.Doors[i].Key) ? MapLooks.Green : MapLooks.Red, Door | i, open ? "Open door" : "Locked door");
        }
        if (l.Lever is { } lever) Add(map, lever, MapIcon.Winch, MapGroup.Exits, 34f, run.LeverRuns(tick) ? MapLooks.Green : MapLooks.Amber, Lever, "Winch");
        Ways(map, feet, tick);
        Tasks(map);
    }

    RaidSpot Spot(int container, int poses)
    {
        var s = _deep.Layout.Containers[container].Spot;
        return poses <= 1 ? s : new(s.Source, s.Place, s.Floor, s.Locked, s.Chance / poses, s.Room);
    }

    static void Add(MapScreen map, Vector3 world, MapIcon icon, MapGroup group, float size, uint tint, int about, string name)
    {
        var at = Here(world);
        map.Marks.Add(new() { X = at.X, Z = at.Z, Size = size, Tint = tint, Icon = icon, Group = group, Floor = (byte)map.Chart.FloorAt(at.Y + 0.5f), About = about, Name = name });
    }

    void Ways(MapScreen map, Vector3 feet, int tick)
    {
        ref readonly var me = ref _deep.Goods;
        ref readonly var state = ref _deep.Run;
        float run = state.Run(tick);
        var exits = _deep.Layout.Exits;
        for (int i = 0; i < exits.Length; i++)
        {
            var e = exits[i];
            string say;
            int shut = 0;
            var luck = me.Inside && me.KnowsExit(i) ? me.IsExitOpen(i) ? ExitLuck.Open : ExitLuck.Shut : e.Chance >= 1f ? ExitLuck.Open : ExitLuck.Unknown;
            var icon = e.Windows.Length > 0 ? MapIcon.Boat : e.NeedsLever ? MapIcon.Lift : MapIcon.Exit;
            if (e.Side != RaidSide.Any && me.Side != RaidSide.Any && e.Side != me.Side) { shut = 2; say = e.Side == RaidSide.Sea ? "Only if you came in from the sea" : "Only if you came in from the church"; }
            else if (e.NoPack && me.WearsPack) { shut = 1; say = MapLooks.Way(luck, "Not with a pack on", ref shut); }
            else if (e.NeedsLever && !state.LeverRuns(tick)) { shut = 1; say = MapLooks.Way(luck, "Start the winch first", ref shut); }
            else if (e.Windows.Length > 0) say = MapLooks.Boat(luck, _from[i], _stays[i], run, out shut);
            else say = MapLooks.Way(luck, null, ref shut);
            float far = Vector3.Distance(e.At, feet);
            if (shut == 0 && e.Windows.Length > 0 && Leaves(e, run) < far / Pace) shut = 1;       // it will be gone
            var at = Here(e.At);
            int floor = map.Chart.FloorAt(at.Y + 0.5f), metres = MapLooks.Metres(far);
            _order[i] = (shut * 10000f + far, i);
            map.Marks.Add(MapLooks.Exit(icon, shut, at.X, at.Z, floor, Exit | i, e.Name));
            // words only when they are others than before
            if (_exits[i].Name != null && _said[i] == (shut, metres, say)) continue;
            _said[i] = (shut, metres, say);
            _exits[i] = new() { Name = e.Name, State = shut == 2 ? say : $"{say}, {metres} m", Shut = shut, X = at.X, Z = at.Z, Floor = floor, Icon = icon, Note = luck == ExitLuck.Unknown && shut < 2 ? _notes[i] : null };
        }
        // nearest first, but a list that changes places under the pointer is no use
        if (_sorted != tick / 120) { _sorted = tick / 120; Array.Sort(_order); for (int i = 0; i < _order.Length; i++) _place[i] = _order[i].i; }
        for (int i = 0; i < _list.Length; i++) _list[i] = _exits[_place[i]];
        map.SetExits(_list, _list.Length);
    }
    readonly int[] _place = new int[64];

    static float Leaves(RaidExit e, float run)
    {
        foreach (var (from, stays) in e.Windows) if (run >= from && run < from + stays) return from + stays - run;
        return 0f;
    }

    void Tasks(MapScreen map)
    {
        ref readonly var log = ref _deep.Goods.Tasks;
        if (!_read || !Same(in _tasks, in log))
        {
            (_read, _tasks) = (true, log);
            _goals.Clear();
            foreach (var t in TaskCatalog.All)
                for (int g = 0; g < t.Goals.Length; g++)
                {
                    var goal = t.Goals[g];
                    if (log.Get(t.Id) != TaskStatus.Active || !TaskRules.Wants(in log, t, g) || goal.Where == null || goal.Kind == TaskKind.Survive) continue;
                    int k = _goals.FindIndex(r => r.room == goal.Where), room = Array.FindIndex(_deep.Layout.Rooms, r => r.Name == goal.Where);
                    if (k >= 0) _goals[k] = (goal.Where, _goals[k].at, _goals[k].text + "\n" + goal.Text);
                    else if (room >= 0 && _deep.Layout.Rooms[room].Boxes is [var (lo, hi), ..]) _goals.Add((goal.Where, ((lo + hi) / 2f) with { Y = lo.Y }, goal.Text));
                }
        }
        for (int i = 0; i < _goals.Count; i++) Add(map, _goals[i].at, MapIcon.Quest, MapGroup.Quests, 32f, MapLooks.Gold, Goal | i, _goals[i].room);
    }

    static bool Same(in TaskLog a, in TaskLog b) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<TaskLog>(in a)).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<TaskLog>(in b)));

    public void Tell(MapTip tip, int kind, int n)
    {
        switch (kind)
        {
            case Container:
                var room = _deep.Layout.Containers[n].Spot.Room;
                var spot = Spot(n, room >= 0 && _seen[room] ? 1 : _deep.Layout.Containers[n].Poses.Length);
                MapLooks.TellLoot(tip, in spot, _deep.Goods.SeenEmpty[n]);
                break;
            case Door:
                ushort key = _deep.Layout.Doors[n].Key;
                bool open = (_doors >> n & 1) != 0;
                tip.Kind = open ? "Unlocked this run" : _deep.Goods.HasKey(key) ? "You carry its key" : "Locked";
                if (open) break;
                tip.Text = ItemCatalog.Get(key).Name + " opens it, once.";
                tip.Note = "Keys lie in unlocked containers, somewhere else every run.";
                break;
            case Exit: (tip.Kind, tip.Text, tip.Note) = ("Way out", _exits[n].State ?? "", _exits[n].Note ?? ""); break;
            case Lever: (tip.Kind, tip.Text) = ("Machine", "The lift works only while it runs. Starting it is heard everywhere."); break;
            case Goal when n < _goals.Count: (tip.Kind, tip.Text) = ("Task", _goals[n].text); break;
        }
    }
}
