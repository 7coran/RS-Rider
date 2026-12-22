using System.Numerics;
using static System.MathF;

namespace Sapien.Foes;

/// <summary>
/// A body nobody holds up any more: sixteen heavy pieces hung on each other by joints that bend as far as a person's do. It starts from
/// the pose and the speed the creature had, knees and back give way within half a second, and the shot that killed it pushes the piece it went
/// into. It lies on whatever is solid there. Only for looking at: every game reckons its own. Takes no memory while running.
/// </summary>
public sealed class Ragdoll
{
    const int Parts = 16, Balls = 22;
    const float Rad = PI / 180f, Gravity = 9.81f, Longest = 1f / 360f, Slides = 0.75f;

    struct Part
    {
        public int Bone, Up;                    // the bone it moves; the piece it hangs on
        public Vector3 Middle, Joint, UpJoint;  // rest: middle in body space; from the middles to the joint they share
        public float Light, Free;               // one over weight and inertia
        public Vector3 X, Y, Z, Low, High;      // the joint's axes and how far it turns about each
        public Quaternion Held, Gives;          // turn against the piece above when it died, and what it gives way to
        public float Holds;                     // seconds its muscles last
        public Vector3 At, Was, V, W;
        public Quaternion Turn, WasTurn;
    }
    struct Ball { public int Part; public Vector3 At; public float Radius; public Vector3 Way; public float Floor; public bool On; }

    readonly FoeRig _rig;
    readonly Part[] _p = new Part[Parts];
    readonly Ball[] _balls = new Ball[Balls];
    readonly int[] _of = new int[FoeRig.Bones];
    readonly float _size;
    int _ballCount;
    float _time, _still, _felt;
    float _flat;

    /// <summary>What it falls on. Null: a flat floor at its feet.</summary>
    public ISolids? Solids;
    /// <summary>It has come to rest: nothing moves it any more.</summary>
    public bool Rests { get; private set; }

    static readonly (Bone bone, int up, float weight, Bone to)[] s_parts =
    {
        (Bone.Hips, -1, 14f, Bone.Spine), (Bone.Spine, 0, 11f, Bone.Chest), (Bone.Chest, 1, 20f, Bone.Neck), (Bone.Neck, 2, 6f, Bone.Head),
        (Bone.UpperArmL, 2, 3.2f, Bone.LowerArmL), (Bone.LowerArmL, 4, 2.4f, Bone.HandL), (Bone.HandL, 5, 1.6f, Bone.HandL),
        (Bone.UpperArmR, 2, 3.2f, Bone.LowerArmR), (Bone.LowerArmR, 7, 2.4f, Bone.HandR), (Bone.HandR, 8, 1.6f, Bone.HandR),
        (Bone.UpperLegL, 0, 8f, Bone.LowerLegL), (Bone.LowerLegL, 10, 4.5f, Bone.FootL), (Bone.FootL, 11, 2f, Bone.ToeL),
        (Bone.UpperLegR, 0, 8f, Bone.LowerLegR), (Bone.LowerLegR, 13, 4.5f, Bone.FootR), (Bone.FootR, 14, 2f, Bone.ToeR),
    };
    // pieces that may not lie in each other: limbs as round sticks
    static readonly (int a, int b)[] s_apart = { (10, 13), (11, 14), (10, 14), (11, 13), (5, 1), (8, 1), (5, 0), (8, 0), (5, 2), (8, 2), (5, 8), (5, 10), (8, 13), (5, 13), (8, 10) };

    public Ragdoll(FoeRig rig)
    {
        _rig = rig;
        _size = rig.Tall / 1.8f;
        var r = rig.Rest;
        for (int i = 0; i < Parts; i++)
        {
            var (bone, up, weight, to) = s_parts[i];
            ref var p = ref _p[i];
            Vector3 a = r[(int)bone], b = r[(int)to];
            if (bone is Bone.HandL or Bone.HandR) b = a + Maths.Unit(a - r[(int)bone - 1], -Vector3.UnitY) * 0.12f * _size;
            if (bone == Bone.Neck) b = r[(int)Bone.Head] + Vector3.UnitY * 0.12f * _size;
            float half = Vector3.Distance(a, b) * 0.5f, thick = (i < 3 ? 0.14f : 0.09f) * _size;
            p.Bone = (int)bone; p.Up = up; p.Middle = (a + b) * 0.5f; p.Joint = a - p.Middle; p.Turn = Quaternion.Identity;
            p.Light = 1f / weight; p.Free = 1f / (weight * (half * half / 3f + thick * thick * 0.5f));
            if (up >= 0) p.UpJoint = a - _p[up].Middle;
            Limits(ref p, bone, r);
        }
        // every bone goes with a piece
        for (int b = 0; b < FoeRig.Bones; b++)
        {
            int at = b;
            while (Array.FindIndex(_p, p => p.Bone == at) < 0) at = rig.Parent[at];
            _of[b] = Array.FindIndex(_p, p => p.Bone == at);
        }
        void Put(Bone part, Vector3 at, float radius) { int k = Array.FindIndex(_p, p => p.Bone == (int)part); _balls[_ballCount++] = new() { Part = k, At = at - _p[k].Middle, Radius = radius * _size }; }
        Vector3 R(Bone b) => r[(int)b];
        Put(Bone.Hips, R(Bone.UpperLegL), 0.115f); Put(Bone.Hips, R(Bone.UpperLegR), 0.115f); Put(Bone.Spine, R(Bone.Spine), 0.13f);
        Put(Bone.Chest, Vector3.Lerp(R(Bone.UpperArmL), R(Bone.Chest), 0.25f), 0.12f); Put(Bone.Chest, Vector3.Lerp(R(Bone.UpperArmR), R(Bone.Chest), 0.25f), 0.12f); Put(Bone.Chest, R(Bone.Chest), 0.14f);
        Put(Bone.Neck, R(Bone.Head) + new Vector3(0f, 0.09f, 0.03f) * _size, 0.11f);
        foreach (var (upper, lower, hand) in new[] { (Bone.UpperArmL, Bone.LowerArmL, Bone.HandL), (Bone.UpperArmR, Bone.LowerArmR, Bone.HandR) })
        { Put(upper, R(lower), 0.055f); Put(lower, R(hand), 0.045f); Put(hand, rig.Fists[hand == Bone.HandL ? 0 : 1].At, 0.045f); }
        foreach (var (upper, lower, foot) in new[] { (Bone.UpperLegL, Bone.LowerLegL, Bone.FootL), (Bone.UpperLegR, Bone.LowerLegR, Bone.FootR) })
        { Put(upper, R(lower), 0.075f); Put(lower, R(foot), 0.06f); Put(foot, R(foot + 1) + new Vector3(0f, 0.01f, 0f), 0.045f); }
        // what it holds lies on the floor and not in it
        var (from, along) = rig.Weapon switch { "rifle" => (-0.3f, 0.7f), "maul" => (-0.3f, 0.75f), "pistol" => (0f, 0.13f), "sword" => (0f, 0.54f), "knife" => (0f, 0.38f), _ => (0f, 0f) };
        if (along > 0f) { Put(Bone.HandR, rig.WeaponAt + rig.WeaponAlong * along * _size, rig.Weapon == "maul" ? 0.09f : 0.03f); if (from < 0f) Put(Bone.HandR, rig.WeaponAt + rig.WeaponAlong * from * _size, 0.035f); }
    }

    /// <summary>The ways a joint turns, by what a body can do. Angles are measured from the pose the model was made in.</summary>
    static void Limits(ref Part p, Bone bone, Vector3[] r)
    {
        (p.X, p.Y, p.Z) = (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        void Set(ref Part q, Vector3 low, Vector3 high) { q.Low = low * Rad; q.High = high * Rad; }
        p.Gives = Quaternion.Identity; p.Holds = 0.35f;
        bool left = bone is >= Bone.ShoulderL and <= Bone.HandL or >= Bone.UpperLegL and <= Bone.ToeL;
        switch (bone)
        {
            case Bone.Spine: Set(ref p, new(-14, -18, -16), new(32, 18, 16)); p.Gives = About(Vector3.UnitX, 14f); break;
            case Bone.Chest: Set(ref p, new(-14, -22, -16), new(30, 22, 16)); p.Gives = About(Vector3.UnitX, 12f); break;
            case Bone.Neck: Set(ref p, new(-40, -55, -32), new(45, 55, 32)); p.Gives = About(Vector3.UnitX, 25f); p.Holds = 0.2f; break;
            case Bone.HandL or Bone.HandR: Set(ref p, new(-40, -30, -30), new(40, 30, 30)); p.Holds = 0.6f; break;
            case Bone.FootL or Bone.FootR: Set(ref p, new(-28, -10, -14), new(42, 10, 14)); break;
            case Bone.Hips: break;
            default:
                // limbs: about the axis they fold on, about themselves, and to the side
                int i = (int)bone, end = bone is Bone.LowerArmL or Bone.LowerArmR or Bone.LowerLegL or Bone.LowerLegR ? i + 1 : i + 2, top = end - 2;
                bool leg = i >= (int)Bone.UpperLegL;
                Vector3 all = r[end] - r[top], half = r[top + 1] - r[top];
                Vector3 pole = leg ? Vector3.UnitZ : Maths.Unit(half - all * (Vector3.Dot(half, all) / all.LengthSquared()), -Vector3.UnitZ);
                p.Y = Vector3.Normalize(r[i + 1] - r[i]);
                p.X = Vector3.Normalize(Vector3.Cross(pole, p.Y)); p.Z = Vector3.Cross(p.X, p.Y);
                float s = left ? 1f : -1f;
                if (bone is Bone.LowerLegL or Bone.LowerLegR) { Set(ref p, new(-2, -6, -4), new(118, 6, 4)); p.Gives = About(p.X, 95f); p.Holds = 0.45f; }
                else if (leg) { Set(ref p, new(-105, -30, s > 0 ? -14 : -45), new(18, 30, s > 0 ? 45 : 14)); p.Gives = About(p.X, -48f); p.Holds = 0.4f; }
                else if (bone is Bone.LowerArmL or Bone.LowerArmR) { Set(ref p, new(-34, -60, -5), new(100, 60, 5)); p.Holds = 0.25f; }
                else { Set(ref p, new(-45, -55, s > 0 ? -95 : -22), new(140, 55, s > 0 ? 22 : 95)); p.Holds = 0.25f; }
                break;
        }
    }

    // ------------------------------------------------------------------ beginning

    /// <summary>
    /// From here on it falls by itself. The pose is the one drawn last, in the body's own space; <paramref name="before"/> the one drawn
    /// <paramref name="dt"/> seconds earlier.
    /// </summary>
    public void Begin(Vector3 place, float yaw, ReadOnlySpan<Vector3> at, ReadOnlySpan<Quaternion> turn, ReadOnlySpan<Vector3> before, float dt, Vector3 going, int chance)
    {
        var body = About(Vector3.UnitY, yaw);
        _flat = place.Y; _time = _still = 0f; _felt = 1f; Rests = false;
        for (int i = 0; i < Parts; i++)
        {
            ref var p = ref _p[i];
            p.Turn = Quaternion.Normalize(body * turn[p.Bone]);
            p.At = place + Vector3.Transform(at[p.Bone], body) - Vector3.Transform(p.Joint, p.Turn);
            Vector3 v = Vector3.Transform(at[p.Bone] - before[p.Bone], body) / Math.Max(dt, 1e-3f);
            float fast = v.Length();
            p.V = going + (fast > 4f ? v * (4f / fast) : v); p.W = default;
            if (p.Up < 0) continue;
            p.Held = Quaternion.Normalize(Quaternion.Conjugate(_p[p.Up].Turn) * p.Turn);
        }
        // no two go down alike: one knee before the other, a little to one side
        float a = Frac(chance * 0.61803f), c = Frac(chance * 0.38197f + 0.3f);
        _p[10].Holds = 0.32f + 0.22f * a; _p[13].Holds = 0.54f - 0.22f * a;
        _p[0].W += Vector3.Transform(new Vector3(0f, (c - 0.5f) * 2.4f, (a - 0.5f) * 1.6f), body);
    }

    /// <summary>A shot, a blow or a blast: where, which way (length 1) and how hard, in kilograms times metres a second.</summary>
    public void Push(Vector3 at, Vector3 way, float force)
    {
        int best = 2; float near = float.MaxValue;
        for (int i = 0; i < Parts; i++) { float d = Vector3.DistanceSquared(_p[i].At, at) * (i < 4 ? 0.7f : 1f); if (d < near) (near, best) = (d, i); }
        // most of it goes into the piece it met, the rest into what that hangs on
        for (float share = 0.62f; best >= 0; best = _p[best].Up, share *= 0.45f)
        {
            ref var p = ref _p[best];
            Vector3 arm = at - p.At; float l = arm.Length(); if (l > 0.12f) arm *= 0.12f / l;
            p.V += way * MathF.Min(7f, force * share * p.Light);
            Vector3 spin = Vector3.Cross(arm, way) * (force * share * p.Free); float w = spin.Length();
            p.W += w > 9f ? spin * (9f / w) : spin;
        }
        Rests = false; _still = 0f;
    }

    /// <summary>A blast throws all of it.</summary>
    public void Throw(Vector3 velocity) { for (int i = 0; i < Parts; i++) _p[i].V += velocity * (i < 10 ? 1f : 0.75f); Rests = false; _still = 0f; }

    // ------------------------------------------------------------------ falling

    public void Step(float dt)
    {
        if (Rests) return;
        int n = Math.Max(1, (int)Ceiling(dt / Longest));
        float h = dt / n;
        for (int k = 0; k < n; k++)
        {
            if ((_felt += h) >= 1f / 60f) { _felt = 0f; Feel(); }
            Small(h);
        }
        _time += dt;
        float fastest = 0f;
        for (int i = 0; i < Parts; i++) fastest = Math.Max(fastest, Math.Max(_p[i].V.Length(), _p[i].W.Length() * 0.12f));
        _still = fastest < 0.09f ? _still + dt : 0f;
        if (_time > 0.8f && (_still > 0.25f || _time > 5f)) Rests = true;
    }

    /// <summary>What is solid where the pieces are now.</summary>
    void Feel()
    {
        const float Margin = 0.06f;
        Span<Push> push = stackalloc Push[4];
        for (int i = 0; i < _ballCount; i++)
        {
            ref var b = ref _balls[i]; ref var p = ref _p[b.Part];
            Vector3 at = p.At + Vector3.Transform(b.At, p.Turn);
            b.On = false;
            if (Solids == null) { b.On = at.Y < _flat + b.Radius + Margin * 2f; b.Way = Vector3.UnitY; b.Floor = _flat + b.Radius; continue; }
            int n = Solids.Overlap(at, at, b.Radius + Margin, push);
            float deep = 0f;
            for (int k = 0; k < n; k++) if (push[k].Depth > deep) { deep = push[k].Depth; b.On = true; b.Way = push[k].Way; b.Floor = Vector3.Dot(at, b.Way) + deep - Margin; }
        }
    }

    void Small(float h)
    {
        for (int i = 0; i < Parts; i++)
        {
            ref var p = ref _p[i];
            p.V.Y -= Gravity * h;
            p.V *= 1f - 0.25f * h; p.W *= 1f - 1.5f * h;
            float w = p.W.Length(); if (w > 25f) p.W *= 25f / w;
            p.Was = p.At; p.WasTurn = p.Turn;
            p.At += p.V * h; Turn(ref p, p.W * h);
        }
        for (int round = 0; round < 2; round++)
        {
            for (int i = 1; i < Parts; i++) Joint(i, h, round == 0);
            for (int i = 0; i < s_apart.Length; i++) Apart(s_apart[i].a, s_apart[i].b);
            for (int i = 0; i < _ballCount; i++) Floor(ref _balls[i]);
        }
        for (int i = 0; i < Parts; i++)
        {
            ref var p = ref _p[i];
            p.V = (p.At - p.Was) / h;
            var d = p.Turn * Quaternion.Conjugate(p.WasTurn);
            p.W = Log(d) / h;
        }
        // flesh and clothes: pieces drag each other along instead of swinging like chains
        float drag = 1f - Exp(-9f * h);
        for (int i = 1; i < Parts; i++)
        {
            ref var p = ref _p[i]; ref var u = ref _p[p.Up];
            if (i is 11 or 14)
            {
                // a knee likes to be nearly straight: a shin that points up falls back to the floor and not over the back
                Vector3 bent = Log(Quaternion.Conjugate(u.Turn) * p.Turn);
                Vector3 pull = Vector3.Transform(p.X, u.Turn) * (-38f * Math.Max(0f, Vector3.Dot(bent, p.X) - 0.3f) * Math.Clamp((_time - 0.35f) * 3f, 0f, 1f) * h);
                p.W += pull; u.W -= pull * (u.Free / p.Free);
            }
            Vector3 d = (p.W - u.W) * (drag / (p.Free + u.Free));
            p.W -= d * p.Free; u.W += d * u.Free;
        }
    }

    void Joint(int i, float h, bool muscles)
    {
        ref var p = ref _p[i]; ref var u = ref _p[p.Up];
        // ---- turned no further than it goes
        var now = Quaternion.Conjugate(u.Turn) * p.Turn;
        if (muscles && _time < p.Holds + 0.25f)
        {
            // it goes from what it held to giving way, and then hangs loose
            float t = Math.Clamp(_time / p.Holds, 0f, 1f);
            var want = Quaternion.Slerp(p.Held, Quaternion.Slerp(p.Held, p.Gives, 0.8f), t * t * (3f - 2f * t));
            float firm = 1f - Exp(-h * 60f * Math.Clamp(1f - (_time - p.Holds * 0.6f) / (p.Holds * 0.4f + 0.25f), 0f, 1f));
            Turned(ref p, ref u, Vector3.Transform(Log(want * Quaternion.Conjugate(now)), u.Turn) * firm);
            now = Quaternion.Conjugate(u.Turn) * p.Turn;
        }
        Vector3 a = Log(now);
        Vector3 b = new(Vector3.Dot(a, p.X), Vector3.Dot(a, p.Y), Vector3.Dot(a, p.Z)), c = Vector3.Clamp(b, p.Low, p.High);
        if (b != c) Turned(ref p, ref u, Vector3.Transform(Log(Exp(p.X * c.X + p.Y * c.Y + p.Z * c.Z) * Quaternion.Conjugate(now)), u.Turn) * 0.6f);
        // ---- and never out of its socket
        Vector3 r = Vector3.Transform(p.Joint, p.Turn), s = Vector3.Transform(p.UpJoint, u.Turn), off = u.At + s - p.At - r;
        float l = off.Length();
        if (l < 1e-6f) return;
        Vector3 n = off / l;
        float rn = Vector3.Dot(r, n), sn = Vector3.Dot(s, n), wp = p.Light + (r.LengthSquared() - rn * rn) * p.Free, wu = u.Light + (s.LengthSquared() - sn * sn) * u.Free;
        Vector3 k = off / (wp + wu);
        p.At += k * p.Light; Turn(ref p, Vector3.Cross(r, k) * p.Free);
        u.At -= k * u.Light; Turn(ref u, Vector3.Cross(s, k) * -u.Free);
    }

    static void Turned(ref Part p, ref Part u, Vector3 by) { by /= p.Free + u.Free; Turn(ref p, by * p.Free); Turn(ref u, by * -u.Free); }

    /// <summary>Two limbs as round sticks from joint to end: they do not lie in each other.</summary>
    void Apart(int i, int j)
    {
        ref var p = ref _p[i]; ref var q = ref _p[j];
        Vector3 pd = Vector3.Transform(p.Joint, p.Turn), qd = Vector3.Transform(q.Joint, q.Turn), a = p.At + pd, b = q.At + qd, d1 = pd * -2f, d2 = qd * -2f, r = a - b;
        float aa = d1.LengthSquared(), ee = d2.LengthSquared(), f = Vector3.Dot(d2, r), c = Vector3.Dot(d1, r), bb = Vector3.Dot(d1, d2), den = aa * ee - bb * bb;
        float s = den > 1e-6f ? Math.Clamp((bb * f - c * ee) / den, 0f, 1f) : 0.5f, t = Math.Clamp((bb * s + f) / ee, 0f, 1f);
        s = Math.Clamp((bb * t - c) / aa, 0f, 1f);
        Vector3 off = a + d1 * s - b - d2 * t;
        float l = off.Length(), least = (Thick(i) + Thick(j)) * _size;
        if (l >= least || l < 1e-4f) return;
        Vector3 n = off / l, k = n * ((least - l) * 0.5f / (p.Light + q.Light));
        p.At += k * p.Light; q.At -= k * q.Light;
    }
    static float Thick(int part) => part switch { 0 or 1 => 0.12f, 2 => 0.13f, 10 or 13 => 0.07f, 11 or 14 => 0.05f, _ => 0.045f };

    void Floor(ref Ball b)
    {
        if (!b.On) return;
        ref var p = ref _p[b.Part];
        Vector3 r = Vector3.Transform(b.At, p.Turn), at = p.At + r;
        float deep = b.Floor - Vector3.Dot(at, b.Way);
        if (deep <= 0f) return;
        Vector3 foot = r - b.Way * b.Radius;
        float rn = Vector3.Dot(foot, b.Way), k = deep / (p.Light + (foot.LengthSquared() - rn * rn) * p.Free);
        p.At += b.Way * (k * p.Light); Turn(ref p, Vector3.Cross(foot, b.Way * k) * p.Free);
        // it grips: what it slid in this moment is taken back, as far as its weight allows
        Vector3 was = p.Was + Vector3.Transform(Vector3.Transform(foot, Quaternion.Conjugate(p.Turn)), p.WasTurn), slid = p.At + foot - was;
        slid -= b.Way * Vector3.Dot(slid, b.Way);
        float l = slid.Length();
        if (l < 1e-7f) return;
        Vector3 n = slid / l; rn = Vector3.Dot(foot, n);
        float hold = Math.Min(l / (p.Light + (foot.LengthSquared() - rn * rn) * p.Free), k * Slides);
        p.At -= n * (hold * p.Light); Turn(ref p, Vector3.Cross(foot, n * -hold) * p.Free);
    }

    // ------------------------------------------------------------------ out

    /// <summary>The bones as they lie now, in the space of a body that stands at <paramref name="place"/>.</summary>
    public void Write(Vector3 place, float yaw, Span<Vector3> at, Span<Quaternion> turn)
    {
        var back = About(Vector3.UnitY, -yaw);
        var r = _rig.Rest;
        for (int b = 0; b < FoeRig.Bones; b++)
        {
            ref var p = ref _p[_of[b]];
            turn[b] = Quaternion.Normalize(back * p.Turn);
            at[b] = Vector3.Transform(p.At + Vector3.Transform(r[b] - p.Middle, p.Turn) - place, back);
        }
    }

    // ------------------------------------------------------------------ tools

    static void Turn(ref Part p, Vector3 by)
    {
        var q = new Quaternion(by * 0.5f, 0f) * p.Turn;
        p.Turn = Quaternion.Normalize(p.Turn + q);
    }

    static Vector3 Log(Quaternion q)
    {
        if (q.W < 0f) q = -q;
        Vector3 v = new(q.X, q.Y, q.Z);
        float l = v.Length();
        return l < 1e-6f ? v * 2f : v * (2f * Atan2(l, q.W) / l);
    }
    static Quaternion Exp(Vector3 v) { float l = v.Length(); return l < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(v / l, l); }
    static float Exp(float x) => MathF.Exp(x);
    static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * Rad);
    static float Frac(float x) => x - Floor(x);
    static float Floor(float x) => MathF.Floor(x);
}
