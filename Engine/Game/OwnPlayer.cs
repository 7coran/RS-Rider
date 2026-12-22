using System.Numerics;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>
/// This player, ahead of the server by however long the line is: every tick is played at once with the same rules the server uses,
/// and played again from the server's word when the two differ. Between ticks the next one is tried with the newest input, so the
/// body answers on the frame a key is pressed, not on the next tick. A tick may also be played up to one early, when a key went down: then the
/// body is still shown on its way there.
/// </summary>
sealed class OwnPlayer(ISolids solids, MoveScene scene)
{
    const int Kept = 256;
    readonly PlayerInput[] _inputs = new PlayerInput[Kept];
    readonly PlayerState[] _states = new PlayerState[Kept];
    readonly Bystanders[] _near = new Bystanders[Kept];
    Vector3 _off;

    public PlayerState State;
    public PlayerKit Kit;
    public int Id, Tick, Health = 100, MaxHealth = 100;
    /// <summary>How often the server did not agree, and the last time by how much.</summary>
    public int Corrections;
    public float LastCorrection;
    /// <summary>As in <see cref="BodyNews"/>.</summary>
    public byte Race;
    public bool Woman;
    /// <summary>See <see cref="OwnNews"/>.</summary>
    public float Lost;
    public int LostEnd, DownEnd;
    /// <summary>The tick of the server's newest word.</summary>
    public int Heard = -1;
    /// <summary>Feet, velocity and facing on this frame.</summary>
    public Vector3 Feet;
    public float Facing;

    public void Start(int id, int tick, in OwnNews news)
    {
        (Id, Tick, State, Kit, Race, Woman, Health, MaxHealth, Feet, _off) = (id, tick, news.State, news.Kit, news.Race, news.Woman, news.Health, news.MaxHealth, news.State.Position, default);
        _states[Math.Max(0, tick) % Kept] = _states[Math.Max(0, tick - 1) % Kept] = State;
    }

    /// <summary>One tick. <paramref name="world"/> draws what this player's own skills do.</summary>
    /// <param name="near">Who is in the way.</param>
    public PlayerEvents Step(in PlayerInput input, in Bystanders near, ISkillWorld world)
    {
        Tick++;
        var ev = new PlayerEvents();
        PlayerSim.Step(ref State, input, in Kit, Id, Tick, solids, world, true, ref ev, scene, in near);
        _inputs[Tick % Kept] = input;
        _near[Tick % Kept] = near;
        _states[Tick % Kept] = State;
        return ev;
    }

    /// <summary>The program slept and the server went on: carries on at that tick, standing where it was until the server says otherwise.</summary>
    public void Skip(int tick)
    {
        for (int t = Math.Max(Tick + 1, tick - Kept + 1); t <= tick; t++) (_inputs[t % Kept], _near[t % Kept], _states[t % Kept]) = (default, default, State);
        Tick = tick;
    }

    public void Hear(in OwnNews news)
    {
        (Race, Woman) = (news.Race, news.Woman);
        (Health, MaxHealth, Lost, LostEnd, DownEnd) = (news.Health, news.MaxHealth, news.Lost, news.LostEnd, news.DownEnd);
        Kit = news.Kit;
        Heard = news.Tick;
        if (news.Tick > Tick || news.Tick <= Tick - Kept || PlayerState.Same(in _states[news.Tick % Kept], in news.State)) return;
        var before = State.Position;
        State = _states[news.Tick % Kept] = news.State;
        var ev = new PlayerEvents();
        for (int t = news.Tick + 1; t <= Tick; t++)
        {
            PlayerSim.Step(ref State, _inputs[t % Kept], in Kit, Id, t, solids, NoSkillWorld.Instance, false, ref ev, scene, in _near[t % Kept]);
            _states[t % Kept] = State;
        }
        LastCorrection = (State.Position - before).Length();
        if (LastCorrection < 0.0005f) return;
        Corrections++;
        // small ones melt away, big ones are a teleport
        _off = LastCorrection < 3f ? _off + before - State.Position : default;
    }

    /// <param name="part">How much of the next tick has gone by, 0 to 1; below 0 while the last tick, played early, is not over yet.</param>
    /// <param name="input">What the keys say right now.</param>
    public void Show(float part, in PlayerInput input, in Bystanders near, float dt)
    {
        _off *= MathF.Exp(-14f * dt);
        if (_off.LengthSquared() < 1e-6f) _off = default;
        if (part < 0f) { Between(in _states[(Tick - 1) % Kept], in State, part + 1f); return; }
        var next = State;
        var ev = new PlayerEvents();
        PlayerSim.Step(ref next, input, in Kit, Id, Tick + 1, solids, NoSkillWorld.Instance, false, ref ev, scene, in near);
        Between(in State, in next, part);
    }

    void Between(in PlayerState a, in PlayerState b, float part)
    {
        bool jumped = Vector3.DistanceSquared(b.Position, a.Position) > 9f;
        Feet = (jumped ? a.Position : Vector3.Lerp(a.Position, b.Position, part)) + _off;
        Facing = Maths.LerpAngle(a.Motor.FacingYaw, b.Motor.FacingYaw, part);
    }
}
