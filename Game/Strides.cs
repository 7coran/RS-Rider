using System.Numerics;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// The player's own body on foot. How it looks comes from the engine's captured walk, run and standing; when a foot falls comes from the player: the steps keep to <see cref="Play.Turned"/>, two in a full turn. How far a step
/// goes is then what the speed leaves for it, so the captured feet can't be used as they are: how long a foot stays on the ground follows from how far a leg reaches, the rest of the step is spent in the air, and a foot that has
/// come down stays where it is in the world until it is lifted again, with hip and knee reaching for it. Nothing here goes back into the ride.
/// </summary>
sealed class Strides(Clips clips)
{
    /// <summary>What the feet have to know of this moment. Speed: over the ground of the picture, metres a second. Turned, Cadence, Knees as in the game; Lean and Bend as <see cref="Course"/> has them.</summary>
    public readonly record struct Going(Vector3 At, float Yaw, float Speed, float Turned, float Cadence, float Knees, float Effort, float Slope, float Lean, float Bend);

    /// <summary>A foot has come down since this number was last looked at: which (0 left), how hard (0 to 1), and whether in a run. Never two at once.</summary>
    public int Landed { get; private set; } public int Foot { get; private set; } public float Weight { get; private set; } public bool Runs { get; private set; }
    /// <summary>Where the steps are, 0 the left foot lands and 0.5 the right; how many times a second they go round; and how far they are from the player's, in steps.</summary>
    public float Phase => _phase; public float Rate => _rate + _slip; public float Late { get; private set; } public float RunShare => Ease(_run); public bool Goes => _goes;

    struct Step1 { public Vector3 World, Seen, Off, Ball; public float Yaw, From, Share, Up, Heel; public bool Down; }
    readonly Animator _animator = new(clips); readonly float _walks = clips["walk"].Stride, _runs = clips["run"].Stride, _sprints = clips["sprint"].Stride;
    Sapien.Motion.Body? _body; Actor _walk = null!, _still = null!; readonly Actor[] _jogs = new Actor[3]; readonly Step1[] _feet = new Step1[2]; Vector3 _at; float _yaw;
    readonly Quaternion[] _gait = new Quaternion[64], _turns = new Quaternion[64]; readonly Vector3[] _steps = new Vector3[64], _joints = new Vector3[64], _hangs = new Vector3[64]; readonly Rows[] _rows = new Rows[64]; bool[] _upper = []; int[] _part = [];
    float _phase, _rate = 1, _slip, _run, _move, _since, _speed, _tired, _breath, _fresh, _shown, _ran;
    float _push, _pushPace, _tilt, _tiltPace, _roll, _rollPace, _look, _lookPace, _high, _highPace, _knees, _kneesPace; bool _goes, _fast;

    /// <summary>Walking turns into running above so many metres a second, about 7 km/h, as with everybody.</summary>
    const float Changes = 1.95f;
    /// <summary>The longest anybody hangs in the air between two steps, in seconds: a hop of nine centimetres. Whoever goes so fast with so few steps that it would take longer is shown with more of them.</summary>
    const float Hang = 0.27f;

    static float Ease(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    static float Wrap(float x) => x - MathF.Floor(x);
    static float Near(float rate, float dt) => 1 - MathF.Exp(-rate * dt);
    static Quaternion About(Vector3 axis, float radians) => Quaternion.CreateFromAxisAngle(axis, radians);
    static Quaternion Between(Vector3 a, Vector3 b) { a = Vector3.Normalize(a); b = Vector3.Normalize(b); float w = 1 + Vector3.Dot(a, b); return w < 1e-4f ? Quaternion.Identity : Quaternion.Normalize(new(Vector3.Cross(a, b), w)); }
    static Vector3 Turn(Quaternion q, Vector3 v) => Vector3.Transform(v, q);

    /// <summary>A joint as it was shown last, in the world; and whether that foot stands.</summary>
    public Vector3 Joint(int bone) => _at + Turn(About(Vector3.UnitY, _yaw), _joints[bone]); public bool Stands(int side) => _feet[side].Down; /// <summary>How high the ball of a foot is while it stands.</summary>
    public float Rests => _body?.Rest[Bone.ToeL].Y ?? 0;

    public void Step(Sapien.Motion.Body body, Going g, Ground? ground, float dt)
    {
        dt = Math.Clamp(dt, 1e-4f, 0.1f); float leg = body.Rest[Bone.UpperLegL].Y;
        if (body != _body)
        {
            bool first = _body == null; (_body, _walk, _still) = (body, new(body, 3), new(body, 5)); _walk.Quiet(); for (int i = 0; i < 3; i++) (_jogs[i] = new(body, 4)).Quiet(); if (first) _fresh = 0; _upper = new bool[body.Rest.Length]; _part = new int[body.Rest.Length];
            for (int i = 0; i < _upper.Length; i++) { int from = i; while (from >= Bone.Count) from = body.Parent[from]; _upper[i] = from is >= Bone.Chest and < Bone.UpperLegL; _part[i] = from < Bone.UpperLegL ? 2 : from < Bone.Leg(1) ? 0 : 1; }
        }
        bool jumped = _fresh == 0 || Vector3.Distance(g.At, _at) > 1.5f + g.Speed * dt * 3; if (jumped) (_fresh, _high, _highPace, _speed) = (1, g.At.Y, 0, g.Speed);
        (_at, _yaw) = (g.At, g.Yaw); var facing = About(Vector3.UnitY, g.Yaw); var back = Quaternion.Conjugate(facing); float speed = g.Speed;
        float Under(Vector3 at) { float h = ground?.Height(at.X, at.Z) ?? g.At.Y; return MathF.Abs(h - g.At.Y) < 0.6f ? h : g.At.Y; }

        Settle(ref _push, ref _pushPace, Math.Clamp((speed - _speed) / dt, -7, 6), 0.16f, dt); _speed = speed; Settle(ref _tilt, ref _tiltPace, Math.Clamp(g.Slope, -0.3f, 0.3f), 0.35f, dt); Settle(ref _knees, ref _kneesPace, g.Knees, 0.3f, dt);
        Settle(ref _high, ref _highPace, g.At.Y, 0.05f, dt); _tired += (Math.Clamp((g.Effort - 0.35f) / 0.9f, 0, 1) - _tired) * Near(g.Effort > 0.35f ? 1 / 25f : 1 / 40f, dt);

        // ---- when: the player's steps, glided to and never jumped to
        bool own = g.Cadence > 10, goes = own || speed > (_goes ? 0.45f : 0.7f); _since += dt;
        if (goes && !_goes)
        {
            // off with the foot that is further behind, or already in the air
            bool left = !_feet[0].Down || _feet[1].Down && Turn(back, _feet[0].World - g.At).Z <= Turn(back, _feet[1].World - g.At).Z + 0.02f; (_phase, _since, _slip, _run) = (left ? 0.5f : 0, 0, 0, speed > Changes ? 1 : 0); _fast = _run > 0; _rate = own ? Math.Max(0.6f, g.Cadence / 60) : 1;
        }
        _goes = goes;
        float pace = speed / Changes + (own ? Math.Max(0, (2 * g.Cadence - 135) / 25) : 0); if (goes) _fast = pace > (_fast ? 0.88f : 1.05f); _run = Math.Clamp(_run + (_fast ? dt : -dt) / 0.32f, 0, 1); float run = Ease(_run);
        // how much ground passes under a foot that stands, for these legs
        float most = 1.05f * leg, reach = leg * Math.Clamp(0.9f + 0.04f * (speed - 2.5f), 0.6f, 1.08f);
        float least = float.Lerp(speed / (2 * most), 0.5f / (Hang + reach / Math.Max(speed, 0.1f)), run), usual = float.Lerp(0.52f + 0.28f * speed, 1.3f + 0.05f * speed, run), hers = own ? Math.Max(0.5f, g.Cadence / 60) : usual, want = Math.Max(hers, least);
        _rate += (want - _rate) * Near(7, dt); 
        Late = own ? MathF.IEEERemainder(g.Turned / MathF.Tau - _phase, 0.5f) : 0; float held = own ? Math.Clamp(1 - (least - hers) / (0.08f * hers), 0, 1) : 0, give = (0.1f + 0.25f * MathF.Exp(-_since / 0.8f)) * _rate;
        _slip += (Math.Clamp(Late * 2, -give, give) * held - _slip) * Near(6, dt); if (goes) _phase = Wrap(_phase + (_rate + _slip) * dt); Late *= 2;

        // ---- how: the capture's own time is stretched so that its feet stand for as long as these do, for each leg by itself; arms and back keep even time
        float round = 1 / Math.Max(_rate, 0.3f), bound = Math.Clamp(reach / Math.Max(speed * round, 0.01f), 0.1f, 0.4f), duty = float.Lerp(Math.Min(0.5f, most / Math.Max(speed * round, 0.01f)), bound, run);
        // a pose shows where the capture was before it went on, so it is told now where it has to be in the next picture
        float quick = Math.Clamp((speed - 6) * 0.5f, 0, 2.6f), fastest = Math.Clamp((quick - 1.2f) / 3.3f, 0, 1), size = (body.IsHuman ? 1 : body.Style.Stride) * body.Leg, soon = Wrap(_phase + (_rate + _slip) * dt);
        float Leg(float p, int i) => i == 2 ? p : Captured(Wrap(p + 0.5f * i), bound, float.Lerp(0.215f, 0.25f, fastest)) + 0.5f * i;
        void Pose(Actor who, bool anew, float pace, float length, float now, float to)
        {
            void On(float on) => _animator.Pose(who, new() { Is = Is.Grounded, Health = 1, Velocity = Vector3.UnitZ * pace, RunSpeed = 3.6f, SprintSpeed = 6 }, on * length * size / pace);
            if (anew) On(Wrap(now - who.Phase)); float on = Wrap(to - who.Phase); On(on > 0.5f ? 0 : on);
        }
        _move += ((goes ? 1 : 0) - _move) * Near(goes ? 9 : 6, dt); if (!goes && _move < 0.002f) _move = 0;
        _animator.Pose(_still, new() { Is = Is.Grounded, Health = 1, RunSpeed = 3.6f, SprintSpeed = 6 }, dt);
        if (_move > 0) { if (run < 1) Pose(_walk, _shown <= 0 || _ran >= 1, 1.5f, _walks, _phase, soon); if (run > 0) for (int i = 0; i < 3; i++) Pose(_jogs[i], _shown <= 0 || _ran <= 0, 5 + quick, float.Lerp(_runs, _sprints, fastest), Leg(_phase, i), Leg(soon, i)); } (_shown, _ran) = (_move, run);
        var turns = _turns; var joints = _joints; var parent = body.Parent; int n = body.Rest.Length; float move = _move; for (int i = 0; i < n; i++) { var jog = _jogs[_part[i]]; (_gait[i], _steps[i]) = (run <= 0 ? _walk.Turns[i] : run >= 1 ? jog.Turns[i] : Quaternion.Slerp(_walk.Turns[i], jog.Turns[i], run), Vector3.Lerp(_walk.Joints[i], jog.Joints[i], run)); }
        // the captured hips drop into every step to make their own feet reach; these reach by themselves, so the hips rise and fall as they do in people: four centimetres in a walk, highest over the standing foot; in a run thrown up
        // by one foot and caught by the other, a flight and a spring that go over into each other
        float half = _phase % 0.5f, flight = (0.5f - bound) * round, thrown = 0.8f * 4.9f * flight, x = half < bound ? half / bound : (half - bound) / (0.5f - bound);
        float walks = -0.034f - 0.024f * MathF.Cos(4 * MathF.PI * _phase), leaps = -0.035f + (half < bound ? -thrown * bound * round / MathF.PI * MathF.Sin(MathF.PI * x) : thrown * flight * x * (1 - x)) / leg;
        _steps[0].Y = _still.Joints[0].Y + leg * float.Lerp(walks, leaps, run); var hips = Vector3.Lerp(_still.Joints[0], _steps[0], move);
        for (int i = 0; i < n; i++)
        {
            turns[i] = Quaternion.Slerp(_still.Turns[i], _gait[i], move); if (i == 0) continue; int p = parent[i]; Vector3 Hangs(Actor who) => Turn(Quaternion.Conjugate(who.Turns[p]), who.Joints[i] - who.Joints[p]);
            _hangs[i] = Vector3.Lerp(Hangs(_still), run <= 0 ? Hangs(_walk) : Vector3.Lerp(Hangs(_walk), Hangs(_jogs[_part[i]]), run), move);
        }
        // what is worn hangs from its bone as it did
        Span<Quaternion> worn = stackalloc Quaternion[n]; for (int i = Bone.Count; i < n; i++) worn[i] = Quaternion.Conjugate(turns[parent[i]]) * turns[i];

        // ---- the body over the feet: pushes off, holds back, leans into hill and bend, breathes, looks where it goes
        Settle(ref _roll, ref _rollPace, Math.Clamp(g.Lean * 0.45f, -0.14f, 0.14f) * move, 0.15f, dt); Settle(ref _look, ref _lookPace, Math.Clamp(g.Bend * Math.Max(speed, 1) * 0.75f, -0.6f, 0.6f) * move, 0.25f, dt);
        float pitch = Math.Clamp(_push * 0.042f, -0.12f, 0.2f) + Math.Clamp(_tilt * 0.55f, -0.07f, 0.13f) * move; _breath = Wrap(_breath + dt * float.Lerp(0.24f, 0.72f, _tired));
        float air = MathF.Sin(_breath * MathF.Tau) * _tired * (1 - 0.75f * move), spent = _tired * (1 - move), bow = 0.65f * pitch + 0.10f * spent, rise = 0; if (run < 1 && move > 0) { var up = Turn(_walk.Turns[Bone.Chest], Vector3.UnitY); bow -= rise = (1 - run) * move * 0.8f * (MathF.Atan2(up.Z, up.Y) - 0.06f); } /* the captured walk stalks along bent forward, as in a fight; the arms hang as they did */ Vector3 x_ = Vector3.UnitX, y_ = Vector3.UnitY;
        Quaternion all = About(Vector3.UnitZ, -_roll) * About(x_, 0.35f * pitch), trunk = About(x_, bow - 0.022f * air), chest = About(y_, 0.15f * _look) * trunk * About(x_, -0.03f * air), head = About(y_, _look) * About(Vector3.UnitZ, 0.6f * _roll) * About(x_, 0.2f * pitch + 0.02f * air);
        for (int i = 0; i < Bone.Count; i++) turns[i] = (i switch { Bone.Hips => all, Bone.Spine => all * About(x_, 0.5f * bow), Bone.Head => head, Bone.Neck => Quaternion.Slerp(all * chest, head, 0.5f), Bone.Chest => all * chest, < Bone.UpperLegL => all * chest * About(x_, rise), _ => all }) * turns[i];
        // the shoulders come up with every deep breath
        _hangs[Bone.ShoulderL].Y += 0.012f * air; _hangs[Bone.ShoulderR].Y += 0.012f * air;
        joints[0] = Turn(all, hips) + Vector3.UnitY * (_high - g.At.Y); for (int i = 1; i < Bone.Count; i++) joints[i] = joints[parent[i]] + Turn(turns[parent[i]], _hangs[i]);

        // ---- the feet
        float sweep = duty * speed * round, along = Math.Clamp(speed * round / (size * float.Lerp(_walks, float.Lerp(_runs, _sprints, fastest), run)), 0.12f, 1.12f), lift = float.Lerp(1, float.Lerp(0.5f, 1, Math.Clamp((speed - 1.5f) / 4.5f, 0, 1)), run), raised = Ease((_knees - 0.42f) / 0.5f) * move;
        float lands = float.Lerp(0.48f, float.Lerp(0.385f, 0.44f, fastest), run) * size * along, ahead = sweep * float.Lerp(0.6f, 0.48f, run);
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref _feet[f]; int hip = Bone.Leg(f), ankle = hip + 2, toe = hip + 3; float p = Wrap(_phase + 0.5f * f); var rest = body.Rest[toe];
            var made = _steps[toe]; made.Z *= along; float up = Math.Max(0, made.Y - rest.Y), flat = 0; var home = _still.Joints[toe] with { Y = 0 }; home.Z += speed * 0.3f;
            Quaternion sole = Quaternion.Slerp(_still.Turns[ankle], _gait[ankle], move), toes = Quaternion.Slerp(_still.Turns[toe], _gait[toe], move);
            Vector3 World(Vector3 v) => _at + Turn(facing, v); Vector3 Here(Vector3 v) => Turn(back, v - _at);
            if (jumped) (foot.World, foot.Yaw, foot.Down) = (World(goes ? made : home), g.Yaw, true);
            // it leaves from, and lands on, the very place in the world where it was last seen
            if (foot.Down) foot.Ball = Here(foot.World) with { Y = 0 };
            if (goes)
            {
                if (!foot.Down && _since == 0) (foot.From, foot.Off) = (p, foot.Ball with { Y = foot.Up } - made with { Y = up });
                if (foot.Down && p >= duty) (foot.Down, foot.From, foot.Off) = (false, p, foot.Ball with { Y = foot.Up } - made with { Y = up });
                if (!foot.Down && p < duty) { Put(ref foot, foot.Seen, g.Yaw); Fell(f, Math.Clamp(float.Lerp(0.18f + 0.12f * speed, 0.42f + 0.07f * speed, run), 0, 1), run > 0.5f); }
                if (!foot.Down)
                {
                    float w = Math.Clamp((p - foot.From) / (1 - foot.From), 0, 1), b = Ease(w); foot.Ball = made with { Y = 0 } + foot.Off with { Y = 0 } * (1 - b) + new Vector3(0, 0, ahead - lands) * b; foot.Share = 0; foot.Up = up = up * float.Lerp(1, lift, Ease(3 * w)) + 0.035f * leg * MathF.Sin(MathF.PI * w) + foot.Off.Y * (1 - Ease(3 * w));
                    // asked for: thighs level, the shin hanging from the knee
                    if (raised > 0) { float k = raised * MathF.Pow(MathF.Sin(MathF.PI * w), 1.3f); foot.Ball.Z += (0.42f * leg - foot.Ball.Z) * k; foot.Up = up = float.Lerp(up, joints[hip].Y - 0.56f * leg, k); sole = Quaternion.Slerp(sole, About(x_, 0.35f), k); toes = Quaternion.Slerp(toes, About(x_, 0.35f), k); }
                }
                else foot.Up = up;
            }
            else
            {
                // coming to a stand: whichever foot is not under the body yet goes there, one after the other
                var off = Here(foot.World) - home; off.Y = 0; ref var other = ref _feet[1 - f]; if (foot.Down && (off.Length() > 0.075f || MathF.Abs(MathF.IEEERemainder(foot.Yaw - g.Yaw, MathF.Tau)) > 0.45f) && other.Down && (f == 1 || off.Length() >= ((Here(other.World) - (_still.Joints[Bone.ToeR] with { Y = 0 })) with { Y = 0 }).Length() - 0.05f)) (foot.Down, foot.Share, foot.Off, foot.From) = (false, 0, foot.World, 0);
                if (!foot.Down)
                {
                    if (foot.Share == 0) (foot.Off, foot.From) = (World(foot.Ball), foot.Up); foot.Share += dt / 0.3f; float b = Ease(foot.Share), s = Math.Clamp(foot.Share, 0, 1); foot.Ball = Vector3.Lerp(Here(foot.Off), home, b); foot.Ball.Y = 0; up = foot.Up = foot.From * (1 - b) + 0.26f * s * (1 - s) * leg;
                    if (foot.Share >= 1) { Put(ref foot, World(foot.Ball), g.Yaw); foot.Up = 0; Fell(f, 0.16f, false); }
                }
                else up = foot.Up = foot.Up * MathF.Exp(-12 * dt);
            }
            var turned = Quaternion.Identity;
            if (foot.Down) { foot.Ball = Here(foot.World) with { Y = 0 }; turned = About(y_, Math.Clamp(MathF.IEEERemainder(foot.Yaw - g.Yaw, MathF.Tau), -0.7f, 0.7f)); }
            foot.Seen = World(foot.Ball); var ball = foot.Ball; float floor = Under(World(ball)) - g.At.Y; ball.Y = floor + rest.Y + up;
            var slope = About(x_, -MathF.Atan(_tilt)) * turned; (sole, toes) = (slope * sole, slope * toes);

            // the leg reaches for it; when it is too far the heel comes up first
            float thigh = Vector3.Distance(body.Rest[hip + 1], body.Rest[hip]), shin = Vector3.Distance(body.Rest[ankle], body.Rest[hip + 1]), far = (thigh + shin) * 0.99f; var from = joints[hip]; var arch = body.Rest[ankle] - rest; if (!foot.Down) sole = About(x_, flat = foot.Heel * MathF.Exp(-14 * dt)) * sole; var to = ball + Turn(sole, arch);
            for (int k = 0; k < 4 && Vector3.Distance(from, to) > far && flat < 0.9f; k++) { float d = MathF.Min(0.4f, (Vector3.Distance(from, to) - far) / 0.13f + 0.01f); flat += d; sole = About(x_, d) * sole; to = ball + Turn(sole, arch); }
            foot.Heel = flat; var way = to - from; float l = Math.Clamp(way.Length(), 0.25f * far, far); way = Vector3.Normalize(way); to = from + way * l;
            Vector3 was = joints[hip + 1] - from, below = joints[ankle] - joints[hip + 1], bends = new(0.5f * was.X / thigh, 0.15f, 1); bends -= way * Vector3.Dot(bends, way); float x2 = (thigh * thigh - shin * shin + l * l) / (2 * l); var knee = from + way * x2 + Vector3.Normalize(bends) * MathF.Sqrt(Math.Max(0, thigh * thigh - x2 * x2));
            var first = Between(was, knee - from); turns[hip] = first * turns[hip]; turns[hip + 1] = Between(Turn(first, below), to - knee) * first * turns[hip + 1]; (turns[ankle], turns[toe]) = (sole, toes);
            (joints[hip + 1], joints[ankle], joints[toe]) = (knee, to, to - Turn(sole, arch));
        }
        for (int i = Bone.Count; i < n; i++) { int p = parent[i]; turns[i] = turns[p] * worn[i]; joints[i] = joints[p] + Turn(turns[p], _hangs[i]); }
        body.Write(turns, joints, _rows);

        void Put(ref Step1 foot, Vector3 world, float yaw) => (foot.World, foot.Yaw, foot.Down) = (world, yaw, true);
        void Fell(int f, float weight, bool runs) { Landed++; (Foot, Weight, Runs) = (f, weight, runs); }
    }
    static void Settle(ref float now, ref float pace, float to, float time, float dt) => Course.Settle(ref now, ref pace, to, time, dt);

    /// <summary>Where in the capture a leg is that landed at 0: it lands and lifts at the same moments in both, and between those it goes on smoothly.</summary>
    static float Captured(float phase, float duty, float made)
    {
        float a = made / duty, b = (1 - made) / (1 - duty), t = 2 * a * b / (a + b); return phase < duty ? Curve(phase / duty, 0, made, duty) : Curve((phase - duty) / (1 - duty), made, 1, 1 - duty);
        float Curve(float x, float from, float to, float wide) { float x2 = x * x, x3 = x2 * x; return from * (2 * x3 - 3 * x2 + 1) + to * (3 * x2 - 2 * x3) + t * wide * (2 * x3 - 3 * x2 + x); }
    }

    /// <summary>The same moment as somebody posed by hand has it, for what is done with the arms or the whole body on top.</summary>
    public Puppet.Pose As(Puppet puppet)
    {
        static float Pitch(Quaternion q) { var up = Turn(q, Vector3.UnitY); return MathF.Atan2(up.Z, up.Y); } static float Down(Quaternion q) { var ahead = Turn(q, Vector3.UnitZ); return MathF.Atan2(-ahead.Y, MathF.Sqrt(ahead.X * ahead.X + ahead.Z * ahead.Z)); }
        var chest = Turn(_turns[Bone.Chest], Vector3.UnitZ); float bow = Pitch(_turns[0]), back = Pitch(_turns[Bone.Chest]);
        return new() { Hips = _joints[0] + Turn(_turns[0], puppet.Waist - _body!.Rest[0]), Bow = bow, Back = back - bow, Nod = Pitch(_turns[Bone.Head]) - back, Twist = MathF.Atan2(chest.X, chest.Z), HandL = _joints[Bone.HandR], HandR = _joints[Bone.HandL], FootL = _joints[Bone.FootR], FootR = _joints[Bone.FootL], ToeL = Down(_turns[Bone.FootR]), ToeR = Down(_turns[Bone.FootL]), Elbow = new(0.35f, -0.2f, -1), Flat = true };
    }
    /// <summary>The bones as the card wants them, with so much of another pose over the arms and the back, and over everything.</summary>
    public ReadOnlySpan<Rows> Rows(ReadOnlySpan<Rows> other, float arms, float whole)
    {
        var body = _body!; int n = body.Rest.Length; if (other.Length < n || arms <= 0 && whole <= 0) return _rows.AsSpan(0, n);
        var shift = new Vector4(0, 0, 0, 1); var chest = body.Made.Joints[Bone.Chest]; var apart = _rows[Bone.Chest].Move(chest) - other[Bone.Chest].Move(chest);
        for (int i = 0; i < n; i++)
        {
            ref var r = ref _rows[i]; var o = other[i]; if (_upper[i] && arms > 0) { r.X = Vector4.Lerp(r.X, o.X + shift * apart.X, arms); r.Y = Vector4.Lerp(r.Y, o.Y + shift * apart.Y, arms); r.Z = Vector4.Lerp(r.Z, o.Z + shift * apart.Z, arms); }
            if (whole > 0) { r.X = Vector4.Lerp(r.X, o.X, whole); r.Y = Vector4.Lerp(r.Y, o.Y, whole); r.Z = Vector4.Lerp(r.Z, o.Z, whole); }
        }
        return _rows.AsSpan(0, n);
    }
}
