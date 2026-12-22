using System.Numerics;
using Sapien.Combat;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>What the camera has to know of the player it follows, each drawn frame.</summary>
struct Followed
{
    /// <summary>The feet as drawn on this frame.</summary>
    public Vector3 Feet;
    public MotorState Motor;
    public float RunSpeed;
    public int Tick;
    public bool Aim, Fire;
}

/// <summary>
/// The camera behind the player: the mouse always steers it, the wheel zooms, aiming pulls it in over the right shoulder. The shooter
/// style glides the same camera to the eyes and keeps the crosshair on what it was on. <see cref="Turn"/> comes before the ticks of a
/// frame, so moving is never a frame behind the mouse; <see cref="Follow"/> after them.
/// </summary>
sealed class PlayerCamera(ISolids solids)
{
    // ---- as coran had them in the game so far
    public float PivotHeight = 1.6f;
    public float Distance = 4.6f, MinDistance = 1.8f, MaxDistance = 9f, ZoomStep = 0.8f, ZoomSharpness = 12f;
    public float Shoulder = 0.35f, AimDistance = 1.9f, AimShoulder = 0.65f, AimDrop = 0.05f, AimSpeed = 9f;
    public float Fov = 62f, SprintFov = 70f, AimFov = 48f, FovSharpness = 8f;
    /// <summary>Degrees the picture rolls away from a wall one runs along.</summary>
    public float WallRoll = 10f, WallRollSharpness = 8f;
    public float EyeHeight = 1.68f, SlideDrop = 0.62f, StyleTime = 0.075f, ShooterFov = 66f, ShooterAimFov = 48f, ShooterSprintFov = 4f;
    /// <summary>Degrees the head leans in a slide.</summary>
    public float SlideLean = 5f;
    public float VerticalTime = 0.09f, HorizontalSharpness = 40f, Radius = 0.22f, RecoverSharpness = 6f;
    /// <summary>Third person, first person.</summary>
    public float LowPitch = -35f, HighPitch = 72f, ShooterPitch = 85f;

    float _yaw, _pitch = 14f, _zoomTo = 4.6f, _zoom = 4.6f, _back = 4.6f, _pivotSpeed, _roll, _fov = 62f, _style, _styleSpeed, _styleSeen, _slid, _dip, _dipSpeed, _lean, _since;
    Vector3 _pivot;
    ViewKick _kick;
    ViewWeight _weight;
    bool _placed;

    public bool Shooter;
    /// <summary>Firing pulls the camera in as aiming does; not while shots go to a locked target.</summary>
    public bool FirePullsIn = true;
    /// <summary>Seconds the held weapon takes to the eye.</summary>
    public float AimSeconds = 0.2f;
    public float AimBlend { get; private set; }
    /// <summary>A wall behind pushed the camera so close that the player's own back would fill the picture: draw the body's shadow alone.</summary>
    public bool TooClose { get; private set; }
    /// <summary>Metres behind the shoulder at which the body goes and comes back; apart, so that it does not flicker between the two.</summary>
    public float BodyGoes = 0.75f, BodyComes = 0.95f;
    /// <summary>0 behind the player, 1 at the eyes.</summary>
    public float FirstPerson => _style;

    /// <summary>Where the view points, recoil included: also where shots go.</summary>
    public float Yaw => Maths.Repeat(_yaw + _kick.Yaw, 360f);
    public float Pitch => Maths.Clamp(_pitch + _kick.Pitch, -89f, 89f);
    public Vector3 At { get; private set; }
    public Vector3 Ahead { get; private set; } = Vector3.UnitZ;
    public Vector3 Up { get; private set; } = Vector3.UnitY;
    public float FovNow => _fov + _weight.Widen;
    public float Near => _style > 0 ? 0.01f : 0.1f;

    public void Look(float yaw, float pitch) => (_yaw, _pitch) = (Maths.Repeat(yaw, 360f), pitch);
    /// <summary>A shot pushes the view: degrees up and right.</summary>
    public void Kick(float up, float right) => _kick.Add(-up, right);
    /// <summary>The weight of a shot in the picture alone; the aim stays.</summary>
    public void Punch(float tip, float widen) => _weight.Add(tip, widen);

    /// <param name="right">Degrees the mouse asks for.</param>
    public void Turn(float right, float down, float zoom, float dt)
    {
        float eyeAim = MathF.Tan(ShooterAimFov * 0.5f * Maths.ToRadians) / MathF.Tan(ShooterFov * 0.5f * Maths.ToRadians);
        float slow = Maths.Lerp(1f, Maths.Lerp(0.6f, eyeAim, _style), AimBlend);     // finer when aiming, by as much as the picture is magnified
        _yaw = Maths.Repeat(_yaw + right * slow, 360f);
        _pitch += down * slow;
        if (zoom != 0f && !Shooter) _zoomTo = Maths.Clamp(_zoomTo - zoom * ZoomStep, MinDistance, MaxDistance);
        _pitch = Maths.Clamp(_pitch, Maths.Lerp(LowPitch, -ShooterPitch, _style), Maths.Lerp(HighPitch, ShooterPitch, _style));
        Recoil(dt);
    }

    /// <summary>The body comes down: the view gives way and comes back up, more the harder it lands. The aim stays.</summary>
    /// <param name="speed">Metres a second downwards.</param>
    public void Land(float speed)
    {
        float hard = Maths.Clamp01((speed - 2.5f) / 14f);
        if (hard <= 0f) return;
        _dipSpeed -= Maths.Lerp(0.5f, 4.2f, hard);
        _weight.Add(Maths.Lerp(0.15f, 1.6f, hard) * (_since < 0f ? -1f : 1f), -2.5f * hard);
        _since = -MathF.CopySign(1f, _since);     // to the other side next time
    }

    /// <summary>Lets the push of shots go on for this long. Once a picture by itself; once more for a shot in this picture, so that the view answers in it.</summary>
    public void Recoil(float dt) { _kick.Step(dt); _weight.Step(dt); }

    static float Ease(float sharpness, float dt) => 1f - MathF.Exp(-sharpness * dt);

    /// <summary>A spring without overshoot (Game Programming Gems 4, 1.10), as the game has always used it.</summary>
    static float Damp(float now, float to, ref float speed, float time, float dt)
    {
        if (dt <= 0f) return now;
        float omega = 2f / MathF.Max(0.0001f, time), x = omega * dt, exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float off = now - to, temp = (speed + omega * off) * dt;
        speed = (speed - omega * temp) * exp;
        float next = to + (off + temp) * exp;
        if (to - now > 0f == next > to) { next = to; speed = 0f; }
        return next;
    }

    public void Follow(in Followed p, float dt)
    {
        bool aiming = Shooter ? p.Aim : p.Aim || FirePullsIn && p.Fire;
        if (!_placed)
        {
            _placed = true;
            _style = _styleSeen = Shooter ? 1f : 0f;
            _pivot = p.Feet + Vector3.UnitY * PivotHeight;
        }
        _style = Damp(_style, Shooter ? 1f : 0f, ref _styleSpeed, StyleTime, dt);
        if (MathF.Abs(_style - (Shooter ? 1f : 0f)) < 0.0005f) _style = Shooter ? 1f : 0f;
        AimBlend = Maths.MoveTowards(AimBlend, aiming ? 1f : 0f, Maths.Lerp(AimSpeed, 1f / MathF.Max(0.05f, AimSeconds), _style) * dt);
        float a = AimBlend * AimBlend * (3f - 2f * AimBlend);

        // tight sideways, softer up and down, so jumps and stairs do not jerk the view
        var goal = p.Feet + Vector3.UnitY * (PivotHeight - AimDrop * a);
        float h = Ease(HorizontalSharpness, dt);
        _pivot = new(Maths.Lerp(_pivot.X, goal.X, h), Damp(_pivot.Y, goal.Y, ref _pivotSpeed, VerticalTime, dt), Maths.Lerp(_pivot.Z, goal.Z, h));
        _zoom = Maths.Lerp(_zoom, _zoomTo, Ease(ZoomSharpness, dt));

        var ahead = Maths.Look(Yaw, Pitch);
        var right = Maths.Turn(Yaw, Vector3.UnitX);
        // out to the shoulder, then back; both stop at walls
        float aside = Maths.Lerp(Shoulder, AimShoulder, a), want = Maths.Lerp(_zoom, AimDistance, a);
        if (solids.Cast(_pivot, _pivot, Radius, right, aside, out var wall)) aside = MathF.Max(0f, wall.Far - 0.02f);
        var shoulder = _pivot + right * aside;
        if (solids.Cast(shoulder, shoulder, Radius, -ahead, want, out wall)) want = MathF.Max(0.2f, wall.Far - 0.02f);
        _back = want < _back ? want : Maths.Lerp(_back, want, Ease(RecoverSharpness, dt));      // in at once, out with ease
        TooClose = _back < (TooClose ? BodyComes : BodyGoes);
        var at = shoulder - ahead * _back;

        if (_style > 0f || _styleSeen > 0f)
        {
            // the eyes sit exactly on the player: any lag sideways would swim against the weapon
            _slid = Maths.Lerp(_slid, p.Motor.IsSliding(p.Tick) ? 1f : 0f, Ease(22f, dt));
            float knees = Damp(_dip, 0f, ref _dipSpeed, 0.11f, dt);
            _dip = Maths.Clamp(knees, -0.34f, 0f);
            var eye = new Vector3(p.Feet.X, _dip + _pivot.Y + (EyeHeight - PivotHeight) + AimDrop * a - SlideDrop * _slid, p.Feet.Z);
            var before = Vector3.Lerp(at, eye, _styleSeen);
            at = Vector3.Lerp(at, eye, _style);
            if (_styleSeen != _style) KeepCrosshair(before, at);
            _styleSeen = _style;
            ahead = Maths.Look(Yaw, Pitch);
            right = Maths.Turn(Yaw, Vector3.UnitX);
        }

        var side = new Vector3(p.Motor.WallNormal.X, 0f, p.Motor.WallNormal.Y);
        _roll = Maths.Lerp(_roll, p.Motor.OnWall ? -Vector3.Dot(side, right) * WallRoll : 0f, Ease(WallRollSharpness, dt));
        // sliding, the head hangs to the side the body slides to, or a little left going straight on
        bool slides = p.Motor.IsSliding(p.Tick);
        float across = Vector3.Dot(new Vector3(p.Motor.Velocity.X, 0f, p.Motor.Velocity.Z), right);
        _lean = Maths.Lerp(_lean, slides ? SlideLean * Maths.Clamp(across / 5f - 0.55f, -1f, 1f) * _style : 0f, Ease(slides ? 14f : 9f, dt));
        float tip = (_roll + _lean + _weight.Tip) * Maths.ToRadians;
        // turning anticlockwise about the view, as the picture has always leaned
        Up = Vector3.Cross(ahead, right) * MathF.Cos(tip) - right * MathF.Sin(tip);
        (At, Ahead) = (at, ahead);

        var v = p.Motor.Velocity;
        float wide = Fov;
        if (p.Motor.Sprinting && MathF.Sqrt(v.X * v.X + v.Z * v.Z) > p.RunSpeed + 0.5f) wide = SprintFov;
        if (slides) wide = MathF.Max(wide, SprintFov + 2f);
        if (p.Motor.IsDashing(p.Tick)) wide = SprintFov + 4f;
        float eyes = ShooterFov + (wide > Fov ? ShooterSprintFov : 0f);
        wide = Maths.Lerp(Maths.Lerp(wide, AimFov, a), Maths.Lerp(eyes, ShooterAimFov, a), _style);
        _fov = Maths.Lerp(_fov, wide, Ease(Maths.Lerp(FovSharpness, 30f, _style), dt));
    }

    /// <summary>The camera moved between the two styles: turn the view so that whatever the crosshair was on stays under it.</summary>
    void KeepCrosshair(Vector3 from, Vector3 to)
    {
        if (Vector3.DistanceSquared(from, to) < 1e-8f) return;
        var way = Maths.Look(Yaw, Pitch);
        float past = MathF.Max(0f, Vector3.Dot(_pivot - from, way)) + 0.6f, far = 60f;
        if (solids.Ray(from + way * past, way, far, out var hit)) far = hit.Far;
        var aim = Maths.Unit(from + way * (past + far) - to);
        _yaw = Maths.Repeat(MathF.Atan2(aim.X, aim.Z) * Maths.ToDegrees - _kick.Yaw, 360f);
        _pitch = -MathF.Asin(Maths.Clamp(aim.Y, -1f, 1f)) * Maths.ToDegrees - _kick.Pitch;
    }
}
