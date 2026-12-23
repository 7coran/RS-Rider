using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// Where mist gathers in the finished level, worked out from its ground when it is loaded: in hollows, over water and in the open, hardly between houses and never under a roof.
/// It lies on the ground evened out, so it fills a hollow to a flat top and leaves a rise free. And where fireflies fly: over the same places, but for the roads.
/// </summary>
sealed class Mist
{
    const int Step = 4;             // cells of the ground to one of these: two metres
    /// <summary>X: how high it lies, Y: how much there is.</summary>
    public readonly Vector2[] Lies; public readonly int Wide; readonly int _nz; readonly float _cell; readonly Vector2 _from; readonly bool[] _road;

    public Mist(float[] ground, float[]? tops, float[] water, int nx, int nz, float cell, Vector2 from, Roads roads, Func<float, float, float> height)
    {
        int w = Wide = (nx - 1) / Step + 1, h = _nz = (nz - 1) / Step + 1, n = w * h; (_cell, _from) = (cell * Step, from); Lies = new Vector2[n]; _road = new bool[n]; _water = new float[n]; _height = height;
        float[] floor = new float[n], built = new float[n], wet = new float[n], known = new float[n];
        for (int z = 0; z < h; z++) for (int x = 0; x < w; x++)
        {
            float sum = 0, roofs = 0, wets = 0; int count = 0;
            for (int k = Math.Max(0, z * Step - 2); k <= Math.Min(nz - 1, z * Step + 2); k++) for (int i = Math.Max(0, x * Step - 2); i <= Math.Min(nx - 1, x * Step + 2); i++)
            {
                int at = k * nx + i; float g = ground[at], s = water[at]; bool swims = s > -99 && !(g > s); if (swims) g = s; if (float.IsNaN(g)) continue;
                count++; sum += g; if (swims) wets++; if (tops != null && tops[at] > g + 1.8f) roofs++;
            }
            _water[z * w + x] = MathF.Max(water[z * Step * nx + x * Step], -100);
            if (count > 0) (floor[z * w + x], built[z * w + x], wet[z * w + x], known[z * w + x]) = (sum / count, roofs / count, wets / count, 1);
        }
        // what is evened out over fourteen metres about; where nothing is known nothing counts
        var weight = Even(known, 5); var level = Even(floor, 5); var town = Even(built, 4); var shore = Even(wet, 3);
        for (int i = 0; i < n; i++)
        {
            if (known[i] == 0) { Lies[i] = new(0, 0); continue; }
            float all = MathF.Max(weight[i], 1e-3f), deep = level[i] / all - floor[i], much = 0.42f + 0.55f * deep + 1.1f * shore[i] / all;
            Lies[i] = new(floor[i] + Math.Clamp(deep, -0.7f, 1.0f), Math.Clamp(much, 0, 0.85f) * Math.Clamp(1.15f - 2.6f * town[i] / all, 0.12f, 1) * (1 - built[i]));
        }
        foreach (var road in roads.All) for (float a = 0; a <= road.Length; a += 0.5f)
        {
            var at = road.Where(a).At; float r = road.Wide / 2 + 0.6f;
            for (float z = -r; z <= r; z += 1) for (float x = -r; x <= r; x += 1) if (Place(at.X + x, at.Z + z) is >= 0 and var i) _road[i] = true;
        }

        // twice along the rows and twice along the columns: as good as a bell
        float[] Even(float[] of, int r)
        {
            var a = (float[])of.Clone(); var b = new float[n];
            for (int t = 0; t < 2; t++)
            {
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) { float s = 0; for (int k = -r; k <= r; k++) if (x + k >= 0 && x + k < w) s += a[z * w + x + k]; b[z * w + x] = s / (2 * r + 1); }
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) { float s = 0; for (int k = -r; k <= r; k++) if (z + k >= 0 && z + k < h) s += b[(z + k) * w + x]; a[z * w + x] = s / (2 * r + 1); }
            }
            return a;
        }
    }
    int Place(float x, float z) { int i = (int)MathF.Round((x - _from.X) / _cell), k = (int)MathF.Round((z - _from.Y) / _cell); return i < 0 || k < 0 || i >= Wide || k >= _nz ? -1 : k * Wide + i; }

    /// <summary>The ground, or the water that stands on it.</summary>
    public float Floor(float x, float z) => MathF.Max(_height(x, z), Place(x, z) is >= 0 and var i ? _water[i] : -100);
    readonly float[] _water; readonly Func<float, float, float> _height;
    /// <summary>How much fireflies like it there, 0 to 1.</summary>
    public float Wild(float x, float z) { int i = Place(x, z); return i < 0 || _road[i] ? 0 : Math.Clamp((Lies[i].Y - 0.03f) * 2.5f, 0, 1); }
}

/// <summary>Sparks that wander over grass and along the water after dark, each with its own slow blinking. They keep to their places while the camera goes by.</summary>
static class Fireflies
{
    const int Places = 220, Most = 56; const float Area = 34;
    static float Chance(int seed, int which) { uint h = (uint)(seed * 73856093) ^ (uint)(which * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffffff) / 16777216f; }

    /// <param name="much">0 to 1.</param>
    public static void Fly(Renderer to, Vector3 eye, Vector3 ahead, float time, float much, Town town)
    {
        var middle = eye + Vector3.Normalize(ahead with { Y = 0 }) * (Area * 0.42f);
        int lit = 0;
        for (int i = 0; i < Places * much && lit < Most; i++)
        {
            // every so often one goes out and another begins elsewhere
            float life = time / (9 + 6 * Chance(i, 0)) + Chance(i, 1); int seed = i * 131 + (int)life * 7919; life -= MathF.Floor(life);
            float x = Chance(seed, 2) * Area, z = Chance(seed, 3) * Area; x += MathF.Round((middle.X - x) / Area) * Area; z += MathF.Round((middle.Z - z) / Area) * Area;
            float likes = town.Mist.Wild(x, z); if (likes <= Chance(seed, 4)) continue;
            float a = time * (0.35f + 0.3f * Chance(seed, 5)) + Chance(seed, 6) * 6.28f, b = time * (0.5f + 0.4f * Chance(seed, 7)) + Chance(seed, 8) * 6.28f;
            var at = new Vector3(x + 1.1f * MathF.Sin(a) + 0.35f * MathF.Sin(b * 1.7f), 0, z + 1.1f * MathF.Cos(a * 0.83f) + 0.35f * MathF.Cos(b)); at.Y = town.Mist.Floor(at.X, at.Z) + 0.45f + 1.3f * Chance(seed, 9) + 0.25f * MathF.Sin(b);
            float far = Vector3.Distance(at, eye); if (far < 1.5f) continue;
            // a glow that swells quickly and dies slowly
            float t = time * (0.28f + 0.14f * Chance(seed, 10)) + Chance(seed, 11); t -= MathF.Floor(t); float glow = t < 0.15f ? t / 0.15f : MathF.Max(0, 1 - (t - 0.15f) / 0.65f); glow *= MathF.Min(1, MathF.Min(life, 1 - life) * 8) * Math.Clamp((Area * 0.9f - far) / 10, 0, 1); if (glow < 0.02f) continue;
            var c = Vector3.Lerp(new(0.75f, 1, 0.22f), new(1, 0.80f, 0.25f), Chance(seed, 12)) * glow; float size = 0.020f + far * 0.0022f; lit++;
            Put(to, at, size, c * 11, 0.20f); Put(to, at, size * 5, c * 0.18f, 0);
        }
    }
    static void Put(Renderer to, Vector3 at, float size, Vector3 c, float covers) => to.Sparks.Add(new() { X = at.X, Y = at.Y, Z = at.Z, Size = size, Soft = 1, R = c.X, G = c.Y, B = c.Z, A = covers });
}
