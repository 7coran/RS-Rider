using System.Numerics;
using System.Text.Json;

namespace Rider.Game;

/// <summary>A place on the roads where something can be done.</summary>
public sealed record Spot(string Id, string Kind, string What, Vector3 At, float Reach, string Say);

/// <summary>One road, as a smooth line of points about a metre apart.</summary>
public sealed class Road(int from, int to, float wide, Vector3[] points, float[]? left = null, float[]? right = null, int[][]? eye = null)
{
    public readonly int From = from, To = to; public readonly float Wide = wide; public readonly Vector3[] Points = points;
    readonly float[] _along = Along(points);
    static float[] Along(Vector3[] p) { var a = new float[p.Length]; for (int i = 1; i < p.Length; i++) a[i] = a[i - 1] + Vector3.Distance(p[i - 1], p[i]); return a; }
    public float Length => _along[^1];
    public (Vector3 At, Vector3 Ahead) Where(float along)
    {
        along = Math.Clamp(along, 0, Length);
        int i = Array.BinarySearch(_along, along);
        if (i < 0) i = ~i;
        i = Math.Clamp(i, 1, Points.Length - 1);
        float part = (along - _along[i - 1]) / MathF.Max(_along[i] - _along[i - 1], 1e-4f);
        return (Vector3.Lerp(Points[i - 1], Points[i], part), Vector3.Normalize(Points[i] - Points[i - 1]));
    }
    readonly float[]? _left = left, _right = right;
    /// <summary>Which of the eyes behind the rider (<see cref="Follow.Eyes"/>) sees them without leaves in front there; the road file knows, 0 is the usual one.</summary>
    public int Eye(float along, bool forward)
    {
        if (eye == null) return 0; int i = 0; while (i < _along.Length - 1 && _along[i + 1] < along) i++;
        if (i < _along.Length - 1 && along - _along[i] > _along[i + 1] - along) i++;
        return forward ? eye[0][i] : eye[1][i];
    }
    /// <summary>Metres to the left and to the right of the middle in which one can ride there, looking forwards.</summary>
    public (float Left, float Right) Room(float along)
    {
        if (_left == null || _right == null) { float half = MathF.Max(0, Wide / 2 - 0.6f); return (half, half); }
        along = Math.Clamp(along, 0, Length); int i = Array.BinarySearch(_along, along); if (i < 0) i = ~i; i = Math.Clamp(i, 1, _along.Length - 1);
        float part = (along - _along[i - 1]) / MathF.Max(_along[i] - _along[i - 1], 1e-4f); return (_left[i - 1] + (_left[i] - _left[i - 1]) * part, _right[i - 1] + (_right[i] - _right[i - 1]) * part);
    }
    /// <summary>How steep it is forwards, over the length of a few bikes: single stones and steps are not for the legs.</summary>
    public float Slope(float along)
    {
        float from = MathF.Max(0, along - Even), to = MathF.Min(Length, along + Even), up = Where(to).At.Y - Where(from).At.Y, far = to - from;
        return Rise(up, far);
    }
    const float Even = 6; /// <summary>Metres to both sides over which legs feel a hill: every hump of a rough road would shake a trainer.</summary>
    public const float Few = 12;
    /// <summary>Rise over run, from metres up and metres of way.</summary>
    public static float Rise(float up, float far) => up / MathF.Sqrt(MathF.Max(far * far - up * up, 0.04f));
}

/// <summary>
/// Where one can ride: roads between places, and what waits at them. Content/world/NAME.world.json, made for one level. The rules know
/// spots only by what they are, so another map needs another file and nothing else.
/// </summary>
public sealed class Roads
{
    public readonly string Name; public readonly string[] Nodes, Signs; public readonly Vector3[] At; public readonly Road[] All; public readonly Spot[] Spots; public readonly int Start;
    readonly float _wildFrom, _wildStep; public float WildFrom => _wildFrom;
    /// <summary>The routes of this map lie beside it: NAME.routes to NAME.world.json.</summary>
    public readonly string RouteFile;

    public Roads(string file)
    {
        RouteFile = (file.EndsWith(".world.json") ? file[..^".world.json".Length] : Path.ChangeExtension(file, null)) + ".routes";
        using var text = JsonDocument.Parse(File.ReadAllText(file));
        var w = text.RootElement;
        Name = w.GetProperty("name").GetString()!;
        var nodes = w.GetProperty("nodes").EnumerateObject().ToArray();
        Nodes = Array.ConvertAll(nodes, n => n.Name); At = Array.ConvertAll(nodes, n => V(n.Value));
        Signs = Array.ConvertAll(Nodes, n => w.TryGetProperty("signs", out var signs) && signs.TryGetProperty(n, out var sign) ? sign.GetString()! : n);
        int Node(JsonElement e, string key) { string n = e.GetProperty(key).GetString()!; int i = Array.IndexOf(Nodes, n); return i >= 0 ? i : throw new InvalidDataException($"{file}: there is no node {n}"); }
        All = [.. w.GetProperty("roads").EnumerateArray().Select(r =>
        {
            int a = Node(r, "from"), b = Node(r, "to");
            Vector3[] via = r.TryGetProperty("via", out var v) ? [.. v.EnumerateArray().Select(V)] : [];
            Vector3[] along = [At[a], .. via, At[b]], points = Smooth(along);
            float[]? Side(string name) => r.TryGetProperty(name, out var free) ? Sides(along, points, [.. free.EnumerateArray().Select(m => m.GetSingle())]) : null;
            return new Road(a, b, r.TryGetProperty("wide", out var wide) ? wide.GetSingle() : 5, points, Side("left"), Side("right"), r.TryGetProperty("eye", out var eye) ? Eyes(along, [.. eye.EnumerateArray().Select(e => e.EnumerateArray().Select(x => x.GetInt32()).ToArray())]) : null);
        })];
        Spots = [.. w.GetProperty("spots").EnumerateArray().Select(s => new Spot(s.GetProperty("id").GetString()!, s.GetProperty("kind").GetString()!, s.TryGetProperty("what", out var what) ? what.GetString()! : "",
            s.TryGetProperty("at", out var at) ? V(at) : At[Node(s, "node")], s.TryGetProperty("reach", out var reach) ? reach.GetSingle() : 12, s.GetProperty("say").GetString()!))];
        string more = RouteFile[..^".routes".Length] + ".spots";
        if (File.Exists(more)) Spots = [.. Spots, .. More(more)];
        Start = Node(w, "start");
        var wild = w.GetProperty("wild"); (_wildFrom, _wildStep) = (wild.GetProperty("from").GetSingle(), wild.GetProperty("step").GetSingle());
        foreach (int i in Enumerable.Range(0, Nodes.Length)) if (!All.Any(r => r.From == i || r.To == i)) throw new InvalidDataException($"{file}: no road leads to {Nodes[i]}");
    }
    /// <summary>What is really worked at, where a spot is only the piece of road beside it.</summary>
    public readonly List<Vector3> Looks = [];
    /// <summary>NAME.spots beside the map: "look what x z", or a line for each spot, "kind what where reach Say"; where is a node, or @ and somebody of the map.</summary>
    IEnumerable<Spot> More(string file)
    {
        int n = 0;
        foreach (string line in File.ReadLines(file))
        {
            n++; if (line.Length == 0 || line[0] == '#') continue;
            if (line.Split(' ') is ["look", _, var x, var z]) { Looks.Add(new(float.Parse(x), 0, float.Parse(z))); continue; }
            var p = line.Split(' ', 5); if (p.Length < 5) throw new InvalidDataException($"{file}, line {n}: kind what where reach Say");
            Vector3 at;
            if (p[2][0] == '@') at = (Spots.FirstOrDefault(s => s.Kind == "talk" && s.What == p[2][1..]) ?? throw new InvalidDataException($"{file}, line {n}: nobody is called {p[2][1..]}")).At;
            else at = Array.IndexOf(Nodes, p[2]) is >= 0 and var node ? At[node] : throw new InvalidDataException($"{file}, line {n}: there is no node {p[2]}");
            yield return new($"{p[0]}_{p[1]}_{p[2].TrimStart('@')}", p[0], p[1], at, float.Parse(p[3]), p[4]);
        }
    }

    public int Nearest(Vector3 at) { int best = 0; for (int i = 1; i < At.Length; i++) if (Vector3.DistanceSquared(At[i], at) < Vector3.DistanceSquared(At[best], at)) best = i; return best; }

    /// <summary>The road that passes closest, and how far along it.</summary>
    public (int Road, float Along) On(Vector3 at)
    {
        (int, float) best = (0, 0); float near = float.MaxValue;
        for (int i = 0; i < All.Length; i++)
            for (float a = 0; a <= All[i].Length; a++)
                if (Vector3.DistanceSquared(All[i].Where(a).At, at) is var d && d < near) (best, near) = ((i, a), d);
        return best;
    }

    /// <summary>Metres by road from every node to this one.</summary>
    public float[] Far(int to) { var far = new float[At.Length]; Array.Fill(far, float.MaxValue); far[to] = 0; return Spread(far); }
    /// <summary>Metres by road from every node to a place on one.</summary>
    public float[] Far(int road, float along)
    {
        var far = new float[At.Length]; Array.Fill(far, float.MaxValue);
        far[All[road].To] = All[road].Length - along; far[All[road].From] = MathF.Min(far[All[road].From], along);
        return Spread(far);
    }
    float[] Spread(float[] far)
    {
        for (bool any = true; any;)
        {
            any = false;
            foreach (var r in All)
                foreach (var (a, b) in new[] { (r.From, r.To), (r.To, r.From) })
                    if (far[b] < float.MaxValue && far[b] + r.Length < far[a] - 0.01f) { far[a] = far[b] + r.Length; any = true; }
        }
        return far;
    }

    static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());

    /// <summary>How deep in the Wilderness, 0 for not at all.</summary>
    public int Depth(Vector3 at) => at.Z < _wildFrom ? 0 : Math.Min(56, 1 + (int)((at.Z - _wildFrom) / _wildStep));

    public bool Wild(Vector3 at) => at.Z >= _wildFrom;

    static Vector3[] Smooth(Vector3[] p)
    {
        var all = new List<Vector3>();
        for (int i = 0; i + 1 < p.Length; i++)
        {
            Vector3 b = p[i], c = p[i + 1], a = i > 0 ? p[i - 1] : 2 * b - c, d = i + 2 < p.Length ? p[i + 2] : 2 * c - b;
            int n = Steps(b, c);
            for (int k = 0; k < n; k++) all.Add(Between(a, b, c, d, k / (float)n));
        }
        all.Add(p[^1]);
        return [.. all];
    }
    static int Steps(Vector3 b, Vector3 c) => Math.Max(1, (int)Vector3.Distance(b, c));
    /// <summary>The free metres to one side, for every smoothed point: less the rider's own half, and closing in gently before a narrow place.</summary>
    static float[] Sides(Vector3[] along, Vector3[] points, float[] free)
    {
        if (free.Length != along.Length) throw new InvalidDataException($"A road with {along.Length} points has room written for {free.Length}");
        var all = new List<float>();
        for (int i = 0; i + 1 < along.Length; i++) { int n = Steps(along[i], along[i + 1]); for (int k = 0; k < n; k++) all.Add(free[i] + (free[i + 1] - free[i]) * k / n); }
        all.Add(free[^1]); float[] room = [.. all.Select(m => MathF.Max(0, m - Half))];
        for (int i = 1; i < room.Length; i++) room[i] = MathF.Min(room[i], room[i - 1] + Closes * Vector3.Distance(points[i - 1], points[i]));
        for (int i = room.Length - 2; i >= 0; i--) room[i] = MathF.Min(room[i], room[i + 1] + Closes * Vector3.Distance(points[i + 1], points[i]));
        return room;
    }
    /// <summary>The eye for every smoothed point, forwards and backwards, both in the order of the points; the file counts the second from the far end.</summary>
    static int[][] Eyes(Vector3[] along, int[][] of)
    {
        int[] One(int[] raw) { var all = new List<int>(); for (int i = 0; i + 1 < along.Length; i++) { int n = Steps(along[i], along[i + 1]); for (int k = 0; k < n; k++) all.Add(raw[k * 2 < n ? i : i + 1]); } all.Add(raw[^1]); return [.. all]; }
        return [One(of[0]), One([.. of[1].Reverse()])];
    }
    /// <summary>Half a rider's width, and metres of room lost or won with every metre ridden at most.</summary>
    const float Half = 0.4f, Closes = 0.3f;
    static Vector3 Between(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
}

/// <summary>One turn that can be taken at the next junction.</summary>
public readonly record struct Turn(int Road, bool Forward, float Angle);

/// <summary>
/// Somebody on the roads. The bike holds the road by itself; steering moves it across the road, and at a junction a hand to the left or right takes that way.
/// Nobody who is out of breath has to steer to stay out of a wall.
/// </summary>
public sealed partial class Riding
{
    readonly Roads _roads;
    public int Road; public float Along; public bool Forward = true;
    /// <summary>Metres to the right of the middle.</summary>
    public float Across;
    public Vector3 At, Ahead; public float Slope, Lean;
    float _yaw; bool _first = true; readonly Course _line;
    /// <summary>How sharply the way bends to the right here, radians a metre.</summary>
    public float Bend => _line.Bend;
    public float Yaw => _yaw;
    /// <summary>The way that will be taken at the junction ahead.</summary>
    public Turn Next; public float ToNext;
    Turn? _picked; int _side, _spent; float _pace, _sway;
    /// <summary>Metres before a junction from which on it can be chosen, some six seconds of riding: enough to read the signs, lean and see what it did.</summary>
    public float Within { get; private set; } = 45; const float Ahead1 = 6;
    /// <summary>A hand has chosen the way at the junction ahead.</summary>
    public bool Picked => _picked != null;
    /// <summary>-1 or 1 for a moment when a hand asked for a road on a side that has none.</summary>
    public int NoRoad { get; private set; }
    /// <summary>A lean this far over chooses, and one this small is none any more. Bodies before a camera come in gently, and what they show has already been thought over.</summary>
    const float Leant = 0.27f, Upright = 0.14f, Again = 1.3f;
    static bool Same(Turn a, Turn b) => a.Road == b.Road && a.Forward == b.Forward;
    /// <summary>One lean is one sign further to that side, and held it goes on to the next: what is lit is what will be ridden. It counts from the moment the junction is near, also when it began before.</summary>
    void Choose(Turn[] ways, Turn led, float steer, float dt, bool busy)
    {
        int side = MathF.Abs(steer) > (_side == 0 ? Leant : Upright) ? Math.Sign(steer) : 0; bool fresh = side != _side; _side = side; if (side == 0 || side != _spent) _spent = 0; if (fresh) NoRoad = 0;
        // what it did elsewhere says nothing about roads, not even while it comes back
        if (busy) { (_spent, _held, NoRoad) = (side, 0, 0); return; }
        // slowing down makes the stretch shorter; a road chosen before stays chosen
        if (ToNext > Within) { _held = 0; return; }
        if (side == 0) { _held = 0; return; }
        if (_spent != 0) return;
        // on a route everybody swerves, so there it takes a moment longer to leave it
        bool first = _picked == null, route = first && Planned != null; if (route && side == Lure) { _held = 0; return; }
        if (fresh) _held = 0; float was = _held; _held += dt; if (route ? _held < Held : was > 0 && _held < Again) return; if (was > 0) _held = 1e-3f;
        int at = Array.FindIndex(ways, w => Same(w, _picked ?? led)), to = at + side;
        if (to < 0 || to >= ways.Length || ways.Length == 1) { if (first) NoRoad = side; if (first && Planned == null && ways.Length > 1) _picked = ways[at]; return; }
        (_picked, NoRoad) = (ways[to], 0);
    }
    /// <summary>The same with a click on its sign.</summary>
    public void Pick(Turn way) { if (Ways().Any(w => Same(w, way))) _picked = way; }
    /// <summary>Metres by road to where the rider wants to go (<see cref="Roads.Far"/>), or null. Junctions then take the short way unless a hand says otherwise.</summary>
    public float[]? Goal { get => _goal; set => (_goal, _stop, _led) = (value, null, null); }
    float[]? _goal; Vector3? _led; (int Road, float Along)? _stop;
    /// <summary>Leads to a place on the way, not only to a junction.</summary>
    public void Lead(Vector3? to) { if (to is not { } at) { Goal = null; return; } if (_led == at) return; var (road, along) = _roads.On(at); Goal = _roads.Far(road, along); (_stop, _led) = ((road, along), at); }
    /// <summary>Metres to the goal without turning round.</summary>
    public float GoalFar => _stop is { } s && s.Road == Road && (Forward ? s.Along - Along : Along - s.Along) is >= 0 and var d ? d : Goal![Node] + (Forward ? _roads.All[Road].Length - Along : Along);
    /// <summary>The turn a route takes next, or null. It stands unless a hand is held to one side for a while just before the junction, so that swerving along the way never leaves it.</summary>
    public Turn? Planned;
    /// <summary>Which way to take when nobody leads and no hand is at the bars, instead of the straightest.</summary>
    public Turn? Drift;
    /// <summary>The rider takes the turns: without a hand it goes straight on, and the way to the goal is only shown (<see cref="Best"/>).</summary>
    public bool Own;
    /// <summary>The way at the junction ahead that is the shortest to the goal, or null.</summary>
    public Turn? Best { get; private set; }
    /// <summary>Junctions in a row at which it wasn't taken, by nobody's choice.</summary>
    public int Missed;
    /// <summary>How quickly a hand moves the rider across the road, 1 as meant.</summary>
    public float Swing = 1;
    /// <summary>A hand took another way than the one that leads to the goal. Whoever wants to know puts it back.</summary>
    public bool Strayed;
    /// <summary>Metres before a junction in which a hand is listened to on a route, at the least, and the seconds it has to be held for.</summary>
    public const float Choosing = 18, Choosing1 = 30, Held = 0.9f;
    float _held;
    /// <summary>Metres to the right of the middle where the bike rides by itself, if there is room.</summary>
    public const float Mine = 1.1f;
    /// <summary>-1 or 1 when something worth steering for lies on that side just ahead: a hand that way is after it, and doesn't mean to leave the route.</summary>
    public int Lure;
    /// <summary>How far a hand has gone in leaving the route, 0 to 1.</summary>
    public float Leaving => Planned == null || _picked != null ? 0 : MathF.Min(1, _held / Held);
    public int Node => Forward ? _roads.All[Road].To : _roads.All[Road].From;
    /// <summary>What stands on the sign of a way: where it comes out, or behind a plain fork the nearest place that has a name.</summary>
    public string Sign(Turn t) => _signs.TryGetValue((t.Road, t.Forward), out var known) ? known : _signs[(t.Road, t.Forward)] = Read(t);
    readonly Dictionary<(int, bool), string> _signs = [];
    string Read(Turn t)
    {
        int at = Beyond(t); if (_roads.Signs[at] != "Fork") return _roads.Signs[at];
        var far = new PriorityQueue<int, float>(); var been = new HashSet<int> { t.Forward ? _roads.All[t.Road].From : _roads.All[t.Road].To }; far.Enqueue(at, 0);
        while (far.TryDequeue(out int n, out float d)) { if (!been.Add(n)) continue; if (_roads.Signs[n] != "Fork") return _roads.Signs[n]; foreach (var r in _roads.All) if (r.From == n) far.Enqueue(r.To, d + r.Length); else if (r.To == n) far.Enqueue(r.From, d + r.Length); }
        return "Side road";
    }
    public int Beyond(Turn t) => t.Forward ? _roads.All[t.Road].To : _roads.All[t.Road].From;
    float Left(Turn t) => _stop is { } s && s.Road == t.Road ? t.Forward ? s.Along : _roads.All[t.Road].Length - s.Along : Goal![Beyond(t)] + _roads.All[t.Road].Length;
    /// <summary>The goal lies behind: turning round now is clearly shorter.</summary>
    public bool GoalBehind
    {
        get
        {
            if (Goal == null) return false;
            var r = _roads.All[Road]; float back = Forward ? Along : r.Length - Along;
            float behind = _stop is { } s && s.Road == Road && (Forward ? Along - s.Along : s.Along - Along) is > 0 and var d ? d : Goal[Forward ? r.From : r.To] + back;
            return behind + 25 < GoalFar;
        }
    }

    public Riding(Roads roads, int node)
    {
        _roads = roads; _line = new(roads);
        Road = Array.FindIndex(roads.All, r => r.From == node || r.To == node);
        Forward = roads.All[Road].From == node;
        Along = Forward ? 0 : roads.All[Road].Length;
        Move(0, 0, 0.05f);
    }

    public Turn[] Ways()
    {
        var r = _roads.All[Road]; int node = Forward ? r.To : r.From;
        var (_, way) = r.Where(Forward ? r.Length : 0); if (!Forward) way = -way;
        var all = new List<Turn>();
        for (int i = 0; i < _roads.All.Length; i++)
        {
            if (i == Road) continue;
            var o = _roads.All[i];
            if (o.From == node) all.Add(new(i, true, Angle(way, o.Where(0).Ahead)));
            if (o.To == node) all.Add(new(i, false, Angle(way, -o.Where(o.Length).Ahead)));
        }
        all.Sort((a, b) => a.Angle.CompareTo(b.Angle));
        return all.Count > 0 ? [.. all] : [new(Road, !Forward, 180)];
    }
    /// <summary>There is something to choose at the junction ahead.</summary>
    public bool Forks { get { int n = Node, k = 0; foreach (var r in _roads.All) k += (r.From == n ? 1 : 0) + (r.To == n ? 1 : 0); return k > 2; } }
    /// <summary>Degrees to the right.</summary>
    static float Angle(Vector3 a, Vector3 b) => MathF.Atan2(a.Z * b.X - a.X * b.Z, a.X * b.X + a.Z * b.Z) * 180 / MathF.PI;

    /// <summary>Somewhere else at once, at a junction.</summary>
    public void Put(int node) { Road = Array.FindIndex(_roads.All, r => r.From == node || r.To == node); Forward = _roads.All[Road].From == node; Along = Forward ? 0 : _roads.All[Road].Length; (Across, Called, _picked, _held, _spent, _first, _came) = (0, null, null, 0, _side, true, null); Move(0, 0, 0.05f); }
    /// <summary>On a road, some metres from where one enters it.</summary>
    public void Put(int road, bool forward, float along) { (Road, Forward) = (road, forward); Along = forward ? along : _roads.All[road].Length - along; (Across, Called, _picked, _held, _spent, _first, _came) = (0, null, null, 0, _side, true, null); Move(0, 0, 0.05f); }
    /// <summary>Turned round just behind a corner that was missed: there is no time to choose at it once more, so it is taken towards the goal.</summary>
    bool _back;
    /// <summary>How far the bike is turned round on the spot already, -1 to 1, to the side of the sign. It only shows: <see cref="Around"/> does it.</summary>
    public float Rounds { set => _line.Rounds = value; }
    /// <summary>Back the way one came, in a bow over to the other side of the road.</summary>
    public void Around() { _came = null; Forward = !Forward; _back = (Forward ? _roads.All[Road].Length - Along : Along) < 20; (Called, _picked, _held, _spent) = (null, null, 0, _side); }

    Turn Led(Turn[] ways) => Planned is { } plan && Array.FindIndex(ways, w => Same(w, plan)) is >= 0 and var there ? ways[there] : Best is { } best && (!Own || _back) ? best : Drift is { } free && Array.FindIndex(ways, w => Same(w, free)) is >= 0 and var on ? ways[on] : ways.MinBy(w => MathF.Abs(w.Angle));

    /// <summary>The place across the road that company leaves the rider, or null: then the hand and the habit of keeping right decide.</summary>
    public float? Seat;
    /// <param name="steer">-1 to 1.</param><param name="busy">What the hand does while it answers a question, goes through a window or gets out of the way of a blow: it chooses no road then.</param>
    public void Move(float metres, float steer, float dt, float? busy = null)
    {
        Stray = false; var ways = Ways();
        var road = _roads.All[Road];
        ToNext = Forward ? road.Length - Along : Along;
        _pace += (metres / MathF.Max(dt, 1e-3f) - _pace) * (1 - MathF.Exp(-dt * 3)); Within = Planned == null ? Math.Clamp(_pace * Ahead1, 45, 85) : Math.Clamp(_pace * 3.2f, Choosing, Choosing1);
        Best = Goal == null || Planned != null ? null : ways.MinBy(Left);
        // straight on or towards the goal, unless a hand says otherwise
        var led = Led(ways);
        if (_picked is { } old && !ways.Any(w => Same(w, old))) _picked = null;
        Choose(ways, led, busy ?? steer, dt, busy != null); Next = _picked ?? led;
        Along += Forward ? metres : -metres;
        float over = Forward ? Along - road.Length : -Along;
        if (over >= 0)
        {
            if (!Own && _picked != null && Goal != null && Planned == null && !Same(Next, ways.MinBy(Left))) Strayed = true;
            if (_picked != null) Called = null;
            Missed = !Own || Best is not { } shown || _picked != null || Same(Next, shown) ? 0 : Missed + 1;
            _came = new(Road, Forward, 0); (Road, Forward) = (Next.Road, Next.Forward);
            road = _roads.All[Road];
            Along = Forward ? over : road.Length - over;
            // a hand still held over from this corner doesn't mean the next one too
            (_picked, _held, _spent, NoRoad, _back) = (null, 0, _side, 0, false); Calls(); var on = Ways(); Best = Goal == null || Planned != null ? null : on.MinBy(Left); Next = _picked ?? Led(on);
        }
        var (left, right) = road.Room(Along); if (!Forward) (left, right) = (right, left);
        // a key is all or nothing, a bike isn't: it comes over softly and stops softly
        _sway += (steer * 3.4f * Swing * MathF.Min(1, metres / MathF.Max(dt, 1e-3f) / 2) - _sway) * (1 - MathF.Exp(-dt * 8));
        float was = Across; Across = Math.Clamp(Across + _sway * dt, -left, right);
        if (Seat is { } seat) Across = was + Math.Clamp((seat - was) * (1 - MathF.Exp(-dt * 8)), -1.8f * dt, 1.8f * dt); else if (MathF.Abs(steer) < 0.1f) Across += (MathF.Min(Mine, right) - Across) * dt * 0.25f;
        if (_first || metres == 0 && dt > 0.04f) _line.Forget();
        _line.Step(new(Road, Forward), new(Next.Road, Next.Forward), Forward ? Along : road.Length - Along, Across, steer, metres, dt);
        // it follows a little late, so it looks as much ahead
        if (_first) (Slope, _slopes) = (Rise(0), 0); else Course.Settle(ref Slope, ref _slopes, Rise(dt > 1e-5f ? metres / dt * 0.3f : 0), 0.3f, dt); _first = false;
        (At, _yaw, Lean) = (_line.At, _line.Yaw, _line.Lean); Ahead = new(MathF.Sin(_yaw), 0, MathF.Cos(_yaw));
    }

    float _slopes; Turn? _came;
    /// <summary>How steep the way is so many metres on, over the length of a few bikes and from one road into the next.</summary>
    public float Rise(float on, float few = 6) { var (low, from) = On(on - few); var (high, to) = On(on + few); return Rider.Game.Road.Rise(high - low, to - from); }
    /// <summary>How high the way is there, and how far it could be looked along.</summary>
    (float High, float Metres) On(float metres)
    {
        var road = _roads.All[Road]; float along = (Forward ? Along : road.Length - Along) + metres, over = 0; bool forward = Forward;
        if (along > road.Length) { along -= road.Length; (road, forward) = (_roads.All[Next.Road], Next.Forward); over = MathF.Max(0, along - road.Length); }
        else if (along < 0) { if (_came is { } back) { (road, forward) = (_roads.All[back.Road], back.Forward); along += road.Length; } over = MathF.Min(0, along); }
        return (road.Where(forward ? along : road.Length - along).At.Y, metres - over);
    }

    public Spot? Near() { Spot? best = null; float near = float.MaxValue; foreach (var s in _roads.Spots) { float d = Vector3.Distance(s.At, At); if (d < s.Reach && d < near) (best, near) = (s, d); } return best; }
}
