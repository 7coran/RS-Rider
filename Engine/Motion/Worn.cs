using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// The bones no clip moves, worked out from the finished pose: armour plates (Plate.UpperArm.L, elbows, knees, skirts on Plate.UpperLeg.L) turn part of the way with the limb
/// below them, the flaps before and behind (FlapF, FlapB) swing with the higher thigh, a tail (Tail1 ..) trails the hips on springs and balances
/// the steps, wings (Wing.L, Wing2.L ..) ride the back and open in the air (feathered ones with fans: <see cref="Wings"/>), a jaw opens with a blow or a shout, a weapon (Held.R) lies in the fist,
/// fingers (Fingers.L, Fingers2.L, Thumb.L) close round it. A body has those it has.
/// </summary>
sealed class Worn
{
    public static readonly int[] Plated = [Bone.UpperArmL, Bone.UpperArmR, Bone.LowerArmL, Bone.LowerArmR, Bone.LowerLegL, Bone.LowerLegR, Bone.UpperLegL, Bone.UpperLegR];
    const float ShoulderShare = 0.6f, JointShare = 0.5f;
    const int MostSprings = 16;

    /// <summary>A spring at the end of each bone of a tail or wing, in the world.</summary>
    [System.Runtime.CompilerServices.InlineArray(MostSprings)]
    public struct Ends { Vector3 _0; }
    public struct Memory
    {
        public Ends Tip, Speed;
        public Vector3 Hips;
        public float Pace, Time, Open, Jaw;
        public Wings.Memory Wings;
        /// <summary>How far each hand is closed: 0 flat, 1 round a weapon.</summary>
        public float GripL, GripR;
        internal Dropped.Memory FallenL, FallenR;
        public bool Primed;
    }

    /// <summary>What it needs to know besides the pose.</summary>
    public struct Moment { public Vector3 At; public Quaternion Facing; public float Step, Air, Rising, Low, Shout, Dt, GripL, GripR, LaidL; public bool Tucked; public Held Left, Right; public float Dead; public IGround? Ground; }

    /// <summary>The bones of one hand's fingers, the lines they turn about, and the degrees they are bent at rest, all as the body was made.</summary>
    struct Hand { public int Bone, Near, Far, Thumb, Side; public Vector3 Across, ThumbAcross; public float ThumbTurn; public float NearRest, FarRest; }
    struct Chain { public int First, Count, Side; public bool Wing; }
    readonly (int Plate, int Limb, float Share)[] _plates;
    readonly int _front, _back, _jaw, _heldL, _heldR;
    readonly int[] _earL, _earR;
    readonly Wings? _wings;
    readonly Hand[] _hands;
    readonly Chain[] _chains;
    readonly int[] _links;                // bones of all chains, root to tip
    readonly Vector3[] _along;            // from each one's joint to the next, at rest
    readonly float[] _thighRest = new float[2], _thighOut = new float[2];
    readonly Body _body;

    public Worn(Body body)
    {
        _body = body;
        var made = body.Made;
        _plates = [.. Plated.Select((limb, i) => (made.Find("Plate." + Bone.Names[limb]), limb, i < 2 || i > 5 ? ShoulderShare : JointShare)).Where(p => p.Item1 >= 0)];
        (_front, _back, _jaw) = (made.Find("FlapF"), made.Find("FlapB"), made.Find("Jaw"));
        (_heldL, _heldR) = (made.Find("Held.L"), made.Find("Held.R"));
        (_earL, _earR) = (Named("Ear.L"), Named("Ear.R"));
        int[] Named(string b) => made.Find(b) is >= 0 and var i ? [i] : [];
        for (int s = 0; s < 2; s++)
        {
            int up = Bone.Leg(s);
            var d = Vector3.Normalize(body.Rest[up + 1] - body.Rest[up]);
            (_thighRest[s], _thighOut[s]) = (MathF.Atan2(d.Z, -d.Y), MathF.Abs(d.X));
        }
        var hands = new List<Hand>();
        for (int s = 0; s < 2; s++)
        {
            string side = s == 0 ? ".L" : ".R";
            int hand = s == 0 ? Bone.HandL : Bone.HandR, near = made.Find("Fingers" + side), far = made.Find("Fingers2" + side), thumb = made.Find("Thumb" + side);
            if (near < 0) continue;
            Vector3 Along(int bone) => Turn(made.Axes[bone], Vector3.UnitY);
            var ahead = Vector3.Normalize(made.Joints[near] - made.Joints[hand]);
            // the thumb grows out of one edge of the hand: the fingers close about the line from that edge to the other, on the side of the thing held
            var fist = Turn(Quaternion.Conjugate(body.Align[hand]), body.Fists[s]);
            var edge = thumb < 0 ? Vector3.UnitZ : made.Joints[thumb] - made.Joints[hand];
            edge = Vector3.Normalize(edge - ahead * Vector3.Dot(edge, ahead));
            var palm = far >= 0 ? Body.Palm(made, s, ahead, edge) : Vector3.Cross(edge, ahead);
            if (far < 0 && Vector3.Dot(palm, fist) < 0f) palm = -palm;
            float Bent(int bone) => bone < 0 ? 0f : MathF.Atan2(Vector3.Dot(Along(bone), palm), Vector3.Dot(Along(bone), ahead)) * Deg;
            var over = thumb < 0 ? default : Vector3.Cross(Along(thumb), palm * 0.55f + ahead * 0.8f - edge * 0.25f); // over the closed fingers
            hands.Add(new() { Bone = hand, Near = near, Far = far, Thumb = thumb, Side = s, Across = Vector3.Cross(ahead, palm), ThumbTurn = thumb < 0 ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(Along(thumb), Vector3.Normalize(palm * 0.55f + ahead * 0.8f - edge * 0.25f)), -1f, 1f)) * Deg, ThumbAcross = over.LengthSquared() > 1e-4f ? Vector3.Normalize(over) : Vector3.UnitX, NearRest = Bent(near), FarRest = Bent(far) });
        }
        _hands = [.. hands];
        var chains = new List<Chain>();
        var links = new List<int>();
        void Add(Func<int, string> name, bool wing, int side)
        {
            int first = links.Count;
            for (int k = 1; made.Find(name(k)) is >= 0 and var b && links.Count < MostSprings; k++) links.Add(b);
            if (links.Count > first) chains.Add(new() { First = first, Count = links.Count - first, Wing = wing, Side = side });
        }
        Add(k => "Tail" + k, false, 0);
        _wings = Wings.On(made);
        if (_wings == null)
        {
            Add(k => k == 1 ? "Wing.L" : $"Wing{k}.L", true, 0);
            Add(k => k == 1 ? "Wing.R" : $"Wing{k}.R", true, 1);
        }
        (_chains, _links, _along) = ([.. chains], [.. links], new Vector3[links.Count]);
        foreach (var c in _chains)
            for (int i = c.First; i < c.First + c.Count; i++)
            {
                bool tip = i == c.First + c.Count - 1;
                _along[i] = !tip ? body.Rest[_links[i + 1]] - body.Rest[_links[i]] : c.Count > 1 ? body.Rest[_links[i]] - body.Rest[_links[i - 1]] : new(0f, 0f, -0.15f);
            }
    }

    /// <summary>Fills in turns and joints from bone 21 on.</summary>
    public void Finish(ref Memory m, in Moment now, Span<Quaternion> turns, Span<Vector3> at)
    {
        var rest = _body.Rest;
        var parent = _body.Parent;
        for (int i = Bone.Count; i < rest.Length; i++) turns[i] = turns[parent[i]];
        foreach (var (plate, limb, share) in _plates)
        {
            var from = turns[Bone.Parent[limb]];
            var way = Quaternion.Conjugate(from) * turns[limb];
            turns[plate] = from * (limb is Bone.UpperLegL or Bone.UpperLegR ? Skirt(way, Vector3.Normalize(rest[limb + 1] - rest[limb]), MathF.Sign(rest[limb].X), share) : limb is Bone.UpperArmL or Bone.UpperArmR ? Cap(way, share) : Part(way, share));
        }
        if (_front >= 0 || _back >= 0) Flaps(turns);
        if (_jaw >= 0)
        {
            m.Jaw = Lerp(m.Jaw, now.Shout, Ease(now.Shout > m.Jaw ? 25f : 9f, now.Dt));
            turns[_jaw] = turns[parent[_jaw]] * X(22f * m.Jaw);
        }
        if (now.Dt > 0f) Moved(ref m, now, now.At + Turn(now.Facing, at[0]));
        if (_earL.Length > 0) turns[_earL[0]] = turns[Bone.Head] * Twitch(m.Time, 0);
        if (_earR.Length > 0) turns[_earR[0]] = turns[Bone.Head] * Twitch(m.Time, 1);
        foreach (ref readonly var h in _hands.AsSpan()) Close(h, ref h.Side == 0 ? ref m.GripL : ref m.GripR, h.Side == 0 ? now.GripL : now.GripR, h.Side == 0 ? now.LaidL : 0f, m.Primed ? now.Dt : 1f, turns);
        Place left = Hold.Where(_body, now.Left, 0, turns, at), right = Hold.Where(_body, now.Right, 1, turns, at);
        Dropped.Fall(ref m.FallenL, now.Left, false, now.Dead, _body.HeldSize, now.At, now.Facing, now.Ground, now.Dt, ref left);
        Dropped.Fall(ref m.FallenR, now.Right, true, now.Dead, _body.HeldSize, now.At, now.Facing, now.Ground, now.Dt, ref right);
        if (_heldL >= 0) turns[_heldL] = left.Turn;
        if (_heldR >= 0) turns[_heldR] = right.Turn;
        _wings?.Spread(ref m.Wings, now, m.Pace, _body, turns, at);
        for (int i = Bone.Count; i < rest.Length; i++) at[i] = at[parent[i]] + Turn(turns[parent[i]], rest[i] - rest[parent[i]]);
        if (_heldL >= 0) at[_heldL] = left.At;
        if (_heldR >= 0) at[_heldR] = right.At;
        foreach (var c in _chains) Swing(c, ref m, now, turns, at);
        if (now.Dt > 0f) m.Primed = true;
    }

    /// <summary>Degrees the thumb stands off the hand where it lies along a rifle's side instead of round it.</summary>
    const float Beside = -14f;

    /// <summary>Knuckles and middle joints bend to where flat, easy and closed fingers are, whatever way the hand was modelled. The thumb comes last:
    /// it folds over in a fist and lies along something thick, like the front of a rifle.</summary>
    static void Close(in Hand h, ref float grip, float want, float laid, float dt, Span<Quaternion> turns)
    {
        grip = Lerp(grip, want, Ease(16f, dt));
        var hand = turns[h.Bone];
        turns[h.Near] = hand * About(h.Across, 6f + 72f * grip - h.NearRest);
        if (h.Far >= 0) turns[h.Far] = hand * About(h.Across, 12f + 150f * grip - h.FarRest);
        if (h.Thumb >= 0) turns[h.Thumb] = hand * About(h.ThumbAcross, Lerp(h.ThumbTurn * grip * grip * grip * grip * grip, Beside, laid));
    }

    /// <summary>An ear flicks now and then, each at its own times.</summary>
    static Quaternion Twitch(float time, int side)
    {
        float t = Wrap(time * 0.19f + side * 0.37f) * 5.2f, second = t < 0.35f ? MathF.Sin(t / 0.35f * MathF.PI * 2f) * (1f - t / 0.35f) : 0f;
        return Z((side == 0 ? 14f : -14f) * second) * X(-10f * second);
    }

    /// <summary>A shoulder cap rises and falls with the arm; swung round the trunk it would dig its edge into the breastplate, so of that it takes little.</summary>
    static Quaternion Cap(Quaternion way, float share)
    {
        if (way.W < 0f) way = -way;
        var v = new Vector3(way.X, way.Y, way.Z);
        float sin = v.Length();
        v *= sin < 1e-5f ? 2f * share : 2f * share * MathF.Atan2(sin, way.W) / sin;
        v.Y *= 0.2f;
        float angle = v.Length();
        return angle < 1e-5f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(v / angle, angle);
    }

    /// <summary>A hip plate lies on the thigh: one lifted or set wide pushes it all the way, up to a limit; back, inwards and round it only follows part of the way.</summary>
    static Quaternion Skirt(Quaternion way, Vector3 thigh, float outside, float share)
    {
        var swing = FromTo(thigh, Turn(way, thigh));
        if (swing.W < 0f) swing = -swing;
        var v = new Vector3(swing.X, swing.Y, swing.Z);
        float sin = v.Length();
        v *= sin < 1e-5f ? 2f : 2f * MathF.Atan2(sin, swing.W) / sin;
        float wide = v.Z * outside;
        v = new(v.X < 0f ? -Soft(-v.X, 1.35f) : share * v.X, share * v.Y, outside * (wide > 0f ? Soft(wide, 0.9f) : share * wide));
        float angle = v.Length();
        return (angle < 1e-5f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(v / angle, angle)) * Part(Quaternion.Conjugate(swing) * way, share);
    }

    void Flaps(Span<Quaternion> turns)
    {
        var back = Quaternion.Conjugate(turns[0]);
        float front = 0f, rear = 0f;
        for (int s = 0; s < 2; s++)
        {
            int up = Bone.Leg(s);
            var d = Turn(back * turns[up], Vector3.Normalize(_body.Rest[up + 1] - _body.Rest[up]));
            float lift = MathF.Atan2(d.Z, MathF.Max(-d.Y, 0.02f)) - _thighRest[s];
            // a thigh spread wide goes past the flap, not under it
            lift *= 1f - Smooth((MathF.Abs(d.X) - _thighOut[s] - 0.2f) / 0.35f);
            front = MathF.Max(front, lift);
            rear = MathF.Min(rear, lift);
        }
        // cloth folds over a thigh lifted high and hangs off one stretched far back; it never stands straight out
        // a trunk bent forward comes down on the front one, which then has less room to rise
        var trunk = Turn(back * turns[Bone.Chest], Vector3.UnitY);
        float lean = MathF.Max(MathF.Atan2(trunk.Z, MathF.Max(trunk.Y, 0.02f)), 0f);
        if (_front >= 0) turns[_front] = turns[0] * X(-Soft(front, MathF.Max(1.05f - lean, 0.35f)) * Deg);
        if (_back >= 0) turns[_back] = turns[0] * X(Soft(-rear, 0.7f) * Deg);
    }

    /// <summary>Follows <paramref name="a"/> up to two thirds of <paramref name="most"/>, then eases towards it.</summary>
    static float Soft(float a, float most)
    {
        float free = most * 0.66f;
        return a <= free ? a : free + (most - free) * MathF.Tanh((a - free) / (most - free));
    }

    void Moved(ref Memory m, in Moment now, Vector3 hips)
    {
        var moved = hips - m.Hips;
        if (moved.LengthSquared() > 4f) m.Primed = false;
        moved = m.Primed ? moved / now.Dt : default;
        moved.Y = 0f;
        m.Hips = hips;
        m.Pace = Lerp(m.Pace, Clamp01(moved.Length() / 6f), Ease(6f, now.Dt));
        m.Open = Lerp(m.Open, now.Air, Ease(now.Air > m.Open ? 9f : 5f, now.Dt));
        m.Time += now.Dt;
        if (m.Time > 4096f) m.Time -= 4096f;
    }

    // tail: how fast its root follows (a second; the tip about half as fast), below 1 it overshoots; degrees it swings with the steps, rises at a run, sweeps standing
    const float TailSpeed = 2.6f, TailDamping = 0.5f, TailSwing = 13f, TailRise = 24f, TailIdle = 9f;
    const float WingSpeed = 4.5f, WingDamping = 0.6f;

    void Swing(in Chain c, ref Memory m, in Moment now, Span<Quaternion> turns, Span<Vector3> at)
    {
        float still = 1f - m.Pace, step = now.Step * Tau, dt = MathF.Min(now.Dt, 0.05f);
        int hold = _body.Parent[_links[c.First]];
        // a tail hangs from the pelvis but doesn't copy its rocking; wings sit on the back
        var root = turns[hold];
        for (int k = 0; k < c.Count; k++)
        {
            int i = c.First + k, bone = _links[i];
            if (k > 0) at[bone] = at[_links[i - 1]] + Turn(turns[_links[i - 1]], _body.Rest[bone] - _body.Rest[_links[i - 1]]);
            float along = (k + 1f) / c.Count;
            Quaternion want;
            float speed, damping;
            if (c.Wing)
            {
                // folded they breathe and bob a little; in the air they open out to the side, tips lagging, and beat slowly
                float side = c.Side == 0 ? 1f : -1f, beat = MathF.Sin(m.Time * 7f - along * 1.3f);
                float open = m.Open * (38f + 10f * beat) + m.Pace * (1f - m.Open) * (4f + 3f * MathF.Sin(2f * step - along)) + still * 1.5f * MathF.Sin(m.Time * 1.5f - along);
                want = root * Z(-side * open * (0.5f + 0.5f * along)) * Y(side * open * 0.35f);
                (speed, damping) = (WingSpeed * (1.2f - 0.5f * along), WingDamping);
            }
            else
            {
                // against the shoulders with each step, a wave running to the tip; standing, a slow sweep that never repeats
                float side = TailSwing * m.Pace * MathF.Sin(step - along * 1.9f) * (0.1f + 1.3f * along)
                    + TailIdle * still * (MathF.Sin(m.Time * 0.83f - along * 1.4f) + 0.6f * MathF.Sin(m.Time * 1.37f - along * 2.1f)) * along;
                // the root stays as it is modelled on the pelvis, or the skin round it creases
                want = Part(root, Lerp(1.15f, 0.45f, along)) * Y(side) * X(TailRise * m.Pace * MathF.Min(1f, 1.5f * along));
                (speed, damping) = (TailSpeed * Lerp(1.15f, 0.55f, along), TailDamping);
            }
            var arm = Turn(now.Facing * want, _along[i]);
            var joint = now.At + Turn(now.Facing, at[bone]);
            ref var tip = ref m.Tip[i];
            ref var going = ref m.Speed[i];
            if (!m.Primed) (tip, going) = (joint + arm, default);
            else if (dt > 0f) Spring(ref tip, ref going, joint + arm, Tau * speed, damping, dt);
            var got = tip - joint;
            float bend = Angle(arm, got);
            float most = c.Wing || k > 1 ? 38f : k == 0 ? 10f : 26f;
            if (bend > most) got = Turn(Part(FromTo(arm, got), most / bend), arm);
            got *= arm.Length() / MathF.Max(got.Length(), 1e-6f);
            // rolling over his back, he lays the tail along the ground
            if (!c.Wing && now.Low > float.MinValue)
            {
                float long_ = got.Length(), least = MathF.Max(now.At.Y + now.Low - joint.Y, -0.99f * long_);
                if (got.Y < least)
                {
                    least = MathF.Min(least, 0.99f * long_);
                    var flat = new Vector3(got.X, 0f, got.Z);
                    flat = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Turn(now.Facing, -Vector3.UnitZ);
                    got = flat * MathF.Sqrt(long_ * long_ - least * least) + Vector3.UnitY * least;
                }
            }
            tip = joint + got;
            turns[bone] = Quaternion.Conjugate(now.Facing) * FromTo(arm, got) * now.Facing * want;
        }
    }

    /// <summary>A damped spring solved exactly, so it is the same at any frame rate and never blows up.</summary>
    static void Spring(ref Vector3 at, ref Vector3 speed, Vector3 to, float w, float damping, float dt)
    {
        float decay = MathF.Exp(-damping * w * dt), wd = w * MathF.Sqrt(1f - damping * damping);
        var (s, c) = MathF.SinCos(wd * dt);
        Vector3 off = at - to, b = (speed + off * (damping * w)) / wd;
        at = to + (off * c + b * s) * decay;
        speed = ((b * wd - off * (damping * w)) * c - (off * wd + b * (damping * w)) * s) * decay;
    }
}
