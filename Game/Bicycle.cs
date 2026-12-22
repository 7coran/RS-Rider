using System.Numerics;
using System.Runtime.InteropServices;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>Shapes of our own that move: like <see cref="Boxes"/>, but each keeps its shape. Made after the scene is closed.</summary>
sealed class Moved(Scene scene)
{
    readonly List<(int Object, Shape Shape)> _all = [];
    public int Add(Shape shape, uint tone) { _all.Add((scene.Objects.Count, shape)); scene.Place(shape, tone, Pose.Still, Scene.None, 1); Hide(_all.Count - 1); return _all.Count - 1; }
    public void Hide(int i) => CollectionsMarshal.AsSpan(scene.BoundsList)[_all[i].Object].Sphere = new(0, 0, 0, -1e9f);
    public void Put(int i, in Pose at, uint? tone = null)
    {
        var (n, shape) = _all[i]; var rows = Scene.Rows(at); ref var o = ref CollectionsMarshal.AsSpan(scene.Objects)[n];
        (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z); if (tone is { } t) o.Material = t;
        CollectionsMarshal.AsSpan(scene.BoundsList)[n].Sphere = new(at.Move(shape.Centre), shape.Radius * at.Right.Length());
    }
}

/// <summary>
/// The rider's bike until a modelled one arrives: round tubes, tyres, spokes and a chain, worked out here. Frame, wheels and drivetrain each take the colour of what is worn.
/// Built for the people of the level, who are small: 0.9 of a grown-up's.
/// </summary>
sealed class Bicycle
{
    const float R = 0.31f, Crank = 0.15f;
    static readonly Vector3 s_bottom = new(0, 0.265f, -0.02f), s_rear = new(0, R, -0.40f), s_front = new(0, R, 0.55f), s_saddle = new(0, 0.845f, -0.20f), s_seat = new(0, 0.70f, -0.155f), s_head = new(0, 0.735f, 0.385f), s_neck = new(0, 0.62f, 0.425f), s_bars = new(0, 0.815f, 0.44f);
    readonly Moved _moved; readonly int _frame, _fork, _dark, _bright, _chain; readonly int[] _tyre = new int[2], _rim = new int[2], _spokes = new int[2], _arm = new int[2], _pedal = new int[2];
    readonly uint[] _tones; readonly uint _black, _steel, _rubber, _grey;

    internal sealed class Mesh
    {
        readonly List<Vector3> _at = [], _normal = []; readonly List<int> _tris = [];
        /// <summary>A round tube along a line; thick at each point, or the same all along.</summary>
        public Mesh Tube(Vector3[] way, float[] thick, int sides = 10, bool closed = false, float flat = 1)
        {
            int first = _at.Count, n = way.Length; Vector3 side = default;
            for (int i = 0; i < n; i++)
            {
                var d = Vector3.Normalize(closed ? way[(i + 1) % n] - way[(i + n - 1) % n] : way[Math.Min(i + 1, n - 1)] - way[Math.Max(i - 1, 0)]);
                if (i == 0) side = Vector3.Normalize(Vector3.Cross(MathF.Abs(d.X) > 0.9f ? Vector3.UnitY : Vector3.UnitX, d)); else side = Vector3.Normalize(side - d * Vector3.Dot(side, d));
                var up = Vector3.Cross(d, side); float r = thick[Math.Min(i, thick.Length - 1)] / 2;
                for (int k = 0; k < sides; k++) { float a = k * MathF.Tau / sides; var o = side * MathF.Cos(a) * flat + up * MathF.Sin(a); _at.Add(way[i] + o * r); _normal.Add(Vector3.Normalize(side * MathF.Cos(a) / flat + up * MathF.Sin(a))); }
            }
            for (int i = 0; i < (closed ? n : n - 1); i++) for (int k = 0; k < sides; k++) { int a = first + i * sides + k, b = first + i * sides + (k + 1) % sides, c = first + (i + 1) % n * sides + k, e = first + (i + 1) % n * sides + (k + 1) % sides; _tris.AddRange([a, b, c, b, e, c]); }
            if (!closed) foreach (int end in new[] { 0, n - 1 })
            {
                var d = Vector3.Normalize(end == 0 ? way[0] - way[1] : way[^1] - way[^2]); int centre = _at.Count; _at.Add(way[end]); _normal.Add(d);
                for (int k = 0; k < sides; k++) { _at.Add(_at[first + end * sides + k]); _normal.Add(d); }
                for (int k = 0; k < sides; k++) { int a = centre + 1 + k, b = centre + 1 + (k + 1) % sides; if (end == 0) _tris.AddRange([centre, b, a]); else _tris.AddRange([centre, a, b]); }
            }
            return this;
        }
        public Mesh Tube(Vector3 a, Vector3 b, float thick, float end = 0, int sides = 10, float flat = 1) => Tube([a, b], [thick, end > 0 ? end : thick], sides, false, flat);
        public Mesh Ring(Vector3 at, float radius, float thick, int round = 48, int sides = 8, float flat = 1) => Tube([.. Enumerable.Range(0, round).Select(i => at + new Vector3(0, MathF.Cos(i * MathF.Tau / round), MathF.Sin(i * MathF.Tau / round)) * radius)], [thick], sides, true, flat);
        public Raw Made => new([.. _at], [.. _normal], new Vector2[_at.Count], [.. _tris]);
    }
    static Vector3 Smooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    static Vector3[] Curve(params Vector3[] p)
    {
        var all = new List<Vector3>();
        for (int i = 0; i + 1 < p.Length; i++) for (int k = 0; k < 6; k++) all.Add(Smooth(p[Math.Max(i - 1, 0)], p[i], p[i + 1], p[Math.Min(i + 2, p.Length - 1)], k / 6f));
        all.Add(p[^1]); return [.. all];
    }

    public Bicycle(Scene scene, Moved moved, uint[] tiers)
    {
        _moved = moved;
        uint T(float r, float g, float b, float shine) => scene.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);
        (_black, _steel, _rubber, _grey) = (T(0.10f, 0.10f, 0.11f, 0.45f), T(0.74f, 0.75f, 0.77f, 0.8f), T(0.07f, 0.07f, 0.075f, 0.15f), T(0.30f, 0.31f, 0.33f, 0.5f));
        _tones = tiers;
        int Add(Mesh m, uint tone) => moved.Add(scene.Add(m.Made), tone);

        var frame = new Mesh().Tube(s_bottom, s_neck + new Vector3(0, 0.02f, -0.01f), 0.052f, 0.056f).Tube(s_bottom, s_seat + new Vector3(0, 0.03f, -0.012f), 0.040f, 0.034f).Tube(s_seat, s_head, 0.034f, 0.042f)
            .Tube(s_neck - new Vector3(0, 0.02f, -0.008f), s_head + new Vector3(0, 0.02f, -0.006f), 0.054f, 0.048f).Tube([s_bottom - new Vector3(0.042f, 0, 0), s_bottom + new Vector3(0.042f, 0, 0)], [0.056f]);
        foreach (float x in new[] { -1f, 1f }) frame.Tube(Curve(s_bottom + new Vector3(x * 0.025f, 0, -0.02f), s_bottom + new Vector3(x * 0.045f, 0.02f, -0.18f), s_rear + new Vector3(x * 0.062f, 0, 0)), [0.026f, 0.024f, 0.022f, 0.018f]).Tube(Curve(s_seat + new Vector3(x * 0.012f, -0.03f, -0.01f), s_seat + new Vector3(x * 0.045f, -0.16f, -0.09f), s_rear + new Vector3(x * 0.062f, 0, 0)), [0.020f, 0.018f, 0.016f]);
        _frame = Add(frame, _tones[0]);
        var fork = new Mesh();
        foreach (float x in new[] { -1f, 1f }) fork.Tube(Curve(s_neck + new Vector3(0, -0.015f, 0.006f), s_neck + new Vector3(x * 0.045f, -0.07f, 0.024f), s_front + new Vector3(x * 0.052f, 0.12f, -0.055f), s_front + new Vector3(x * 0.052f, 0, 0)), [0.040f, 0.036f, 0.034f, 0.032f, 0.030f, 0.028f, 0.026f, 0.024f, 0.022f, 0.020f]);
        _fork = Add(fork, _tones[0]);
        // saddle, post, bars with drops, tape and hoods
        var dark = new Mesh().Tube(s_seat, s_saddle - new Vector3(0, 0.03f, 0), 0.026f)
            .Tube([s_saddle + new Vector3(0, 0.002f, -0.115f), s_saddle + new Vector3(0, 0.006f, -0.085f), s_saddle + new Vector3(0, 0, -0.03f), s_saddle + new Vector3(0, -0.004f, 0.04f), s_saddle + new Vector3(0, -0.006f, 0.11f), s_saddle + new Vector3(0, -0.014f, 0.128f)], [0.07f, 0.13f, 0.11f, 0.055f, 0.038f, 0.012f], 12, false, 1);
        dark.Tube(s_head + new Vector3(0, 0.01f, -0.004f), s_bars - new Vector3(0, 0.0f, 0.075f), 0.036f, 0.03f).Tube(s_bars - new Vector3(0, 0, 0.075f), s_bars, 0.032f);
        dark.Tube(Curve(s_bars + new Vector3(-0.17f, 0, 0), s_bars, s_bars + new Vector3(0.17f, 0, 0)), [0.028f]);
        foreach (float x in new[] { -1f, 1f })
        {
            Vector3 B(float a, float y, float z) => s_bars + new Vector3(x * a, y, z);
            dark.Tube(Curve(B(0.165f, 0, 0), B(0.185f, -0.004f, 0.02f), B(0.19f, -0.012f, 0.075f), B(0.192f, -0.055f, 0.10f), B(0.195f, -0.105f, 0.065f), B(0.198f, -0.115f, -0.01f)), [0.030f]);
            dark.Tube(Curve(B(0.19f, -0.004f, 0.065f), B(0.19f, 0.018f, 0.10f), B(0.19f, 0.045f, 0.125f)), [0.034f, 0.036f, 0.034f, 0.026f]).Tube(Curve(B(0.19f, 0.0f, 0.118f), B(0.192f, -0.05f, 0.135f), B(0.194f, -0.10f, 0.115f)), [0.014f, 0.012f, 0.01f]);
        }
        _dark = Add(dark, _black);
        // the things that shine: chainring, cassette, bottle cage, brakes
        var bright = new Mesh().Ring(s_bottom + new Vector3(0.045f, 0, 0), 0.078f, 0.010f, 40, 6).Ring(s_bottom + new Vector3(0.045f, 0, 0), 0.052f, 0.010f, 32, 6);
        for (int i = 0; i < 5; i++) { float a = i * MathF.Tau / 5; bright.Tube(s_bottom + new Vector3(0.045f, 0, 0), s_bottom + new Vector3(0.045f, MathF.Cos(a) * 0.078f, MathF.Sin(a) * 0.078f), 0.014f, 0.010f, 6); }
        for (int i = 0; i < 5; i++) bright.Ring(s_rear + new Vector3(0.028f + i * 0.006f, 0, 0), 0.045f - i * 0.006f, 0.006f, 24, 5);
        bright.Tube([s_front - new Vector3(0.06f, 0, 0), s_front + new Vector3(0.06f, 0, 0)], [0.018f]).Tube([s_rear - new Vector3(0.068f, 0, 0), s_rear + new Vector3(0.068f, 0, 0)], [0.018f]);
        _bright = Add(bright, _steel);
        var chain = new Mesh(); Vector3 c0 = s_bottom + new Vector3(0.045f, 0, 0), c1 = s_rear + new Vector3(0.045f, 0, 0), jockey = s_rear + new Vector3(0.045f, -0.13f, 0.02f);
        chain.Tube(c0 + new Vector3(0, 0.078f, -0.01f), c1 + new Vector3(0, 0.036f, 0), 0.009f, 0, 6).Tube(c0 + new Vector3(0, -0.078f, -0.01f), jockey, 0.009f, 0, 6).Tube(c1 + new Vector3(0.006f, -0.03f, 0), jockey + new Vector3(0.006f, 0, 0), 0.022f, 0.016f, 6).Ring(jockey, 0.02f, 0.01f, 16, 5).Ring(c1 + new Vector3(0, -0.075f, 0.02f), 0.02f, 0.01f, 16, 5);
        _chain = Add(chain, _grey);

        var tyre = scene.Add(new Mesh().Ring(default, R - 0.013f, 0.028f, 64, 10).Made); var rim = scene.Add(new Mesh().Ring(default, R - 0.040f, 0.032f, 64, 8, 0.62f).Made);
        var spokes = new Mesh().Tube([new(-0.03f, 0, 0), new(0.03f, 0, 0)], [0.034f]);
        for (int i = 0; i < 20; i++) { float a = i * MathF.Tau / 20, b = a + (i % 4 < 2 ? 0.55f : -0.55f), x = i % 2 == 0 ? 0.024f : -0.024f; spokes.Tube(new(x, MathF.Cos(b) * 0.017f, MathF.Sin(b) * 0.017f), new(x * 0.1f, MathF.Cos(a) * (R - 0.05f), MathF.Sin(a) * (R - 0.05f)), 0.0045f, 0, 4); }
        var turning = scene.Add(spokes.Made);
        for (int i = 0; i < 2; i++) { _tyre[i] = moved.Add(tyre, _rubber); _rim[i] = moved.Add(rim, _black); _spokes[i] = moved.Add(turning, _steel); }
        var arm = scene.Add(new Mesh().Tube([new(0, 0, 0), new(0, -Crank * 0.5f, 0), new(0, -Crank, 0)], [0.034f, 0.024f, 0.026f], 8, false, 0.6f).Made); var pedal = scene.Add(new Mesh().Tube([new(0.045f, 0, 0), new(0.045f, 0, 0)], [0.022f], 6).Tube([new(0, 0, -0.045f), new(0, 0, 0.045f)], [0.05f], 6, false, 1.5f).Made);
        for (int i = 0; i < 2; i++) { _arm[i] = moved.Add(arm, _black); _pedal[i] = moved.Add(pedal, _grey); }
    }

    static Quaternion About(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, a);
    static Pose Turned(in Pose on, Vector3 at, float a) { var q = About(a); return new(on.Turn(Vector3.Transform(Vector3.UnitX, q)), on.Turn(Vector3.Transform(Vector3.UnitY, q)), on.Turn(Vector3.Transform(Vector3.UnitZ, q)), on.Move(at)); }
    static Vector3 Pedal(int side, float turn) { float a = turn + (side == 0 ? 0 : MathF.PI); return s_bottom + new Vector3((side == 0 ? 1 : -1) * 0.10f, MathF.Cos(a) * Crank, MathF.Sin(a) * Crank); }

    /// <param name="pose">Where the bike stands: x to its right, z ahead, the ground at 0.</param>
    /// <param name="ghost">One tone for all of it, for a rider who is not really there.</param>
    public void Put(in Pose pose, float turn, float wheel, Hero h, uint? ghost = null)
    {
        if (ghost is { } g)
        {
            foreach (int i in (int[])[_frame, _fork, _dark, _bright, _chain]) _moved.Put(i, pose, g);
            for (int i = 0; i < 2; i++)
            {
                var at = Turned(pose, i == 0 ? s_rear : s_front, wheel); foreach (int k in (int[])[_tyre[i], _rim[i], _spokes[i]]) _moved.Put(k, at, g);
                _moved.Put(_arm[i], Turned(pose, s_bottom + new Vector3((i == 0 ? 1 : -1) * 0.058f, 0, 0), turn + (i == 0 ? MathF.PI : 0)), g); _moved.Put(_pedal[i], Turned(pose, Pedal(i, turn), 0), g);
            }
            return;
        }
        int Tier(Slot s) => h.Worn[0, (int)s]?.Tier ?? 0;
        _moved.Put(_frame, pose, _tones[Tier(Slot.Frame)]); _moved.Put(_fork, pose, _tones[Tier(Slot.Frame)]); _moved.Put(_dark, pose); _moved.Put(_chain, pose); _moved.Put(_bright, pose, Tier(Slot.Drivetrain) == 0 ? _steel : _tones[Tier(Slot.Drivetrain)]);
        for (int i = 0; i < 2; i++)
        {
            var at = Turned(pose, i == 0 ? s_rear : s_front, wheel);
            _moved.Put(_tyre[i], at); _moved.Put(_rim[i], at, Tier(Slot.Wheels) == 0 ? _black : _tones[Tier(Slot.Wheels)]); _moved.Put(_spokes[i], at);
            _moved.Put(_arm[i], Turned(pose, s_bottom + new Vector3((i == 0 ? 1 : -1) * 0.058f, 0, 0), turn + (i == 0 ? MathF.PI : 0))); _moved.Put(_pedal[i], Turned(pose, Pedal(i, turn), 0));
        }
    }
    /// <summary>Somebody else's: a frame of one colour, everything else plain.</summary>
    public void Put(in Pose pose, float turn, float wheel, uint frame)
    {
        _moved.Put(_frame, pose, frame); _moved.Put(_fork, pose, frame); _moved.Put(_dark, pose); _moved.Put(_chain, pose); _moved.Put(_bright, pose);
        for (int i = 0; i < 2; i++)
        {
            var at = Turned(pose, i == 0 ? s_rear : s_front, wheel); _moved.Put(_tyre[i], at); _moved.Put(_rim[i], at); _moved.Put(_spokes[i], at);
            _moved.Put(_arm[i], Turned(pose, s_bottom + new Vector3((i == 0 ? 1 : -1) * 0.058f, 0, 0), turn + (i == 0 ? MathF.PI : 0))); _moved.Put(_pedal[i], Turned(pose, Pedal(i, turn), 0));
        }
    }
    public void Hide() { foreach (int i in (int[])[_frame, _fork, _dark, _bright, _chain, .. _tyre, .. _rim, .. _spokes, .. _arm, .. _pedal]) _moved.Hide(i); }

    /// <summary>How somebody of this build sits on it.</summary>
    /// <param name="push">0 upright to 1 low over the bars.</param>
    public static Puppet.Pose Sit(Puppet who, float turn, float push, float time, bool stands = false)
    {
        float leg = who.Thigh + who.Shin; var p = new Puppet.Pose();
        float sway = MathF.Sin(turn) * (0.008f + 0.016f * push);
        // as high as their legs reach: nearly straight at the bottom of the turn
        p.Hips = new(sway, MathF.Max(s_saddle.Y + 0.045f, s_bottom.Y - Crank + who.Sole * 0.75f + leg * 0.955f), s_saddle.Z - 0.02f);
        if (stands) p.Hips += new Vector3(sway * 3, 0.06f, 0.14f);
        p.Bow = 0.52f + 0.14f * push; p.Back = 0.30f + 0.20f * push + 0.012f * MathF.Sin(time * 2.2f); p.Nod = -(p.Bow + p.Back) * 0.80f; p.Roll = sway * 0.8f;
        for (int s = 0; s < 2; s++)
        {
            float a = turn + (s == 0 ? 0 : MathF.PI); var pedal = Pedal(s, turn);
            // the heel comes up on the way back and drops as it pushes
            float toe = 0.08f - 0.24f * MathF.Sin(a); var ankle = pedal + new Vector3(-(s == 0 ? 1 : -1) * 0.012f, 0.018f + who.Sole * 0.92f + 0.035f * toe, -0.075f);
            var hand = s_bars + new Vector3((s == 0 ? 1 : -1) * 0.19f, 0.026f, 0.055f);
            if (s == 0) (p.FootL, p.ToeL, p.HandL) = (ankle, toe, hand); else (p.FootR, p.ToeR, p.HandR) = (ankle, toe, hand);
        }
        p.Elbow = new(0.55f, -0.7f, -0.25f); p.Grip = -0.1f;
        return p;
    }
}
