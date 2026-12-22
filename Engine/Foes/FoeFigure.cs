using System.Numerics;
using Sapien.Dungeon;
using Sapien.Mobs;
using Sapien.Zone;
using static System.MathF;

namespace Sapien.Foes;

/// <summary>
/// One creature as it is drawn: fed with what the server sends of it (<see cref="FoeState"/>), it keeps 21 bone places.
/// Nothing is played from files: feet are put on the ground and stay there, hands follow the weapon, blows land on the
/// tick the server says. Takes no memory while running; one <see cref="Update"/> costs a few microseconds.
/// </summary>
public sealed class FoeFigure
{
    const float Rad = PI / 180f;

    public readonly FoeRig Rig;
    readonly FoeManner _how;
    readonly float _size, _leg, _arm, _chance;
    readonly (float duck, bool chain) _build;

    /// <summary>Bone places in the body's own space: x right, y up from the floor, z ahead.</summary>
    public readonly Vector3[] At = new Vector3[FoeRig.Bones];
    public readonly Quaternion[] Turn = new Quaternion[FoeRig.Bones];
    /// <summary>Where the body stands and faces (degrees, clockwise from +z).</summary>
    public Vector3 Place { get; private set; }
    public float Yaw { get; private set; }
    /// <summary>A foot came down in this update: 1 left, 2 right.</summary>
    public int Stepped { get; private set; }
    /// <summary>Lamp, candle and the light in the ribs burn.</summary>
    public bool Lit { get; private set; }

    Vector3 _velocity;
    bool _begun;
    float _guard, _run, _hangs, _phase, _go, _crouch, _sleep, _look, _strikes, _air, _stagger, _dead = -1f, _clock, _pitch;
    byte _health;
    Hold _hold;
    float _twist, _lean, _sink, _step;

    // ---- hits
    readonly Ragdoll? _doll;
    readonly Vector3[] _was = new Vector3[FoeRig.Bones];
    readonly float _stands;
    Shaken _shaken;
    bool _falls;
    float _owed, _wasDt;
    (Vector3 at, Vector3 way, float force, float when) _last = (default, default, 0f, -9f);

    /// <summary>What it falls on when it dies. Null: a flat floor at its feet.</summary>
    public ISolids? Solids { get => _doll?.Solids; set { if (_doll != null) _doll.Solids = value; } }

    public FoeFigure(FoeRig rig, int id)
    {
        Rig = rig;
        _how = FoeManner.Of(rig.Kind);
        _size = rig.Tall / 1.8f; _leg = rig.Leg; _arm = rig.Arm;
        _chance = Frac(id * 0.61803f);
        _build = (FoeShape.Build(rig.Kind).duck, rig.Weapon == "chain");
        _hold = _how.Ease;
        _stands = FoeCast.Of(rig.Kind).Health;
        // Bones fall apart by themselves, and the Warden goes down with its bell.
        if (!_how.Heap && !_build.chain) _doll = new Ragdoll(rig);
        for (int i = 0; i < FoeRig.Bones; i++) { At[i] = rig.Rest[i]; Turn[i] = Quaternion.Identity; }
    }

    // ------------------------------------------------------------------ hits

    /// <summary>
    /// It was hit: where and which way in the world, how much health that took, and by which skill. It gives where it was hit; when it dies of
    /// it, it falls that way. Call it for every hit the server tells of, before or after the state that shows it.
    /// </summary>
    public void Struck(Vector3 at, Vector3 way, int amount, ushort skill = 0)
    {
        if (amount <= 0) return;
        float l = way.Length();
        way = l > 1e-3f ? way / l : Maths.Turn(Yaw, -Vector3.UnitZ);
        float hard = Math.Clamp(amount / (_stands * 0.3f), 0f, 1f), force = 45f + 110f * hard;
        _last = (at, way, force, _clock); _owed = 0f;
        if (_falls) { if (_dead < 0.35f) _doll!.Push(at, way, force); return; }
        Shake(Maths.Turn(-Yaw, at - Place), Maths.Turn(-Yaw, way), hard);
    }

    void Shake(Vector3 at, Vector3 way, float hard)
    {
        if (_dead >= 0f || _sleep > 0.5f) return;
        Bone part = Bone.Chest; float near = float.MaxValue;
        foreach (var (from, to, thick) in s_flesh)
        {
            Vector3 a = At[(int)from], d = (to == Bone.Head && from == Bone.Head ? a + Vector3.Transform(new Vector3(0f, 0.16f * _size, 0f), Turn[(int)from]) : At[(int)to]) - a;
            float t = Math.Clamp(Vector3.Dot(at - a, d) / Math.Max(1e-6f, d.LengthSquared()), 0f, 1f), far = Vector3.Distance(at, a + d * t) - thick * _size;
            if (far < near) (near, part) = (far, from);
        }
        Vector3 middle = (At[(int)Bone.Chest] + At[(int)Bone.Neck]) * 0.5f;
        _shaken.Hit(part, (at - middle) / Rig.Tall, way, hard, Rig.Kind == MobKind.Mourner ? 0.6f : 1f);      // her candle stays where shots find it
    }

    static readonly (Bone from, Bone to, float thick)[] s_flesh =
    {
        (Bone.Hips, Bone.Spine, 0.15f), (Bone.Spine, Bone.Chest, 0.15f), (Bone.Chest, Bone.Neck, 0.17f), (Bone.Head, Bone.Head, 0.1f),
        (Bone.UpperArmL, Bone.LowerArmL, 0.06f), (Bone.LowerArmL, Bone.HandL, 0.05f), (Bone.UpperArmR, Bone.LowerArmR, 0.06f), (Bone.LowerArmR, Bone.HandR, 0.05f),
        (Bone.UpperLegL, Bone.LowerLegL, 0.08f), (Bone.LowerLegL, Bone.FootL, 0.06f), (Bone.UpperLegR, Bone.LowerLegR, 0.08f), (Bone.LowerLegR, Bone.FootR, 0.06f),
    };

    // ------------------------------------------------------------------ one frame

    /// <param name="now">The moment shown, in ticks with a fraction (the client's view time).</param>
    /// <param name="place">Where it stands at that moment, between the two states around it.</param>
    public void Update(in FoeState s, float now, float dt, Vector3 place, float yaw)
    {
        dt = Math.Clamp(dt, 0.0001f, 0.1f);
        _clock += dt;
        if (_falls) { Falls(in s, dt, place, yaw); if (_falls) return; }
        bool dead = s.State == MobState.Dead || s.Mood == FoeMood.Dead;
        var attack = FoeCast.Of(s.Kind).Profile.Attacks;
        int which = Math.Min(s.Attack, attack.Length - 1);
        var shape = attack[which].Shape;
        bool strikes = !dead && s.State is MobState.Windup or MobState.Recover;
        float after = (now - s.Strike) / FoeWorld.Hz, wind = Math.Clamp((now - s.Start) / Math.Max(1f, s.Strike - s.Start), 0f, 1f);

        At.CopyTo(_was, 0); _wasDt = dt;
        // ---- how it moves over the ground
        Vector3 v = _begun ? (place - Place) / dt : default;
        if (v.LengthSquared() > 625f) v = default; // put somewhere else
        if (!_begun) { _begun = true; _health = s.Health; _dead = dead ? 9f : -1f; _sleep = s.Mood == FoeMood.Asleep ? 1f : 0f; _phase = _chance; }
        _velocity = Vector3.Lerp(_velocity, v, 1f - Exp(-14f * dt));
        Place = place; Yaw = yaw;
        float sy = Sin(yaw * Rad), cy = Cos(yaw * Rad);
        Vector2 local = new(_velocity.X * cy - _velocity.Z * sy, _velocity.X * sy + _velocity.Z * cy); // right, ahead
        float speed = local.Length(), pace = speed / Sqrt(_leg / 0.9f);
        bool leaps = strikes && shape == AttackShape.Leap && s.Carried;
        Vector2 way = speed > 0.05f ? local / speed : new(0f, 1f);
        float stride = _leg * (0.95f + 0.47f * pace) * _how.Long, was = _phase;
        if (!dead && !leaps) _phase = Frac(_phase + speed * dt / stride);
        Stepped = _go > 0.4f && !leaps ? (_phase < was ? 1 : 0) | (was < 0.5f && _phase >= 0.5f ? 2 : 0) : 0;

        // ---- moods, eased
        var trunk = FoePosture.Of(in s, now);
        bool still = speed < 0.5f, calm = s.Mood == FoeMood.Calm, searches = calm && still && s.Pastime == FoePastime.Searching, binds = s.Mood == FoeMood.Withdrawing && still;
        _go = Ease(_go, dead || leaps ? 0f : Smooth(speed / 0.7f), 12f, dt);
        _crouch = Ease(_crouch, trunk.Crouch, 12f, dt); _run = Ease(_run, dead ? 0f : trunk.Run, 12f, dt);
        _sleep = Toward(_sleep, s.Mood == FoeMood.Asleep ? 1f : 0f, dt * (s.Mood == FoeMood.Asleep ? 10f : 0.95f));
        _guard = Ease(_guard, !dead && (strikes || s.Mood == FoeMood.Fighting) ? 1f : 0f, 7f, dt);
        _look = Ease(_look, !dead && (calm && !searches || s.Mood == FoeMood.Wary || s.Mood == FoeMood.Hunting && still) ? 1f : 0f, 5f, dt);
        _air = Ease(_air, leaps ? 1f : 0f, leaps ? 16f : 12f, dt);
       
        _stagger = Ease(_stagger, s.State == MobState.Staggered ? 1f : 0f, 10f, dt);
        _strikes = Ease(_strikes, strikes ? 1f : 0f, strikes ? 22f : 7f, dt);
        // Where it was hit is told apart from its health. Health that goes with nothing told is a hit from ahead, high on one side.
        if (s.Health < _health && _clock - _last.when > 0.2f) _owed = 0.1f;
        _health = s.Health;
        if (_owed > 0f && (_owed -= dt) <= 0f) Shake(At[(int)Bone.Chest] + new Vector3((Frac(_clock * 7.3f + _chance) - 0.5f) * 0.4f, 0.25f, 0.1f) * _size, -Vector3.UnitZ, 0.4f);
        _shaken.Step(dt);
        _pitch = Ease(_pitch, strikes ? s.Pitch : 0f, 12f, dt);
        if (dead && _dead < 0f && _doll != null) { Drop(place, yaw, dt); return; }
        _dead = dead ? _dead < 0f ? 0f : _dead + dt : -1f;
        Lit = !dead;

        // ---- what the hands want
        Hold hold = calm || s.Mood == FoeMood.Asleep || dead ? _how.Ease : _how.Ready;
        float quick = 9f, aim = 0f, kicked = 0f;
        if (strikes)
        {
            var beats = which < _how.Blows.Length ? _how.Blows[which] : null;
            if (which < _how.Last.Length && _how.Last[which] is { } last && s.Stage >= 2) beats = last;
            if (beats != null) { Play(beats, s.State == MobState.Windup ? wind - 1f : after, out hold); quick = 40f; }
            else if (shape == AttackShape.Bolt)
            {
                hold = _how.Aim; aim = 1f; quick = 12f;
                if (after is >= 0f and < 0.6f)
                {
                    float kick = Exp(-after * 11f);
                    hold.Grip += new Vector3(0f, 0.05f, -0.1f) * kick; hold.Along = Maths.Unit(hold.Along + new Vector3(0f, 0.22f * kick, 0f)); kicked = -5f * kick; quick = 45f;
                }
            }
            else if (shape == AttackShape.Leap)
            {
                if (s.State == MobState.Windup) { hold.Grip += new Vector3(0.1f, -0.2f, -0.55f) * wind; hold.Free += new Vector3(-0.1f, -0.2f, -0.55f) * wind; }
                else if (leaps) { quick = 7f; hold.Grip = new Vector3(0.35f, 0.75f, 0.55f); hold.Free = new Vector3(-0.4f, 0.7f, 0.55f); hold.Both = 0f; }
            }
        }
        else if (s.Reloads && !dead)
        {
            // The free hand goes to the belt and back to the weapon.
            float k = 0.5f + 0.5f * Cos(_clock * 5.2f);
            hold = _how.Ready;
            Vector3 chamber = hold.Grip + new Vector3(-0.03f, -0.06f, 0.1f);
            hold.Along = Maths.Unit(hold.Along + new Vector3(-0.3f, 0.6f, 0f)); hold.Both = 0f; hold.Free = Vector3.Lerp(new Vector3(-0.3f, -0.62f, 0.18f), chamber, k);
        }
        else if (searches) { hold.Both = 0f; if (Rig.Weapon == "rifle") hold.Along = new Vector3(-0.6f, 0.15f, 0.8f); hold.Free = new Vector3(-0.16f + 0.1f * Sin(_clock * 4f), -0.22f, 0.8f + 0.08f * Sin(_clock * 5.3f)); hold.Grip = new Vector3(0.22f, -0.3f + 0.06f * Sin(_clock * 3.1f), 0.6f); }
        else if (binds) { hold.Both = 0f; hold.Free = new Vector3(-0.05f + 0.12f * Sin(_clock * 4.6f), -0.3f, 0.36f + 0.08f * Cos(_clock * 4.6f)); }
        else if (calm && s.Pastime == FoePastime.Talking && hold.Both < 0.5f) hold.Free += new Vector3(0.05f, 0.45f + 0.12f * Sin(_clock * 2.6f + _chance * 6f), 0.3f) * (0.5f + 0.5f * Sin(_clock * 0.9f + _chance * 9f));
        if (_stagger > 0.01f)
        {
            // Thrown open, then bent over the weapon's weight with a hand on the knee.
            float since = Math.Max(0f, (now - s.Start) / FoeWorld.Hz), over = Smooth((since - 0.18f) / 0.3f);
            Vector3 low = Vector3.Lerp(new Vector3(0.62f, 0.08f, 0.05f), new Vector3(0.34f, -0.72f, 0.42f), over), open = Vector3.Lerp(new Vector3(-0.78f, 0.16f, 0.1f), new Vector3(-0.2f, -0.78f, 0.5f), over);
            hold.Both = 0f; hold.Free = Vector3.Lerp(hold.Free, open, _stagger); hold.Grip = Vector3.Lerp(hold.Grip, low, _stagger);
            if (Rig.Weapon != null && !_build.chain) hold.Along = Maths.Unit(Vector3.Lerp(hold.Along, new Vector3(0.25f, -0.75f * over + 0.3f * (1f - over), 0.7f), _stagger), hold.Along);
            quick = since < 0.2f ? 22f : 9f;
        }
        float follow = 1f - Exp(-quick * dt);
        _hold = Hold.Mix(in _hold, in hold, follow);
        _hangs = Ease(_hangs, trunk.Hangs, 10f, dt);
        // Blows, leaps and charges to the tick; the rest gathers.
        follow = 1f - Exp(-(!strikes ? s.State == MobState.Staggered ? 45f : 12f : shape == AttackShape.Charge && s.State == MobState.Recover && !s.Carried ? 18f : 45f) * dt);      // it comes up out of a charge, it does not snap
        _twist += (trunk.Twist - _twist) * follow; _lean += (trunk.Lean + kicked - _lean) * follow; _sink += (trunk.Sink - _sink) * follow; _step += (trunk.Step - _step) * follow;

        Trunk(way, speed, pace, stride, aim);
        Arms(pace, aim);
        if (_dead >= 0f && !_how.Heap) Fall();
        if (_how.Heap && (_sleep > 0f || _dead >= 0f)) Collapse(_dead >= 0f ? Math.Clamp(_dead / 0.75f, 0f, 1f) : Smooth(_sleep), _dead >= 0f);
        else if (_sleep > 0f) Lie(Smooth(_sleep));
    }

    /// <summary>The bones as matrices in the world: a corner of the model in its rest pose, less the bone's rest place, goes through one of these.</summary>
    public void Write(Span<Matrix4x4> into)
    {
        var body = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * Rad);
        for (int i = 0; i < FoeRig.Bones; i++)
        {
            into[i] = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(body * Turn[i]));
            into[i].Translation = Place + Vector3.Transform(At[i], body);
        }
    }

    /// <summary>The same as everybody's bodies go to the card (Motion/Body.Write): from the made mesh at rest to its place in the creature's own axes. The bones are in the same order.</summary>
    public void Write(Span<Motion.Rows> into)
    {
        for (int i = 0; i < FoeRig.Bones; i++)
        {
            Vector3 x = Vector3.Transform(Vector3.UnitX, Turn[i]), y = Vector3.Transform(Vector3.UnitY, Turn[i]), z = Vector3.Transform(Vector3.UnitZ, Turn[i]), r = Rig.Rest[i], p = At[i] - x * r.X - y * r.Y - z * r.Z;
            into[i] = new() { X = new(x.X, y.X, z.X, p.X), Y = new(x.Y, y.Y, z.Y, p.Y), Z = new(x.Z, y.Z, z.Z, p.Z) };
        }
    }

    /// <summary>A place on the weapon in the world: this far along it from the grip and to its upper side (metres). The muzzle, the lens of the scope.</summary>
    public Vector3 OnWeapon(float along, float up) => Place + Maths.Turn(Yaw, _grip + _along * along + _up * up);
    Vector3 _grip, _along, _up;

    // ------------------------------------------------------------------ legs and trunk

    void Trunk(Vector2 way, float speed, float pace, float stride, float aim)
    {
        var r = Rig.Rest;
        float run = _run, duty = Math.Min(0.62f - 0.26f * run, (_how.Glides ? 0.56f : 0.96f) * _leg / stride), turn = _phase * 2f * PI;
        float crouch = _crouch * _build.duck, breath = Sin(_clock * 1.7f + _chance * 6f);

        // ---- feet
        Vector3 ankleL = default, ankleR = default;
        Quaternion footL = default, footR = default;
        float half = stride * duty * 0.5f, planted = float.MaxValue;
        float roll = _how.Glides ? 14f : 32f + 14f * run;
        for (int side = 0; side < 2; side++)
        {
            int foot = (int)(side == 0 ? Bone.FootL : Bone.FootR);
            float sign = side == 0 ? -1f : 1f, ph = Frac(_phase + side * 0.5f), drag = side == 1 ? _how.Drags : 0f;
            float along, lift, pitch;
            if (ph < duty)
            {
                float t = ph / duty;
                along = half - 2f * half * t; lift = 0f;
                pitch = t < 0.18f ? -14f * (1f - t / 0.18f) * (1f - run) : t > 0.62f ? roll * Smooth((t - 0.62f) / 0.38f) : 0f;
            }
            else
            {
                float t = (ph - duty) / (1f - duty), m = -stride * (1f - duty) * 0.45f, t2 = t * t, t3 = t2 * t;
                along = (2f * t3 - 3f * t2 + 1f) * -half + (t3 - 2f * t2 + t) * m + (-2f * t3 + 3f * t2) * half + (t3 - t2) * m;
                lift = _leg * (_how.Lift * (0.6f + 0.4f * Math.Min(1f, pace)) + (_how.Glides ? 0.03f : 0.16f) * run) * Sin(PI * Pow(t, 0.8f));
                pitch = t < 0.55f ? roll * (1f - t / 0.55f) + (_how.Glides ? 6f : 24f) * run * Sin(PI * t / 0.55f) : -14f * (1f - run) * Smooth((t - 0.55f) / 0.45f);
            }
            lift *= 1f - 0.75f * drag; pitch = pitch * (1f - 0.5f * drag) + (ph >= duty ? 16f * drag : 0f);
            float apart = _leg * _how.Stance * 0.5f, wide = apart * (1f - 0.55f * _go * Math.Min(1f, pace * 0.3f)) + crouch * 0.25f;
            // At ease one foot stands a little ahead of the other.
            float rest = (_chance < 0.5f ? sign : -sign) * _leg * (0.05f + 0.35f * crouch) * (1f - _guard) - sign * _leg * (0.17f * _guard + 0.2f * crouch * _guard) + (side == 0 ? _step * _leg * 1.3f : 0f);
            float x = sign * wide + way.X * along * _go, z = (way.Y * along) * _go + rest * (1f - _go);
            Place2(foot, new Vector3(x, 0f, z), lift * _go, pitch * _go, sign * (9f + 8f * crouch) * (1f - 0.6f * _go), out var ankle, out var q);
            if (_air > 0.01f) { ankle = Vector3.Lerp(ankle, new Vector3(sign * apart, _leg * (side == 0 ? 0.42f : 0.2f), _leg * (side == 0 ? 0.1f : -0.42f)), _air); q = Quaternion.Slerp(q, About(Vector3.UnitX, 40f), _air); }
            float toe = ankle.Y + Vector3.Transform(new Vector3(r[foot + 1].X, 0f, r[foot + 1].Z) - r[foot], q).Y;
            if (toe < 0f) ankle.Y -= toe;
            if (side == 0) { ankleL = ankle; footL = q; } else { ankleR = ankle; footR = q; }
            if (ph < duty || _go < 0.5f)
            {
                // As high as the hips may be with this foot on the ground.
                float h2 = (ankle.X - sign * Abs(r[(int)Bone.UpperLegR].X)) * (ankle.X - sign * Abs(r[(int)Bone.UpperLegR].X)) + ankle.Z * ankle.Z, l = _leg * 0.992f;
                planted = Math.Min(planted, ankle.Y + Sqrt(Math.Max(0.04f, l * l - h2)) + r[(int)Bone.Hips].Y - r[(int)Bone.UpperLegR].Y);
            }
        }

        // ---- hips
        float bounce = _leg * _how.Bounce, wave = Cos(2f * (turn - PI * duty));       // 1 in the middle of each stance
        float up = (wave * bounce * (1f - run) - wave * bounce * 1.5f * run) * _go;
        float lower = _leg * (_sink + _shaken.Sink) + crouch * 0.9f;
        Vector3 hips = r[(int)Bone.Hips] + new Vector3(_leg * _how.Sway * -Cos(turn - PI * duty) * _go * (1f - 0.5f * run), up - lower + 0.003f * breath, 0f);
        hips.X += (_chance < 0.5f ? 1f : -1f) * 0.018f * Sin(_clock * 0.4f + _chance * 9f) * (1f - _go);
        hips.X += _leg * (0.35f * _shaken.Over + _shaken.Gives.X);
        hips.Z += (_step + _shaken.Gives.Y) * _leg - crouch * 0.18f;
        if (_air < 0.5f) hips.Y = Math.Min(hips.Y, planted);
        float swing = _how.Turn * Cos(turn) * _go * (0.6f + 0.4f * run);
        float leanAll = _lean + _shaken.Lean;
        float side2 = way.X * 6f * _go * run + _shaken.Side;
        float twistAll = _twist + _shaken.Twist;
        At[0] = hips;
        Turn[0] = Pose(swing * 0.5f + twistAll * 0.25f + 14f * _guard * (1f - _go), leanAll * 0.3f, -Cos(turn - PI * duty) * 3.2f * _go * (1f + _how.Sway * 12f) + side2 * 0.3f);
        Turn[(int)Bone.Spine] = Pose(twistAll * 0.55f - swing * 0.1f, leanAll * 0.6f, side2 * 0.6f);
        Turn[(int)Bone.Chest] = Pose(twistAll - swing * 0.75f, leanAll + 1.1f * breath - _pitch * 0.35f * aim, side2 + Cos(turn - PI * duty) * 2f * _go);
        Follow(Bone.Spine); Follow(Bone.Chest);

        // ---- head: looks where the body goes, glances about when at ease
        float glance = Sin(_clock * 0.55f + _chance * 20f) + Sin(_clock * 0.23f + 1f + _chance * 40f);
        glance = Math.Clamp(glance * 1.6f, -1f, 1f) * 48f * _look;
        float hangs = _hangs, level = leanAll * 0.18f + hangs - _pitch * 0.8f * aim + _shaken.Nod;
        Turn[(int)Bone.Neck] = Pose(glance * 0.45f + twistAll * 0.35f, leanAll * 0.45f + hangs * 0.4f, side2 * 0.3f);
        Turn[(int)Bone.Head] = Pose(glance + twistAll * 0.08f + _shaken.Shake, level, _shaken.Tip - side2 * 0.2f - (aim > 0f && Rig.Weapon == "rifle" ? 9f : 0f));
        Follow(Bone.Neck); Follow(Bone.Head);

        // ---- legs
        for (int side = 0; side < 2; side++)
        {
            int u = (int)(side == 0 ? Bone.UpperLegL : Bone.UpperLegR);
            At[u] = At[0] + Vector3.Transform(r[u] - r[0], Turn[0]);
            float sign = side == 0 ? -1f : 1f;
            Limb(u, side == 0 ? ankleL : ankleR, side == 0 ? footL : footR, new Vector3(sign * (0.12f + 0.35f * _crouch + 0.1f * _how.Stance), 0f, 1f), Vector3.UnitZ);
            At[u + 3] = At[u + 2] + Vector3.Transform(r[u + 3] - r[u + 2], Turn[u + 2]);
            Turn[u + 3] = Turn[u + 2] * About(Vector3.UnitX, -_toe[side]); // toes stay flat while the heel is up
        }
    }

    readonly float[] _toe = new float[2];

    /// <summary>A foot on the ground (or lifted), rolling over its heel and its ball. The place is where it stands when flat.</summary>
    void Place2(int foot, Vector3 at, float lift, float pitch, float outward, out Vector3 ankle, out Quaternion q)
    {
        var r = Rig.Rest;
        Vector3 toAnkle = new(0f, r[foot].Y, 0f), toBall = new(0f, 0f, r[foot + 1].Z - r[foot].Z);
        var yaw = About(Vector3.UnitY, outward - (foot == (int)Bone.FootL ? -1f : 1f) * Atan2(Abs(r[foot + 1].X) - Abs(r[foot].X), toBall.Z) / Rad);
        var tilt = About(Vector3.UnitX, pitch);
        Vector3 pivot = pitch > 0f ? toBall : new Vector3(0f, 0f, -0.05f * _size);
        ankle = at + new Vector3(0f, lift, 0f) + Vector3.Transform(pivot + Vector3.Transform(toAnkle - pivot, tilt), yaw);
        q = yaw * tilt;
        _toe[foot == (int)Bone.FootL ? 0 : 1] = pitch > 0f ? pitch * 0.8f : 0f;
    }

    // ------------------------------------------------------------------ arms

    void Arms(float pace, float aim)
    {
        var r = Rig.Rest;
        int chest = (int)Bone.Chest;
        float run = _run, turn = _phase * 2f * PI, swing = _how.Swing * (0.16f + 0.2f * run) * _go * (1f - _strikes) * (1f - _crouch);
        // The hold turns with the chest; taking aim it keeps to the line of fire.
        var frame = Quaternion.Slerp(Turn[chest], Pose(0f, -_pitch, 0f), aim * _strikes);
        Vector3 middle = At[chest] + Vector3.Transform(new Vector3(0f, r[(int)Bone.UpperArmR].Y - 0.35f * _arm - r[chest].Y, r[(int)Bone.UpperArmR].Z - r[chest].Z), Turn[chest]);
        Vector3 grip = _hold.Grip, free = _hold.Free, along = _hold.Along, up = _hold.Up;
        grip += _shaken.Right; free += _shaken.Left;
        float both = _hold.Both, beat = Cos(turn);
        if (_build.chain && _strikes < 0.99f)
        {
            // Hangs straight down whatever the trunk does, and swings a little behind the step.
            Vector3 down = Vector3.Transform(Maths.Unit(new Vector3(0.05f * beat, -1f, 0.14f * Sin(turn) * _go - 0.05f * pace * _go * 0.4f)), Quaternion.Conjugate(frame));
            along = Maths.Unit(Vector3.Lerp(down, along, _strikes), down);
        }
        grip.Z += swing * beat * (1f - both); grip.Y += swing * 0.35f * Abs(beat) * (1f - both);
        free.Z -= swing * beat * (1f - both); free.Y += swing * 0.35f * Abs(beat);
        free += new Vector3(0.06f, 0.26f, 0.12f) * (run * _go * _how.Swing * (1f - both) * (1f - _strikes));
        grip += new Vector3(-0.04f * beat, 0.02f * Cos(2f * turn), 0f) * (_go * both);

        // ---- right
        Vector3 g = middle + Vector3.Transform(grip * _arm, frame);
        _along = Vector3.Normalize(Vector3.Transform(along, frame));
        _up = Vector3.Transform(up, frame);
        _up = Maths.Unit(_up - _along * Vector3.Dot(_up, _along), Vector3.UnitY);
        if (_build.chain)
        {
            // What is too long to hang lies on the floor and is dragged behind.
            const float Long = 1.26f, Ball = 0.02f;
            float drop = Math.Max(0f, (g.Y - Ball) / Long);
            if (-_along.Y > drop)
            {
                Vector3 flat = Maths.Unit(new Vector3(_along.X, 0f, _along.Z) + new Vector3(0.12f, 0f, -0.35f) * (1f - _strikes), -Vector3.UnitZ);
                _along = new Vector3(0f, -drop, 0f) + flat * Sqrt(Math.Max(0f, 1f - drop * drop));
                _up = Maths.Unit(_up - _along * Vector3.Dot(_up, _along), Vector3.UnitZ);
            }
        }
        int ur = (int)Bone.UpperArmR, ul = (int)Bone.UpperArmL;
        Carry(ur); Carry(ul);
        Quaternion hand;
        if (Rig.Weapon != null)
        {
            hand = Turned(Rig.WeaponAlong, Rig.WeaponUp, _along, _up);
            Vector3 wrist = g + Vector3.Transform(r[ur + 2] - Rig.WeaponAt, hand);
            Limb(ur, wrist, hand, Out(ur, wrist, 0.62f, -0.75f, -0.45f), ElbowRest(ur));
            _grip = At[ur + 2] + Vector3.Transform(Rig.WeaponAt - r[ur + 2], Turn[ur + 2]);
        }
        else { Limb(ur, g, default, Out(ur, g, 0.62f, -0.7f, -0.45f), ElbowRest(ur)); _grip = g; }

        // ---- left
        Vector3 f = middle + Vector3.Transform(free * _arm, Turn[chest]);
        if (both > 0.01f)
        {
            Vector3 side = Vector3.Cross(_up, _along);
            Vector3 on = _grip + (side * _hold.Left.X + _up * _hold.Left.Y + _along * _hold.Left.Z) * _size;
            ref var fist = ref Rig.Fists[0];
            Quaternion q = Rig.Weapon switch
            {
                "rifle" => Turned(fist.Palm, fist.Fingers, _up, Maths.Unit(side * 0.55f + _along * 0.8f)),
                "pistol" => Turned(fist.Palm, fist.Fingers, Maths.Unit(side * 0.8f - _up * 0.2f), Maths.Unit(_along - _up * 0.35f)),
                _ => Turned(fist.Thumb, fist.Palm, _along, Maths.Unit(side)),
            };
            Vector3 wrist = on + Vector3.Transform(r[ul + 2] - fist.At, q);
            wrist = Vector3.Lerp(f, wrist, both);
            Limb(ul, wrist, both > 0.5f ? q : default, Out(ul, wrist, -0.62f, -0.75f, -0.4f), ElbowRest(ul));
        }
        else Limb(ul, f, default, Out(ul, f, -0.62f, -0.75f, -0.4f), ElbowRest(ul));
    }

    /// <summary>Which way a knee or elbow points now.</summary>
    Vector3 Bend(int upper) => Maths.Unit(At[upper + 1] - (At[upper] + At[upper + 2]) * 0.5f, Vector3.UnitY);

    /// <summary>Which way an elbow goes: down, out and back, but to the side for a hand above the shoulder. Straight against that way the arm would snap from one side to the other.</summary>
    Vector3 Out(int upper, Vector3 hand, float x, float y, float z)
    {
        var turn = Turn[(int)Bone.Chest];
        Vector3 to = Vector3.Transform(hand - At[upper], Quaternion.Conjugate(turn));
        float t = Math.Clamp((to.Y / Math.Max(to.Length(), 1e-3f) + 0.2f) / 0.6f, 0f, 1f);
        return Vector3.Transform(Vector3.Lerp(new(x, y, z), new(MathF.Sign(x) * 0.95f, -0.2f, 0.15f), t * t * (3f - 2f * t)), turn);
    }

    /// <summary>Which way the elbow points at rest.</summary>
    Vector3 ElbowRest(int upper)
    {
        var r = Rig.Rest;
        Vector3 all = r[upper + 2] - r[upper], half = r[upper + 1] - r[upper];
        return Maths.Unit(half - all * (Vector3.Dot(half, all) / all.LengthSquared()), -Vector3.UnitZ);
    }

    /// <summary>A shoulder follows its chest, and rises a little when the arm goes up.</summary>
    void Carry(int upperArm)
    {
        int shoulder = upperArm - 1;
        Turn[shoulder] = Turn[(int)Bone.Chest];
        Follow((Bone)shoulder);
        At[upperArm] = At[shoulder] + Vector3.Transform(Rig.Rest[upperArm] - Rig.Rest[shoulder], Turn[shoulder]);
    }

    // ------------------------------------------------------------------ dying

    /// <summary>Nobody holds it up from here on: it falls as it stood and went, the way the last shot pushed it.</summary>
    void Drop(Vector3 place, float yaw, float dt)
    {
        _dead = 0f; _falls = true; Lit = false; Stepped = 0; Place = place; Yaw = yaw;
        _doll!.Begin(place, yaw, At, Turn, _was, _wasDt, _velocity, (int)(_chance * 997f) + (int)(_clock * 60f));
        if (_clock - _last.when < 0.3f) _doll.Push(_last.at, _last.way, _last.force);
        else _doll.Push(place + Maths.Turn(yaw, At[(int)Bone.Chest]), Maths.Turn(yaw, new Vector3(_chance - 0.5f, 0f, -0.8f)), 50f);
        Lies(dt);
    }

    void Falls(in FoeState s, float dt, Vector3 place, float yaw)
    {
        if (s.State != MobState.Dead && s.Mood != FoeMood.Dead) { _falls = _begun = false; _shaken = default; return; }     // another one under the same number
        Place = place; Yaw = yaw; _dead += dt; Stepped = 0;
        Lies(dt);
    }

    void Lies(float dt)
    {
        _doll!.Step(dt);
        _doll.Write(Place, Yaw, At, Turn);
        int hand = (int)Bone.HandR;
        _grip = At[hand] + Vector3.Transform(Rig.WeaponAt - Rig.Rest[hand], Turn[hand]); _along = Vector3.Transform(Rig.WeaponAlong, Turn[hand]); _up = Vector3.Transform(Rig.WeaponUp, Turn[hand]);
    }

    // ------------------------------------------------------------------ lying down

    /// <summary>Knees give, then the body goes over; its feet stay about where they were.</summary>
    void Fall()
    {
        var r = Rig.Rest;
        float over = Math.Clamp((_dead - 0.1f) / 0.55f, 0f, 1f), knees = Smooth(_dead / 0.3f);
        over = over * over * (1.6f - 0.6f * over);
        bool back = _chance < 0.6f && !_build.chain; // the Warden has its bell on its back
        float side = (Frac(_chance * 7f) - 0.5f) * 40f, thick = _build.chain ? 0.62f : 0.15f * _size, sign = back ? -1f : 1f;
        Vector3 hips = At[0], lies = new(0f, thick, sign * _leg * 0.62f);
        hips.Y -= _leg * 0.3f * knees * (1f - over);
        hips = Vector3.Lerp(hips, lies, over);
        At[0] = hips;
        float bent = sign * 88f * over;
        Turn[0] = Quaternion.Slerp(Turn[0], Pose(side * 0.4f, bent, 0f), Math.Max(over, knees * 0.3f));
        Turn[(int)Bone.Spine] = Quaternion.Slerp(Turn[(int)Bone.Spine], Pose(side * 0.7f, sign * 88f * over, 0f), over);
        Turn[(int)Bone.Chest] = Quaternion.Slerp(Turn[(int)Bone.Chest], Pose(side, sign * 87f * over, side * 0.2f), over);
        Turn[(int)Bone.Neck] = Quaternion.Slerp(Turn[(int)Bone.Neck], Pose(side, sign * 84f, side * 0.4f), over);
        Turn[(int)Bone.Head] = Quaternion.Slerp(Turn[(int)Bone.Head], Pose(side * 1.6f, sign * 80f, side), over);
        Follow(Bone.Spine); Follow(Bone.Chest); Follow(Bone.Neck); Follow(Bone.Head);
        for (int s = 0; s < 2; s++)
        {
            int u = (int)(s == 0 ? Bone.UpperLegL : Bone.UpperLegR);
            float x = s == 0 ? -1f : 1f;
            Vector3 foot = Vector3.Lerp(At[u + 2], new Vector3(x * _leg * (0.2f + 0.1f * _chance), (back ? 0.09f : 0.2f) * _size, sign * -_leg * (s == 0 ? 0.3f : 0.14f)), over);
            Vector3 bend0 = Bend(u);
            At[u] = At[0] + Vector3.Transform(r[u] - r[0], Turn[0]);
            Limb(u, foot, Quaternion.Slerp(Turn[u + 2], Pose(x * 40f, back ? -62f : 70f, 0f), over), Vector3.Lerp(bend0, new Vector3(x * 0.8f, 1f, back ? 0.4f : -0.4f), over), Vector3.UnitZ);
            Turn[u + 3] = Turn[u + 2]; Follow((Bone)(u + 3));
            int a = (int)(s == 0 ? Bone.UpperArmL : Bone.UpperArmR);
            bend0 = Bend(a);
            Carry(a);
            Vector3 hand = At[a] + new Vector3(x * _arm * (0.62f + 0.25f * _chance), 0f, _arm * (s == 0 ? 0.5f : -0.45f) * sign);
            hand.Y = 0.07f * _size;
            Quaternion held = Turn[a + 2], flat = Pose(x * -50f, back ? 10f : 90f, 0f);
            if (s == 1 && Rig.Weapon != null) flat = Flat(x * 60f);
            Limb(a, Vector3.Lerp(At[a + 2], hand, over), Quaternion.Slerp(held, flat, over), Vector3.Lerp(bend0, new Vector3(x * 0.4f, 0.8f, 0.3f), over), ElbowRest(a));
        }
        _grip = At[(int)Bone.HandR] + Vector3.Transform(Rig.WeaponAt - r[(int)Bone.HandR], Turn[(int)Bone.HandR]);
    }

    /// <summary>The right hand as its weapon lies on the floor, pointing so far to the right.</summary>
    Quaternion Flat(float yaw) => Turned(Rig.WeaponAlong, Rig.WeaponUp, Vector3.Transform(Vector3.UnitZ, About(Vector3.UnitY, yaw)), Vector3.Transform(Vector3.UnitX, About(Vector3.UnitY, yaw)));

    /// <summary>Floats face down, or sinks to its knees, as it waits for somebody.</summary>
    void Lie(float k)
    {
        Vector3 pivot = new(0f, _leg * 0.9f, 0f);
        var q = About(Vector3.UnitX, 78f * k);
        Vector3 down = new(0f, -_leg * 0.72f * k, 0f);
        for (int i = 0; i < FoeRig.Bones; i++) { At[i] = pivot + down + Vector3.Transform(At[i] - pivot, q); Turn[i] = q * Turn[i]; }
    }

    /// <summary>The bones fall apart into a heap, or rise out of it: each piece in its own time.</summary>
    void Collapse(float k, bool falls)
    {
        var r = Rig.Rest;
        for (int i = 0; i < FoeRig.Bones; i++)
        {
            var b = (Bone)i;
            // What armour and rags hold together stays together.
            bool alone = b is Bone.Hips or Bone.Spine or Bone.Neck or Bone.Head or Bone.UpperArmL or Bone.UpperArmR or Bone.LowerArmL or Bone.LowerLegL or Bone.LowerLegR;
            float a = Frac(i * 0.61803f + _chance), c = Frac(i * 0.7548f + _chance * 3f), far = b is Bone.Hips or Bone.Spine ? 0.08f : b == Bone.Head ? 0.42f : 0.2f + 0.24f * c;
            var lies = b switch
            {
                Bone.Hips => Pose(20f, -70f, 0f), Bone.Spine or Bone.Chest => Pose(30f, 84f, 12f), Bone.Head => Pose(a * 360f, 24f, 70f),
                Bone.UpperLegL or Bone.UpperLegR => Pose(a * 60f, -60f, 0f), _ => Pose(a * 360f, 88f, 0f),
            };
            if (b == Bone.HandR && Rig.Weapon != null) lies = Flat(a * 90f - 45f);
            // The top of the pile comes down last, and gets up last.
            float late = falls ? 0.25f * a + 0.1f * r[i].Y / Rig.Tall : 0.55f * r[i].Y / Rig.Tall;
            float t = falls ? Math.Clamp((k - late) / (1f - late), 0f, 1f) : 1f - Math.Clamp((1f - k - late * 0.8f) / 0.45f, 0f, 1f);
            t = falls ? t * t : Smooth(t);
            if (alone)
            {
                Vector3 to = new(Sin(a * 6.28f) * far, 0.07f + (b is Bone.Head or Bone.Spine ? 0.05f : 0.03f * c), Cos(a * 6.28f) * far);
                At[i] = Vector3.Lerp(At[i], to, t);
            }
            else
            {
                int p = Rig.Parent[i];
                At[i] = At[p] + Vector3.Transform(r[i] - r[p], Turn[p]);
            }
            Turn[i] = Quaternion.Slerp(Turn[i], lies, t);
        }
    }

    // ------------------------------------------------------------------ tools

    void Follow(Bone b)
    {
        int i = (int)b, p = Rig.Parent[i];
        At[i] = At[p] + Vector3.Transform(Rig.Rest[i] - Rig.Rest[p], Turn[p]);
    }

    void Limb(int upper, Vector3 to, Quaternion end, Vector3 pole, Vector3 restPole) => Limbs.Reach(At, Turn, Rig.Rest, upper, to, end, pole, restPole);
    static Quaternion Turned(Vector3 a, Vector3 u, Vector3 to, Vector3 toUp) => Limbs.Turned(a, u, to, toUp);
    static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * Rad);
    /// <summary>Turned to the right, bent forward, tipped to the right side (degrees).</summary>
    static Quaternion Pose(float yaw, float forward, float side) => About(Vector3.UnitY, yaw) * About(Vector3.UnitX, forward) * About(Vector3.UnitZ, -side);
    static float Frac(float v) => v - Floor(v);
    static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
    static float Ease(float v, float to, float rate, float dt) => v + (to - v) * (1f - Exp(-rate * dt));
    static float Toward(float v, float to, float step) => Abs(to - v) <= step ? to : v + Sign(to - v) * step;

    static void Play(Beat[] b, float t, out Hold hold)
    {
        int i = 0;
        while (i < b.Length - 2 && t >= b[i + 1].At) i++;
        ref readonly var x = ref b[i]; ref readonly var y = ref b[i + 1];
        float k = Math.Clamp((t - x.At) / (y.At - x.At), 0f, 1f);
        hold = Hold.Mix(in x.Hold, in y.Hold, y.At == 0f ? k * k : Smooth(k)); // a blow gathers speed until it lands
    }
}
