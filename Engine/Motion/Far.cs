using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// People far off, whom the card stands up by itself. What <see cref="Animator"/> does with a body is written down once, movement by movement, as turns
/// of its bones; the card plays that back on anybody with that skeleton, whatever his sliders. So people look the same far and near, and one of
/// them costs the processor next to nothing.
/// </summary>
public sealed class FarMoves
{
    /// <summary>Whole-body movements first, then those that only the upper body does while the legs go on.</summary>
    public enum Clip : byte { Stand, Ready, Crouch, Walk, Run, Sprint, Back, Left, Right, Air, WallLeft, WallRight, Slide, Rope, Hang, Death,
        /// <summary>In the order of <see cref="Work"/>.</summary>
        Sit, Hammer, Stir, Sell, Browse, Crank, Dig, HangUp, Table, Drink, Push, Load, Act, Beg, Cheer, Warm, Music, Sup, Read, Study, Sleep,
        Carry, Aim, Pistol, Bow, Cut, Cut2, Cut3, Heavy, Great, Great2, Great3, GreatHeavy, Guard, Cast, Staff, Count }
    public const Clip FirstUpper = Clip.Carry;

    public struct Info
    {
        /// <summary>First frame and how many; a loop comes back to its first.</summary>
        public int First, Frames;
        public float Seconds;
        /// <summary>Metres that one loop of steps covers, for the body it was made on; 0 for what is no walking.</summary>
        public float Metres;
        public bool Loops;
    }

    public readonly Info[] Clips = new Info[(int)Clip.Count];
    /// <summary>For each frame the hips' place (away from rest, in leg lengths of the human), then a turn for each bone: four numbers each.</summary>
    public readonly Vector4[] Frames;
    public readonly int Bones;
    /// <summary>Numbers of four a frame takes.</summary>
    public int Stride => Bones + 1;
    public readonly Body Body;

    const int AimSteps = 9; const float AimMost = 60f;

    public FarMoves(Animator animator, Skeleton made)
    {
        Body = new(made);
        Bones = made.Bones.Length;
        var frames = new List<Vector4>();
        for (var c = Clip.Stand; c < Clip.Count; c++)
        {
            int first = frames.Count / Stride;
            var info = Record(animator, c, frames);
            info.First = first;
            info.Frames = frames.Count / Stride - first;
            Clips[(int)c] = info;
        }
        Frames = [.. frames];
    }

    Info Record(Animator animator, Clip clip, List<Vector4> to)
    {
        const float dt = 1f / 120f;
        var actor = new Actor(Body, 1);
        actor.Quiet();
        var s = new State { Is = Is.Grounded, Main = Held.Blade, Off = Held.Shield, Health = 1f, RunSpeed = 6.2f, SprintSpeed = 9.5f };
        void Go(float seconds) { for (int i = (int)MathF.Round(seconds / dt); i > 0; i--) Tick(); }
        void Tick() { s.At += s.Velocity * dt; animator.Pose(actor, s, dt); }
        void Keep()
        {
            to.Add(new((actor.Joints[0] - Body.Rest[0]) / Body.Leg, 0f));
            for (int b = 0; b < Bones; b++) { var q = actor.Turns[b]; to.Add(new(q.X, q.Y, q.Z, q.W)); }
        }
        Info Loop(float seconds, int frames)
        {
            for (int f = 0; f < frames; f++) { Keep(); Go(seconds / frames); }
            return new() { Seconds = seconds, Loops = true };
        }
        Info Steps(Vector3 velocity, int frames)
        {
            s.Velocity = velocity;
            Go(3f);
            // from the moment the left foot lands, once round
            float last = actor.Phase, seconds = 0f;
            for (int i = 0; i < 600 && actor.Phase >= last; i++) { last = actor.Phase; Tick(); }
            int kept = 0;
            last = actor.Phase;
            for (int i = 0; i < 600; i++)
            {
                if (actor.Phase < last) break;
                last = actor.Phase;
                while (kept < frames && actor.Phase >= kept / (float)frames) { Keep(); kept++; }
                Tick();
                seconds += dt;
            }
            while (kept++ < frames) Keep();
            return new() { Seconds = seconds, Metres = velocity.Length() * seconds, Loops = true };
        }
        Info Strike(Act act, bool both, float windup, float active, float recovery, bool main = true)
        {
            const int frames = 25;
            Go(1f);
            float all = windup + active + recovery;
            for (int f = 0; f < frames; f++)
            {
                float t = all * f / (frames - 1);
                for (float until = t - all / (frames - 1) + dt; f > 0 && until <= t + 1e-4f; until += dt)
                {
                    var d = At(MathF.Min(until, all));
                    if (main) s.MainHand = d; else s.OffHand = d;
                    Tick();
                }
                Keep();
            }
            return new() { Seconds = all };
            Doing At(float t)
            {
                var (phase, share) = t < windup ? (Phase.Windup, t / windup) : t < windup + active ? (Phase.Active, (t - windup) / active) : (Phase.Recovery, (t - windup - active) / recovery);
                return new() { Act = act, Phase = phase, T = share, BothHands = both };
            }
        }
        Info Cut(int number, bool both)
        {
            // a frame every 1/30 s of the captured swing, the earlier ones of the chain first, and the follow-through after it
            const int frames = 38; const float step = 1f / 30f;
            Go(1f);
            for (int n = number == Strokes.Heavy ? number : 0; n <= number; n++)
            {
                var stroke = Strokes.All[n];
                float all = n == number ? (frames - 1) * step : stroke.End - stroke.Ready;
                int ticks = (int)MathF.Round(all / dt), each = (int)MathF.Round(step / dt);
                for (int i = 0; i <= ticks; i++)
                {
                    float c = stroke.Ready + i * dt;
                    s.MainHand = c >= stroke.End ? default : new()
                    {
                        Act = number == Strokes.Heavy ? Act.Heavy : Act.Swing, BothHands = both,
                        Phase = c < stroke.Hit ? Phase.Windup : c < stroke.Through ? Phase.Active : Phase.Recovery,
                        T = c < stroke.Hit ? (c - stroke.Ready) / (stroke.Hit - stroke.Ready) : c < stroke.Through ? (c - stroke.Hit) / (stroke.Through - stroke.Hit) : (c - stroke.Through) / (stroke.End - stroke.Through),
                    };
                    Tick();
                    if (n == number && i % each == 0) Keep();
                }
            }
            return new() { Seconds = (frames - 1) * step };
        }
        Info Aims()
        {
            s.Is |= Is.Aiming;
            for (int f = 0; f < AimSteps; f++) { s.Pitch = AimMost * (2f * f / (AimSteps - 1) - 1f); Go(1f); Keep(); }
            return new() { Seconds = 1f };
        }
        switch (clip)
        {
            case Clip.Stand: Go(1f); return Loop(6f, 36);
            case Clip.Ready: s.Is |= Is.Aiming; Go(1f); return Loop(2f, 12);
            case Clip.Crouch: s.Is |= Is.Crouched; return Steps(new(0f, 0f, 1.5f), 24);
            case Clip.Walk: return Steps(new(0f, 0f, 1.5f), 24);
            case Clip.Run: return Steps(new(0f, 0f, 6.2f), 24);
            case Clip.Sprint: return Steps(new(0f, 0f, 9.5f), 24);
            case Clip.Back: return Steps(new(0f, 0f, -5f), 24);
            case Clip.Left: return Steps(new(-6.2f, 0f, 0f), 24);
            case Clip.Right: return Steps(new(6.2f, 0f, 0f), 24);
            case Clip.Air:
                s.Velocity = new(0f, 0f, 6f); Go(1f);
                s.Is &= ~Is.Grounded; s.Velocity.Y = 6.8f;
                for (int f = 0; f < 12; f++) { Keep(); for (int i = 0; i < 9; i++) { s.Velocity.Y -= 18f * dt; Tick(); } }
                return new() { Seconds = 0.9f };
            case Clip.WallLeft or Clip.WallRight:
                (s.Is, s.Wall) = (Is.OnWall, clip == Clip.WallRight ? -Vector3.UnitX : Vector3.UnitX);
                return Steps(new(0f, 0f, 8f), 24);
            case Clip.Slide: s.Is |= Is.Sliding; s.Velocity = new(0f, 0f, 9f); Go(1f); return Loop(0.5f, 2);
            case Clip.Rope: s.Is = Is.Riding; s.Velocity = new(0f, 0f, 9f); Go(1f); return Loop(2f, 12);
            case Clip.Hang: s.Is = Is.Hanging; Go(1f); return Loop(2f, 12);
            case Clip.Death:
                Go(1f);
                (s.Is, s.Health, s.Hits) = (s.Is | Is.Dead, 0f, 1);
                for (int f = 0; f < 46; f++) { Keep(); Go(1f / 15f); }
                return new() { Seconds = 3f };
            case >= Clip.Sit and <= Clip.Sleep: s.Work = Work.Sit + (clip - Clip.Sit); (s.Main, s.Off) = (Held.Nothing, Held.Nothing); Go(ByCode.Seconds(s.Work) - actor.Now.WorkTime * ByCode.Seconds(s.Work)); return Loop(ByCode.Seconds(s.Work), 24);
            case Clip.Carry: s.Main = Held.Rifle; Go(1f); return Loop(6f, 12);
            case Clip.Aim: s.Main = Held.Rifle; return Aims();
            case Clip.Pistol: s.Main = Held.Pistol; return Aims();
            case Clip.Bow: s.Main = Held.Bow; return Strike(Act.BowDraw, true, 0.6f, 0.1f, 0.3f);
            case >= Clip.Cut and <= Clip.Heavy: return Cut(clip - Clip.Cut, false);
            case >= Clip.Great and <= Clip.GreatHeavy: s.Main = Held.GreatBlade; return Cut(clip - Clip.Great, true);
            case Clip.Guard: return Strike(Act.Guard, false, 0.05f, 0.4f, 0.25f, false);
            case Clip.Cast: s.Main = Held.Staff; return Strike(Act.Cast, false, 0.5f, 0.2f, 0.3f);
            case Clip.Staff: s.Main = Held.Staff; Go(1f); return Loop(6f, 12);
            default: throw new ArgumentOutOfRangeException(nameof(clip));
        }
    }

    /// <summary>How far through a strike's clip a hand is: the clips have all three phases, each as long as it was written down.</summary>
    float Through(Clip clip, in Doing d)
    {
        var (w, a, r) = clip switch { Clip.Bow => (0.6f, 0.1f, 0.3f), Clip.Guard => (0.05f, 0.4f, 0.25f), _ => (0.5f, 0.2f, 0.3f) };
        return (d.Phase switch { Phase.Windup => w * d.T, Phase.Active => w + a * d.T, _ => w + a + r * d.T }) / (w + a + r);
    }

    /// <summary>What a far person remembers: two movements, the older one fading out, and what the upper body does over them.</summary>
    public struct Person { public Clip Now, Before, Upper; public float Time, TimeBefore, Fade, Over, UpperTime, Shown, Still; public bool Started, BothHands; internal Strokes Strokes; }

    /// <summary>What the card needs to know of a far person this frame: how much of E and G the upper body shows (Over) and the hips and legs (Under, when he stands). Frames count in <see cref="Frames"/> by <see cref="Stride"/>.</summary>
    public struct Moment { public int A, B, C, D, E, G; public float T, U, Fade, V, Over, Under; }

    const float Blend = 0.18f;

    /// <summary>A far person who comes near goes on with the step he is in, and the other way round.</summary>
    public void Near(in Person p, Actor actor)
    {
        if (p.Started && p.Now is >= Clip.Sit and <= Clip.Sleep) actor.Now.WorkTime = p.Time;
        if (p.Started && Clips[(int)p.Now].Metres > 0f) actor.Phase = p.Time;
    }
    public void Leave(ref Person p, in State s, Actor actor)
    {
        p = default;
        Step(ref p, s, actor.Body, 0f);
        if (Clips[(int)p.Now].Metres > 0f) p.Time = p.TimeBefore = actor.Phase;
        else if (p.Now is >= Clip.Sit and <= Clip.Sleep) p.Time = p.TimeBefore = actor.Now.WorkTime;
    }

    /// <summary>Moves a far person on by one frame.</summary>
    public Moment Step(ref Person p, in State s, Body body, float dt)
    {
        var planar = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
        float speed = planar.Length();
        bool dead = (s.Is & Is.Dead) != 0;
        var clip = Pick(s, planar, speed);
        if (!p.Started) p = new() { Started = true, Now = clip, Before = clip, Upper = Clip.Carry, Strokes = new(), Fade = 1f, Time = dead ? 1f : 0f };
        if (clip != p.Now)
        {
            // steps go on where they were
            bool steps = Clips[(int)clip].Metres > 0f && Clips[(int)p.Now].Metres > 0f;
            (p.Before, p.TimeBefore, p.Now, p.Fade) = (p.Now, p.Time, clip, 0f);
            p.Time = steps ? p.Time : 0f;
        }
        p.Fade = MathF.Min(1f, p.Fade + dt / Blend);
        Advance(ref p.Time, p.Now); if (p.Fade < 1f) Advance(ref p.TimeBefore, p.Before);

        var upper = dead || (s.Is & (Is.OnWall | Is.Grappling | Is.Riding | Is.Hanging | Is.Flipping)) != 0 ? Clip.Count : PickUpper(ref p, s, dt);
        // one swing follows straight on another; anything else goes by way of the plain movement, so nothing jumps
        bool Cuts(Clip c) => c is >= Clip.Cut and <= Clip.GreatHeavy;
        if (upper == p.Upper || p.Over <= 0f || Cuts(upper) && Cuts(p.Upper))
        {
            if (upper != Clip.Count) (p.Upper, p.Shown) = (upper, p.UpperTime);
            p.Over = Towards(p.Over, upper != Clip.Count ? 1f : 0f, dt / (Blend / 2f));
        }
        else p.Over = Towards(p.Over, 0f, dt / (Blend / 2f));

        // standing, a strike takes the legs along
        p.Still = Towards(p.Still, speed < 0.5f && (s.Is & Is.Grounded) != 0 ? 1f : 0f, dt / Blend);
        var m = new Moment { Fade = p.Fade, Over = Smooth(p.Over), Under = Smooth(p.Over) * Smooth(p.Still) };
        (m.A, m.B, m.T) = Frame(p.Now, p.Time);
        (m.C, m.D, m.U) = Frame(p.Before, p.TimeBefore);
        (m.E, m.G, m.V) = Frame(p.Upper, p.Shown);
        return m;

        void Advance(ref float time, Clip c)
        {
            ref readonly var k = ref Clips[(int)c];
            time += k.Metres > 0f ? speed * dt / (k.Metres * body.Leg / Body.Leg) : dt / k.Seconds;
            time = k.Loops ? time - MathF.Floor(time) : MathF.Min(time, 1f);
        }
    }

    static Clip Pick(in State s, Vector3 planar, float speed)
    {
        if ((s.Is & Is.Dead) != 0) return Clip.Death;
        if ((s.Is & (Is.Hanging | Is.Climbing)) != 0) return Clip.Hang;
        if ((s.Is & (Is.Riding | Is.Grappling)) != 0) return Clip.Rope;
        var away = Turn(Y(-s.Yaw), (s.Is & Is.OnWall) != 0 ? s.Wall : planar);
        if ((s.Is & Is.OnWall) != 0) return away.X > 0f ? Clip.WallLeft : Clip.WallRight;
        if ((s.Is & Is.Grounded) == 0) return Clip.Air;
        if ((s.Is & Is.Sliding) != 0) return Clip.Slide;
        if ((s.Is & (Is.WindingUp | Is.Coiled)) != 0) return Clip.Ready;
        if ((s.Is & (Is.Crouched | Is.OnRail | Is.Downed)) != 0) return Clip.Crouch;
        if (Animator.Works(s, speed)) return Clip.Sit + (s.Work - Work.Sit);
        if (speed < 0.3f) return (s.Is & Is.Aiming) != 0 ? Clip.Ready : Clip.Stand;
        if (MathF.Abs(away.X) > 1.2f * MathF.Abs(away.Z)) return away.X < 0f ? Clip.Left : Clip.Right;
        if (away.Z < 0f) return Clip.Back;
        float run = s.RunSpeed > 0f ? s.RunSpeed : 6.2f, sprint = s.SprintSpeed > 0f ? s.SprintSpeed : 9.5f;
        return speed < 0.45f * run ? Clip.Walk : speed < (run + sprint) / 2f ? Clip.Run : Clip.Sprint;
    }

    Clip PickUpper(ref Person p, in State s, float dt)
    {
        ref readonly var hand = ref s.MainHand;
        bool shoots = (s.Is & Is.Aiming) != 0 || hand.Act == Act.Fire, cuts = hand.Act is Act.Swing or Act.Heavy;
        p.Strokes.Step(cuts, hand.Act == Act.Heavy, hand.Phase, hand.T, dt);
        if (cuts) p.BothHands = hand.BothHands;
        else if (hand.Act != Act.None || s.OffHand.Act == Act.Guard || p.Strokes.Since > 0.35f) p.Strokes.Stop();
        if (p.Strokes.Current >= 0)
        {
            var c = (Clip)((int)(p.BothHands ? Clip.Great : Clip.Cut) + p.Strokes.Current);
            p.UpperTime = Clamp01((p.Strokes.Time - Strokes.All[p.Strokes.Current].Ready) / Clips[(int)c].Seconds);
            return c;
        }
        switch (s.Main)
        {
            case Held.Rifle or Held.Pistol when shoots: p.UpperTime = 0.5f + Math.Clamp(s.Pitch, -AimMost, AimMost) / (2f * AimMost); return s.Main == Held.Rifle ? Clip.Aim : Clip.Pistol;
            case Held.Bow when hand.Act is Act.BowDraw or Act.SkyShot or Act.Volley: p.UpperTime = Through(Clip.Bow, hand); return Clip.Bow;
        }
        if (s.OffHand.Act == Act.Guard) { p.UpperTime = Through(Clip.Guard, s.OffHand); return Clip.Guard; }
        if (hand.Act != Act.None) { p.UpperTime = Through(Clip.Cast, hand); return Clip.Cast; }
        if (s.Main is not (Held.Rifle or Held.Staff)) return Clip.Count;
        p.UpperTime += dt / 6f; p.UpperTime -= MathF.Floor(p.UpperTime);
        return s.Main == Held.Rifle ? Clip.Carry : Clip.Staff;
    }

    (int A, int B, float T) Frame(Clip clip, float time)
    {
        ref readonly var k = ref Clips[(int)clip];
        float f = time * (k.Loops ? k.Frames : k.Frames - 1);
        int a = Math.Clamp((int)f, 0, k.Frames - 1), b = a + 1 < k.Frames ? a + 1 : k.Loops ? 0 : a;
        return (k.First + a, k.First + b, f - a);
    }

    /// <summary>The bones that the upper body's clip moves: a bit for each, from the spine up. Tails, flaps and knees stay with the legs.</summary>
    public static ulong UpperBones(Skeleton made)
    {
        ulong bits = 0;
        for (int i = 1; i < made.Bones.Length; i++)
            if (!Bone.IsLeg(i) && (made.Parent[i] == 0 ? i == Bone.Spine : (bits >> made.Parent[i] & 1) != 0)) bits |= 1ul << i;
        return bits;
    }

    /// <summary>What people.comp does, on the processor: for checks, and for the place of a far hand.</summary>
    public void Pose(in Moment m, Body body, Span<Quaternion> turns, Span<Vector3> at)
    {
        ulong upper = UpperBones(body.Made);
        var hips = Vector4.Lerp(Frames[m.A * Stride], Frames[m.B * Stride], m.T);
        if (m.Fade < 1f) hips = Vector4.Lerp(Vector4.Lerp(Frames[m.C * Stride], Frames[m.D * Stride], m.U), hips, m.Fade);
        if (m.Under > 0f) hips = Vector4.Lerp(hips, Vector4.Lerp(Frames[m.E * Stride], Frames[m.G * Stride], m.V), m.Under);
        for (int b = 0; b < Bones; b++)
        {
            float over = (upper >> b & 1) != 0 ? m.Over : m.Under;
            var q = Two(m.A, m.B, m.T, b);
            if (m.Fade < 1f) q = Mix(Two(m.C, m.D, m.U, b), q, m.Fade);
            if (over > 0f) q = Mix(q, Two(m.E, m.G, m.V, b), over);
            turns[b] = q;
            at[b] = b == 0 ? body.Rest[0] + new Vector3(hips.X, hips.Y, hips.Z) * body.Leg : at[body.Parent[b]] + Turn(turns[body.Parent[b]], body.Rest[b] - body.Rest[body.Parent[b]]);
        }
        Quaternion Two(int a, int b, float t, int bone) => Mix(Get(a, bone), Get(b, bone), t);
        Quaternion Get(int f, int bone) { var v = Frames[f * Stride + 1 + bone]; return new(v.X, v.Y, v.Z, v.W); }
    }
}
