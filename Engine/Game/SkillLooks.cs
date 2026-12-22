using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Skills;

namespace Sapien.Game;

/// <summary>
/// How the gunner's skills look: the shield that unfolds, takes shots and falls apart, the grenade on its way and its blast, the wave of a
/// concussion shell, the piercing round from the first glow to the smoke it leaves, and dust under whoever slides. What this player does shows
/// at once; what others do is read from what the server says of them. Decides nothing.
/// </summary>
sealed class SkillLooks(Impacts impacts, SkillProps? props, Boxes boxes, (uint dark, uint pale, uint wood, uint glow) tones, ISolids solids)
{
    sealed class Shield
    {
        public int Slot, By;
        public Vector3 At;
        public float Yaw, Shakes, Falls = -1f, Quick;
        public double Born, End, Struck = -9;
        public bool Slammed, Open, Broken;
        public readonly List<Vector3> Dents = [];
    }
    struct Burn { public Vector3 At, Up; public float Size, Turn, Left; }

    /// <summary>Waiting for the server's word on this player's own shield.</summary>
    const int Own = -1;
    const float Drop = 0.09f, Opened = 0.25f, Fallen = 0.42f, Gone = 1.7f, Out = 14f;
    readonly List<Shield> _shields = [];
    readonly List<Burn> _burns = [];
    readonly Dictionary<int, (ushort skill, int start)> _acts = [];
    double _now;

    /// <summary>The view is shaken: degrees it tips, and how far it widens.</summary>
    public Action<float, float> Punch = (_, _) => { };

    // ---------------------------------------------------------------- shields

    /// <summary>This player puts one down: it stands before the server has said so.</summary>
    public void Place(in PlaceRequest r)
    {
        if (r.Kind != PlacedKind.Cover || r.Skill != SkillIds.DeployCover) return;
        _shields.RemoveAll(s => s.Slot == Own);
        _shields.Add(new() { Slot = Own, By = r.Who, At = r.A, Yaw = r.B.Z, Born = _now, End = _now + 1.0 });
    }

    public static bool Is(in Note n) => n.Thing == PlacedKind.Cover && n.Skill == SkillIds.DeployCover;

    /// <summary>The server has put one down, worn it or taken it away.</summary>
    /// <param name="shown">The tick others are drawn at.</param>
    public void Placed(in Note n, bool mine, double shown)
    {
        int slot = n.Number;
        var s = _shields.Find(x => x.Slot == slot && x.Falls < 0f);
        if (n.End <= n.Tick) { if (s != null) Fall(s); return; }
        double left = (n.End - shown) / 60.0;
        if (s == null)
        {
            s = mine ? _shields.Find(x => x.Slot == Own) : null;
            if (s == null) _shields.Add(s = new() { Born = _now });
            (s.Slot, s.By, s.At, s.Yaw, s.End) = (slot, n.By, n.At, n.B.Z, _now + left);
            return;
        }
        if (_now + left < s.End - 0.02) s.Struck = _now;
        s.End = _now + left;
    }

    /// <summary>Somebody's shot ends here: on a shield it rings, and leaves a mark.</summary>
    public bool Meets(Vector3 at, Vector3 way)
    {
        foreach (var s in _shields)
        {
            if (s.Falls >= 0f) continue;
            var p = Maths.Turn(-s.Yaw, at - s.At);
            if (MathF.Abs(p.Z) > 0.5f || MathF.Abs(p.X) > GunnerRules.CoverHalfWidth + 0.05f || p.Y < -0.1f || p.Y > SkillProps.High + 0.05f) continue;
            impacts.Clang(at, -way, 1.2f);
            s.Shakes = MathF.Min(1f, s.Shakes + 0.45f);
            if (s.Dents.Count >= 14) s.Dents.RemoveAt(0);
            s.Dents.Add(new(p.X, p.Y, Vector3.Dot(way, Maths.Turn(s.Yaw, Vector3.UnitZ)) < 0f ? 1f : -1f));
            return true;
        }
        return false;
    }

    void Fall(Shield s)
    {
        (s.Falls, s.Broken) = (0f, _now - s.Struck < 0.4);
        s.Quick = s.Broken ? 1.5f : 1f;
        if (!s.Broken) return;
        for (int i = -1; i <= 1; i++) impacts.Clang(s.At + Maths.Turn(s.Yaw, new(i * 0.8f, 0.7f, 0f)), Vector3.UnitY, 0.9f);
    }

    void Shields(float dt)
    {
        for (int i = _shields.Count - 1; i >= 0; i--)
        {
            var s = _shields[i];
            float age = (float)(_now - s.Born);
            var right = Maths.Turn(s.Yaw, Vector3.UnitX);
            if (s.Falls < 0f && _now >= s.End) { if (s.Slot == Own) { _shields.RemoveAt(i); continue; } Fall(s); }
            if (!s.Slammed && age >= Drop) { s.Slammed = true; impacts.Slam(s.At, right, 0.6f); s.Shakes = 0.7f; if (Near(s.At, 4f)) Punch(0.5f, -0.8f); }
            if (!s.Open && age >= Opened) { s.Open = true; for (int k = -1; k <= 1; k += 2) { impacts.Slam(s.At + right * (k * 0.95f), right, 0.4f, 8); impacts.Clang(s.At + right * (k * 0.5f) + Vector3.UnitY * 0.8f, Vector3.UnitY, 0.25f); } }

            s.Shakes = MathF.Max(0f, s.Shakes - dt * 3.2f);
            // the last second and a half it rattles: whoever stands behind it is warned
            float left = (float)(s.End - _now), rattles = s.Slot != Own && s.Falls < 0f ? Math.Clamp(1f - left / 1.5f, 0f, 1f) * 0.35f : 0f, wild = MathF.Max(s.Shakes, rattles);
            float wobble = MathF.Sin((float)_now * 74f) * wild * 2.2f, sway = MathF.Sin((float)_now * 57f + 1f) * wild * 1.2f;

            float down = Math.Clamp(age / Drop, 0f, 1f), lift = (1f - down * down) * 0.6f;
            float open = Math.Clamp((age - Drop * 0.6f) / (Opened - Drop * 0.6f), 0f, 1f);
            open = 1f + 2.2f * MathF.Pow(open - 1f, 3f) + 1.2f * MathF.Pow(open - 1f, 2f);      // a little too far, and back
            float fold = 172f + (Out - 172f) * open, tip = (1f - down) * 14f + wobble, sinks = 0f;
            float fall = 0f;
            if (s.Falls >= 0f)
            {
                s.Falls += dt * s.Quick;
                if (s.Falls > Gone) { _shields.RemoveAt(i); continue; }
                float f = Math.Clamp(s.Falls / Fallen, 0f, 1f);
                bool lay = s.Falls - dt * s.Quick >= Fallen;
                fall = f * f * 86f;
                if (f >= 1f && !lay) impacts.Slam(s.At + Maths.Turn(s.Yaw, Vector3.UnitZ) * 0.6f, right, 1.2f, 22);
                sinks = MathF.Max(0f, s.Falls - (Gone - 0.5f)) * 0.3f;
            }
            var foot = Pose.Yaw(s.Yaw + sway, s.At + Vector3.UnitY * (lift - sinks));
            var middle = foot.Then(Tipped(tip + fall));
            if (props == null) { boxes.Put(middle with { At = middle.Move(Vector3.UnitY * 0.62f) }, new(2.6f, 1.25f, 0.12f), tones.dark); continue; }
            props.Put(SkillProps.Kind.Middle, in middle);
            // the wings swing back to whoever stands behind it, and fall each its own way
            for (int k = -1; k <= 1; k += 2)
            {
                float own = s.Falls >= 0f ? Math.Clamp(s.Falls / (Fallen * (k < 0 ? 0.8f : 1.15f)), 0f, 1f) : 0f;
                var hinge = foot.Then(Pose.Still with { At = new(k * SkillProps.Middle / 2f, 0f, 0f) }).Then(Pose.Yaw(k > 0 ? fold : 180f - fold, default));
                // the left one is the same plate the other way round, its rivets behind
                var wing = hinge.Then(Tipped((tip + own * own * 86f) * (k > 0 ? 1f : -1f)));
                props.Put(SkillProps.Kind.Wing, in wing);
            }
            foreach (var d in s.Dents)
            {
                float over = MathF.Abs(d.X) - SkillProps.Middle / 2f, back = over > 0f ? -over * MathF.Tan(Out * Maths.ToRadians) : 0f;
                var at = middle.Then(new Pose(Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY, new(d.X, d.Y, back + d.Z * 0.034f)));
                boxes.Put(at, new(0.055f, 0.004f, 0.048f), tones.pale);
                boxes.Put(at, new(0.030f, 0.008f, 0.030f), tones.dark);
            }
        }
        static Pose Tipped(float degrees)
        {
            // about its lower edge, forwards
            float a = degrees * Maths.ToRadians, c = MathF.Cos(a), n = MathF.Sin(a);
            return new(Vector3.UnitX, new(0f, c, n), new(0f, -n, c), default);
        }
    }

    // ---------------------------------------------------------------- the others

    /// <summary>A grenade where it is now.</summary>
    /// <param name="left">Seconds until it goes off.</param>
    /// <param name="flown">Metres it has gone: it turns as it goes.</param>
    public void Grenade(Vector3 at, Vector3 velocity, float left, float flown, float dt)
    {
        var way = velocity.LengthSquared() > 0.05f ? Vector3.Normalize(new Vector3(velocity.X, 0f, velocity.Z) + new Vector3(1e-3f)) : Vector3.UnitZ;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way) + Vector3.UnitY * 0.25f), flown * 1.5f);
        var pose = Pose.Turned(turn, at);
        if (props == null) boxes.Put(Pose.Still with { At = at }, new(0.12f), tones.dark);
        else props.Put(SkillProps.Kind.Grenade, pose.Scaled(1.25f));
        // it blinks faster and faster
        float beat = 3f + 9f * Math.Clamp(1f - left / GunnerRules.FragFuse, 0f, 1f);
        impacts.Fuse(pose.Move(new(0f, 0.13f, 0f)), pose.Up, dt, 0.25f + 0.75f * MathF.Pow(0.5f + 0.5f * MathF.Sin((float)_now * beat * MathF.Tau), 3f));
    }

    /// <summary>How many grenades have gone off.</summary>
    public int Bursts { get; private set; }

    public void Burst(Vector3 at, float reach)
    {
        Bursts++;
        impacts.Blast(at, reach);
        if (solids.Ray(at + Vector3.UnitY * 0.2f, -Vector3.UnitY, 1.1f, out var hit) && hit.Surface != Surface.Water)
        {
            if (_burns.Count >= 8) _burns.RemoveAt(0);
            _burns.Add(new() { At = hit.Point, Up = hit.Normal, Size = reach * 0.30f, Turn = (float)(_now * 1000 % 360), Left = 25f });
        }
        float near = Vector3.Distance(at, _eye), hard = Math.Clamp(1.25f - near / (reach * 4f), 0f, 1f);
        if (hard > 0f) Punch(2.6f * hard, 3.5f * hard);
    }

    /// <summary>A cue of this player's own skills, at once.</summary>
    /// <param name="muzzle">Where the weapon's shots seem to leave.</param>
    public void Cue(string cue, Vector3 at, Vector3 way, Vector3 muzzle)
    {
        if (cue == "concussion") { impacts.Wave(muzzle, way, GunnerRules.ConcussionLength, GunnerRules.ConcussionRadius); Punch(-3.4f, 6f); }
        else if (cue == "pierce") { Lance(muzzle, Vector3.Normalize(at + way * 40f - muzzle)); Punch(-2.6f, 4.5f); }
        else if (cue == "slide") Punch(0.4f, 3.5f);
    }

    /// <summary>Straight on through whoever is on the line, into the wall behind them.</summary>
    void Lance(Vector3 from, Vector3 way)
    {
        float far = solids.Ray(from, way, GunnerRules.PierceLength, out var wall) ? wall.Far : GunnerRules.PierceLength;
        impacts.Lance(from, from + way * far);
        if (far < GunnerRules.PierceLength) impacts.World(from + way * far, way, 2.4f);
    }

    /// <summary>Somebody else's piercing round has left; for everybody, what it did to who it met.</summary>
    public void Pierced(bool mine, Vector3 from, Vector3 chest)
    {
        if (Vector3.DistanceSquared(from, chest) < 0.01f) return;
        var way = Vector3.Normalize(chest - from);
        if (!mine) Lance(from, way);
        impacts.Pierced(chest, way);
    }

    /// <summary>The round is being charged.</summary>
    public void Charge(in HandTrack t, double tick, Vector3 muzzle, Vector3? target, List<StreetCrowd.Spark>? sparks, float dt)
    {
        if (!t.Busy || t.Ability != SkillIds.PiercingRound || tick >= t.Active || tick < t.Start) return;
        float full = Math.Clamp((float)(tick - t.Start) / Math.Max(1, t.Active - t.Start), 0f, 1f);
        var to = (target ?? muzzle + Vector3.UnitZ) - muzzle;
        impacts.Gather(muzzle, to.LengthSquared() > 0.01f ? Vector3.Normalize(to) : Vector3.UnitZ, full, dt);
        if (target == null) return;
        // a thread of light on the way it will go
        float lit = 0.12f + 0.9f * full * full * full;
        foreach (var (tip, tail) in (ReadOnlySpan<(Vector3, Vector3)>)[(muzzle, to), (muzzle + to, -to)])
            sparks?.Add(new() { X = tip.X, Y = tip.Y, Z = tip.Z, DX = tail.X, DY = tail.Y, DZ = tail.Z, Size = 0.006f + 0.004f * full, Soft = 1f, R = 2.6f * lit, G = 1.5f * lit, B = 0.5f * lit });
    }

    /// <summary>What another player begins, for skills nobody sends a word about.</summary>
    /// <param name="shown">The tick they are drawn at.</param>
    public void Other(in BodyNews o, double shown, float dt)
    {
        if (o.Sliding && o.Grounded) Slide(o.Feet, o.Velocity, dt);
        if (o.Main != SkillIds.ConcussionShell) { _acts.Remove(o.Id); return; }
        // it goes off once its wind-up is over
        if (_acts.TryGetValue(o.Id, out var was) && was.start == o.MainStart || !SkillCatalog.TryGet(o.Main, out var info)) return;
        double since = shown - o.MainStart - info.ToSpec().WindupTicks;
        if (since < 0) return;
        _acts[o.Id] = (o.Main, o.MainStart);
        if (since < 12) impacts.Wave(o.Feet + Vector3.UnitY * 1.35f, Maths.Turn(o.Yaw, Vector3.UnitZ), GunnerRules.ConcussionLength, GunnerRules.ConcussionRadius);
    }

    public void Slide(Vector3 feet, Vector3 velocity, float dt)
    {
        var flat = new Vector3(velocity.X, 0f, velocity.Z);
        if (flat.LengthSquared() > 1f) impacts.Skid(feet + Vector3.Normalize(flat) * 0.55f, velocity, dt);
    }

    Vector3 _eye;
    bool Near(Vector3 at, float far) => Vector3.DistanceSquared(at, _eye) < far * far;

    /// <summary>Once a picture, between Begin and End of the boxes; what is told to it comes before and after.</summary>
    public void Begin(Vector3 eye, float dt) { (_now, _eye) = (_now + dt, eye); props?.Begin(); }
    public void End(float dt)
    {
        Shields(dt);
        for (int i = _burns.Count - 1; i >= 0; i--)
        {
            var b = _burns[i];
            if ((b.Left -= dt) <= 0f) { _burns.RemoveAt(i); continue; }
            _burns[i] = b;
            float size = b.Size * MathF.Min(1f, b.Left);
            var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(b.Up.X) > 0.9f ? Vector3.UnitZ : Vector3.UnitX, b.Up));
            var lies = new Pose(side, b.Up, Vector3.Cross(side, b.Up), b.At + b.Up * 0.006f).Then(Pose.Yaw(b.Turn, default));
            props?.Put(SkillProps.Kind.Scorch, lies.Scaled(size));
        }
        props?.End();
    }
}
