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
    /// <summary>Where they are among the scene's objects.</summary>
    public IEnumerable<int> Objects => _all.Select(a => a.Object);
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

    /// <summary>How somebody is on the bike at one moment; <see cref="Saddle"/> lets all of it glide. Sides are the bike's: right is above 0.</summary>
    public struct Seat
    {
        /// <summary>Radians of the cranks and of the bars.</summary>
        public float Turn, Steer; /// <summary>0 upright to 1 low over the bars; 0 in the saddle to 1 up on the pedals.</summary>
        public float Low, Stand; /// <summary>How hard the legs push, 0 to 1, and how far they rest with the pedals level.</summary>
        public float Drive, Rest;
        /// <summary>Radians the bike leans further than its rider, and how far their head is held against their own lean.</summary>
        public float Over, Level; /// <summary>Radians the head looks aside, and how far the knee on that side opens.</summary>
        public float Look, Knee;
        /// <summary>-1 hands on the tops of the bars, 0 on the hoods, 1 down in the drops.</summary>
        public float Hold; /// <summary>How deep the breath is just now, in radians of the back; metres the saddle has come up under them.</summary>
        public float Breath, Heave;
        /// <summary>0 to 1: a foot has left its pedal for the ground; which one, and how the ground lies to the bike.</summary>
        public float Down, Ground; public int Foot;
    }
    /// <summary>How somebody of this build sits on it while nothing else happens.</summary>
    /// <param name="push">0 upright to 1 low over the bars.</param>
    public static Puppet.Pose Sit(Puppet who, float turn, float push, float time) => Sit(who, new() { Turn = turn, Low = push, Drive = push, Breath = 0.012f * MathF.Sin(time * 2.2f) });
    /// <summary>Radians a back goes down at most.</summary>
    const float Lowest = 1.38f;
    /// <summary>These shoes stand a little further over the pedal than a racer's: it spares the ankles, for the saddle is low for long legs.</summary>
    public const float Ball = 0.85f;
    /// <summary>Where an ankle is when the ball of the foot rests on a point, the toes so far down.</summary>
    static Vector3 Ankle(Puppet who, Vector3 on, float toe) { var (sin, cos) = MathF.SinCos(toe); float sole = who.Sole * 0.92f, ball = who.Ball * Ball; return on + new Vector3(0, sole * cos + ball * sin, sole * sin - ball * cos); }
    /// <summary>The pedal's top under the middle of a shoe.</summary>
    public static Vector3 Tread(int side, float turn) => Pedal(side, turn) + new Vector3((side == 0 ? -1 : 1) * 0.012f, 0.018f, 0);
    /// <summary>Radians the toes point down. The heel drops as it pushes and comes up on the way back; at rest and on the pedals' level it hardly moves.</summary>
    static float Toe(in Seat s, float a) => 0.17f + 0.10f * s.Stand - (0.25f - 0.03f * s.Stand) * (1 - 0.75f * s.Rest) * MathF.Sin(a - 0.15f) - 0.03f * s.Rest;

    public static Puppet.Pose Sit(Puppet who, in Seat s)
    {
        var p = new Puppet.Pose(); float leg = who.Thigh + who.Shin, push = MathF.Sin(s.Turn - 0.25f) * s.Drive, up = s.Stand, trunk = 1 - 0.35f * s.Down;
        // what stays upright while the bike goes over under it, in the bike's axes
        var (sin, cos) = MathF.SinCos(s.Over); Vector3 Free(Vector3 v) => new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
        p.Bow = (0.42f + 0.26f * s.Low + 0.10f * up) * trunk; p.Back = (0.27f + 0.20f * s.Low + 0.06f * up) * trunk + s.Breath; p.Nod = -(p.Bow + p.Back - s.Breath) * 0.80f - s.Breath * 0.9f;
        // in the saddle as high as their legs reach, nearly straight at the bottom of the turn; on the pedals right above them
        var hips = new Vector3(0.012f * push, MathF.Max(s_saddle.Y + 0.04f, s_bottom.Y - Crank + who.Sole * 0.75f + leg * 0.935f) - s.Heave, s_saddle.Z - 0.02f);
        // children sit on the tip of the saddle, for nobody lies lower than that; where even this is too far their hands end before the bars
        { var (top, _) = who.Shoulders(new() { Hips = hips, Bow = Lowest }); float down = top.Y - s_bars.Y - 0.026f, arm = who.Arm * 0.92f; hips.Z += Math.Clamp(s_bars.Z + 0.055f - top.Z - MathF.Sqrt(MathF.Max(0, arm * arm - down * down)), 0, 0.14f); }
        if (up > 0)
        {
            var low = Ankle(who, Tread(0, MathF.PI), Toe(s, MathF.PI)); var joint = Vector3.Transform(who.Hip, About(p.Bow)); float z = -0.055f + 0.03f * s.Low, dz = z + joint.Z - low.Z, dx = joint.X - low.X, reach = leg * 0.975f;
            // the weight goes over onto the leg that pushes, and sinks a little with it twice a turn
            var above = Free(new(0.022f * push, low.Y + MathF.Sqrt(MathF.Max(0, reach * reach - dz * dz - dx * dx)) - joint.Y - 0.012f + 0.010f * MathF.Cos(2 * s.Turn) * s.Drive, z)); hips = Vector3.Lerp(hips, above, up);
        }
        // a saddle takes the hips along; shoulders and head stay out of it, and go a little against the hips
        p.Roll = s.Over * (0.45f + 0.45f * up) + 0.025f * push * (1 - up); p.Side = s.Over - p.Roll - 0.012f * push; p.Level = s.Level; p.Look = s.Look; p.Twist = 0.10f * s.Look - (0.018f + 0.035f * up) * push;
        var bars = Steered(s.Steer); float tops = MathF.Max(0, -s.Hold), drops = MathF.Max(0, s.Hold); p.Elbow = new(0.55f + 0.25f * s.Low + 0.2f * up, -0.7f, -0.25f); p.Grip = -0.1f + 0.25f * drops;
        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? 1 : -1, a = s.Turn + (k == 0 ? 0 : MathF.PI), toe = Toe(s, a); var ankle = Ankle(who, Tread(k, s.Turn), toe);
            var hand = Vector3.Lerp(Vector3.Lerp(new(0.19f, 0.026f, 0.055f), new(0.125f, 0.034f, -0.035f), tops), new(0.197f, -0.070f, -0.015f), drops); hand.X += 0.03f * MathF.Sin(MathF.PI * MathF.Abs(s.Hold)); hand = bars.Move(s_bars + hand with { X = hand.X * side } - s_neck);
            float knee = 0.35f * MathF.Max(0, s.Knee * side);
            if (k == s.Foot && s.Down > 0)
            {
                // off the pedal, out and down; the hips come off the saddle towards it
                float g = s.Down, toes = 0.20f, x = 0.27f; var ground = Ankle(who, new(x * side, x * MathF.Tan(s.Ground), 0.12f), toes); ankle = Vector3.Lerp(ankle, ground, g) + new Vector3(side * 0.05f, 0.03f, 0) * MathF.Sin(MathF.PI * g); toe += (toes - toe) * g; knee += 0.10f * g;
                var joint = Vector3.Transform(new(who.Hip.X * side, who.Hip.Y, who.Hip.Z), About(p.Bow)); var stands = new Vector3(0.035f * side, hips.Y, 0); var to = stands + joint - ground; float reach = leg * 0.975f; stands.Y = MathF.Min(hips.Y, ground.Y + MathF.Sqrt(MathF.Max(0.01f, reach * reach - to.X * to.X - to.Z * to.Z)) - joint.Y); hips = Vector3.Lerp(hips, stands, g);
            }
            if (k == 0) (p.FootL, p.ToeL, p.HandL, p.KneeL) = (ankle, toe, hand, knee); else (p.FootR, p.ToeR, p.HandR, p.KneeR) = (ankle, toe, hand, knee);
        }
        p.Hips = hips;
        // arms are as long as they are: whoever sits too upright to reach the bars bends down to them
        // Both arms are asked together, and the limit comes softly: the bike rocks under the hands without the head nodding along
        float want = 0; for (int i = 0; i < 5; i++)
        {
            var (l, r) = who.Shoulders(p); float far = (Vector3.Distance(l, p.HandL) + Vector3.Distance(r, p.HandR)) / 2; const float Soft = 0.012f; if (i == 0) { float over = (far - who.Arm * 0.925f) / Soft; if (over < -6) break; want = far - Soft * MathF.Log(1 + MathF.Exp(over)); }
            far -= want; float bow = Math.Clamp(far * 3, -0.4f, MathF.Max(0, Lowest - p.Bow - p.Back)); p.Bow += bow; p.Nod -= bow * 0.85f;
        }
        return p;
    }
}
