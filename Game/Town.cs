using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Core;
using Sapien.Engine;
using Sapien.Motion;
using Stream = Sapien.Engine.Stream;

namespace Rider.Game;

/// <summary>
/// A finished level: PACKS/levels/NAME.pack with everything it names, and NAME.level.json beside the packs for who stands where. It loads round the camera.
/// Such a level belongs to whoever paid for it, so it never lies in this repository: the game looks for a folder and rides over <see cref="Land"/> without one.
/// </summary>
sealed class Town : Ground, IDisposable
{
    /// <summary>Half a metre a cell is finer than anything a wheel feels.</summary>
    const float Cell = 0.5f;
    public static readonly Vector3 Sun = new(-0.661f, 0.545f, -0.516f);
    /// <summary>What a body stands up to: walls and trunks above this height over the ground hold a camera back.</summary>
    const float Wall = 1.4f;

    readonly Roads _roads; readonly float[] _ground, _wall; readonly float _x0, _z0, _side; readonly int _nx, _nz; readonly HashSet<(int, int)> _squares;
    public readonly Folk Folk; readonly string _packs, _world; Stream? _stream;

    /// <summary>The folder with a world of this name, or null: as asked for, beside the game, or where the player keeps such things.</summary>
    public static string? Find(string? asked, string world)
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RS Rider");
        foreach (string? dir in new[] { asked, Path.Combine(AppContext.BaseDirectory, "World"), Path.Combine(home, "World") })
            if (dir != null && File.Exists(Path.Combine(dir, "packs", "levels", world + ".pack")) && File.Exists(Path.Combine(dir, world + ".level.json"))) return dir;
        return null;
    }

    public Town(Scene scene, string dir, string world, Roads roads)
    {
        _roads = roads;
        string packs = _packs = Path.Combine(dir, "packs"); _world = world;
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, world + ".level.json")));
        var grounds = text.RootElement.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("kind").GetString() == "ground").Select(i => (Model: i.GetProperty("model").GetString()!, At: V(i.GetProperty("at")))).ToArray();
        // a square stands by its middle
        float side = _side = text.RootElement.GetProperty("square").GetSingle(); _x0 = grounds.Min(g => g.At.X) - side / 2; _z0 = grounds.Min(g => g.At.Z) - side / 2;
        _nx = (int)((grounds.Max(g => g.At.X) + side / 2 - _x0) / Cell) + 1; _nz = (int)((grounds.Max(g => g.At.Z) + side / 2 - _z0) / Cell) + 1;
        _squares = [.. grounds.Select(g => Square(g.At))];
        _ground = new float[_nx * _nz]; _wall = new float[_nx * _nz];
        Array.Fill(_ground, float.NaN); Array.Fill(_wall, float.NegativeInfinity);
        Parallel.ForEach(grounds.GroupBy(g => g.At), square => { foreach (var (model, at) in square) Read(packs, model, at); });
        // where a square is missing its neighbour stands in, turned over: see Again
        Tops = Roofs.Of(world, _ground.Length); int cells = (int)(side / Cell);
        for (int k = 0; k * cells < _nz - 1; k++) for (int i = 1; i * cells < _nx - 1; i++) if (!_squares.Contains((i, k)))
            for (int z = k * cells; z <= (k + 1) * cells; z++) for (int x = i * cells + 1; x <= (i + 1) * cells; x++) { int here = z * _nx + x, there = z * _nx + 2 * i * cells - x; if (float.IsNaN(_ground[here])) _ground[here] = _ground[there]; if (Tops is { } tops && tops[here] < -99) tops[here] = tops[there]; }
        Gates();
        Folk = new(scene, packs, text.RootElement.GetProperty("places"), this);
        static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
    }

    /// <summary>The highest thing over a place: a roof, or the ground.</summary>
    public float Top(float x, float z)
    {
        float ground = Height(x, z); if (Tops == null) return ground; int i = (int)((x - _x0) / Cell + 0.5f), k = (int)((z - _z0) / Cell + 0.5f);
        return i < 0 || k < 0 || i >= _nx || k >= _nz ? ground : MathF.Max(ground, Tops[k * _nx + i]);
    }
    /// <summary>What <see cref="Sapien.Engine.Fine.Over"/> asks: the highest thing (-100: only the sky), metres beside the nearest road, and metres from its middle; both end at 8.</summary>
    public Vector3 Over(float x, float z)
    {
        int i = (int)MathF.Round((x - _x0) / Cell), k = (int)MathF.Round((z - _z0) / Cell); if (i < 0 || k < 0 || i >= _nx || k >= _nz) return new(-100, 8, 8);
        var way = (_ways ??= Beside())[k * _nx + i]; return new(Tops?[k * _nx + i] ?? -100, 8 - way.X, 8 - way.Y);
    }
    Vector2[]? _ways;
    /// <summary>8 less how far each cell is from the edge of the nearest road, and from its middle.</summary>
    Vector2[] Beside()
    {
        const float Far = 5; var ways = new Vector2[_nx * _nz];
        foreach (var road in _roads.All) for (int p = 1; p < road.Points.Length; p++)
        {
            Vector2 a = new(road.Points[p - 1].X, road.Points[p - 1].Z), b = new Vector2(road.Points[p].X, road.Points[p].Z) - a; float half = road.Wide / 2, reach = half + Far, length = MathF.Max(b.LengthSquared(), 1e-6f);
            for (int k = Math.Max(0, (int)((MathF.Min(a.Y, a.Y + b.Y) - reach - _z0) / Cell)); k < _nz && _z0 + k * Cell <= MathF.Max(a.Y, a.Y + b.Y) + reach; k++)
                for (int i = Math.Max(0, (int)((MathF.Min(a.X, a.X + b.X) - reach - _x0) / Cell)); i < _nx && _x0 + i * Cell <= MathF.Max(a.X, a.X + b.X) + reach; i++)
                {
                    var at = new Vector2(_x0 + i * Cell, _z0 + k * Cell) - a; float far = Vector2.Distance(at, b * Math.Clamp(Vector2.Dot(at, b) / length, 0, 1));
                    ref var way = ref ways[k * _nx + i]; if (8 - far + half > way.X) way = new(8 - far + half, MathF.Max(8 - far, 0));
                }
        }
        return ways;
    }
    /// <summary>For each cell of the ground (<see cref="Roofs"/>); null without the file.</summary>
    public float[]? Tops { get; private set; }

    /// <summary>Where the water ends and what lies under it (<see cref="Game.Shore"/>); null without the file.</summary>
    public (Vector2[] Bank, uint[] Bed)? Shore => Game.Shore.Of(_world, _nx, _nz);

    Mist? _mist;
    /// <summary>Where mist gathers and fireflies fly.</summary>
    public Mist Mist => _mist ??= new(_ground, Tops, Waters(), _nx, _nz, Cell, new(_x0, _z0), _roads, Height);
    /// <summary>How high the water stands over each cell of the ground; far below everything where there is none.</summary>
    float[] Waters()
    {
        var all = new float[_nx * _nz]; Array.Fill(all, float.NegativeInfinity);
        if (Shore is { } shore) for (int z = 0; z < _nz; z++) for (int x = 0; x < _nx; x++) if (shore.Bank[z * 2 * (_nx * 2 - 1) + x * 2] is { X: > 0 } b) all[z * _nx + x] = b.Y;
        return all;
    }

    /// <summary>The corners of the ground, x and z.</summary>
    public (Vector2 Lo, Vector2 Hi) Edges => (new(_x0, _z0), new(_x0 + (_nx - 1) * Cell, _z0 + (_nz - 1) * Cell));
    /// <summary>Everything of our own is in the scene: from here the level comes round the camera.</summary>
    /// <summary>The whole level at its finest is 2.9 GB. A card with 8 GB holds that, now that no ray trees lie beside it; a smaller one makes do with coarser shapes far off.</summary>
    static long Roomy(Gpu gpu) => (gpu.Whole >= 7L << 30 ? 3200L : gpu.Whole >= 5L << 30 ? 2048 : gpu.Whole >= 7L << 29 ? 1536 : 1024) << 20;
    public void Open(Gpu gpu, Scene scene) { Lawn.Sow(scene, _world, new(_x0, _z0), _nx, _nz, _ground, Tops, _roads); scene.Stream = _stream = new(gpu, scene, _packs, [new("levels/" + _world), new("levels/" + _world, Again: Again)], Roomy(gpu)); scene.SunReach = 600; }

    // ---- beyond the edges

    /// <summary>
    /// The level ends as if cut off, so beyond each edge it stands again, turned over as in a mirror: ground, water and trees meet without a gap, and it takes no memory of its own. The further out, the coarser, but for the ground, whose squares would no longer meet.
    /// The first turn lies as flat as the level; the next two lean outwards, a rising valley side that hides where it all ends. x: how wide a turn is; y, z, w: how steep the three are.
    /// </summary>
    public Vector4 Beyond => new(_side, 0, 0.12f, 0.35f);
    /// <summary>To see what the land beyond the edges costs.</summary>
    public bool Wider { set => _stream?.ShowLevel(1, value); }

    (int, int) Square(Vector3 at) => ((int)Math.Clamp((at.X - _x0) / _side, 0, (_nx - 1) * Cell / _side - 1), (int)Math.Clamp((at.Z - _z0) / _side, 0, (_nz - 1) * Cell / _side - 1));

    /// <summary>One way across, in the turn'th square before the first edge (below 0) or after the last (from `count` on): the square it repeats, which way round and moved how far, and how it rises with the place there.</summary>
    static (int Of, float Hand, float Move, float Rise, float Up) Turn(int turn, int count, float edge, float side, Vector4 beyond)
    {
        if (turn >= 0 && turn < count) return (turn, 1, 0, 0, 0);
        bool low = turn < 0; int n = low ? -turn : turn - count + 1; float e = low ? edge : edge + count * side, s = low ? -1 : 1, up = 0; for (int i = 1; i < n; i++) up += beyond[i] * side;
        // q: metres into this square, away from the level
        bool over = n % 2 == 1; float steep = beyond[n];
        return over ? (low ? 0 : count - 1, -1, 2 * e + s * side * (n - 1), -s * steep, up + s * steep * e) : (low ? 0 : count - 1, 1, s * side * n, s * steep, up + steep * (side - s * e));
    }

    static int Out(int turn, int count) => Math.Max(-turn, turn - count + 1);

    IEnumerable<(Pose, float)> Again(string? kind, Vector3 middle)
    {
        var at = Square(middle); int nx = (int)((_nx - 1) * Cell / _side), nz = (int)((_nz - 1) * Cell / _side); var beyond = Beyond;
        for (int k = -3; k < nz + 3; k++) for (int i = -3; i < nx + 3; i++)
        {
            var x = Turn(i, nx, _x0, _side, beyond); var z = Turn(k, nz, _z0, _side, beyond); bool there = _squares.Contains((x.Of, z.Of));
            if (at != (there ? x.Of : x.Of - 1, z.Of) || there && i == x.Of && k == z.Of || kind == "water" && (x.Rise != 0 || z.Rise != 0)) continue;
            Pose by = new(new(x.Hand, x.Rise, 0), Vector3.UnitY, new(0, z.Rise, z.Hand), new(x.Move, x.Up + z.Up, z.Move));
            yield return (there ? by : by.Then(new(-Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new(2 * (_x0 + x.Of * _side), 0, 0))), Math.Max(Out(i, nx), Out(k, nz)) switch { 0 => 1, _ when kind == "ground" => 0.2f, 1 => 1.5f, 2 => 3, _ => 5 });
        }
    }

    /// <summary>Doors and gates are solid in the level, though the roads lead through them: they hold no camera back.</summary>
    void Gates()
    {
        foreach (var road in _roads.All) for (float along = 0; along <= road.Length; along += 0.25f)
        {
            var (at, ahead) = road.Where(along); var (left, right) = road.Room(along); var side = Vector3.Normalize(new Vector3(ahead.Z, 0, -ahead.X));
            for (float off = -MathF.Min(left, 2); off <= MathF.Min(right, 2) + 0.01f; off += 0.25f) { var p = at + side * off; int x = (int)((p.X - _x0) / Cell + 0.5f), z = (int)((p.Z - _z0) / Cell + 0.5f); if (x >= 0 && z >= 0 && x < _nx && z < _nz) _wall[z * _nx + x] = float.NegativeInfinity; }
        }
    }

    void Read(string packs, string name, Vector3 at)
    {
        using var pack = Pack.Open($"{packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
        var model = new Model(pack);
        foreach (var (note, solid) in model.About.Solids.Zip(model.Solids()))
        {
            bool earth = note.Material == "earth"; var into = earth ? _ground : _wall;
            for (int t = 0; t + 2 < solid.Triangles.Length; t += 3) Fill(into, solid.At[solid.Triangles[t]] + at, solid.At[solid.Triangles[t + 1]] + at, solid.At[solid.Triangles[t + 2]] + at);
        }
    }

    /// <summary>The highest of everything over each cell's corner.</summary>
    void Fill(float[] into, Vector3 a, Vector3 b, Vector3 c)
    {
        float det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(det) < 1e-6f) return;
        int x0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, MathF.Min(b.X, c.X)) - _x0) / Cell - 0.01f)), x1 = Math.Min(_nx - 1, (int)((MathF.Max(a.X, MathF.Max(b.X, c.X)) - _x0) / Cell + 0.01f));
        int z0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - _z0) / Cell - 0.01f)), z1 = Math.Min(_nz - 1, (int)((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - _z0) / Cell + 0.01f));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float px = _x0 + x * Cell, pz = _z0 + z * Cell;
                float u = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / det, v = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / det, w = 1 - u - v;
                if (u < -0.01f || v < -0.01f || w < -0.01f) continue;
                ref float h = ref into[z * _nx + x]; float y = u * a.Y + v * b.Y + w * c.Y;
                if (!(h >= y)) h = y;
            }
    }

    public override float Height(float x, float z)
    {
        float fx = Math.Clamp((x - _x0) / Cell, 0, _nx - 1.01f), fz = Math.Clamp((z - _z0) / Cell, 0, _nz - 1.01f);
        int i = (int)fx, k = (int)fz; fx -= i; fz -= k;
        float sum = 0, all = 0;
        for (int c = 0; c < 4; c++)
        {
            float h = _ground[(k + c / 2) * _nx + i + c % 2]; if (float.IsNaN(h)) continue;
            float w = (c % 2 == 0 ? 1 - fx : fx) * (c / 2 == 0 ? 1 - fz : fz) + 1e-5f; sum += h * w; all += w;
        }
        return all > 0 ? sum / all : _roads.At[_roads.Nearest(new(x, 0, z))].Y;
    }

    public override float Free(Vector3 from, Vector3 to)
    {
        var way = to - from; int n = (int)(way.Length() / 0.2f);
        for (int i = 2; i <= n + 2; i++)
        {
            var p = from + way * (i / (float)Math.Max(n, 1)); int x = (int)((p.X - _x0) / Cell + 0.5f), z = (int)((p.Z - _z0) / Cell + 0.5f);
            if (x < 0 || z < 0 || x >= _nx || z >= _nz) continue;
            float top = _wall[z * _nx + x]; float floor = _ground[z * _nx + x];
            // collision stops at 2.2 m, walls do not
            if (top > floor + Wall) return Math.Clamp((i - 2) / (float)Math.Max(n, 1), 0.15f, 1);
        }
        return 1;
    }

    public override (Vector3 At, float Yaw) Beside(Spot spot)
    {
        if (Folk.Of(spot) is { } who) return (who.At, who.Yaw);
        if (spot.Kind is "job" or "patch") foreach (var look in _roads.Looks) if (Vector2.Distance(new(look.X, look.Z), new(spot.At.X, spot.At.Z)) < 18) return (look with { Y = Height(look.X, look.Z) }, 0);
        return (spot.At with { Y = Height(spot.At.X, spot.At.Z) }, 0);
    }
    public override float Tall(Spot spot) => Folk.Of(spot) is { } who ? who.Tall + 0.35f : 2.4f;
    public void Dispose() => _stream?.Dispose();
}
