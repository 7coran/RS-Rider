using System.Numerics;
using System.Runtime.InteropServices;
using static Sapien.Motion.Maths;
using Clip = Sapien.Motion.Clips.Clip;

namespace Sapien.Motion;

/// <summary>
/// Works out a character's whole pose from what the game says he does. Steps advance with the distance travelled, so planted feet stay put at any
/// speed. Jumps follow the vertical speed and swings follow the skill's own phases, so both always line up with the game. Running sideways and
/// backward have clips of their own; the hips turn by what is left between those and the way of travel. Standing is a breathing loop with a small
/// extra movement now and then; after a fight he stays in a low ready stance for a while. What has no clip is made <see cref="ByCode"/>.
///
/// Looks only: nothing here may ever reach the rules. One of these for each thread that works on characters; it holds no character's state and
/// takes no memory while running.
/// </summary>
public sealed partial class Animator
{
    // speeds at which the walk, run and sprint play unmixed (m/s)
    const float SlopeLean = 14f;
    const float WalkSpeed = 1.5f, RunSpeed = 5f, SprintSpeed = 9.5f;
    /// <summary>Most step cycles a second for the human's legs; shorter ones may step faster. Beyond it the body stays in the air longer, up to this many times.</summary>
    const float MostCadence = 2.6f, MostFlight = 2.2f, LegCadence = 0.35f, BackShorter = 0.3f;
    /// <summary>The motor's friction and stop speed: how far he still slides when he lets go of the keys.</summary>
    const float Friction = 4f, StopSpeed = 1.905f;
    const float ExtraEvery = 7f, ExtraUpTo = 16f, ExtraBlend = 0.5f, ExtraCancel = 0.15f, ReadySeconds = 8f, ReadyIn = 0.25f, ReadyOut = 1.1f;
    // seconds in the jump clip, the speed at its start, seconds of the landing, how much of its reaching arms shows
    const float JumpRise = 0.62f, JumpTop = 1.04f, JumpFall = 1.5f, JumpEnd = 2.3f, JumpSpeed = 6.8f, LandSeconds = 0.45f, AirArms = 0.55f, HardFrom = 0.26f, HardSeconds = 0.78f, KickSeconds = 0.42f, OverSeconds = 0.5f;
    const float RunLean = 9f, SprintLean = 4f, MostLean = 16f;
    /// <summary>On a wall he runs as on the ground, tilted until his feet are on it, degrees; the soles turn some more towards it.</summary>
    const float WallTilt = 16f, WallSoles = 36f;
    /// <summary>How deep a crouch goes, in leg lengths.</summary>
    const float CrouchDepth = 0.3f;

    /// <summary>Steps in one direction, slow to fast.</summary>
    readonly record struct Steps(Clip Walk, Clip Run, Clip Sprint);
    const int Ahead = 0, Right = 1, Back = 2, Left = 3, Glove = 3;
    readonly Steps[] _steps;
    readonly Clip _neutral, _idle, _jump, _death, _ready;
    readonly Clip[] _extras;

    // the character being worked on
    Actor _a = null!;
    Body _body = null!;
    Frame _f;
    readonly Quaternion[] _turns = new Quaternion[Bone.Count], _gait = new Quaternion[Bone.Count], _shaped = new Quaternion[Bone.Count], _code = new Quaternion[Bone.Count];
    Vector3 _hips, _gaitHips;
    float _gaitSum, _gaitStride, _gaitAirborne, _gaitMost;
    Clip _gaitMain;

    struct Frame
    {
        public float Dt, Speed, VerticalSpeed, LeanAhead, LeanSide;
        public Quaternion Reel;
        public bool Grounded, Dashing, Dead, Knocked;
        public float Stride;
        /// <summary>Degrees through a somersault.</summary>
        public float Over;
        public State S;
        public readonly bool Has(Is what) => (S.Is & what) != 0;
        public Trick Trick;
        public Work Work;
    }

    public Animator(Clips clips)
    {
        (_neutral, _idle, _jump, _death, _ready) = (clips["neutral"], clips["idle"], clips["jump"], clips["death"], clips["ready"]);
        Clip right = clips["run_right"], left = clips["run_left"], back = clips["run_back"];
        _steps = [new(clips["walk"], clips["run"], clips["sprint"]), new(right, right, right), new(clips["walk_back"], back, back), new(left, left, left)];
        _extras = [clips["idle_look"], clips["idle_step"], clips["idle_roll"], clips["idle_glove"]];
        _gaitMain = _steps[0].Walk;
        FindMoves(clips);
    }

    /// <summary>What the feet stand on; none is a plain floor. May change from one person to the next.</summary>
    public IGround? Ground;

    /// <summary>
    /// The pose <paramref name="dt"/> seconds after the last one, into <see cref="Actor.Turns"/> and <see cref="Actor.Joints"/>.
    /// <see cref="Body.Write"/> makes the card's bones of it.
    /// </summary>
    public void Pose(Actor actor, in State state, float dt)
    {
        if (dt <= 0f) dt = 1e-5f;
        (_a, _body) = (actor, actor.Body);
        ref var m = ref actor.Now;
        var shown = state;
        Rearm(ref m, ref shown, dt);
        Notice(ref m, shown, dt);

        _hips = default;
        Walk(ref m);
        Halt(ref m);
        InTheAir(ref m);
        float dash = Dash(ref m);
        Guard(ref m);
        float swing = Swing(ref m);
        Fade(ref m);
        Throw(ref m);
        Hit(ref m, swing);
        Finish(ref m, swing, MathF.Max(dash, Smooth(m.Guard)), Die(ref m));
        m.LastSpeed = _f.Speed;
    }

    /// <summary>Whoever walks, fights or falls has stopped working.</summary>
    internal static bool Works(in State s, float speed) => s.Work != Work.None && speed < 0.3f && (s.Is & (Is.Grounded | Is.Dead | Is.Aiming | NoClip)) == Is.Grounded && s.MainHand.Act == Act.None && s.OffHand.Act == Act.None;

    /// <summary>What the state looks like from outside: speeds, leans, and shares that ease from one thing to the next.</summary>
    void Notice(ref Actor.Memory m, in State s, float dt)
    {
        _f = new() { Dt = dt, S = s, Grounded = (s.Is & (Is.Grounded | Is.OnWall)) != 0, Dead = (s.Is & Is.Dead) != 0, Reel = Quaternion.Identity, Stride = _body.StepLength };
        var planar = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
        _f.Speed = planar.Length();
        _f.VerticalSpeed = s.Velocity.Y;
        if (!m.Started) (m.LastVelocity, m.LastYaw, m.LastSpeed, m.Started, m.Move, m.Air) = (planar, s.Yaw, _f.Speed, true, Clamp01(_f.Speed / 1.2f), _f.Grounded ? 0f : 1f);
        var face = Y(-s.Yaw);
        _f.Trick = s.TrickAge < ByCode.Seconds(s.Trick) && !_f.Dead && (!_f.Grounded || s.Trick is Trick.Roll or Trick.Strike) ? s.Trick : Trick.None;
        _f.Work = Works(s, _f.Speed) ? s.Work : Work.None;
        // two works are two kinds of movement
        var kind = s.Is & NoClip | (Is)((uint)_f.Work << 24);
        bool noClip = _f.Trick != Trick.None || (kind & ~Is.OnWall) != 0;
        if (_f.Work != Work.None) m.WorkTime = Wrap(m.WorkTime + dt / ByCode.Seconds(_f.Work));
        _f.Dashing = _f.Has(Is.Dashing) && !noClip;
        bool other = Change(ref m, kind);

        if (_f.Speed > 0.3f)
        {
            var way = Turn(face, planar);
            float to = MathF.Atan2(way.X, way.Z), from = MathF.Atan2(m.Way.X, m.Way.Z);
            // a dash turns at once
            var (sin, cos) = MathF.SinCos(_f.Has(Is.Dashing) ? to : from + Turned(from * Deg, to * Deg) * Rad * Ease(12f, dt));
            m.Way = new(sin, 0f, cos);
        }
        m.TurnRate = Lerp(m.TurnRate, Turned(m.LastYaw, s.Yaw) / dt, Ease(12f, dt));
        m.LastYaw = s.Yaw;
        var pushed = Turn(face, planar - m.LastVelocity) / dt;
        float push = pushed.Z;
        m.LastVelocity = planar;

        float run = s.RunSpeed > 0f ? s.RunSpeed : RunSpeed, sprint = s.SprintSpeed > 0f ? s.SprintSpeed : SprintSpeed, k = Ease(10f, dt);
        m.Move = Lerp(m.Move, Clamp01(_f.Speed / 1.2f), k);
        m.Run = Lerp(m.Run, Clamp01((_f.Speed - 2f) / 4f), k);
        m.Sprint = Lerp(m.Sprint, Clamp01((_f.Speed - run) / MathF.Max(0.1f, sprint - run)), k);
        m.Air = Lerp(m.Air, _f.Grounded ? 0f : 1f, Ease(_f.Grounded ? 18f : 8f, dt));
        m.Aim = Lerp(m.Aim, _f.Has(Is.Aiming) ? 1f : 0f, Ease(14f, dt));
        m.Dash = Lerp(m.Dash, _f.Has(Is.Dashing) ? 1f : 0f, Ease(25f, dt));
        m.Slide = Lerp(m.Slide, _f.Has(Is.Sliding) ? 1f : 0f, Ease(14f, dt));
        m.Crouch = Lerp(m.Crouch, _f.Has(Is.Crouched) ? 1f : _f.Has(Is.Skimming) ? 0.45f : 0f, Ease(12f, dt));
        m.Rope = Towards(m.Rope, _f.Has(Is.Grappling | Is.Riding | Is.Hanging) ? 1f : 0f, dt * 8f);

        // the clips already lean into the run; code adds the push of speeding up, braking and turning
        float ahead = m.Run * RunLean + m.Sprint * SprintLean + Math.Clamp(push * 1.1f, -8f, 10f);
        float side = Math.Clamp(-m.TurnRate * _f.Speed * 0.0035f, -MostLean, MostLean) * (1f - m.Aim) - Math.Clamp(pushed.X * 1.1f, -9f, 9f) * (1f - 0.5f * m.Aim);
        if (_f.Has(Is.OnWall)) side = 0f;
        m.Wall = Lerp(m.Wall, _f.Has(Is.OnWall) ? MathF.CopySign(1f, Turn(face, s.Wall).X) : 0f, Ease(13f, dt));
        m.LeanAhead = Lerp(m.LeanAhead, Math.Clamp(ahead, -MostLean, MostLean + 10f), Ease(8f, dt));
        m.LeanSide = Lerp(m.LeanSide, side, Ease(8f, dt));
        // up a slope he leans into it, down a slope back
        _f.LeanAhead = m.LeanAhead - m.Run * RunLean - m.Sprint * SprintLean + Math.Clamp(_a.Footing.Grade, -0.7f, 0.7f) * SlopeLean * m.Move * Math.Clamp(m.Way.Z, -1f, 1f);
        _f.LeanSide = m.LeanSide;
        // knocked silly: the trunk hangs back and circles over the feet, two rhythms so that it never repeats
        m.Reel = Lerp(m.Reel, _f.Has(Is.Reeling) && _f.Grounded ? 1f : 0f, Ease(9f, dt));
        if (m.Reel > 0.01f)
        {
            m.ReelTime += dt;
            _f.Reel = Z(m.Reel * (15f * MathF.Cos(m.ReelTime * 3.1f) + 5f * MathF.Sin(m.ReelTime * 5.3f))) * X(m.Reel * (2f + 14f * MathF.Sin(m.ReelTime * 3.6f)));
        }
        else m.ReelTime = 0f;
        if (MathF.Abs(m.KnockAhead) + MathF.Abs(m.KnockSide) + MathF.Abs(m.KnockSpeedAhead) + MathF.Abs(m.KnockSpeedSide) > 0.1f)
        {
            // back in about a third of a second, a little past the middle
            for (float left = MathF.Min(dt, 0.1f); left > 0f; left -= 0.01f)
            {
                float h = MathF.Min(left, 0.01f);
                m.KnockSpeedAhead += (-m.KnockAhead * 190f - m.KnockSpeedAhead * 17f) * h;
                m.KnockSpeedSide += (-m.KnockSide * 190f - m.KnockSpeedSide * 17f) * h;
                (m.KnockAhead, m.KnockSide) = (m.KnockAhead + m.KnockSpeedAhead * h, m.KnockSide + m.KnockSpeedSide * h);
            }
            _f.Reel = Z(m.KnockSide) * X(m.KnockAhead) * _f.Reel;
            _f.Knocked = true;
        }

        // the knees give when he lands, on a spring
        if (_f.Grounded && !m.WasGrounded) m.LandSpeed -= (Math.Clamp(-m.FallSpeed * 0.02f, 0f, 0.35f) + Math.Clamp((-m.FallSpeed - 7f) * 0.08f, 0f, 0.55f) * m.Move) * 18f;
        for (float left = MathF.Min(dt, 0.1f); left > 0f; left -= 0.01f)
        {
            float h = MathF.Min(left, 0.01f);
            m.LandSpeed += (-m.Land * 260f - m.LandSpeed * 22f) * h;
            m.Land += m.LandSpeed * h;
        }
        m.MainShare = Towards(m.MainShare, ByCode.Shown(s.MainHand), dt * 18f);
        m.OffShare = Towards(m.OffShare, ByCode.Shown(s.OffHand), dt * 18f);
        // a movement of another kind starts at once and whole; Carry takes what was showing over into it
        m.CodeBody = noClip && !_f.Dead ? 1f : _f.Dead ? Towards(m.CodeBody, 0f, dt * 8f) : 0f;
        if (other) (m.Slide, m.Rope) = (_f.Has(Is.Sliding) ? 1f : 0f, _f.Has(Is.Grappling | Is.Riding | Is.Hanging) ? 1f : 0f);
        // these poses stand on the ground, whatever the size of the legs
        m.Stands = _f.Trick is Trick.Strike or Trick.Roll || _f.Work != Work.None || _f.Has(Is.OnRail | Is.Downed | Is.WindingUp | Is.Coiled) ? 1f : 0f;
    }

    /// <summary>The nearest of the four directions.</summary>
    static int WayOf(Vector3 way) => (int)(MathF.Round(MathF.Atan2(way.X, way.Z) * Deg / 90f) + 4f) % 4;

    /// <summary>How far hips, and knees and feet, turn with steps that go this far to the side: all the way a little to the side, less when it is far.</summary>
    static (float Hips, float Knees) Aside(float yaw)
    {
        float far = MathF.Pow(MathF.Min(1f, MathF.Abs(yaw) / 90f), 1.5f);
        return (yaw * (1f - 0.5f * far), yaw * (1f - 0.36f * far));
    }

    /// <summary>Turns a leg about the line from its hip to its ankle and the foot with it: the steps still go where they went, the knee faces more to the front.</summary>
    void Face(Span<Quaternion> turns, int root, float turn)
    {
        var u = Vector3.Normalize(Turn(turns[root], _body.Rest[root + 1] - _body.Rest[root]) + Turn(turns[root + 1], _body.Rest[root + 2] - _body.Rest[root + 1]));
        var about = About(u, -turn);
        (turns[root], turns[root + 1]) = (about * turns[root], about * turns[root + 1]);
        (turns[root + 2], turns[root + 3]) = (Y(turn) * turns[root + 2], Y(turn) * turns[root + 3]);
    }

    void Walk(ref Actor.Memory m)
    {
        // Sideways the legs run that way with the hips half turned and the trunk still to the front (see Aside); further back he runs backward.
        float angle = MathF.Atan2(m.Way.X, m.Way.Z) * Deg, off = MathF.Abs(angle);
        if (off > 116f) m.StepWay = Back;
        else if (off < 102f) m.StepWay = Ahead;
        m.HipYaw = Lerp(m.HipYaw, Turned(90f * m.StepWay, angle) * m.Move, Ease(12f, _f.Dt));

        float run = Smooth(Share(WalkSpeed + 0.4f, RunSpeed, _f.Speed)), sprint = Share(RunSpeed + 1.2f, SprintSpeed, _f.Speed);
        m.RunShare = run;
        _gaitSum = _gaitStride = _gaitAirborne = _gaitMost = 0f;
        for (int i = 0; i < 4; i++)
        {
            float w = m.WayShare[i] = Towards(m.WayShare[i], i == m.StepWay ? 1f : 0f, _f.Dt / 0.14f);
            if (w <= 0f) continue;
            AddSteps(_steps[i].Walk, w * (1f - run));
            AddSteps(_steps[i].Run, w * run * (1f - sprint));
            AddSteps(_steps[i].Sprint, w * sprint);
        }
        // running backward takes shorter, quicker steps than the capture's, or he lunges
        _f.Stride = _body.StepLength * (1f - BackShorter * m.WayShare[Back] * run);
        _a.Footfall = -1;
        if (_f.Grounded)
        {
            float stride = _f.Stride * _gaitStride / _gaitSum, before = _a.Phase, now = before + Cadence(ref m, _f.Speed / (stride * _body.Leg), run) * _f.Dt;
            if (m.Move > 0.2f && (int)(now * 2f) != (int)(before * 2f)) (_a.Footfall, _a.FootfallWeight, _a.Steps) = ((int)(now * 2f) & 1, Lerp(0.25f, 1f, _f.Speed / SprintSpeed), _a.Steps + 1);
            _a.Phase = Wrap(now);
        }
        Stand(ref m);
        if (m.Move <= 0.001f) return;
        for (int i = 0; i < Bone.Count; i++) _turns[i] = Mix(_turns[i], _gait[i], m.Move);
        _hips = Vector3.Lerp(_hips, _gaitHips, m.Move);
    }

    /// <summary>Mixes a walking clip into the steps with its share of all that are added.</summary>
    void AddSteps(Clip clip, float weight)
    {
        if (weight <= 0.001f) return;
        _gaitSum += weight;
        _gaitStride += clip.Stride * weight;
        _gaitAirborne += clip.Airborne * weight;
        if (weight > _gaitMost) (_gaitMost, _gaitMain) = (weight, clip);
        float share = weight / _gaitSum;
        Clips.Mix(clip, _a.Phase * clip.Frames, share, share, _gait, ref _gaitHips);
    }

    /// <summary>
    /// Step cycles a second for a <paramref name="rate"/> that keeps planted feet still. Past the most this body steps, the time between two footfalls
    /// grows instead: planted feet still move with the ground, and the body hops a little higher.
    /// </summary>
    float Cadence(ref Actor.Memory m, float rate, float run)
    {
        float airborne = _gaitAirborne / _gaitSum, want = 1f, most = MostCadence * MathF.Pow(_body.Leg, -LegCadence) / MathF.Min(1f, _f.Stride);
        if (rate > most && airborne > 0.05f) want = Math.Clamp((rate / most - (1f - airborne)) / airborne, 1f, MostFlight);
        want = MathF.Max(want, 1f + _body.Style.Spring * run);
        m.Flight = Lerp(m.Flight, want, Ease(6f, _f.Dt));
        m.Hop = 0f;
        if (m.Flight <= 1.001f) return MathF.Min(rate, most * MostFlight);

        float through = _gaitMain.InFlight(_a.Phase, out float share);
        if (through < 0f) return rate;
        // the arc a body falls in the added time
        float seconds = share * m.Flight / rate, before = share / rate;
        m.Hop = MathF.Min(9.81f * (seconds * seconds - before * before) / 8f, 0.12f) * 4f * through * (1f - through) * m.Move;
        return rate / m.Flight;
    }

    void Play(Clip clip, float seconds, float body, float legs) => Clips.Mix(clip, seconds * clip.Fps, body, legs, _turns, ref _hips);

    /// <summary>The standing loop, with the ready stance and the extras over it.</summary>
    void Stand(ref Actor.Memory m)
    {
        float dt = _f.Dt * _body.Style.IdleRate; // small bodies fidget, huge ones take their time
        m.IdleTime = Wrap((m.IdleTime + dt) / _idle.Length) * _idle.Length;
        Play(_idle, m.IdleTime, 1f, 1f);

        bool acting = m.Aim > 0.01f || Flinching(m) || _f.S.MainHand.Act != Act.None || _f.S.OffHand.Act != Act.None;
        m.SinceFight = acting ? 0f : m.SinceFight + _f.Dt;
        bool guard = m.SinceFight < ReadySeconds;
        m.Ready = Towards(m.Ready, guard ? 1f : 0f, _f.Dt / (guard ? ReadyIn : ReadyOut));
        if (m.Ready > 0f)
        {
            m.ReadyTime = Wrap((m.ReadyTime + dt) / _ready.Length) * _ready.Length;
            // the stance holds a blade; with a gun, bow or staff only the legs and hips take it
            float w = Smooth(m.Ready);
            // a marksman stands higher than a swordsman
            bool close = _f.S.Main is Held.Nothing || Bladed(_f.S.Main);
            Play(_ready, m.ReadyTime, close ? w : 0f, close ? w : w * 0.3f);
        }

        bool calm = !guard && _f.Grounded && m.Move <= 0.001f && m.LandAge > LandSeconds && !_f.Dead && m.Crouch < 0.01f;
        if (m.Extra < 0)
        {
            if (!calm) { if (m.NextExtra < 1e6f) m.NextExtra = Lerp(ExtraEvery, ExtraUpTo, _a.Next()); return; }
            m.NextExtra -= dt;
            if (m.NextExtra > 0f) return;
            m.Extra = PickExtra(m, _f.S.Off != Held.Nothing || TwoHanded(_f.S.Main));
            (m.LastExtra, m.ExtraTime, m.ExtraFade) = (m.Extra, 0f, 1f);
        }
        var clip = _extras[m.Extra];
        m.ExtraTime += dt;
        if (!calm) m.ExtraFade -= _f.Dt / ExtraCancel;
        if (m.ExtraFade <= 0f || m.ExtraTime >= clip.Length) { m.Extra = -1; m.NextExtra = Lerp(ExtraEvery, ExtraUpTo, _a.Next()); return; }
        float show = Smooth(MathF.Min(m.ExtraTime, clip.Length - m.ExtraTime) / ExtraBlend) * m.ExtraFade;
        Play(clip, m.ExtraTime, show, show);
    }

    /// <summary>A random extra other than the last one; the glove is left out while the left hand holds something.</summary>
    int PickExtra(in Actor.Memory m, bool leftHandFull)
    {
        int i = (int)(_a.Next() * _extras.Length);
        while (i == m.LastExtra || leftHandFull && i == Glove) i = (i + 1) % _extras.Length;
        return i;
    }

    static bool Bladed(Held h) => h is Held.Blade or Held.GreatBlade or Held.Dagger;
    static bool TwoHanded(Held h) => h is Held.GreatBlade or Held.Rifle or Held.Bow or Held.Staff;

    void InTheAir(ref Actor.Memory m)
    {
        if (!_f.Grounded) m.FallSpeed = MathF.Min(m.FallSpeed, _f.VerticalSpeed);
        else if (!m.WasGrounded) {
            (m.LandAge, m.Hard, m.FallSpeed) = (m.FallSpeed < -3f ? 0f : 10f, m.FallSpeed < -9.5f, 0f);
            if (m.LandAge == 0f && m.Move < 0.5f) Over(ref m, 0.12f);
        }
        m.WasGrounded = _f.Grounded;
        m.LandAge += _f.Dt;
        if (m.Hard && m.LandAge < HardSeconds)
        {
            // from high up he goes down into his knees; keys pressed meanwhile take over at once
            float w = (1f - m.Move) * Smooth((HardSeconds - m.LandAge) / 0.25f);
            Play(_landHard, HardFrom + m.LandAge, w, w);
        }
        float land = !m.Hard && m.LandAge < LandSeconds ? (1f - m.LandAge / LandSeconds) * (1f - m.Move) : 0f;
        if (land > 0f) Play(_jump, Lerp(JumpFall + 0.1f, JumpEnd, m.LandAge / LandSeconds), land, land);
        if (m.Air <= 0.001f) return;
        float v = _f.VerticalSpeed / JumpSpeed, t = v > 0f ? Lerp(JumpRise, JumpTop, 1f - v) : Lerp(JumpTop, JumpFall, -v);
        // a long way down the legs start to look for the ground
        float far = Share(7f, 13f, -_f.VerticalSpeed) * m.Air;
        // the game moves the body through the jump: leave the clip's own height out
        var hips = _hips;
        Play(_jump, t, m.Air * AirArms, m.Air);
        for (int f = 0; f < 2 && far > 0f; f++)
        {
            int up = Bone.Leg(f);
            float swing = MathF.Sin(m.IdleTime * 7.5f + f * MathF.PI), knee = MathF.Cos(m.IdleTime * 7.5f + f * MathF.PI);
            _turns[up] = X(-20f * swing * far) * _turns[up];
            for (int i = 1; i < 4; i++) _turns[up + i] = X((-20f * swing + 16f + 16f * knee) * far) * _turns[up + i];
        }
        _hips = Vector3.Lerp(hips, default, m.Air);
        Again(ref m);
    }

    /// <summary>
    /// The jumps in the air: the second draws the knees up and kicks down from there, the third goes head over heels, unless he has something to
    /// aim at.
    /// </summary>
    void Again(ref Actor.Memory m)
    {
        if (_f.S.Jumps > m.JumpNow && _f.S.Jumps > 1 && !_f.Grounded) m.JumpAge = 0f;
        m.JumpNow = _f.Grounded ? 0 : _f.S.Jumps;
        if (_f.Grounded || _f.Dead) m.JumpAge = 10f;
        m.JumpAge += _f.Dt;
        bool over = m.JumpNow > 2 && !_f.Has(Is.Aiming) && _f.S.MainHand.Act == Act.None && _f.S.OffHand.Act == Act.None;
        float seconds = over ? OverSeconds : KickSeconds;
        if (m.JumpAge >= seconds) { m.Over = false; return; }
        if (m.JumpAge <= _f.Dt * 1.5f) m.Over = over;
        float t = m.JumpAge / seconds, tuck = m.Over ? Smooth(t / 0.3f) * (1f - Smooth((t - 0.6f) / 0.4f)) : Smooth(t / 0.28f) * (1f - Smooth((t - 0.34f) / 0.3f)), kick = m.Over ? 0f : Smooth((t - 0.34f) / 0.22f) * (1f - Smooth((t - 0.62f) / 0.38f));
        if (m.Over) _f.Over = 360f * (0.35f * t + 0.65f * Smooth(t));
        for (int f = 0; f < 2; f++)
        {
            int up = Bone.Leg(f);
            // one knee a little higher than the other; then both legs drive down, one ahead
            var thigh = X(Lerp(0f, f == 0 ? -98f : -82f, tuck) + (f == 0 ? -12f : 26f) * kick);
            var shin = thigh * X(Lerp(0f, 112f, tuck) + 8f * kick);
            float w = MathF.Max(tuck, kick) * m.Air;
            (_turns[up], _turns[up + 1]) = (Mix(_turns[up], thigh, w), Mix(_turns[up + 1], shin, w));
            var foot = shin * X(28f * kick + 12f * tuck);
            (_turns[up + 2], _turns[up + 3]) = (Mix(_turns[up + 2], foot, w), Mix(_turns[up + 3], foot, w));
        }
        float bend = (m.Over ? 34f : 16f) * tuck - 8f * kick;
        for (int i = Bone.Spine; i <= Bone.Head; i++) _turns[i] = X(bend * (i == Bone.Spine ? 0.5f : 1f)) * _turns[i];
    }

    float Die(ref Actor.Memory m)
    {
        if (!_f.Dead) { (m.DeathAge, m.Fall) = (0f, 0); return 0f; }
        if (m.Fall == 0)
        {
            int side = From(_f.S);
            // whoever runs falls the way he runs
            bool runs = _f.Speed > 3.5f && m.Way.Z > 0.6f;
            m.Fall = 1 + (side < 0 ? _falls.Length - 1 : runs ? 5 : side == 0 && m.LastHealth >= 0.4f ? 4 : side);
        }
        m.DeathAge += _f.Dt;
        float w = Smooth(m.DeathAge * 4.5f);
        Play(_falls[m.Fall - 1], m.DeathAge, w, w);
        return w;
    }

    static float Pulse(float t, float at, float wide) => Smooth(1f - MathF.Abs(t - at) / wide);

    const float GunSteady = 0.62f;
    static float YawOf(Quaternion q) => MathF.Atan2(2f * (q.X * q.Z + q.W * q.Y), 1f - 2f * (q.X * q.X + q.Y * q.Y)) * Deg;

    void Finish(ref Actor.Memory m, float swing, float moves, float dead)
    {
        float live = 1f - dead, dt = _f.Dt, code = m.CodeBody * live;
        ref readonly var s = ref _f.S;
        // holding attack counts as aiming: that raises a bow or a gun, but a blade stays down between swings
        bool holds = Hold.Takes(s.Main, s.MainHand.Act);
        float aim = Bladed(s.Main) || s.Main is Held.Nothing or Held.Rifle or Held.Pistol or Held.Bow ? 0f : m.Aim;
        m.Hold = Towards(m.Hold, m.BothHands ? swing : 0f, dt / 0.12f);
        for (int side = 0; side < 2; side++)
        {
            bool busy = false, both = false;
            for (int h = 0; h < 2; h++)
            {
                var a = h == 1 ? s.MainHand : s.OffHand;
                if (a.Act is Act.None or Act.Guard || h == 1 && holds) continue;
                if (h == 0 && a.Act == Act.Throw && m.Toss > 0f) continue;
                if (a.Act is Act.Swing or Act.Heavy && h == 1) { both |= a.BothHands; continue; }
                busy |= (h == side || a.BothHands) && a.Phase != Phase.Recovery;
            }
            float want = MathF.Max(busy ? 1f : 0f, aim * (1f - moves)) * (both ? 1f - swing : 1f) * live;
            ref float arm = ref side == 0 ? ref m.CodeArmL : ref m.CodeArmR;
            arm = Towards(arm, want, dt * (want > arm ? 12f : 5f));
        }
        bool ropes = _f.Has(Is.Grappling | Is.Riding | Is.Hanging | Is.Flipping);
        var hold = new Hold.Wish
        {
            Main = s.Main, Off = s.Off, Hand = s.MainHand, Aiming = _f.Has(Is.Aiming), Free = (holds || s.Main == Held.Staff && s.MainHand.Act == Act.None) && !ropes && swing <= 0f && m.Guard <= 0f,
            Pitch = s.Pitch, Live = live, OffFree = (1f - m.CodeArmL) * (1f - Smooth(m.Toss)), Dt = dt, Reload = s.Reload,
        };
        (_a.HeldLeft, _a.HeldRight) = s.Main == Held.Bow ? (Held.Bow, Held.Nothing) : (s.Off, s.Main);
        float sideOn = Hold.Notice(ref _a.Holding, hold), level = _a.Holding.Up * live;
        float codeUp = 0f;
        if (code > 0f || m.CodeArmL > 0f || m.CodeArmR > 0f) codeUp = MakeCode(ref m);

        // landing on the run, knees and trunk give
        float give = MathF.Max(0f, -m.Land) * m.Move;
        float step = _a.Phase, ground = 1f - m.Air, steps = m.Move * ground * live;
        Fit.Carry(_body, _turns, _shaped, step, steps, m.RunShare, live * (1f - MathF.Max(swing, moves)) * ground);
        Quaternion side_ = Z(_f.LeanSide * live), lean = side_ * X((_f.LeanAhead + 70f * give) * live);
        float yaw = m.HipYaw * live * (1f - m.Air * 0.5f);
        var (hipYaw, kneeYaw) = Aside(yaw);
        var legFrame = Part(lean, 0.5f) * Y(yaw);
        // drawing a bow or shouldering a rifle turns the trunk side on and bends it with the aim; the head stays on the target
        float jolt = _a.Holding.Kick * live * (s.Main == Held.Pistol ? 3.5f : 12f);
        var top = lean * X(s.Pitch * 0.3f * level - jolt) * Y(hipYaw * 0.2f + sideOn);
        Span<Quaternion> frames = [Part(lean, 0.5f) * Y(hipYaw), lean * Y(hipYaw * 0.65f + sideOn * 0.45f), top, X(s.Pitch * 0.2f * live) * side_ * Y(sideOn * 0.3f), X(s.Pitch * 0.4f * live)];
        // loading, he glances down at the gun, and the shoulders work with the hand
        if (s.Reload > 0f && live > 0f)
        {
            float r = s.Reload, look = Smooth(r / 0.12f) * (1f - Smooth((r - 0.62f) / 0.16f)) * live, pull = Pulse(r, 0.24f, 0.10f) - 0.8f * Pulse(r, 0.62f, 0.10f);
            (frames[1], frames[2]) = (frames[1] * X(3f * look), frames[2] * X(6f * look) * Y((4f * look + 9f * pull) * live) * Z(4f * pull * live));
            (frames[Bone.Neck], frames[Bone.Head]) = (frames[Bone.Neck] * X(9f * look) * Y(7f * look), frames[Bone.Head] * X(20f * look) * Y(14f * look));
        }
        // on one knee he breathes hard
        if (_f.Has(Is.Downed) && code > 0f)
        {
            float breath = MathF.Sin(m.IdleTime * 4.4f);
            for (int i = Bone.Spine; i <= Bone.Head; i++) _code[i] = X((i == Bone.Head ? -1.5f : i == Bone.Neck ? 0.5f : 2.6f) * breath) * Z(1.8f * MathF.Sin(m.IdleTime * 1.7f)) * _code[i];
        }
        // a throw comes from the hips up
        float turning = ByCode.Turning(s.MainHand, m.MainShare, m.Toss > 0f ? default : s.OffHand, m.OffShare) * live * (1f - code);
        if (turning != 0f) (frames[1], frames[2], frames[Bone.Neck], frames[Bone.Head]) = (Y(turning * 0.4f) * frames[1], Y(turning) * frames[2], Y(turning * 0.45f) * frames[Bone.Neck], Y(turning * 0.15f) * frames[Bone.Head]);
        var arms = sideOn != 0f || level > 0f ? lean * X(s.Pitch * 0.3f * level) * Y(sideOn) : lean;
        if (turning != 0f) arms = Y(turning) * arms;
        if ((m.Reel > 0.01f || _f.Knocked) && live > 0f)
        {
            for (int i = 1; i <= Bone.Head; i++) frames[i] = Part(_f.Reel, (i == 1 ? 0.35f : i == Bone.Head ? 1.4f : 1f) * live) * frames[i];
            arms = Part(_f.Reel, live) * arms;
        }
        // two hands on a gun keep the shoulders from swinging with the steps as empty arms let them
        m.Steady = Towards(m.Steady, s.Main is Held.Rifle or Held.Bow ? GunSteady : s.Main == Held.Pistol ? GunSteady * 0.6f : 0f, dt * 3f);
        float steady = m.Steady * steps * (1f - MathF.Max(swing, moves));
        if (steady > 0f)
        {
            for (int i = Bone.Spine; i <= Bone.Neck; i++) frames[i] *= Y(-steady * YawOf(_shaped[i]));
            arms *= Y(-steady * YawOf(_shaped[Bone.Chest]));
        }
        var turns = _a.Turns.AsSpan();
        var at = _a.Joints.AsSpan();
        for (int i = 0; i < Bone.Count; i++)
        {
            var q = (i != Bone.Hips && Bone.IsLeg(i) ? legFrame : i <= Bone.Head ? frames[i] : arms) * _shaped[i];
            float c = i >= Bone.ShoulderL && i <= Bone.HandL ? MathF.Max(code, m.CodeArmL) : i >= Bone.ShoulderR && i <= Bone.HandR ? MathF.Max(code, m.CodeArmR) : code;
            turns[i] = c <= 0f ? q : Mix(q, _code[i], c);
        }

        float crouch = (m.Crouch * CrouchDepth + give) * live * ground;
        var hips = Lerp(Fit.Hips(_body, ref _a.Fit, _hips, step, steps, dt) - new Vector3(0f, crouch * _body.Rest[Bone.UpperLegL].Y, 0f), _body.Rest[0] + new Vector3(0f, codeUp * _body.Leg, 0f), code);
        // the hips sway and surge along the way the steps go
        if (MathF.Abs(yaw) > 0.5f) hips = _body.Rest[0] + Turn(Y(yaw * (1f - code)), hips - _body.Rest[0]);
        if (MathF.Abs(kneeYaw - yaw) > 0.5f && code < 1f) for (int f = 0; f < 2; f++) Face(turns, Bone.Leg(f), (kneeYaw - yaw) * (1f - code));
        Fit.Shoulders(_body, turns);
        Fit.Reach(_body, ref _a.Fit, turns, ref hips, _turns, _hips, new()
        {
            LegFrame = legFrame, Feet = live * (1f - code), Arms = live * (1f - code), TwoHands = Smooth(m.Hold) * (1f - m.CodeArmL) * live, Steps = steps, Stride = _f.Stride, Askew = (kneeYaw - yaw) * (1f - code), Dt = dt,
            Knees = Part(lean, 0.5f) * Y(kneeYaw), Always = crouch > 0.001f,
        }, at);

        Carry(ref m, turns, at);

        // standing feet are put exactly on the ground, running feet only never go through it
        m.Down = Towards(m.Down, MathF.Max(1f - code, MathF.Max(m.Stands, m.Slide)), dt * 9f);
        float down = ground * MathF.Max(live, dead) * m.Down, lift = m.Hop * ground * live;
        if (down > 0.01f)
        {
            float low = float.MaxValue;
            // rolled up he lies on his back, on one knee on that knee
            if (_f.Dead) { for (int i = 0; i < Bone.Count; i++) low = MathF.Min(low, at[i].Y - (i <= Bone.Head ? 0.12f : i is Bone.HandL or Bone.HandR ? 0.03f : 0.055f) * _body.Leg); }
            else if (_f.Trick == Trick.Roll) { for (int i = 0; i < Bone.Count; i++) low = MathF.Min(low, at[i].Y - (i is Bone.Spine or Bone.Chest or Bone.Neck or Bone.Head ? 0.10f : 0.05f) * _body.Leg); }
            else if (_f.Work == Work.Beg || _f.Has(Is.Downed)) for (int f = 0; f < 2; f++) low = MathF.Min(low, at[Bone.Leg(f) + 1].Y - 0.06f * _body.Leg);
            else if (_f.Has(Is.Sliding)) low = at[0].Y - 0.14f * _body.Leg;
            for (int f = 0; f < 2; f++) { int foot = Bone.Leg(f) + 2; low = MathF.Min(low, MathF.Min(at[foot].Y - _body.Rest[foot].Y, at[foot + 1].Y - _body.Rest[foot + 1].Y)); }
            // only a run leaves the ground; a race's own bounce must not lift a walk off it
            if (low > 0f) low *= 1f - (_body.IsHuman ? m.Move : m.Move * m.RunShare) * (1f - MathF.Max(m.Stands, m.Slide));
            lift -= low * down;
            // short legs hang from a seat
            if (_f.Work.Seated()) lift = MathF.Max(lift, (ByCode.Seat + 0.09f * _body.Leg - at[0].Y) * down);
        }
        for (int i = 0; i < Bone.Count; i++) at[i].Y += lift;
        m.LastHips = at[0];
        if (_f.Has(Is.Astride) && live > 0f) ByCode.Astride(_body, turns, at);
        bool stands = _f.Grounded && !_f.Dead && !_f.Dashing && _f.Speed < 0.35f && m.Stop == 0 && m.CodeBody == 0f && _f.Trick == Trick.None && !_f.Has(Is.Astride);
        if (Plant.Keep(_body, ref _a.Plant, s, stands, turns, at, dt) is >= 0 and var down_) (_a.Footfall, _a.FootfallWeight, _a.Steps) = (down_, 0.2f, _a.Steps + 1);
        if (MathF.Abs(m.Wall) > 0.01f && live > 0f)
        {
            var (tilt, soles, middle) = (Z(-WallTilt * m.Wall * live), Z(-WallSoles * m.Wall * live), Lerp(at[0], at[Bone.Chest], 0.6f));
            for (int i = 0; i < Bone.Count; i++) (turns[i], at[i]) = (tilt * turns[i], middle + Turn(tilt, at[i] - middle));
            for (int f = 0; f < 2; f++)
            {
                int foot = Bone.Leg(f) + 2;
                (turns[foot], turns[foot + 1]) = (soles * turns[foot], soles * turns[foot + 1]);
                at[foot + 1] = at[foot] + Turn(turns[foot], _body.Rest[foot + 1] - _body.Rest[foot]);
            }
        }
        if (Ground != null && !_f.Work.Seated() && _f.Work != Work.Sleep && !_f.Has(Is.Astride | Is.OnWall)) Footing.Stand(_body, ref _a.Footing, Ground, s, down, turns, at, dt); else _a.Footing = default;
        Fit.Wrists(_body, turns);
        if (_body.Trunk.Length > 1 && !TwoHanded(s.Main))
        {
            Clear(ref m.PushL, turns, at, 0, live * (1f - code));
            // a muzzle reaches into the way of the sword arm too
            if (_body.Snout) Clear(ref m.PushR, turns, at, 1, live * (1f - code) * swing);
        }
        Hold.Reach(ref _a.Holding, hold, _body, turns, at);
        Stow(ref m, turns, at, live);

        if (_f.Over > 0f)
        {
            // about the middle of the body, a little above the hips
            var (q, middle) = (X(_f.Over * live), Lerp(at[0], at[Bone.Chest], 0.3f));
            for (int i = 0; i < Bone.Count; i++) (turns[i], at[i]) = (q * turns[i], middle + Turn(q, at[i] - middle));
        }
        m.Lies = Towards(m.Lies, _f.Work == Work.Sleep ? 1f : 0f, dt * 1.6f);
        if (m.Lies > 0f && live > 0f)
        {
            // back over the edge of the bed, the middle of the body over the middle of the mattress
            float over = Smooth(m.Lies) * live, half = at[Bone.Head].Y * 0.54f;
            var q = X(-90f * over);
            Vector3 stood = new(0f, half, 0f), lies = new(0f, Lerp(half, ByCode.Bed + 0.13f * _body.Leg, over), 0f);
            for (int i = 0; i < Bone.Count; i++) (turns[i], at[i]) = (q * turns[i], lies + Turn(q, at[i] - stood));
        }
        // the free hand props a gun up from below, its thumb along the side
        bool props = s.Main is Held.Rifle or Held.Pistol && _a.HeldLeft == Held.Nothing && s.OffHand.Act == Act.None && !_f.Dead;
        _body.Worn.Finish(ref _a.Worn, new() { At = s.At, Facing = Y(s.Yaw), Step = step, Air = m.Air * live, Rising = s.Velocity.Y, Tucked = _f.Trick == Trick.Roll, Low = _f.Grounded && (_f.Trick == Trick.Roll || _f.Dead || _f.Has(Is.Downed) || m.OverAge < m.OverSeconds) ? 0.07f * _body.Leg : float.MinValue, Shout = Shout(m), Dt = dt, Left = _a.HeldLeft, Right = _a.HeldRight, Dead = _f.Dead ? m.DeathAge : 0f, Ground = Ground,
            LaidL = !props || s.Main == Held.Pistol ? 0f : s.Reload <= 0f ? 1f : 1f - Smooth((s.Reload - 0.05f) / 0.08f) * (1f - Smooth((s.Reload - 0.76f) / 0.08f)),
            GripL = _f.Dead && m.DeathAge > 0.2f ? 0.3f : props ? s.Main == Held.Pistol ? Lerp(0.25f, 0.8f, level) : 0.85f : Grip(_a.HeldLeft != Held.Nothing || TwoHanded(s.Main) && !ropes || m.BothHands, s.OffHand.Act), GripR = _f.Dead && m.DeathAge > 0.2f ? 0.3f : Grip(_a.HeldRight != Held.Nothing || s.Main == Held.Bow && s.MainHand.Act is Act.BowDraw or Act.SkyShot, s.MainHand.Act) }, turns, at);
    }

    /// <summary>How far a hand is closed: round what it holds, flat for a spell, easy otherwise.</summary>
    /// <summary>An arm out of the face, coming and going over a few ticks however suddenly the face is in its way.</summary>
    void Clear(ref Vector3 push, Span<Quaternion> turns, Span<Vector3> at, int side, float weight)
    {
        int up = Bone.Arm(side) + 1, hand = up + 2;
        var (a, b, c, elbow, was) = (turns[up], turns[up + 1], turns[hand], at[up + 1], at[hand]);
        if (weight > 0f) Fit.Face(_body, turns, at, side, weight);
        var wanted = at[hand] - was;
        push = Vector3.Lerp(push, wanted, Ease(28f, _f.Dt));
        if ((push - wanted).LengthSquared() < 1e-6f) return;
        (turns[up], turns[up + 1], turns[hand], at[up + 1], at[hand]) = (a, b, c, elbow, was);
        if (push.LengthSquared() > 1e-6f) Fit.Hand(_body, turns, at, side, was + push);
    }

    static float Grip(bool holds, Act act) => holds ? 1f : act switch { Act.Cast or Act.Point => 0.02f, Act.Throw or Act.Lob or Act.Guard => 0.6f, _ => 0.25f };

    /// <summary>A mouth opens with a heavy blow, given or taken, and in death.</summary>
    float Shout(in Actor.Memory m) => _f.Dead ? 0.7f : MathF.Max(_a.Strokes.Current >= 0 ? 1f - Clamp01(_a.Strokes.Since * 4f) : 0f, Flinching(m) ? 1f - Clamp01(m.HitAge * 2.5f) : 0f);

    float MakeCode(ref Actor.Memory m)
    {
        ref readonly var s = ref _f.S;
        for (int i = 0; i < Bone.Count; i++) _code[i] = _neutral.Turns[i] * _body.Align[i];
        var rope = s.Anchor - (s.At + new Vector3(0f, 1.4f, 0f));
        return ByCode.Pose(new()
        {
            Phase = _a.Phase, Move = m.Move, Run = m.Run, Sprint = m.Sprint, Air = m.Air, Aim = m.Aim, Dash = m.Dash, Slide = m.Slide, LeanAhead = m.LeanAhead, LeanSide = m.LeanSide,
            Landing = m.Land, Rising = Clamp01(_f.VerticalSpeed / 6f), Pitch = s.Pitch, Flip = _f.Has(Is.Flipping) ? s.Flip : 0f, Time = m.IdleTime, Way = m.Way, Is = s.Is, Trick = _f.Trick, TrickAge = s.TrickAge,
            Rope = _f.Has(Is.Grappling | Is.Riding | Is.Hanging) ? m.Rope : 0f, RopeUp = MathF.Atan2(rope.Y, MathF.Sqrt(rope.X * rope.X + rope.Z * rope.Z)) * Deg,
            Main = s.MainHand, Off = s.OffHand, MainShare = m.MainShare, OffShare = m.OffShare, Work = _f.Work, WorkTime = m.WorkTime,
        }, _code);
    }
}
