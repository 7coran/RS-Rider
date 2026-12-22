using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Loot;
using Sapien.World;
using Shape = Sapien.Engine.Shape;

namespace Sapien.Game;

/// <summary>
/// The pieces of what breaks: staves, hoops, splintered boards, shards. They fly, come to rest flat on the ground and sink away after a
/// while. Only to look at, everybody's own game throws them its own way. Made with the scene, a fixed number of each piece; the oldest
/// is thrown again when they run out.
/// </summary>
sealed class Rubble
{
    struct Bit { public Vector3 At, Speed, Spin, Floor; public Quaternion Turn; public float Left, Size; public bool Lies; }

    /// <summary>One piece, its first place among the objects of the scene, and how high its middle lies over the ground.</summary>
    sealed record Kind(Shape Shape, int First, int Count, float Rest) { public int Next; }

    const float Life = 14f, Sink = 1.5f, Gravity = 14f;
    readonly Scene _scene;
    readonly List<Kind> _kinds = [];
    readonly Bit[] _bits;
    readonly Random _dice = new(5);
    readonly int _first;
    readonly int _stave, _stump, _hoop, _lid, _board, _splinter, _shard, _neck, _foot, _bar, _ring, _wax;
    /// <summary>Shards come in this many shapes.</summary>
    const int Shards = 4;
    int _flying;

    public Rubble(Scene scene)
    {
        (_scene, _first) = (scene, scene.Objects.Count);
        // the colours of the kit's own wood, clay, iron and wax
        uint Tone(float r, float g, float b, float smooth = 0.2f) => scene.Material(Scene.Plain, new(r, g, b, 1f), Scene.None, Scene.None, smooth, Scene.None);
        uint wood = Tone(0.20f, 0.12f, 0.07f), split = Tone(0.30f, 0.20f, 0.12f), clay = Tone(0.42f, 0.21f, 0.12f), iron = Tone(0.10f, 0.10f, 0.11f, 0.5f), wax = Tone(0.78f, 0.72f, 0.56f);
        int Add(Raw raw, uint tone, int count, float rest)
        {
            _kinds.Add(new(scene.Add(raw), scene.Objects.Count - _first, count, rest));
            for (int i = 0; i < count; i++) scene.Place(_kinds[^1].Shape, tone, Pose.Still, Scene.None, 1);
            return _kinds.Count - 1;
        }
        _stave = Add(Splinters.Stave(0.80f, 0.115f, 0.055f, 1), wood, 48, 0.02f);
        _stump = Add(Splinters.Stave(0.42f, 0.11f, 0.02f, 2), split, 48, 0.014f);
        _hoop = Add(Splinters.Hoop(0.31f, 0.045f, 0.75f), iron, 16, 0.024f);
        _lid = Add(Splinters.Lid(0.27f, 3), wood, 16, 0.014f);
        _board = Add(Splinters.Board(0.85f, 0.15f, 0.024f, 4), wood, 40, 0.013f);
        _splinter = Add(Splinters.Board(0.34f, 0.05f, 0.018f, 5), split, 64, 0.01f);
        _shard = Add(Splinters.Shard(0.19f, 0.21f, 6), clay, 40, 0.02f);
        Add(Splinters.Shard(0.13f, 0.17f, 7), clay, 48, 0.014f);
        Add(Splinters.Shard(0.09f, 0.14f, 8), clay, 48, 0.011f);
        Add(Splinters.Shard(0.055f, 0.2f, 9), clay, 48, 0.008f);
        _neck = Add(Splinters.Neck(0.075f, 0.11f, 10), clay, 16, 0.05f);
        _foot = Add(Splinters.Lid(0.10f, 11), clay, 16, 0.014f);
        _bar = Add(Splinters.Board(0.60f, 0.026f, 0.026f, 12), iron, 12, 0.014f);
        _ring = Add(Splinters.Hoop(0.17f, 0.03f, 0.9f), iron, 6, 0.016f);
        _wax = Add(Splinters.Board(0.11f, 0.04f, 0.04f, 13), wax, 12, 0.021f);
        _bits = new Bit[scene.Objects.Count - _first];
        for (int i = 0; i < _bits.Length; i++) Hide(i);
    }

    float Roll(float a, float b) => a + (b - a) * _dice.NextSingle();
    Vector3 Any(float most) => new(Roll(-most, most), Roll(-most, most), Roll(-most, most));

    /// <param name="from">Whoever broke it stood about here: the pieces fly the other way.</param>
    public void Burst(in RaidLayout.Breakable b, Vector3 from)
    {
        Vector3 low = b.Low, size = b.High - b.Low, away = b.Middle - from;
        away.Y = 0f;
        away = away.LengthSquared() > 0.01f ? Vector3.Normalize(away) : Vector3.UnitZ;
        void Throw(int kind, int count, float force = 1f)
        {
            var k = _kinds[kind];
            for (; count > 0; count--)
            {
                _bits[k.First + k.Next] = new()
                {
                    At = low + size * new Vector3(Roll(0.15f, 0.85f), Roll(0.15f, 0.95f), Roll(0.15f, 0.85f)),
                    Speed = (away * Roll(0.4f, 3.2f) + new Vector3(Roll(-1.6f, 1.6f), Roll(0.6f, 3.6f), Roll(-1.6f, 1.6f))) * force,
                    Turn = Quaternion.CreateFromYawPitchRoll(Roll(0f, 6.3f), Roll(0f, 6.3f), Roll(0f, 6.3f)), Spin = Any(9f), Left = Life + Roll(0f, 4f), Size = Roll(0.85f, 1.15f),
                };
                k.Next = (k.Next + 1) % k.Count;
            }
        }
        switch (b.Of)
        {
            case RaidLayout.Stuff.Wood when b.Barrel:
                Throw(_stave, 11); Throw(_stump, 12); Throw(_splinter, 8, 1.2f); Throw(_hoop, 4, 0.7f); Throw(_lid, 4, 0.8f);
                break;
            case RaidLayout.Stuff.Wood:
                Throw(_board, 11, 0.8f); Throw(_stump, 5); Throw(_splinter, 16, 1.2f);
                break;
            case RaidLayout.Stuff.Clay:
                for (int i = 0; i < Shards; i++) Throw(_shard + i, 8 + 2 * i);
                Throw(_neck, 3, 0.8f); Throw(_foot, 3, 0.6f);
                break;
            default:
                Throw(_bar, 3); Throw(_ring, 1); Throw(_wax, 5);
                break;
        }
        _flying = _bits.Length;
    }

    void Hide(int i) => CollectionsMarshal.AsSpan(_scene.BoundsList)[_first + i].Sphere = new(0, 0, 0, -1e9f);

    /// <summary>Once a picture.</summary>
    public void Draw(ISolids solids, float dt)
    {
        if (_flying == 0) return;
        _flying = 0;
        var objects = CollectionsMarshal.AsSpan(_scene.Objects);
        var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList);
        foreach (var k in _kinds)
            for (int i = k.First; i < k.First + k.Count; i++)
            {
                ref var b = ref _bits[i];
                if (b.Left <= 0f) continue;
                b.Left -= dt;
                if (b.Left <= 0f) { Hide(i); continue; }
                _flying++;
                if (b.Lies) b.Turn = Quaternion.Slerp(b.Turn, Flat(b.Turn, b.Floor), MathF.Min(1f, dt * 14f));
                else Fly(ref b, solids, k.Rest, dt);
                var at = b.At - b.Floor * (0.12f * MathF.Max(0f, 1f - b.Left / Sink));
                var pose = Pose.Turned(b.Turn, at).Scaled(b.Size);
                var rows = Scene.Rows(pose);
                ref var o = ref objects[_first + i];
                (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z);
                bounds[_first + i].Sphere = new(pose.Move(k.Shape.Centre), k.Shape.Radius * b.Size);
            }
    }

    static void Fly(ref Bit b, ISolids solids, float rest, float dt)
    {
        b.Speed.Y -= Gravity * dt;
        float spin = b.Spin.Length();
        if (spin > 0.01f) b.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(b.Spin / spin, spin * dt) * b.Turn);
        var step = b.Speed * dt;
        float far = step.Length();
        if (far < 1e-5f || !solids.Ray(b.At, step / far, far + rest, out var hit)) { b.At += step; return; }
        b.At = hit.Point + hit.Normal * rest;
        b.Speed = Vector3.Reflect(b.Speed, hit.Normal) * 0.32f;
        b.Spin *= 0.5f;
        if (hit.Normal.Y > 0.6f && b.Speed.LengthSquared() < 0.7f) (b.Lies, b.Floor) = (true, hit.Normal);
    }

    /// <summary>The nearest way of lying flat on a ground, on whichever side is nearer to it.</summary>
    static Quaternion Flat(Quaternion turn, Vector3 ground)
    {
        var up = Vector3.Transform(Vector3.UnitY, turn);
        if (Vector3.Dot(up, ground) < 0f) ground = -ground;
        var axis = Vector3.Cross(up, ground);
        float sin = axis.Length();
        return sin < 1e-4f ? turn : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / sin, MathF.Atan2(sin, Vector3.Dot(up, ground))) * turn);
    }
}
