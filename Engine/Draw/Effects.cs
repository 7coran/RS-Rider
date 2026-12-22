using System.Numerics;
using System.Runtime.InteropServices;

namespace Sapien.Engine;

/// <summary>
/// One sort of particle in an effect: how many, where they are born, how they fly and what they look like. An effect is a few of these on top of
/// each other. Everything is worked out on the card from the time alone (effects.comp); Layer there must match field by field.
/// Axes of an effect: x to its right, y up, z the way it was cast. Colours are linear light laid over the picture (light + picture * (1 - W)), so
/// W = 0 only adds light.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
struct Layer
{
    /// <summary>At birth, half way and at the end.</summary>
    public Vector4 From, Mid, To;
    /// <summary>Born at Spot, scattered up to Scatter each way, and on a ring this wide.</summary>
    public Vector3 Spot; public float Ring; public Vector3 Scatter;
    /// <summary>Added to the height from the first particle to the last.</summary>
    public float Climb;
    /// <summary>Metres a second along the axes, any way at random, and away from the middle of the ring.</summary>
    public Vector3 Way; public float Burst, Outward;
    /// <summary>Where on the ring, radians from straight ahead: from the first particle to the last, or anywhere between when Loose.</summary>
    public float TurnFrom, TurnTo;
    /// <summary>Seconds. Each lives Life, less up to Vary (0 to 1) of it, and is born within BornOver, one after another unless Loose.</summary>
    public float Life, Vary, BornOver, Wait;
    /// <summary>Metres a second squared downwards; how fast the air stops it, a second; radians a second round the middle.</summary>
    public float Fall, Drag, Spin;
    /// <summary>Half widths in metres; Stretch: drawn as a streak as long as it flew in so many seconds.</summary>
    public float SizeFrom, SizeTo, Stretch, Soft;
    /// <summary>For Flies: metres a second to the target.</summary>
    public float Speed;
    public uint Count; public Is Flags;

    [Flags] public enum Is : uint { None = 0, Loose = 1, /** flies from the caster to the target and ends there */ Flies = 2, /** born at the target, when something of Speed has got there */ AtTarget = 4, /** never thinned out: there is only one, or it has a shape */ Whole = 8, /** goes with its body */ Follows = 16 }
}

/// <summary>What the processor writes for each cast and layer; Cast in common.glsl.</summary>
[StructLayout(LayoutKind.Sequential)]
struct Cast { public Vector3 At; public uint Start; public Vector3 To; public float Last, Floor; public uint Layer, First, Body, Seed; public float Size, Turn, Reach; }

/// <summary>
/// Skill effects that live on the card. A cast is written once, 64 bytes for each layer and 64 particles; from then on the card works out every
/// particle from the time, leaves out what is off the picture or behind a wall, thins what is far or too much (<see cref="Budget"/>), sorts and
/// draws. Two thousand people casting cost the processor a few microseconds a frame.
/// </summary>
sealed unsafe class Effects
{
    public const int MostLayers = 256, MostCasts = 16384;         // casts: slices alive at once, a power of two

    /// <summary>What all particles together may paint, in whole pictures. Above it everything is thinned evenly, the far ones first.</summary>
    public float Budget = 8;

    struct Shine { public Vector3 At, Colour; public float Range, Life; public double From; }
    readonly record struct Kind(int First, int Layers, Vector3 Light, float Range, float LightLife, float LightHeight);

    readonly Layer[] _layers = new Layer[MostLayers];
    int _layerCount;
    readonly List<Kind> _kinds = [];
    readonly Cast[] _casts = new Cast[MostCasts];
    readonly double[] _ends = new double[MostCasts];
    readonly List<Shine> _shines = [];
    ulong _next, _sent, _oldest;
    uint _seed;

    /// <summary>Seconds since the game started, set before casting.</summary>
    public double Now { get; private set; }
    internal bool LayersChanged = true;
    internal ReadOnlySpan<Layer> Layers => _layers.AsSpan(0, _layerCount);
    internal uint Ticks => Tick(Now);
    static uint Tick(double t) => unchecked((uint)(long)(t * 10000));          // a tenth of a millisecond; going round after five days does no harm

    /// <summary>Adds an effect and returns its number.</summary>
    /// <param name="light">A lamp's colour that flares up with it and fades over <paramref name="lightLife"/>.</param>
    public int Add(ReadOnlySpan<Layer> layers, Vector3 light = default, float range = 7, float lightLife = 0.4f, float lightHeight = 0.8f)
    {
        layers.CopyTo(_layers.AsSpan(_layerCount));
        _kinds.Add(new(_layerCount, layers.Length, light, range, lightLife, lightHeight));
        _layerCount += layers.Length;
        LayersChanged = true;
        return _kinds.Count - 1;
    }

    public void Clock(double now)
    {
        Now = now;
        while (_oldest < _next && _ends[_oldest % MostCasts] < now) _oldest++;
        for (int i = _shines.Count - 1; i >= 0; i--) if (_shines[i].From + _shines[i].Life < now) { _shines[i] = _shines[^1]; _shines.RemoveAt(_shines.Count - 1); }
    }

    /// <summary>Forgets everything, as after a cut in time.</summary>
    public void Clear() { _oldest = _sent = _next; _shines.Clear(); }

    /// <param name="start">When it began, on the clock of <see cref="Now"/>.</param>
    /// <param name="to">Where it is cast: its direction, and its target for what flies.</param>
    /// <param name="floor">Height of the ground: what falls below is gone.</param>
    /// <param name="last">Goes on being born anew for this long; 0: once.</param>
    /// <param name="body">Goes with this body (its place in Scene.Moving), for layers that Follow.</param>
    public void Cast(int kind, double start, Vector3 at, Vector3 to, float floor, float size = 1, float last = 0, uint body = Scene.None)
    {
        var k = _kinds[kind];
        var d = to - at;
        float turn = MathF.Atan2(d.X, d.Z), reach = d.Length();
        _seed = _seed * 1664525 + 1013904223;
        for (int n = k.First; n < k.First + k.Layers; n++)
        {
            ref var l = ref _layers[n];
            double end = start + last + l.Wait + l.BornOver + l.Life + (l.Speed > 0 ? reach / l.Speed : 0);
            if (end < Now) continue;
            for (uint first = 0; first < l.Count; first += 64)
            {
                if (_next - _oldest >= MostCasts) _oldest++;           // full: the oldest goes
                int i = (int)(_next++ % MostCasts);
                _casts[i] = new() { At = at, Start = Tick(start), To = to, Last = last, Floor = floor, Layer = (uint)n, First = first, Body = body, Seed = _seed, Size = size, Turn = turn, Reach = reach };
                _ends[i] = end;
            }
        }
        if (k.Light != default && start + k.LightLife > Now) _shines.Add(new() { At = at + new Vector3(0, k.LightHeight, 0), Colour = k.Light, Range = k.Range * size, Life = k.LightLife, From = start });
    }

    /// <summary>Adds the lamps of the brightest effects the camera can notice.</summary>
    public void Light(in Eye eye, List<Lamp> lamps, int most = 32)
    {
        Span<float> worth = stackalloc float[most];
        int first = lamps.Count, n = 0;
        foreach (ref var s in CollectionsMarshal.AsSpan(_shines))
        {
            float left = 1 - (float)(Now - s.From) / s.Life;
            if (left <= 0 || left > 1) continue;
            var d = s.At - eye.At;
            if (Vector3.Dot(d, eye.Ahead) < -s.Range) continue;
            float w = left * s.Range * s.Range / (d.LengthSquared() + 1);
            if (w < 0.001f) continue;
            int at = n;
            if (n == most) { at = 0; for (int i = 1; i < most; i++) if (worth[i] < worth[at]) at = i; if (worth[at] >= w) continue; }
            var lamp = new Lamp { At = s.At, Range = s.Range, Colour = s.Colour * left };
            if (at == n) { lamps.Add(lamp); n++; } else lamps[first + at] = lamp;
            worth[at] = w;
        }
    }

    // ---- for the renderer

    /// <summary>The next run of slices the card doesn't have yet; false when it has all of them.</summary>
    internal bool New(out int at, out int n)
    {
        _sent = Math.Max(_sent, _oldest);
        at = (int)(_sent % MostCasts); n = (int)Math.Min(_next - _sent, (ulong)(MostCasts - at));
        _sent += (ulong)n;
        return n > 0;
    }
    internal Cast[] Casts => _casts;
    internal uint First => (uint)(_oldest % MostCasts);
    internal uint Count => (uint)(_next - _oldest);
}
