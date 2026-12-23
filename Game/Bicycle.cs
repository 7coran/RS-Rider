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
/// A bike of four shapes, one for each two tiers, in the metal of what is worn: frame, wheels and drivetrain each their own. The shapes are made by tools/models/bike.py, which
/// knows the same points as this. Built for the people of the level, who are small: 0.9 of a grown-up's.
/// </summary>
sealed class Bicycle
{
    const float R = 0.31f, Crank = 0.15f;
    static readonly Vector3 s_bottom = new(0, 0.265f, -0.02f), s_rear = new(0, R, -0.40f), s_front = new(0, R, 0.55f), s_saddle = new(0, 0.845f, -0.20f), s_head = new(0, 0.735f, 0.385f), s_neck = new(0, 0.62f, 0.425f), s_bars = new(0, 0.815f, 0.44f);
    static readonly string[] s_parts = ["frame", "fork", "chain", "front", "rear", "sprockets", "ring", "arm", "pedal", "pedal"];
    enum Part { Frame, Fork, Chain, Front, Rear, Sprockets, Ring, Arm, PedalR, PedalL }
    readonly Things.Made[][] _made; readonly Things.Thing[] _at;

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
    /// <summary>Metres from one saddle to the next on a frame for several (tools/models/bosses.py, tandem).</summary>
    public const float Step = 0.66f;
    readonly Things.Made[] _bags = []; readonly Things.Thing? _bag, _roll;
    /// <summary>Bells for the bars and flags behind the saddle: all by a name of Rules/Items.cs that lie in Content/models/bike.</summary>
    public static readonly string[] Trophies = Outfit.There("bike", "bell_", "flag_");
    readonly Dictionary<string, Things.Made> _shows = []; readonly Things.Thing?[] _shown = new Things.Thing?[2]; public string? Bell, Flag;
    /// <summary>0 to 2: a pouch, more on the frame and the bars, all of it with panniers; -1 without any.</summary>
    public int Bags = -1;
    /// <summary>Which of them holds so many kilos.</summary>
    public static int Holds(float kilos) => kilos < 14 ? 0 : kilos < 20 ? 1 : 2;
    readonly int _seats; readonly Things.Made? _frame; readonly Things.Thing? _long; readonly Things.Thing[] _more = [];
    /// <param name="seats">Three: the brothers' bike, one frame with three of everything that turns.</param>
    public Bicycle(Scene scene, int seats = 1)
    {
        _seats = seats;
        var things = Things.Of(scene) ?? throw new FileNotFoundException("The bike's models are missing: Content/models");
        _made = [.. s_parts.Select(p => Enumerable.Range(1, 4).Select(k => things.Get($"bike/{p}_{k}")).ToArray())]; _at = [.. _made.Select(m => things.Place(m))];
        if (seats == 1 && things.Has("bike/bag2")) { _bags = [.. ((string[])["bag0", "bag1", "bag2", "roll"]).Select(b => things.Get("bike/" + b))]; _bag = things.Place(_bags[..3]); _roll = things.Place(_bags[3]); }
        // all of them are read here, before the first picture; there is one place for a bell and one for a flag, whichever it is
        if (seats == 1) for (int i = 0; i < 2; i++) if (Trophies.Where(t => t.StartsWith(i == 0 ? "bell_" : "flag_")).ToArray() is { Length: > 0 } kind) { foreach (string t in kind) _shows[t] = things.Get("bike/" + t); _shown[i] = things.Place([.. kind.Select(t => _shows[t])]); }
        // the flag flies right where the view is kept clear of leaves
        foreach (var own in (Things.Thing?[])[_bag, _roll, .. _shown]) if (own != null) own.Stays = true;
        if (seats > 1) { _frame = things.Get("bike/triple"); _long = things.Place(_frame); _more = [.. Enumerable.Range(0, (seats - 1) * 4).Select(i => things.Place(_made[(int)Part.Ring + i % 4]))]; }
    }

    static Quaternion About(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, a);
    static Pose Turned(in Pose on, Vector3 at, float a) { var q = About(a); return new(on.Turn(Vector3.Transform(Vector3.UnitX, q)), on.Turn(Vector3.Transform(Vector3.UnitY, q)), on.Turn(Vector3.Transform(Vector3.UnitZ, q)), on.Move(at)); }
    static Vector3 Pedal(int side, float turn) { float a = turn + (side == 0 ? 0 : MathF.PI); return s_bottom + new Vector3((side == 0 ? 1 : -1) * 0.10f, MathF.Cos(a) * Crank, MathF.Sin(a) * Crank); }

    /// <param name="pose">Where the bike stands: x to its right, z ahead, the ground at 0.</param>
    /// <param name="ghost">One tone for all of it, for a rider who is not really there.</param>
    /// <param name="steer">Radians the bars are turned, to the right.</param>
    public void Put(in Pose pose, float turn, float wheel, Hero h, uint? ghost = null, float steer = 0)
    {
        int Tier(Slot s) => h.Worn[0, (int)s]?.Tier ?? 0;
        (Bags, Bell, Flag) = (Holds(h.Room), h.Shown.GetValueOrDefault("bell"), h.Shown.GetValueOrDefault("flag")); Put(pose, turn, wheel, Tier(Slot.Frame), Tier(Slot.Wheels), Tier(Slot.Drivetrain), ghost, steer);
    }
    public void Put(in Pose pose, float turn, float wheel, int frame, int wheels, int drive, uint? ghost = null, float steer = 0)
    {
        if (_seats > 1)
        {
            void Of(Things.Thing t, Part p, in Pose at) => t.Put(_made[(int)p][1], at, 1, ghost); var far = pose.Then(new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new(0, 0, Step * (_seats - 1)))); _long!.Put(_frame!, pose, 0, ghost);
            Of(_at[(int)Part.Front], Part.Front, Turned(far, s_front, wheel)); Of(_at[(int)Part.Rear], Part.Rear, Turned(pose, s_rear, wheel)); Of(_at[(int)Part.Sprockets], Part.Sprockets, Turned(pose, s_rear, wheel)); Of(_at[(int)Part.Chain], Part.Chain, pose);
            for (int i = 0; i < _seats; i++) for (int k = 0; k < 4; k++)
            {
                var o = new Vector3(0, 0, Step * i); var p = Part.Ring + k; var t = i == 0 ? _at[(int)p] : _more[(i - 1) * 4 + k]; Of(t, p, k switch { 0 => Turned(pose, s_bottom + o, turn + MathF.PI), 1 => Turned(pose, s_bottom + o, turn), _ => Turned(pose, Pedal(k - 2, turn) + o, 0) });
            }
            return;
        }
        void One(Part p, in Pose at, int tier) => _at[(int)p].Put(_made[(int)p][Math.Clamp(tier / 2, 0, 3)], at, tier, ghost);
        var fork = pose.Then(Steered(steer)); var rear = Turned(pose, s_rear, wheel);
        One(Part.Frame, pose, frame); One(Part.Fork, fork, frame); One(Part.Front, Turned(fork, s_front - s_neck, wheel), wheels); One(Part.Rear, rear, wheels); One(Part.Sprockets, rear, drive); One(Part.Chain, pose, drive);
        One(Part.Ring, Turned(pose, s_bottom, turn + MathF.PI), drive); One(Part.Arm, Turned(pose, s_bottom, turn), drive); One(Part.PedalR, Turned(pose, Pedal(0, turn), 0), drive); One(Part.PedalL, Turned(pose, Pedal(1, turn), 0), drive);
        if (_bag != null) { if (Bags >= 0) _bag.Put(_bags[Bags], pose, 0, ghost); else _bag.Hide(); if (Bags > 0) _roll!.Put(_bags[3], fork, 0, ghost); else _roll!.Hide(); }
        for (int i = 0; i < 2; i++) if (_shown[i] is { } t) { if ((i == 0 ? Bell : Flag) is { } what && _shows.TryGetValue(what, out var made)) t.Put(made, i == 0 ? fork : pose, 0, ghost); else t.Hide(); }
    }
    /// <summary>The fork and all it carries, turned about the head tube.</summary>
    static Pose Steered(float a) => Pose.Turned(Quaternion.CreateFromAxisAngle(Vector3.Normalize(s_head - s_neck), a), s_neck);
    public void Hide() { foreach (var t in _at) t.Hide(); foreach (var t in _more) t.Hide(); _long?.Hide(); _bag?.Hide(); _roll?.Hide(); foreach (var t in _shown) t?.Hide(); }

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
            float toe = 0.08f - 0.24f * MathF.Sin(a); var ankle = pedal + new Vector3(-(s == 0 ? 1 : -1) * 0.012f, 0.018f + who.Sole * 0.92f + 0.035f * toe, -who.Ball);
            var hand = s_bars + new Vector3((s == 0 ? 1 : -1) * 0.19f, 0.026f, 0.03f);
            if (s == 0) (p.FootL, p.ToeL, p.HandL) = (ankle, toe, hand); else (p.FootR, p.ToeR, p.HandR) = (ankle, toe, hand);
        }
        p.Elbow = new(0.55f, -0.7f, -0.25f); p.Grip = -0.1f;
        // whoever has shorter arms leans further, or their hands would hang in the air behind the bars
        float lacks = who.Short(p), more = 0;
        for (int i = 0; i < 4 && lacks > 0.001f; i++) { const float Try = 0.02f; float bow = p.Bow; p.Bow = bow + Try; float gains = (lacks - who.Short(p)) / Try, by = Math.Min(gains > 0.02f ? lacks / gains : 0, 0.35f - more); more += by; p.Bow = bow + by; lacks = who.Short(p); }
        p.Nod -= more * 0.80f;
        return p;
    }
}
