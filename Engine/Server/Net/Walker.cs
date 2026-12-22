using System.Numerics;
using Sapien.Combat;

namespace Sapien.Online;

/// <summary>A creature on two legs that walks where it wants, is thrown, held and slowed, falls, and stands up again where it began. What it wants is up to whoever derives from it.</summary>
public abstract class Walker : IMind
{
    protected const float Hz = 60f;
    protected readonly Vector3 Home;
    readonly int _restTicks;
    public readonly Body Body;
    public Vector3 Velocity;
    public bool Grounded = true;
    /// <summary>It does not stand up again.</summary>
    public bool Stays;
    protected int Now;
    int _held, _slowUntil, _died;
    float _slow = 1f;

    protected Walker(Fight fight, Vector3 home, int health, float restSeconds)
    {
        (Home, _restTicks) = (home, (int)(restSeconds * Hz));
        Body = fight.AddCreature(home, 0f, health, this);
        Body.Spot = default;
    }

    public bool Held => Now < _held;
    public void Slow(float fraction, float seconds) => (_slow, _slowUntil) = (1f - fraction, Now + (int)(seconds * Hz));
    public void Pin(float seconds) => _held = Now + (int)(seconds * Hz);
    public void Shove(Vector3 v) { Velocity += v; Grounded = false; }
    public virtual void Break(int points) { }
    public virtual void Blind(float seconds) { }

    /// <summary>Once a tick while it stands on the ground: metres a second along it.</summary>
    protected abstract Vector3 Want();
    /// <summary>It stands again, as new.</summary>
    protected virtual void Rose() { }

    public void Step(int tick, ISolids solids)
    {
        Now = tick;
        if (Body.Dead)
        {
            if (_died == 0) _died = tick;
            Velocity = default;
            Body.WindingUp = false;
            if (Stays || tick < _died + _restTicks) return;
            (_died, Body.Health, Body.Place, Grounded, Body.Twist) = (0, Body.MaxHealth, Home, true, default);
            Rose();
        }
        var want = Want();
        if (Grounded)
        {
            Velocity = Held ? default : want * (tick < _slowUntil ? _slow : 1f);
            if (Velocity.LengthSquared() > 0.01f) Body.Yaw = MathF.Atan2(Velocity.X, Velocity.Z) * Maths.ToDegrees;
        }
        else Velocity.Y -= 20f / Hz;
        var step = Velocity / Hz;
        var middle = Body.Place + Vector3.UnitY;
        float length = step.Length();
        if (length > 1e-5f && solids.Cast(middle, middle, 0.35f, step / length, length, out var wall)) step = step / length * MathF.Max(0f, wall.Far - 0.01f);
        Body.Place += step;
        if (solids.Ray(Body.Place + Vector3.UnitY, -Vector3.UnitY, Grounded ? 2f : 1.02f, out var floor)) { if (Grounded || Velocity.Y < 0f) (Body.Place, Grounded) = (floor.Point, true); }
        else Grounded = false;
    }
}
