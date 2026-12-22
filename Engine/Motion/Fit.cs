using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Fits the shared clips to a body of other proportions: the race's own carriage goes over the trunk, each foot is reached for on the clip's
/// path at the leg's size, arms are kept out of the trunk, a head that hangs forward nods less, the off hand stays on a two-handed weapon.
/// Works on turns away from rest, in the character's own axes.
/// </summary>
static class Fit
{
    /// <summary>What a body remembers from one frame to the next.</summary>
    public struct Memory { public float Drop, HipLevel; public bool Primed; }

    /// <summary>
    /// How the clips' body holds a blade, in the main hand's resting space: the middle of the fist from the wrist, where the blade points, and
    /// its cutting edge. The swings were made with it (Blender/felknight/moves).
    /// </summary>
    public static readonly Vector3 FistR = new(0.0513f, -0.0683f, 0.0417f), Blade = new(-0.2045f, -0.0794f, 0.9756f), Edge = new(0.6646f, -0.7431f, 0.0789f);
    public static readonly Vector3 FistL = new(-0.0540f, -0.0679f, 0.0388f), BladeL = new(0.2045f, -0.0794f, 0.9756f), EdgeL = new(-0.6646f, -0.7431f, 0.0789f);
    const float HiltLength = 0.16f, FistReach = 0.09f;

    /// <summary>
    /// First half, on the mixed clips before leaning and looking: the race's carriage. Turns away from the human's rest become turns away from
    /// this body's rest.
    /// </summary>
    /// <param name="step">Where the steps are: 0 the left foot lands, 0.5 the right.</param>
    /// <param name="move">How much of the walk or run shows, 0 to 1; <paramref name="run"/>: how much of that is a run.</param>
    /// <param name="free">How free the arms are of a weapon's swing.</param>
    public static void Carry(Body body, ReadOnlySpan<Quaternion> turns, Span<Quaternion> into, float step, float move, float run, float free)
    {
        turns.CopyTo(into);
        if (body.IsHuman) return;
        ref readonly var style = ref System.Runtime.CompilerServices.Unsafe.AsRef(in body.Style);
        var human = Bone.Human;

        // nod: the head's own turn against the chest, held within what the collar leaves
        var backChest = Quaternion.Conjugate(turns[Bone.Chest]);
        into[Bone.Neck] = Nod(body, turns[Bone.Neck] * backChest) * turns[Bone.Chest];
        into[Bone.Head] = Nod(body, turns[Bone.Head] * backChest) * turns[Bone.Chest];

        // the trunk rocks over the standing leg, half a cycle for each foot, heaviest just after it lands
        var (wave, beat) = MathF.SinCos((step - 0.13f) * Tau);
        float gait = Lerp(0.6f, 1f, run);
        (wave, beat) = (wave * move * gait, beat * move);
        float roll = style.Roll * beat * gait, leaning = style.Lean * run * move - style.ChestUp * (1f - move);
        Quaternion rock = Z(roll), lean = X(leaning);
        var spine = X(leaning * 0.5f) * rock;
        var chest = Y(style.Shoulders * wave) * lean * Z(roll * (1f - style.Counter));
        var top = Mix(chest, Quaternion.Identity, style.SteadyHead);
        into[Bone.Hips] = Y(-style.Wind * wave) * rock * into[Bone.Hips];
        into[Bone.Spine] = spine * into[Bone.Spine];
        into[Bone.Chest] = chest * into[Bone.Chest];
        into[Bone.Neck] = Mix(chest, top, 0.5f) * into[Bone.Neck];
        into[Bone.Head] = top * into[Bone.Head];
        if (style.Peck != 0f)
        {
            // out fast as a foot lands, back slowly while the body catches up: the neck tips ahead and the head stays level
            float t = Wrap(step * 2f + 0.1f), dart = t < 0.25f ? Smooth(t * 4f) : 1f - Smooth((t - 0.25f) / 0.75f), tip = style.Peck * (2f * dart - 1f) * move;
            into[Bone.Neck] = X(tip) * into[Bone.Neck];
        }
        for (int s = 0; s < 2; s++)
        {
            int shoulder = Bone.Arm(s), up = shoulder + 1, lo = up + 1, hand = lo + 1;
            into[shoulder] = chest * into[shoulder];
            var arm = chest;
            if (style.ArmsOut != 0f) arm *= Z(s == 0 ? -style.ArmsOut : style.ArmsOut);
            if (style.ArmSwing != 1f && move > 0f)
            {
                // the arm's swing is its turn about the side-to-side axis against the chest: scale it around its middle
                var way = Turn(turns[up] * backChest, human[lo] - human[up]);
                float angle = MathF.Atan2(way.Z, MathF.Max(-way.Y, 0.05f)) * Deg;
                arm *= X(-Math.Clamp(angle * (style.ArmSwing - 1f) * move, -40f, 40f));
            }
            into[up] = arm * into[up];
            if (style.Elbows != 0f && free > 0f)
            {
                // the elbow bends about the axis it already bends around, or the side-to-side one when the arm hangs straight
                Vector3 upper = Turn(into[up], Vector3.Normalize(human[lo] - human[up])), lower = Turn(arm * into[lo], Vector3.Normalize(human[hand] - human[lo]));
                var hinge = Vector3.Cross(upper, lower) - Turn(chest, Vector3.UnitX) * 0.15f;
                float now = Angle(upper, lower);
                arm = About(Vector3.Normalize(hinge), Math.Clamp(now + style.Elbows * free, 5f, 135f) - now) * arm;
            }
            into[lo] = arm * into[lo];
            into[hand] = arm * into[hand];
        }
        for (int i = Bone.ShoulderL; i < Bone.Count; i++) into[i] *= body.Align[i];
    }

    static Quaternion Nod(Body body, Quaternion q)
    {
        if (q.W < 0f) q = -q;
        float limit = MathF.Sin(body.NodLimit * 0.5f * Rad), around = MathF.Sin(body.TurnLimit * 0.5f * Rad);
        // back and to the sides the head has twice the room it has forward
        float x = Math.Clamp(q.X, -limit * 2f, limit), y = Math.Clamp(q.Y, -around, around), z = Math.Clamp(q.Z, -limit * 2f, limit * 2f);
        return x == q.X && y == q.Y && z == q.Z ? q : new(x, y, z, MathF.Sqrt(MathF.Max(0f, 1f - x * x - y * y - z * z)));
    }

    /// <summary>The hips for the clip's offset, sized to this body and moved in its own way.</summary>
    public static Vector3 Hips(Body body, ref Memory memory, Vector3 clip, float step, float move, float dt)
    {
        if (body.IsHuman) return body.Rest[0] + clip;
        if (!memory.Primed) (memory.HipLevel, memory.Primed) = (clip.Y, true);
        memory.HipLevel = Lerp(memory.HipLevel, clip.Y, Ease(2.5f, dt));
        float leg = Bone.Human[Bone.UpperLegL].Y;
        var h = clip;
        h.Y += (clip.Y - memory.HipLevel) * (body.Style.Bounce - 1f) * move - body.Style.Crouch * leg;
        h.X -= body.Style.Sway * leg * MathF.Cos((step - 0.13f) * Tau) * move;
        return body.Rest[0] + h * body.Leg;
    }

    /// <summary>How a finished pose is to be corrected.</summary>
    public struct Wish
    {
        /// <summary>The leaning and turning the legs already carry.</summary>
        public Quaternion LegFrame, Knees;
        /// <summary>How much the feet follow the clip's path (0 in poses made by code and in death), the arms are kept out of the trunk, and the off hand holds the main one's weapon.</summary>
        public float Feet, Arms, TwoHands;
        /// <summary>How much of the walk or run shows, and how much of it goes sideways.</summary>
        public float Steps;
        /// <summary>How long his steps are, next to the clip's.</summary>
        public float Stride;
        /// <summary>Degrees the feet point away from where the steps go.</summary>
        public float Askew;
        public float Dt;
        /// <summary>The feet are reached for on the human too: he crouches.</summary>
        public bool Always;
    }

    /// <summary>
    /// Second half, on the finished turns: legs reach for the clip's feet at this body's size, the off hand stays on the weapon, arms leave the trunk.
    /// <paramref name="at"/> holds the joints afterwards.
    /// </summary>
    public static void Reach(Body body, ref Memory memory, Span<Quaternion> turns, ref Vector3 hips, ReadOnlySpan<Quaternion> clip, Vector3 clipHips, in Wish wish, Span<Vector3> at)
    {
        Place(body, turns, hips, at);
        if ((!body.IsHuman || wish.Always) && wish.Feet > 0.001f) Feet(body, ref memory, turns, ref hips, clip, clipHips, wish, at);
        if (wish.TwoHands > 0.001f) HoldHilt(body, turns, at, wish.TwoHands);
        if (!body.IsHuman && wish.Arms > 0.001f && body.Trunk.Length > 1) for (int s = 0; s < 2; s++) Clear(body, turns, at, s, wish.Arms);
    }

    /// <summary>Joints of the 21 bones for turns away from this body's rest.</summary>
    public static void Place(Body body, ReadOnlySpan<Quaternion> turns, Vector3 hips, Span<Vector3> at)
    {
        at[0] = hips;
        for (int i = 1; i < Bone.Count; i++) { int p = Bone.Parent[i]; at[i] = at[p] + Turn(turns[p], body.Rest[i] - body.Rest[p]); }
    }

    static void Feet(Body body, ref Memory memory, Span<Quaternion> turns, ref Vector3 hips, ReadOnlySpan<Quaternion> clip, Vector3 clipHips, in Wish wish, Span<Vector3> at)
    {
        var human = Bone.Human;
        var rest = body.Rest;
        Span<Vector3> target = stackalloc Vector3[2];
        float need = 0f, longer = Lerp(1f, wish.Stride, wish.Steps), reach = body.LegReach;
        Quaternion frame = wish.LegFrame, askew = Y(-wish.Askew);
        // the steps turn about where he is, not about hips that sway: planted feet would sway with them
        var middle = rest[0] with { Y = rest[0].Y + clipHips.Y * body.Leg };
        for (int s = 0; s < 2; s++)
        {
            int up = Bone.Leg(s), foot = up + 2;
            var there = HumanFoot(clip, clipHips, s, out var toe);
            // rolling over the ball of the foot, it is the ball that stands still, and this foot may be longer or shorter than the clip's
            var to = OnPath(there, foot);
            // a foot pointing elsewhere than the path keeps its ball on it, so the heel comes down beside it
            var sole = Turn(turns[foot], rest[foot + 1] - rest[foot]);
            to += Turn(askew, sole) - sole;
            float rolled = Smooth((there.Y - human[foot].Y - (toe.Y - human[foot + 1].Y)) / (0.03f));
            if (rolled > 0f) to = Lerp(to, OnPath(toe, foot + 1) - Turn(turns[foot], rest[foot + 1] - rest[foot]), rolled);
            // a heel kicked up on a crouching body stops short of the hip, where the knee would have nowhere to go
            var down = at[up] - to;
            float near = 0.42f * reach, flat = down.X * down.X + down.Z * down.Z;
            down.Y = MathF.Max(down.Y, MathF.Sqrt(MathF.Max(0f, near * near - flat)));
            to.Y = at[up].Y - down.Y;
            target[s] = to;
            // a planted foot out of reach lowers the hips
            float planted = Clamp01(1.5f - (toe.Y - human[foot + 1].Y) / 0.06f);
            need = MathF.Max(need, planted * (down.Y - MathF.Sqrt(reach * reach - MathF.Min(flat, reach * reach * 0.76f))));
        }
        Vector3 OnPath(Vector3 clipAt, int joint)
        {
            var path = (clipAt - Bone.Human[joint]) * body.PathScale;
            path.Z *= longer;
            if (path.Y > 0f) path.Y *= body.Style.Lift;
            var to = body.Rest[joint] + path;
            to.X += body.Rest[joint].X * (body.Style.Stance - 1f);
            return middle + Turn(frame, to - middle);
        }
        memory.Drop = MathF.Max(need, memory.Drop * MathF.Exp(-10f * wish.Dt));
        hips.Y -= memory.Drop * wish.Feet;
        Place(body, turns, hips, at);
        for (int s = 0; s < 2; s++)
        {
            // a stretched leg has no bend to keep: the knee points where the thigh faces
            int up = Bone.Leg(s);
            Limb(body, turns, at, up, Lerp(at[up + 2], target[s], wish.Feet), Turn(turns[up], Vector3.UnitZ) * 0.12f);
            Ahead(turns, at, up, Turn(wish.Knees, Vector3.UnitX) * (s == 0 ? -1f : 1f), wish.Steps * wish.Feet);
            at[up + 3] = at[up + 2] + Turn(turns[up + 2], rest[up + 3] - rest[up + 2]);
            // an ankle bends only so far: the heel comes up instead, over the ball that stays where it is
            var bent = Quaternion.Conjugate(turns[up + 1]) * turns[up + 2];
            float angle = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(bent.W))) * Deg, most = Bounded(angle, 58f, 82f);
            if (angle - most < 0.5f) continue;
            var ball = at[up + 3];
            var foot = turns[up + 2] = turns[up + 1] * Part(bent, most / angle);
            Limb(body, turns, at, up, ball - Turn(foot, rest[up + 3] - rest[up + 2]), Turn(turns[up], Vector3.UnitZ) * 0.12f);
            at[up + 3] = at[up + 2] + Turn(foot, rest[up + 3] - rest[up + 2]);
        }
    }

    /// <summary>The captured runner throws his knees out as the heel comes up. Knees stay nearer to the way he goes; hip and foot stay where they are.</summary>
    /// <param name="aside">Away from the other leg, level.</param>
    static void Ahead(Span<Quaternion> turns, Span<Vector3> at, int root, Vector3 aside, float weight)
    {
        const float free = 10f, most = 24f;
        if (weight <= 0f) return;
        Vector3 leg = at[root + 2] - at[root], u = Vector3.Normalize(leg), knee = at[root + 1] - at[root], out_ = knee - u * Vector3.Dot(knee, u);
        var x = aside - u * Vector3.Dot(aside, u);
        if (out_.LengthSquared() < 1e-6f || x.LengthSquared() < 0.05f) return;
        x = Vector3.Normalize(x);
        float along = Vector3.Dot(out_, x), angle = MathF.Asin(Math.Clamp(along / out_.Length(), -1f, 1f)) * Deg;
        if (angle <= free) return;
        float less = (angle - free - (most - free) * MathF.Tanh((angle - free) / (most - free))) * weight;
        // about the line from hip to ankle, towards the front
        var turn = About(u, Vector3.Dot(Vector3.Cross(u, x), out_) >= 0f ? less : -less);
        (turns[root], turns[root + 1]) = (turn * turns[root], turn * turns[root + 1]);
        at[root + 1] = at[root] + Turn(turn, knee);
    }

    /// <summary>Where a foot is on the body the clips were made on.</summary>
    public static Vector3 HumanFoot(ReadOnlySpan<Quaternion> clip, Vector3 clipHips, int side, out Vector3 toe)
    {
        var human = Bone.Human;
        int up = Bone.Leg(side);
        var foot = human[0] + clipHips + Turn(clip[0], human[up] - human[0]) + Turn(clip[up], human[up + 1] - human[up]) + Turn(clip[up + 1], human[up + 2] - human[up + 1]);
        toe = foot + Turn(clip[up + 2], human[up + 3] - human[up + 2]);
        return foot;
    }

    /// <summary>Turns two bones, the first being <paramref name="root"/>, so that the joint after them comes to <paramref name="to"/>; the middle joint keeps bending the way it does, or towards <paramref name="bend"/> when it is nearly straight or told to do <paramref name="only"/> that.</summary>
    public static void Limb(Body body, Span<Quaternion> turns, Span<Vector3> at, int root, Vector3 to, Vector3 bend = default, bool only = false)
    {
        int mid = root + 1, end = root + 2;
        Vector3 a = at[root], k = at[mid] - a, v = to - a;
        float l1 = (body.Rest[mid] - body.Rest[root]).Length(), l2 = (body.Rest[end] - body.Rest[mid]).Length(), far = v.Length();
        if (far < 1e-4f) return;
        var u = v / far;
        float d = Math.Clamp(far, MathF.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.998f);
        var pole = k - u * Vector3.Dot(k, u);
        bend -= u * Vector3.Dot(bend, u);
        pole = only ? bend : pole + bend * (1f - Clamp01(pole.Length() / 0.15f));
        if (pole.LengthSquared() < 1e-8f) return;
        float x = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
        Vector3 knee = u * x + Vector3.Normalize(pole) * MathF.Sqrt(MathF.Max(0f, l1 * l1 - x * x)), shin = at[end] - at[mid];
        turns[root] = FromTo(k, knee) * turns[root];
        turns[mid] = FromTo(shin, u * d - knee) * turns[mid];
        at[mid] = a + knee;
        at[end] = a + u * d;
    }

    /// <summary>The off (left) hand takes hold of the hilt behind the main one.</summary>
    static void HoldHilt(Body body, Span<Quaternion> turns, Span<Vector3> at, float weight)
    {
        const int main = Bone.HandR, off = Bone.HandL;
        var hilt = at[main] + Turn(turns[main] * Quaternion.Conjugate(body.Align[main]), body.Fists[1] - Turn(body.FistTurns[1], Vector3.UnitY) * (HiltLength * body.Arm));
        var joint = hilt - Turn(turns[off] * Quaternion.Conjugate(body.Align[off]), body.Fists[0]);
        // it lets go while the hilt is out of its reach, past the other side
        float across = -Turn(Quaternion.Conjugate(turns[Bone.Chest]), joint - at[Bone.Chest]).X / body.Arm;
        weight *= Smooth(Share(-0.45f, -0.2f, across));
        if (weight > 0f) Hand(body, turns, at, 0, Lerp(at[off], joint, weight));
    }

    /// <summary>Brings a wrist to a place; the hand keeps its turn against the forearm.</summary>
    public static void Hand(Body body, Span<Quaternion> turns, Span<Vector3> at, int side, Vector3 to)
    {
        int up = Bone.Arm(side) + 1, lo = up + 1, hand = lo + 1;
        var before = turns[lo];
        Limb(body, turns, at, up, to);
        turns[hand] = turns[lo] * Quaternion.Conjugate(before) * turns[hand];
    }

    /// <summary>
    /// An arm that goes up takes its shoulder along, a third of the way as in life; clips captured without it would fold the skin over the joint.
    /// The arm keeps its direction.
    /// </summary>
    public static void Shoulders(Body body, Span<Quaternion> turns)
    {
        const float From = -10f, Most = 34f;
        for (int side = 0; side < 2; side++)
        {
            int blade = Bone.Arm(side), arm = blade + 1;
            var chest = Quaternion.Conjugate(turns[Bone.Chest]);
            float Up(Quaternion turn, int bone) { var d = Turn(chest * turn, Vector3.Normalize(body.Rest[bone + 1] - body.Rest[bone])); return MathF.Asin(Math.Clamp(d.Y, -1f, 1f)) * Deg; }
            float raised = Up(turns[arm], arm), has = Up(turns[blade], blade) - Up(turns[Bone.Chest], blade);
            float more = Most * Smooth((raised - From) / (90f - From)) - MathF.Max(has, 0f);
            if (more <= 0f) continue;
            // about the chest's own axis from back to front
            turns[blade] = About(Turn(turns[Bone.Chest], Vector3.UnitZ), side == 0 ? -more : more) * turns[blade];
        }
    }

    /// <summary>An elbow is a hinge: what the forearm is wrung round against the upper arm comes from the shoulder, which rolls the upper arm about its own length. No joint moves.</summary>
    public static void Elbow(Body body, Span<Quaternion> turns, int side)
    {
        int up = Bone.Arm(side) + 1, lo = up + 1;
        var q = Quaternion.Conjugate(turns[up]) * turns[lo];
        if (q.W < 0f) q = -q;
        Vector3 u = Vector3.Normalize(body.Rest[lo] - body.Rest[up]), f = Vector3.Normalize(body.Rest[lo + 1] - body.Rest[lo]), v = new(q.X, q.Y, q.Z);
        float twist = MathF.Abs(2f * MathF.Atan2(Vector3.Dot(v, f), q.W) * Deg), left = Bounded(twist, 35f, 75f);
        if (left > twist - 0.1f) return;
        // the roll that would leave no twist at all, and the share of it that is needed
        float roll = 2f * MathF.Atan(Vector3.Dot(v, f) / Away(q.W * Vector3.Dot(u, f) + Vector3.Dot(Vector3.Cross(u, v), f))) * Deg;
        turns[up] *= About(u, Math.Clamp(roll, -110f, 110f) * (1f - left / twist));
        static float Away(float x) => MathF.Abs(x) < 1e-3f ? 1e-3f : x;
    }

    /// <summary>
    /// Wrists bend and turn only as far as they do in life. Blending two poses turns each bone its own shortest way, and a hand can come out wrung
    /// against its forearm for a moment. The forearm takes most of the twist, as it does in life, and the hand gives up the rest.
    /// </summary>
    public static void Wrists(Body body, Span<Quaternion> turns)
    {
        for (int side = 0; side < 2; side++)
        {
            int hand = Bone.Arm(side) + 3, lo = hand - 1;
            var q = Quaternion.Conjugate(turns[lo]) * turns[hand];
            if (q.W < 0f) q = -q;
            var along = Vector3.Normalize(body.Rest[hand] - body.Rest[lo]);
            float twist = 2f * MathF.Atan2(Vector3.Dot(new(q.X, q.Y, q.Z), along), q.W) * Deg;
            var bend = q * About(along, -twist);
            if (bend.W < 0f) bend = -bend;
            float angle = 2f * MathF.Acos(MathF.Min(1f, bend.W)) * Deg, most = Bounded(angle, 55f, 80f), kept = Bounded(MathF.Abs(twist), 30f, 60f), given = Bounded(MathF.Max(0f, MathF.Abs(twist) - kept), 45f, 80f);
            if (most > angle - 0.1f && kept > MathF.Abs(twist) - 0.1f) { Elbow(body, turns, side); continue; }
            if (angle > 0.1f) bend = Part(bend, most / angle);
            turns[lo] *= About(along, MathF.CopySign(given, twist));
            turns[hand] = turns[lo] * Quaternion.Normalize(About(along, -MathF.CopySign(given, twist)) * bend * About(along, MathF.CopySign(given, twist))) * About(along, MathF.CopySign(kept, twist));
            Elbow(body, turns, side);
        }
    }

    /// <summary>The same up to <paramref name="free"/>, then ever slower towards <paramref name="most"/>.</summary>
    static float Bounded(float x, float free, float most) => x <= free ? x : free + (most - free) * (1f - MathF.Exp(-(x - free) / (most - free)));

    /// <summary>Moves an arm that has sunk into the trunk out to its surface: elbow first, then forearm and fist.</summary>
    static void Clear(Body body, Span<Quaternion> turns, Span<Vector3> at, int side, float weight)
    {
        int up = Bone.Arm(side) + 1, lo = up + 1, hand = lo + 1;
        var push = Out(body, turns, at, at[lo], 0.75f * body.Forearm) * weight;
        if (push.LengthSquared() > 1e-8f)
        {
            Vector3 old = at[lo] - at[up], fore = at[hand] - at[lo];
            var q = FromTo(old, old + push);
            turns[up] = q * turns[up];
            at[lo] = at[up] + Turn(q, old);
            at[hand] = at[lo] + fore;
        }
        var fist = Vector3.Normalize(body.Rest[hand] - body.Rest[lo]) * (FistReach * body.Arm);
        // twice: the first way out bends the arm, which moves the samples
        for (int pass = 0; pass < 2; pass++)
        {
            var along = at[hand] - at[lo];
            var most = Out(body, turns, at, at[hand] + Turn(turns[hand], fist), body.Forearm);
            foreach (float t in (ReadOnlySpan<float>)[0.35f, 0.7f, 1f])
            {
                var p = Out(body, turns, at, at[lo] + along * t, body.Forearm) / MathF.Max(t, 0.6f);
                if (p.LengthSquared() > most.LengthSquared()) most = p;
            }
            if (most.LengthSquared() < 1e-6f) return;
            Hand(body, turns, at, side, at[hand] + AtMost(most * weight, 0.3f * body.Arm));
        }
    }

    /// <summary>
    /// Keeps a forearm out of the throat, face, muzzle or beak: always out to its own side and ahead, or behind when it is behind, and never over the
    /// head, so that an arm on its way past goes round in one sweep and does not choose another side from one frame to the next.
    /// </summary>
    public static void Face(Body body, Span<Quaternion> turns, Span<Vector3> at, int side, float weight)
    {
        int lo = Bone.Arm(side) + 2, hand = lo + 1;
        var head = turns[Bone.Head];
        float size = body.HeadSize, room = 0.10f * size + body.Forearm;
        // two rods: from the neck up into the skull, and from there to the end of the face
        Vector3 skull = at[Bone.Head] + Turn(head, new Vector3(0f, 0.09f, 0.02f) * size), face = Turn(head, new Vector3(0f, -0.02f, body.Snout ? 0.24f : 0.05f) * size), throat = at[Bone.Neck] - skull;
        if ((at[hand] - skull).Length() > room + 0.6f * body.ArmReach) return;
        Vector3 fist = Turn(turns[hand], Vector3.Normalize(body.Rest[hand] - body.Rest[lo]) * (FistReach * body.Arm)), outward = Turn(turns[Bone.Chest], new Vector3(side == 0 ? -1f : 1f, 0f, 0f)), ahead = Turn(turns[Bone.Chest], Vector3.UnitZ);
        for (int pass = 0; pass < 2; pass++)
        {
            float most = 0f; Vector3 to = default;
            for (int k = 0; k < 4; k++)
            {
                var p = k == 3 ? at[hand] + fist : Vector3.Lerp(at[lo], at[hand], 0.3f + 0.35f * k);
                for (int r = 0; r < 2; r++)
                {
                    var rod = r == 0 ? face : throat;
                    var off = p - skull - rod * Clamp01(Vector3.Dot(p - skull, rod) / rod.LengthSquared());
                    float gap = off.Length(), wide = r == 0 ? room : 0.8f * room;
                    if (gap >= wide) continue;
                    // across the face already: then only ahead
                    float own = Smooth(Vector3.Dot(p - skull, outward) / (0.16f * size) + 0.5f), front = Smooth(Vector3.Dot(off, ahead) / (0.16f * size) + 0.6f);
                    var way = Vector3.Normalize(outward * (0.15f + own) + ahead * Lerp(-0.7f, 1f, front) + ahead * 1e-3f);
                    // how far that way until it is clear of the rod
                    float along = Vector3.Dot(off, way), need = -along + MathF.Sqrt(MathF.Max(along * along + wide * wide - gap * gap, 0f));
                    // it comes in gently: what only just touches on its way past is not sent round at once
                    need *= Smooth((wide - gap) / (0.5f * wide));
                    // a point near the elbow moves less than the hand does
                    need /= k == 3 ? 1f : 0.3f + 0.35f * k;
                    if (need > most) (most, to) = (need, way);
                }
            }
            if (most < 1e-3f) return;
            Hand(body, turns, at, side, at[hand] + to * (MathF.Min(most, 0.3f * body.Arm) * weight));
        }
    }

    /// <summary>The way out of the trunk for a point on the arm, or zero.</summary>
    static Vector3 Out(Body body, ReadOnlySpan<Quaternion> turns, ReadOnlySpan<Vector3> at, Vector3 p, float radius)
    {
        int bone = Bone.Chest;
        var q = Turn(Quaternion.Conjugate(turns[bone]), p - at[bone]) + body.Rest[bone];
        while (bone > Bone.Hips && q.Y < body.Rest[bone].Y) { bone--; q = Turn(Quaternion.Conjugate(turns[bone]), p - at[bone]) + body.Rest[bone]; }
        var trunk = body.Trunk;
        if (q.Y <= trunk[0].Height || q.Y >= trunk[^1].Height) return default;
        int k = 1;
        while (trunk[k].Height < q.Y) k++;
        Slice a = trunk[k - 1], b = trunk[k];
        float t = (q.Y - a.Height) / (b.Height - a.Height);
        float rx = Lerp(a.HalfWidth, b.HalfWidth, t) + radius, rz = Lerp(a.HalfDepth, b.HalfDepth, t) + radius;
        float x = q.X / rx, z = (q.Z - Lerp(a.Ahead, b.Ahead, t)) / rz, l = MathF.Sqrt(x * x + z * z);
        if (l is >= 1f or < 1e-3f) return default;
        // no cliff at the top and bottom level
        float go = (1f / l - 1f) * MathF.Min(1f, MathF.Min(q.Y - trunk[0].Height, trunk[^1].Height - q.Y) / 0.06f);
        return Turn(turns[bone], new(x * rx * go, 0f, z * rz * go));
    }
}
