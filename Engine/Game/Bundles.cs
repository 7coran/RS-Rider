using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Loot;

namespace Sapien.Game;

/// <summary>What lies about: a tied sack for what somebody put down, a pack with its bedroll for whoever fell. Made with the scene.</summary>
sealed class Bundles
{
    /// <summary>So many are drawn at once, the first ones in the list.</summary>
    const int Most = 24;
    readonly record struct Bit(Shape Shape, Pose At, uint Tone);

    readonly Scene _scene;
    readonly int _first;
    readonly Bit[] _sack, _pack;
    int _used, _shown;

    public Bundles(Scene scene)
    {
        _scene = scene;
        uint Tone(float r, float g, float b, float smooth = 0.1f) => scene.Material(Scene.Plain, new(r, g, b, 1f), Scene.None, Scene.None, smooth, Scene.None);
        uint cloth = Tone(0.36f, 0.30f, 0.21f), hide = Tone(0.20f, 0.11f, 0.06f, 0.3f), wool = Tone(0.24f, 0.10f, 0.09f), rope = Tone(0.35f, 0.29f, 0.20f), iron = Tone(0.10f, 0.10f, 0.11f, 0.5f);
        Shape Turned(float deep, float folds, params (float, float)[] side) => scene.Add(Splinters.Turned(side, deep, folds));
        var strap = scene.UnitBox();
        static Pose Box(float x, float y, float z, float wide, float high, float deep) => new(Vector3.UnitX * wide, Vector3.UnitY * high, Vector3.UnitZ * deep, new(x, y, z));
        static Pose Lying(float y, float z) => new(Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ, new(0f, y, z));
        _sack = scene.Sack is { } own ? [new(own.shape, Pose.Still, own.material)] :
        [
            new(Turned(0.86f, 0.035f, (0f, 0.52f), (0.10f, 0.50f), (0.12f, 0.47f), (0.045f, 0.40f), (0.12f, 0.36f), (0.21f, 0.27f), (0.25f, 0.16f), (0.23f, 0.05f), (0.15f, 0f), (0f, 0f)), Pose.Still, cloth),
            new(Turned(1f, 0f, (0f, 0.42f), (0.058f, 0.415f), (0.066f, 0.40f), (0.058f, 0.385f), (0f, 0.38f)), Pose.Still, rope),
        ];
        _pack =
        [
            // fallen on its back, straps up, the bedroll above its head
            new(Turned(1.35f, 0.02f, (0f, 0.27f), (0.17f, 0.265f), (0.23f, 0.22f), (0.25f, 0.13f), (0.24f, 0.04f), (0.19f, 0f), (0f, 0f)), Pose.Still, hide),
            new(Turned(1f, 0.015f, (0f, 0.31f), (0.07f, 0.31f), (0.115f, 0.29f), (0.12f, 0f), (0.115f, -0.29f), (0.07f, -0.31f), (0f, -0.31f)), Lying(0.12f, 0.45f), wool),
            new(strap, Box(-0.11f, 0.255f, 0f, 0.045f, 0.05f, 0.52f), rope), new(strap, Box(0.11f, 0.255f, 0f, 0.045f, 0.05f, 0.52f), rope),
            new(strap, Box(-0.17f, 0.12f, 0.45f, 0.035f, 0.255f, 0.255f), rope), new(strap, Box(0.17f, 0.12f, 0.45f, 0.035f, 0.255f, 0.255f), rope),
            new(strap, Box(0f, 0.265f, -0.16f, 0.09f, 0.035f, 0.07f), iron),
        ];
        // which shape a place has never changes, so both kinds have their own
        _first = scene.Objects.Count;
        for (int i = 0; i < Most; i++) foreach (var kind in (ReadOnlySpan<Bit[]>)[_sack, _pack]) foreach (var b in kind) scene.Place(b.Shape, b.Tone, Pose.Still, Scene.None, 1);
        for (int i = 0; i < Most * (_sack.Length + _pack.Length); i++) Hide(i);
    }

    void Hide(int i) => CollectionsMarshal.AsSpan(_scene.BoundsList)[_first + i].Sphere = new(0, 0, 0, -1e9f);

    public void Begin() => _used = 0;

    public void Put(Vector3 at, float yaw, bool fallen)
    {
        if (_used >= Most) return;
        int first = _used++ * (_sack.Length + _pack.Length);
        Set(first, _sack, !fallen); Set(first + _sack.Length, _pack, fallen);
        void Set(int i, Bit[] kind, bool on)
        {
            foreach (var b in kind)
            {
                if (!on) { Hide(i++); continue; }
                var pose = Pose.Yaw(yaw, at).Then(b.At);
                var rows = Scene.Rows(pose);
                ref var o = ref CollectionsMarshal.AsSpan(_scene.Objects)[_first + i];
                (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z);
                CollectionsMarshal.AsSpan(_scene.BoundsList)[_first + i++].Sphere = new(pose.Move(b.Shape.Centre), b.Shape.Radius * pose.Widest);
            }
        }
    }

    public void End()
    {
        int each = _sack.Length + _pack.Length;
        for (int i = _used * each; i < _shown * each; i++) Hide(i);
        _shown = _used;
    }
}
