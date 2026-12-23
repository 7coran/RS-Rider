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

    readonly Roads _roads; readonly float[] _ground, _wall; readonly float _x0, _z0; readonly int _nx, _nz;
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
        _x0 = grounds.Min(g => g.At.X); _z0 = grounds.Min(g => g.At.Z);
        float side = text.RootElement.GetProperty("square").GetSingle();
        _nx = (int)((grounds.Max(g => g.At.X) + side - _x0) / Cell) + 1; _nz = (int)((grounds.Max(g => g.At.Z) + side - _z0) / Cell) + 1;
        _ground = new float[_nx * _nz]; _wall = new float[_nx * _nz];
        Array.Fill(_ground, float.NaN); Array.Fill(_wall, float.NegativeInfinity);
        Parallel.ForEach(grounds.GroupBy(g => g.At), square => { foreach (var (model, at) in square) Read(packs, model, at); });
        Gates();
        Folk = new(scene, packs, text.RootElement.GetProperty("places"), this);
        static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
    }

    /// <summary>The corners of the ground, x and z.</summary>
    public (Vector2 Lo, Vector2 Hi) Edges => (new(_x0, _z0), new(_x0 + (_nx - 1) * Cell, _z0 + (_nz - 1) * Cell));
    /// <summary>Everything of our own is in the scene: from here the level comes round the camera.</summary>
    /// <summary>The whole level at its finest is 2.9 GB. A card with 8 GB holds that, now that no ray trees lie beside it; a smaller one makes do with coarser shapes far off.</summary>
    static long Roomy(Gpu gpu) => (gpu.Whole >= 7L << 30 ? 3200L : gpu.Whole >= 5L << 30 ? 2048 : gpu.Whole >= 7L << 29 ? 1536 : 1024) << 20;
    public void Open(Gpu gpu, Scene scene) { scene.Stream = _stream = new(gpu, scene, _packs, [new("levels/" + _world)], Roomy(gpu)); scene.SunReach = 600; }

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
