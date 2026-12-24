using System.Numerics;
using Sapien.Engine;
using Spark = Sapien.Engine.StreetCrowd.Spark;

namespace Rider.Game;

/// <summary>
/// What is in the air round the camera: rain, snow, leaves in autumn, petals in spring, and the glow of far lightning. Nothing is kept from frame to frame but how far the wind has blown and how far things have fallen.
/// Each piece has a place in a box that repeats all over the world, and the one nearest to the eye is drawn: so it stays where it is when the camera moves, and leaves and comes at the box's edges, where it can't be seen. None under a roof.
/// </summary>
sealed class Falling
{
    const int Many = 8192; static readonly Vector4[] s_any = Chances(1), s_more = Chances(5);
    static Vector4[] Chances(int from) { var all = new Vector4[Many]; for (int i = 0; i < Many; i++) all[i] = new(Chance(i, from), Chance(i, from + 1), Chance(i, from + 2), Chance(i, from + 3)); return all; }
    static float Chance(int seed, int which) { uint h = (uint)(seed * 73856093) ^ (uint)(which * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffffff) / 16777216f; }

    /// <summary>The way the wind blows, the same that moves the clouds and the grass (<see cref="Mood.Wind"/>).</summary>
    static readonly Vector3 s_wind = Vector3.Normalize(new(4, 0, 2)), s_aside = new(-s_wind.Z, 0, s_wind.X);
    // how far the wind has blown and a thing of one metre a second has fallen: summed up, for the wind changes. Doubles, or everything would tremble after hours
    double _then = double.NaN, _blown, _fell;

    List<Spark> _to = null!; Func<float, float, float> _top = null!; Vector3 _eye, _fore, _side, _up; float _now; double _time;

    /// <param name="to">Gets one spark for each.</param>
    /// <param name="light">What a white thing in the open looks like at this hour.</param>
    /// <param name="top">The highest thing over a place.</param>
    /// <returns>Whether there is anything.</returns>
    public bool Fall(List<Spark> to, Sky sky, Vector3 eye, Vector3 ahead, double time, Vector3 light, Func<float, float, float> top)
    {
        float gust = 1 + 0.30f * MathF.Sin((float)(time * 0.71 % Math.Tau)) + 0.20f * MathF.Sin((float)(time * 1.63 % Math.Tau)), steady = 0.6f + 7.4f * sky.Wind * sky.Wind, wind = steady * gust;
        double dt = double.IsNaN(_then) ? 0 : Math.Clamp(time - _then, 0, 0.25); _then = time; _blown += wind * dt; _fell += dt;
        float dry = (1 - Math.Clamp(sky.Rain * 3, 0, 1)) * (1 - Math.Clamp(sky.Snow * 3, 0, 1)) * (1 - 0.9f * sky.Fog), loose = MathF.Max(dry * (0.35f + 0.9f * sky.Wind), sky.Storm * 0.9f), leaves = sky.Turn.Y * loose, petals = sky.Turn.X * loose;
        if (sky.Rain < 0.03f && sky.Snow < 0.02f && leaves < 0.02f && petals < 0.02f && sky.Flash < 0.01f) return false;
        (_to, _top, _eye, _time, _now) = (to, top, eye, time, (float)(time % 3600)); _fore = Vector3.Normalize(ahead); _side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, _fore)); _up = Vector3.Cross(_fore, _side); int before = to.Count;
        if (sky.Flash > 0.01f) Glow(sky, light.Y);
        if (sky.Rain > 0.03f) Rain(sky.Rain, sky.Storm, steady, light);
        if (sky.Snow > 0.02f) { Snow(sky.Snow, 0, 1700, new(15, 9, 15), 0.017f, 1.1f, light); Snow(sky.Snow, 4000, 2300, new(44, 20, 44), 0.034f, 1.4f, light); }
        light *= 0.85f * (1 - 0.30f * sky.Cloud) * (1 - 0.35f * sky.Storm); if (leaves > 0.02f) Leaves((int)(340 * leaves), 0, 0.85f, light); if (petals > 0.02f) Leaves((int)(380 * petals), 1, 0.5f, light);
        return to.Count > before;
    }

    /// <summary>Whether a place can be in the picture; round it there is room for a tail.</summary>
    bool Sees(Vector3 to, out float far) { far = Vector3.Dot(to, _fore); return far > 0.35f && MathF.Abs(Vector3.Dot(to, _side)) < far * 1.15f + 1 && MathF.Abs(Vector3.Dot(to, _up)) < far * 0.75f + 1; }
    /// <summary>The nearest of all the places where a thing of the box is; how often it goes round for that tells one fall from the next.</summary>
    static float Near(float at, float box, float middle, out int turn) { float n = MathF.Floor((middle - at) / box + 0.5f); turn = (int)n; return at + n * box; }
    static float Near(float at, float box, float middle) => at + MathF.Floor((middle - at) / box + 0.5f) * box;
    // not everything is as quick: eight kinds, for each of which it is worked out once how far it has come within its box, and how many boxes besides
    const int Kinds = 8; readonly float[] _down = new float[Kinds], _east = new float[Kinds], _north = new float[Kinds]; readonly int[] _whole = new int[Kinds];
    void Far(Vector3 box, float fast, float slow, float quick, float light, float heavy)
    {
        for (int k = 0; k < Kinds; k++)
        {
            double down = _fell * fast * (slow + (quick - slow) * k / (Kinds - 1)) / box.Y, along = _blown * (light + (heavy - light) * k / (Kinds - 1)), whole = Math.Floor(down);
            (_whole[k], _down[k], _east[k], _north[k]) = ((int)whole, (float)((down - whole) * box.Y), (float)(along * s_wind.X % box.X), (float)(along * s_wind.Z % box.Z));
        }
    }
    // the highest thing over each half metre round about, kept while the rider is near: asking the level for each of three thousand drops took longer than all the rest
    const int Side = 128; readonly float[] _over = new float[Side * Side]; readonly long[] _where = new long[Side * Side];
    float Over(float x, float z)
    {
        int i = (int)MathF.Floor(x * 2), k = (int)MathF.Floor(z * 2), slot = (k & (Side - 1)) * Side + (i & (Side - 1)); long key = ((long)i << 32 | (uint)k) + 1;
        if (_where[slot] == key) return _over[slot];
        _where[slot] = key; return _over[slot] = _top(i * 0.5f + 0.25f, k * 0.5f + 0.25f);
    }
    /// <summary>1 in the middle of the box, 0 at its edges.</summary>
    static float Within(Vector3 at, Vector3 middle, Vector3 box) { var d = Vector3.Abs(at - middle) / box * 2; return Math.Clamp((1 - MathF.Max(d.X, MathF.Max(d.Y, d.Z))) * 5, 0, 1); }

    void Rain(float much, float wild, float wind, Vector3 light)
    {
        // most of them where the camera looks
        var box = new Vector3(26, 11, 26); var middle = _eye + Vector3.Normalize(_fore with { Y = 0 }) * (box.X * 0.38f); middle.Y = _eye.Y + 1;
        float fast = 10.5f + 2.5f * wild; var way = Vector3.Normalize(s_wind * wind - Vector3.UnitY * fast); var tail = way * -(0.50f + 0.45f * wild); float slant = wind / fast; var shine = light * ((0.105f + 0.035f * wild) * Math.Clamp(0.72f + 0.10f * light.Y, 0, 1));
        int streaks = Math.Min(Many, (int)(2300 * much + 2700 * wild));
        Far(box, fast, 0.85f, 1.15f, 0, 0);
        for (int i = 0; i < streaks; i++)
        {
            ref var c = ref s_any[i]; int kind = i & 7; float y = Near(c.Y * box.Y - _down[kind], box.Y, middle.Y, out int turn); turn += _whole[kind];
            // each fall comes down somewhere else; the wind takes it along the more, the lower it is. By the height in the world, not below the eye, or it would sway with the camera
            ref var o = ref s_more[(i * 5 + turn * 977) & (Many - 1)]; float blown = -y * slant;
            var at = new Vector3(Near((c.X + o.X) * box.X + s_wind.X * blown, box.X, middle.X), y, Near((c.Z + o.Z) * box.Z + s_wind.Z * blown, box.Z, middle.Z));
            var to = at - _eye; if (!Sees(to, out float far) || at.Y < Over(at.X, at.Z)) continue;
            // the further off, the more a streak stands for
            float seen = Math.Clamp((far - 0.7f) / 1.5f, 0, 1); if (seen > 0) Put(at, 0.0026f + far * 0.00032f, tail * (0.75f + 0.5f * o.W), 1, shine * seen, 0.10f);
        }
        int bursts = (int)(500 * much + 500 * wild); box = new(24, 0, 24);
        for (int i = 0; i < bursts; i++)
        {
            double all = _time * 3.3 + s_any[i].X; int turn = (int)(all % 1e6); float t = (float)(all - Math.Floor(all)); if (t > 0.45f) continue; t /= 0.45f;
            ref var o = ref s_more[(i * 17 + turn * 977) & (Many - 1)]; var at = new Vector3(Near(o.X * box.X, box.X, middle.X), 0, Near(o.Z * box.Z, box.Z, middle.Z)); at.Y = _top(at.X, at.Z); if (at.Y < -50 || at.Y > _eye.Y + 2 || !Sees(at - _eye, out _)) continue;
            for (int k = 0; k < 3; k++)
            {
                float a = (k + o.W) * 2.094f; var spray = new Vector3(MathF.Cos(a) * 0.07f, 0.10f * (1 - t * 1.6f), MathF.Sin(a) * 0.07f);
                Put(at + new Vector3(spray.X * t, 0.01f + 0.16f * t * (1 - t), spray.Z * t), 0.004f, spray * 0.25f, 1, light * (0.09f * (1 - t)), 0.10f);
            }
        }
    }

    void Snow(float much, int first, int most, Vector3 box, float size, float fast, Vector3 light)
    {
        var middle = _eye + Vector3.Normalize(_fore with { Y = 0 }) * (box.X * 0.42f); middle.Y = _eye.Y + box.Y * 0.12f;
        Far(box, fast, 0.7f, 1.3f, 0.75f, 1.25f);
        for (int i = first; i < first + (int)(most * much); i++)
        {
            ref var c = ref s_any[i]; int kind = i & 7, drift = i >> 3 & 7;
            var at = new Vector3(Near(c.X * box.X + _east[drift], box.X, middle.X), Near(c.Y * box.Y - _down[kind], box.Y, middle.Y), Near(c.Z * box.Z + _north[drift], box.Z, middle.Z)); if (!Sees(at - _eye, out float far)) continue;
            // in slow bows, each its own
            ref var o = ref s_more[i]; float a = _now * (0.5f + 0.6f * o.X) + o.Y * 6.28f, b = _now * (0.8f + 0.5f * o.Z) + o.W * 6.28f, bow = 0.16f + 0.24f * o.X; at += new Vector3(MathF.Sin(a) * bow, 0, MathF.Sin(b) * bow);
            if (at.Y < Over(at.X, at.Z)) continue; float seen = Within(at, middle, box) * Math.Clamp((far - 0.8f) / 1.8f, 0, 1); if (seen <= 0) continue;
            // few large ones among many small, and none that would cover much of the picture
            float wide = MathF.Min(size * (0.55f + 1.1f * o.W * o.W), far * 0.007f), dim = MathF.Min(1, wide / (far * 0.0014f)); wide = MathF.Max(wide, far * 0.0014f);
            Put(at, wide, default, 0.75f, light * (seen * dim), 0.85f * seen * dim);
        }
    }

    // as the eye sees them, not as light: red, gold, brown, and white to pink
    static readonly Vector3[][] s_tones = [[new(0.50f, 0.07f, 0.03f), new(0.72f, 0.36f, 0.05f), new(0.58f, 0.18f, 0.04f), new(0.28f, 0.14f, 0.06f), new(0.78f, 0.50f, 0.09f)], [new(0.95f, 0.62f, 0.72f), new(1, 0.80f, 0.86f), new(0.98f, 0.92f, 0.92f)]];
    void Leaves(int most, int kind, float fast, Vector3 light)
    {
        var box = new Vector3(22, 8, 22); var middle = _eye + Vector3.Normalize(_fore with { Y = 0 }) * (box.X * 0.45f); middle.Y = _eye.Y + 0.4f; var tones = s_tones[kind]; float size = kind == 0 ? 0.027f : 0.019f;
        Far(box, fast, 0.7f, 1.3f, 0.7f, 1.2f);
        for (int i = 0; i < most; i++)
        {
            ref var c = ref s_any[i + 7000]; ref var o = ref s_more[i + 7000]; int kind_ = i & 7, drift = i >> 3 & 7;
            // it swings from side to side, turns over and over, and dips where it lies flat to its way
            float a = _now * (1.3f + 0.9f * o.X) + o.Y * 6.28f, turns = _now * (2.2f + 2.5f * o.Z) + o.W * 6.28f, bow = 0.35f + 0.35f * o.X;
            var at = new Vector3(Near(c.X * box.X + _east[drift], box.X, middle.X), Near(c.Y * box.Y - _down[kind_], box.Y, middle.Y) + 0.10f * MathF.Sin(2 * a), Near(c.Z * box.Z + _north[drift], box.Z, middle.Z)) + s_aside * (MathF.Sin(a) * bow);
            if (!Sees(at - _eye, out float far) || at.Y < Over(at.X, at.Z) + 0.03f) continue; float seen = Within(at, middle, box) * Math.Clamp((far - 1.2f) / 1.5f, 0, 1); if (seen <= 0) continue;
            float open = MathF.Cos(turns), big = size * (0.75f + 0.5f * c.W); var along = Vector3.Normalize(s_aside * MathF.Cos(a) + new Vector3(0, 0.6f * MathF.Sin(a * 1.3f), 0) + s_wind * (0.8f * MathF.Sin(turns * 0.5f)));
            // two halves, each narrowing to its tip
            float wide = big * (0.30f + 0.70f * MathF.Abs(open)); var tone = tones[i % tones.Length] * light * (seen * (0.75f + 0.25f * open)); along *= big * (kind == 0 ? 2.6f : 1.5f);
            Put(at, wide, along, 0.45f, tone, 0.95f * seen); Put(at, wide, -along, 0.45f, tone, 0.95f * seen);
        }
    }

    /// <summary>The sky over there shines for a moment, softly and behind everything that stands before it.</summary>
    void Glow(Sky sky, float light)
    {
        var way = new Vector3(MathF.Sin(sky.Struck), 0, MathF.Cos(sky.Struck)); if (Vector3.Dot(way, _fore) < 0.2f) return; float f = sky.Flash * light;
        Put(_eye + way * 900 + Vector3.UnitY * 150, 420, default, 1, new Vector3(0.55f, 0.60f, 1) * (0.24f * f), 0); Put(_eye + way * 890 + Vector3.UnitY * 90, 170, default, 1, new Vector3(0.85f, 0.85f, 1) * (0.32f * f), 0);
    }

    void Put(Vector3 at, float size, Vector3 tail, float soft, Vector3 c, float covers) => _to.Add(new() { X = at.X, Y = at.Y, Z = at.Z, Size = size, DX = tail.X, DY = tail.Y, DZ = tail.Z, Soft = soft, R = c.X, G = c.Y, B = c.Z, A = covers });

    /// <summary>For `Rider weather`: what each weather takes a frame, and that nothing but time moves a piece.</summary>
    public static void Told(Action<bool, string> must)
    {
        var to = new List<Spark>(32768); var light = new Vector3(3); Func<float, float, float> top = (x, z) => x > 3 && x < 9 ? 6 : 0; var ahead = Vector3.Normalize(new Vector3(0.1f, -0.2f, 1));
        foreach (var (weather, season) in new[] { (Weather.Rain, Season.Summer), (Weather.Storm, Season.Autumn), (Weather.Snow, Season.Winter), (Weather.Cloud, Season.Autumn), (Weather.Clear, Season.Spring), (Weather.Clear, Season.Summer), (Weather.Clear, Season.Winter) })
        {
            var sky = new Sky(); sky.Show(weather, season); var it = new Falling(); int most = 0; bool any = false; long gave = 0; var watch = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 1400; i++) { if (i == 200) { gave = GC.GetAllocatedBytesForCurrentThread(); watch.Start(); } to.Clear(); any = it.Fall(to, sky, new(0, 2.5f, i * 0.07f), ahead, 5000 + i / 120.0, light, top); most = Math.Max(most, to.Count); }
            watch.Stop(); gave = GC.GetAllocatedBytesForCurrentThread() - gave; Console.WriteLine($"{season} {weather}: at most {most} pieces in the air, {watch.Elapsed.TotalMilliseconds / 1200:0.000} ms a frame, {gave} bytes left behind");
            must(gave < 1000, "the air leaves nothing behind"); must(any == !(weather == Weather.Clear && season is Season.Summer or Season.Winter), "something in the air when there should be, and only then"); if (!any) continue;
            // the same moment from half a metre further on: whoever is in both pictures stands where they stood
            var first = new HashSet<(int, int, int)>(); (int, int, int) Spot(Spark s) => ((int)MathF.Round(s.X * 100), (int)MathF.Round(s.Y * 100), (int)MathF.Round(s.Z * 100)); foreach (var s in to) first.Add(Spot(s));
            int same = 0; to.Clear(); it.Fall(to, sky, new(0.2f, 2.6f, 1399 * 0.07f + 0.5f), ahead, 5000 + 1399 / 120.0, light, top); foreach (var s in to) if (first.Contains(Spot(s))) same++; must(same > to.Count * 0.75f, $"{weather}: what is in the air stays there when the camera moves ({same} of {to.Count})");
            // a hundred-and-twentieth of a second later: nobody but the rain has gone further than a hand
            if (sky.Rain == 0) { var last = to.ToArray(); to.Clear(); it.Fall(to, sky, new(0.2f, 2.6f, 1399 * 0.07f + 0.5f), ahead, 5000 + 1400 / 120.0, light, top); int near = 0; foreach (var s in to) foreach (var o in last) if (MathF.Abs(s.X - o.X) < 0.1f && MathF.Abs(s.Y - o.Y) < 0.1f && MathF.Abs(s.Z - o.Z) < 0.1f) { near++; break; } must(near > to.Count * 0.95f, $"{weather}: nothing in the air jumps ({near} of {to.Count})"); }
            // under the roof, which is 6 m up from x = 3 to 9
            foreach (var s in to) if (s.X > 3.1f && s.X < 8.9f && s.Y < 5.9f) must(false, $"{weather}: nothing falls under a roof");
        }
    }
}
