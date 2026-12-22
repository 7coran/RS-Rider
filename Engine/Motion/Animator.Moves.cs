using System.Numerics;
using static Sapien.Motion.Maths;
using Clip = Sapien.Motion.Clips.Clip;

namespace Sapien.Motion;

/// <summary>What he does on top of standing and running: swings, guard, dashes, stops and flinches, and the blends between them.</summary>
public sealed partial class Animator
{
    const float SwingBlend = 0.18f, ChainBlend = 0.14f, ActionBlend = 0.1f, StopBlend = 0.12f, FollowFade = 0.35f, EndFade = 0.25f;
    // dash clips: in the air until DashFlight, on both feet again from DashDown
    const float DashFlight = 0.17f, DashDown = 0.24f, DashSeconds = 0.42f;
    // stop clips: the first frames are laid out by the distance still to go, the rest settle into the standing pose
    const int StopFrames = 36;
    /// <summary>Seconds after a hit before the next one starts the flinch over, and the share of full health that makes a hit heavy.</summary>
    const float HitAgain = 0.28f, HeavyHit = 0.25f;

    Clip[] _strokeClips = [], _dashes = [], _hits = [], _stops = [];
    /// <summary>By where the blow comes from: ahead, his right, behind, his left; then the same four, heavy. Falls: away from the same four, thrown back, running, and nobody knows.</summary>
    Clip[] _falls = [];
    Clip _block = null!, _blockHit = null!, _landHard = null!, _toss = null!;

    void FindMoves(Clips clips)
    {
        _strokeClips = [.. Strokes.All.Select(s => clips[s.Clip])];
        _dashes = [clips["dodge_forward"], clips["dodge_right"], clips["dodge_back"], clips["dodge_left"]];
        _hits = [clips["hit_front"], clips["hit_right"], clips["hit_back"], clips["hit_left"], clips["hit_heavy"], clips["heavy_right"], clips["heavy_back"], clips["heavy_left"]];
        _falls = [clips["fall_back"], clips["fall_left"], clips["fall_ahead"], clips["fall_right"], clips["fall_back_far"], clips["fall_ahead_run"], clips["death"]];
        _landHard = clips["land_hard"];
        _toss = clips["toss"];
        (_block, _blockHit) = (clips["block"], clips["block_hit"]);
        _stops = [clips["stop_left"], clips["stop_right"]];
    }

    /// <summary>Share of a blend a bone waits: hips go first, then trunk, arm and hand follow, so a swing starts from the ground.</summary>
    static readonly float[] Lag = [0f, 0.03f, 0.07f, 0.1f, 0.1f, 0.1f, 0.16f, 0.22f, 0.3f, 0.1f, 0.16f, 0.22f, 0.3f, 0.05f, 0.05f, 0.05f, 0.05f, 0.05f, 0.05f, 0.05f, 0.05f];

    void StartFade(ref Actor.Memory m, float seconds)
    {
        // from what is showing, also in the middle of another blend
        _a.Shown.CopyTo(_a.From, 0);
        (m.FromHips, m.Fade, m.FadeSeconds) = (m.ShownHips, 0f, seconds);
    }

    /// <summary>
    /// Leaves the pose an action started from. Moving, the legs go on running untouched; standing, a foot that has to go somewhere else is lifted there.
    /// </summary>
    void Fade(ref Actor.Memory m)
    {
        if (m.Fade < 1f)
        {
            m.Fade = MathF.Min(1f, m.Fade + _f.Dt / m.FadeSeconds);
            float still = (1f - m.Move) * (1f - m.Air), w = Smooth(m.Fade);
            var wayL = Fit.HumanFoot(_turns, _hips, 0, out _) - Fit.HumanFoot(_a.From, m.FromHips, 0, out _);
            var wayR = Fit.HumanFoot(_turns, _hips, 1, out _) - Fit.HumanFoot(_a.From, m.FromHips, 1, out _);
            for (int i = 0; i < Bone.Count; i++)
            {
                float own = Smooth(m.Fade * 1.3f - Lag[i]);
                if (Bone.IsLeg(i)) own = Lerp(1f, own, still);
                if (own < 1f) _turns[i] = Mix(_a.From[i], _turns[i], own);
            }
            _hips = Lerp(m.FromHips, _hips, Lerp(1f, Smooth(m.Fade * 1.3f), still));
            LiftLeg(0, wayL, w, still);
            LiftLeg(1, wayR, w, still);
        }
        _turns.CopyTo(_a.Shown, 0);
        m.ShownHips = _hips;
    }

    void LiftLeg(int side, Vector3 way, float w, float still)
    {
        way.Y = 0f;
        float lift = MathF.Min(way.Length() * 45f, 16f) * MathF.Sin(MathF.PI * w) * still;
        if (lift < 1f) return;
        int leg = Bone.Leg(side);
        _turns[leg] *= X(-0.75f * lift);
        _turns[leg + 1] *= X(0.9f * lift);
        _turns[leg + 2] *= X(0.2f * lift);
    }

    /// <summary>
    /// He puts his feet down to stop. The game's friction says how far he still slides, and the clip has a frame for each distance, so the planted
    /// foot stays planted.
    /// </summary>
    void Halt(ref Actor.Memory m)
    {
        float slowing = (m.LastSpeed - _f.Speed) / _f.Dt;
        m.Braking = Lerp(m.Braking, slowing, Ease(30f, _f.Dt));
        m.Fastest = MathF.Max(_f.Speed, m.Fastest - 12f * _f.Dt);
        float slide = _f.Speed > StopSpeed ? (_f.Speed - StopSpeed) / Friction + StopSpeed / (2f * Friction) : _f.Speed * _f.Speed / (2f * Friction * StopSpeed);
        if (m.Stop == 0)
        {
            bool braking = _f.Grounded && _f.Speed > StopSpeed && m.Braking > 0.6f * Friction * _f.Speed;
            if (!braking || m.Fastest < 4f || m.StepWay != Ahead || MathF.Abs(m.HipYaw) > 40f || m.DashAge < DashSeconds || _a.Strokes.Current >= 0) return;
            int next = _a.Phase > 0.5f ? 0 : 1; // the foot that lands next
            if (slide > _stops[next].Stride) return;
            (m.Stop, m.StopFrame, m.StopShare) = (next + 1, 0f, 0f);
        }
        var clip = _stops[m.Stop - 1];
        float last = clip.Frames - 1;
        bool over = !_f.Grounded || slowing < -6f || _a.Strokes.Current >= 0 || m.Guard > 0f;
        // blends with the running steps, so no foot is dragged along
        m.StopShare = Towards(m.StopShare, over ? 0f : 1f, _f.Dt / StopBlend);
        float by = _f.Speed > 0.05f ? (1f - MathF.Sqrt(MathF.Min(1f, slide / clip.Stride))) * (StopFrames - 1) : 0f;
        m.StopFrame = by > 0f && m.StopFrame < StopFrames ? MathF.Max(m.StopFrame, by) : m.StopFrame + _f.Dt * clip.Fps;
        if (m.StopFrame >= last || m.StopShare <= 0f) { m.Stop = 0; m.StopShare = 0f; return; }
        float w = Smooth(m.StopShare) * Smooth((last - m.StopFrame) / (0.2f * clip.Fps)) * (_f.S.Main is Held.Rifle or Held.Pistol or Held.Bow ? 0.85f : 1f);     // the captured stops are a swordsman's, deep in the knees
        Clips.Mix(clip, m.StopFrame, w, w, _turns, ref _hips);
    }

    /// <summary>A leap the way he dashes, landing on both feet as the dash ends.</summary>
    float Dash(ref Actor.Memory m)
    {
        if (_f.Dashing && !m.WasDashing)
        {
            (m.DashAge, m.DashWay) = (0f, WayOf(m.Way));
            // the foot that stands pushes off; sideways it is the one on the far side
            m.DashPush = m.DashWay == 1 ? 0 : m.DashWay == 3 ? 1 : m.Move > 0.3f && _a.Phase >= 0.5f ? 1 : 0;
            _a.Strokes.Stop();
        }
        m.WasDashing = _f.Dashing;
        if (m.DashAge >= DashSeconds) return 0f;
        bool down = m.DashAge >= DashDown;
        if (!down)
        {
            // legs and trunk thrown the way he goes, over a captured dodge, which keeps its life in the arms
            Play(_dashes[m.DashWay], m.DashAge, 1f, 1f);
            _neutral.Turns.CopyTo(_code, 0);
            ByCode.Lunge(_code, m.Way, m.DashPush, Smooth((m.DashAge - 0.08f) / (DashDown - 0.08f)));
            for (int i = 0; i < Bone.Count; i++) _turns[i] = Quaternion.Slerp(_turns[i], _code[i], i <= Bone.Head || Bone.IsLeg(i) ? 0.9f : 0.6f);
            _hips = Vector3.Lerp(_hips, new Vector3(0f, -0.10f, 0f), 0.9f);
        }
        m.DashAge += _f.Dt;
        if (!down && m.DashAge >= DashDown)
        {
            m.DashOver = true;
            // he comes down on the other foot and runs on over it
            if (m.Move > 0.3f) _a.Phase = m.DashPush == 0 ? 0.53f : 0.03f;
        }
        else if (m.DashOver) { m.DashOver = false; Over(ref m, DashSeconds - DashDown + 0.04f); }
        if (_f.Dashing) m.DashAge = MathF.Min(m.DashAge, DashFlight); // a longer dash stays in the air
        return down ? 0f : 1f;
    }

    /// <summary>Blade up across the face while a guard skill runs.</summary>
    void Guard(ref Actor.Memory m)
    {
        static bool Up(in Doing a) => a.Act == Act.Guard && a.Phase != Phase.Recovery;
        bool up = Up(_f.S.MainHand) || Up(_f.S.OffHand);
        if (up && m.Guard <= 0f) (m.GuardAge, m.GuardHitAge) = (0f, 10f);
        m.Guard = Towards(m.Guard, up || m.GuardHitAge < 0.4f ? 1f : 0f, _f.Dt / (up ? 0.07f : 0.25f));
        if (m.Guard <= 0f) return;
        float w = Smooth(m.Guard), legs = w * (1f - m.Move) * (1f - m.Air);
        m.GuardAge += _f.Dt;
        m.GuardHitAge += _f.Dt;
        Play(_block, m.GuardAge * 2.2f, w, legs); // twice as fast as captured: a parry has no wind-up
        if (m.GuardHitAge < _blockHit.Length) Play(_blockHit, m.GuardHitAge, w, legs);
    }

    /// <summary>The main hand's swing, over the legs that run on. Standing, the captured footwork joins in.</summary>
    float Swing(ref Actor.Memory m)
    {
        ref var strokes = ref _a.Strokes;
        var a = _f.S.MainHand;
        bool acting = a.Act is Act.Swing or Act.Heavy, busy = !acting && a.Act != Act.None;
        if (acting) m.BothHands = a.BothHands;
        strokes.Step(acting, a.Act == Act.Heavy, a.Phase, a.T, _f.Dt);
        if (strokes.Began) { m.Stop = 0; StartFade(ref m, strokes.Chained ? ChainBlend : SwingBlend); }
        if (strokes.Current < 0) return 0f;
        if (busy || m.Guard > 0f) { strokes.Stop(); StartFade(ref m, ActionBlend); return 0f; }

        var clip = _strokeClips[strokes.Current];
        float going = MathF.Max(m.Move, m.Air), weight = (1f - going * Smooth(strokes.Since / FollowFade)) * Smooth((clip.Length - strokes.Time) / EndFade);
        if (weight <= 0f) { strokes.Stop(); return 0f; }
        Play(clip, strokes.Time, weight, weight * (1f - m.Move) * (1f - m.Air));

        // on the move he keeps facing where he runs: the chest turns a little less, the hips take part of it
        float moving = going * weight;
        if (moving > 0f)
        {
            var chest = Turn(_turns[Bone.Chest], Vector3.UnitZ);
            float yaw = MathF.Atan2(chest.X, chest.Z) * Deg;
            var less = Y(-0.2f * moving * yaw);
            for (int i = Bone.Spine; i < Bone.UpperLegL; i++) _turns[i] = less * _turns[i];
            _turns[0] = Y(0.35f * moving * yaw) * _turns[0];
        }
        return weight;
    }

    // seconds in the throw: arm all the way back
    const float TossBack = 0.5f;

    /// <summary>The free hand throws while the other keeps the gun: he winds up, waits like that as long as he holds on to it, and steps into the throw.</summary>
    void Throw(ref Actor.Memory m)
    {
        ref readonly var a = ref _f.S.OffHand;
        bool throws = a.Act == Act.Throw && _f.S.Off == Held.Nothing && _f.S.Main is Held.Rifle or Held.Pistol && !_f.Dead;
        if (throws)
        {
            if (m.Toss <= 0.01f) m.TossAt = 0f;
            m.TossAt = a.Phase == Phase.Recovery ? MathF.Max(m.TossAt, Lerp(TossBack, _toss.Length, a.T)) : MathF.Min(TossBack, m.TossAt + _f.Dt * (0.15f + 1.5f * Smooth((TossBack - m.TossAt) / 0.2f)));
        }
        else m.TossAt = MathF.Min(_toss.Length, m.TossAt + _f.Dt);
        m.Toss = Towards(m.Toss, throws ? 1f : 0f, _f.Dt / 0.2f);
        if (m.Toss <= 0f) return;
        float w = Smooth(m.Toss);
        var (neck, head) = (_turns[Bone.Neck], _turns[Bone.Head]);
        Play(_toss, m.TossAt, w, w * (1f - m.Move) * (1f - m.Air) * (1f - m.Crouch));
        // his eyes stay where it is to go
        (_turns[Bone.Neck], _turns[Bone.Head]) = (Mix(_turns[Bone.Neck], neck, 0.45f), Mix(_turns[Bone.Head], head, 0.85f));
    }

    const float ReelAt = 0.6f;     // in a hard blow: both feet down, far apart

    bool Flinching(in Actor.Memory m) => m.Hit > 0 && m.HitAge < _hits[m.Hit - 1].Length;

    /// <summary>Which side the last blow came from: 0 ahead, 1 his right, 2 behind, 3 his left; -1 nobody knows.</summary>
    static int From(in State s)
    {
        if (s.HitFrom.LengthSquared() < 0.01f) return -1;
        var from = Turn(Y(-s.Yaw), s.HitFrom);
        return (int)(MathF.Round(MathF.Atan2(from.X, from.Z) * Deg / 90f) + 4f) % 4;
    }

    void Hit(ref Actor.Memory m, float swing)
    {
        ref readonly var s = ref _f.S;
        if (m.LastHits >= 0 && s.Hits > m.LastHits && !_f.Dead)
        {
            if (m.Guard > 0f) m.GuardHitAge = 0f;
            // a new hit restarts the flinch once the last one is past its peak, so rapid fire doesn't freeze the pose
            else
            {
                bool heavy = m.LastHealth - s.Health >= HeavyHit;
                if (heavy || m.HitAge > HitAgain) (m.HitAge, m.Hit) = (0f, (From(s) is >= 0 and var side ? side : s.Hits % 3 * 3 % 4) + (heavy ? 5 : 1));
                // the blow itself, also between flinches: the trunk is knocked away from it and springs back
                if (s.HitFrom.LengthSquared() > 0.01f)
                {
                    var push = Turn(Y(-s.Yaw), -s.HitFrom) * (heavy ? 300f : 150f);
                    (m.KnockSpeedAhead, m.KnockSpeedSide) = (Math.Clamp(m.KnockSpeedAhead + push.Z, -420f, 420f), Math.Clamp(m.KnockSpeedSide - push.X, -420f, 420f));
                }
            }
        }
        (m.LastHits, m.LastHealth) = (s.Hits, s.Health);
        // knocked silly he stumbles as from a hard blow and stays on wide, bent legs until his head is clear
        bool reels = _f.Has(Is.Reeling) && _f.Grounded && !_f.Dead;
        if (reels && !m.Reels && (m.Hit <= 4 || m.HitAge > 0.4f)) (m.HitAge, m.Hit) = (0f, Math.Max(0, From(s)) + 5);
        m.Reels = reels;
        if (reels && m.Hit > 4) m.HitAge = MathF.Min(m.HitAge, ReelAt);
        if (!Flinching(m)) return;
        // his own swing wins over a flinch
        var clip = _hits[m.Hit - 1];
        float w = (1f - 0.6f * swing) * Smooth(m.HitAge / 0.04f + 0.3f) * Smooth((clip.Length - m.HitAge) / 0.2f);
        // a light one shakes him where he stands; only a heavy one moves his feet
        bool light = m.Hit <= 4;
        // chest and head first, then the step that catches him
        Play(clip, m.HitAge, light ? 0.6f * w : w, (light ? 0.12f : Smooth(m.HitAge / 0.2f)) * w * (1f - m.Move) * (1f - m.Air));
        m.HitAge += _f.Dt;
    }
}
