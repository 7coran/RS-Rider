using System.Numerics;

namespace Sapien.Interface;

[Flags]
public enum PadButtons { None = 0, A = 1, B = 2, X = 4, Y = 8, Up = 16, Right = 32, Down = 64, Left = 128, LB = 256, RB = 512, L3 = 1024, R3 = 2048, Menu = 4096, View = 8192 }

/// <summary>A controller as it is held right now. Sticks from -1 to 1, x to the right and y up; triggers 0 to 1.</summary>
public struct PadState
{
    public Vector2 Walk, Look;
    public float Aim, Fire;
    public PadButtons Buttons;
}

/// <summary>What a button stands for. The game knows which key does the same.</summary>
public enum PadKey : byte { Jump, Dash, Sprint, Use, Load, Swap, Lock, Style, Bags, Book, Map, People, Person, No, Tend, Lantern, Menu, Before, Next, Keep, Turn, Tab, Shift, Ctrl }

/// <summary>Where the player is, as far as buttons care.</summary>
public struct PadPlace
{
    /// <summary>A window is open; a dungeon run; an invitation waits; a list of things to do with somebody is open.</summary>
    public bool Window, Inside, Asked, Choices;
    /// <summary>0 to 1: how close to the crosshair somebody to hit is. The view turns more slowly there.</summary>
    public float OnFoe;
    /// <summary>The pointer is over something that can be pressed.</summary>
    public bool Hot;
    /// <summary>Everything that can be pressed, for the cross to go to; in the same units as the pointer.</summary>
    public IReadOnlyList<Vector2> Spots;
    public float Speed;
    public bool InvertLook;
}

/// <summary>
/// Turns a controller into what keys and mouse would have done, so every screen and skill works with it. In the world: left stick walks, right
/// stick looks, triggers aim and strike, and holding LB, RB or both turns the eight buttons under the thumbs into skills. In a window the left
/// stick moves a pointer that slows down over what can be pressed, and the cross jumps from one thing to the next.
/// </summary>
public sealed class PadReader
{
    /// <summary>Degrees a second at full tilt, to the side and up.</summary>
    const float TurnFast = 260f, TiltFast = 170f;
    /// <summary>Heights of the picture a second.</summary>
    const float PointFast = 1.15f;
    const float Dead = 0.14f, Full = 0.97f, Half = 0.4f, HoldFor = 0.35f;
    static readonly PadButtons[] Eight = [PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y, PadButtons.Up, PadButtons.Right, PadButtons.Down, PadButtons.Left];

    PadButtons _was, _skills;
    readonly int[] _skillOf = new int[8];
    bool _fire, _aim, _window, _sprint, _viewLong;
    float _view, _turning;

    /// <summary>Keys held and those that went down now, a bit for each <see cref="PadKey"/>; places on the skill bar likewise.</summary>
    public uint Held { get; private set; }
    public uint Went { get; private set; }
    public uint SkillsHeld { get; private set; }
    public uint SkillsWent { get; private set; }
    /// <summary>Digit from 1 that answers a list, or 0.</summary>
    public int Digit { get; private set; }
    public Vector2 Walk { get; private set; }
    /// <summary>Degrees to the right and down in this frame.</summary>
    public Vector2 Look { get; private set; }
    /// <summary>The pointer, 0,0 top left to 1,1 bottom right, and whether the stick or the cross moved it.</summary>
    public Vector2 Point = new(0.5f);
    public bool Pointed { get; private set; }
    public float Wheel { get; private set; }
    public bool Fire { get; private set; }
    public bool FireWent { get; private set; }
    public bool FireLet { get; private set; }
    public bool Aim { get; private set; }
    public bool AimWent { get; private set; }
    /// <summary>First place of the eight that LB and RB reach now, or -1.</summary>
    public int Reach { get; private set; } = -1;
    /// <summary>Anything at all was moved or pressed.</summary>
    public bool Touched { get; private set; }

    /// <summary>Round dead zone, then slow near the middle: small corrections stay small.</summary>
    static Vector2 Tilt(Vector2 v, float curve)
    {
        float far = v.Length();
        if (far <= Dead) return default;
        float part = Math.Clamp((far - Dead) / (Full - Dead), 0f, 1f);
        return v / far * MathF.Pow(part, curve);
    }

    public void Step(in PadState now, in PadPlace at, float wide, float dt)
    {
        PadButtons down = now.Buttons, went = down & ~_was;
        bool fire = now.Fire > (_fire ? Half - 0.1f : Half), aim = now.Aim > (_aim ? Half - 0.1f : Half);
        uint before = Held, skills = SkillsHeld;
        (Held, SkillsHeld, Digit, Look, Wheel, Pointed, Reach) = (0, 0, 0, default, 0f, false, -1);
        Walk = Tilt(now.Walk, 1.2f);
        var look = Tilt(now.Look, 1.8f);
        Touched = down != 0 || fire || aim || Walk != default || look != default;
        // what was held when a window opened or closed means nothing on the other side
        if (_window != at.Window) { (_window, _skills, _sprint, _stale) = (at.Window, 0, false, down); _staleFire = fire; _staleAim = aim; }
        _stale &= down; _staleFire &= fire; _staleAim &= aim;
        PadButtons real = down & ~_stale;
        went &= ~_stale;
        bool Is(PadButtons b) => (real & b) != 0;
        void Key(PadKey k, bool on) { if (on) Held |= 1u << (int)k; }
        bool strike, sight;

        if (at.Window)
        {
            (strike, sight) = (Is(PadButtons.A), Is(PadButtons.X));
            Move(in at, went, wide, dt);
            Key(PadKey.Menu, Is(PadButtons.B) || Is(PadButtons.Menu)); Key(PadKey.Before, Is(PadButtons.LB)); Key(PadKey.Next, Is(PadButtons.RB)); Key(PadKey.Keep, Is(PadButtons.Y));
            Key(PadKey.Turn, Is(PadButtons.L3)); Key(PadKey.Tab, Is(PadButtons.R3)); Key(PadKey.Map, Is(PadButtons.View));
            Key(PadKey.Shift, aim && !_staleAim); Key(PadKey.Ctrl, fire && !_staleFire);
            if (MathF.Abs(look.Y) > 0f) Wheel = look.Y * dt * 14f;
            Walk = default;
        }
        else
        {
            (strike, sight) = (fire && !_staleFire, aim && !_staleAim);
            // the longer the stick lies at its edge the faster the view turns; near somebody to hit it slows down
            _turning = look.Length() > 0.92f ? MathF.Min(1f, _turning + dt * 2.2f) : 0f;
            float speed = (0.62f + 0.38f * _turning) * (sight ? 0.45f : 1f) * (1f - 0.45f * Math.Clamp(at.OnFoe, 0f, 1f)) * at.Speed * dt;
            Look = new(look.X * TurnFast * speed, (at.InvertLook ? look.Y : -look.Y) * TiltFast * speed);

            bool lb = Is(PadButtons.LB), rb = Is(PadButtons.RB);
            if (lb || rb) Reach = lb && rb ? 17 : rb ? 9 : 1;
            for (int i = 0; i < 8; i++)
            {
                if ((went & Eight[i]) != 0 && Reach > 0) { _skills |= Eight[i]; _skillOf[i] = Reach + i; }
                if (!Is(Eight[i])) _skills &= ~Eight[i];
                // it stays that skill until it is let go, also when LB goes first
                else if ((_skills & Eight[i]) != 0 && _skillOf[i] < 24) SkillsHeld |= 1u << _skillOf[i];
            }
            bool Free(PadButtons b) => Is(b) && (_skills & b) == 0;
            if (at.Choices)
            {
                ReadOnlySpan<PadButtons> digits = [PadButtons.Up, PadButtons.Right, PadButtons.Down, PadButtons.Left, PadButtons.Y, PadButtons.B, PadButtons.A, PadButtons.X];
                for (int i = 0; i < 8; i++) if ((went & digits[i]) != 0 && Free(digits[i])) Digit = i + 1;
            }
            else
            {
                Key(PadKey.Jump, Free(PadButtons.A)); Key(PadKey.Dash, Free(PadButtons.B)); Key(PadKey.Use, Free(PadButtons.X)); Key(PadKey.Load, Free(PadButtons.X)); Key(PadKey.Swap, Free(PadButtons.Y));
                Key(PadKey.Bags, Free(PadButtons.Up)); Key(PadKey.Person, Free(PadButtons.Left));
                Key(at.Asked ? PadKey.No : at.Inside ? PadKey.Lantern : PadKey.People, Free(PadButtons.Right));
                Key(at.Inside ? PadKey.Tend : PadKey.Book, Free(PadButtons.Down));
            }
            if (Is(PadButtons.L3) && (went & PadButtons.L3) != 0) _sprint = !_sprint;
            if (Walk.Length() < 0.5f) _sprint = false;
            Key(PadKey.Sprint, _sprint);
            Key(PadKey.Lock, Is(PadButtons.R3)); Key(PadKey.Menu, Is(PadButtons.Menu));
            // View: the map when tapped, the other pair of eyes when held
            bool view = Is(PadButtons.View);
            if (view) { _view += dt; if (_view >= HoldFor) { _viewLong = true; Key(PadKey.Style, true); } }
            else { if (_view > 0f && !_viewLong) Key(PadKey.Map, true); (_view, _viewLong) = (0f, false); }
        }

        FireWent = strike && !Fire; FireLet = !strike && Fire; Fire = strike;
        AimWent = sight && !Aim; Aim = sight;
        Went = Held & ~before;
        SkillsWent = SkillsHeld & ~skills;
        (_was, _fire, _aim) = (down, fire, aim);
    }
    PadButtons _stale;
    bool _staleFire, _staleAim;

    void Move(in PadPlace at, PadButtons went, float wide, float dt)
    {
        if (Walk != default)
        {
            float speed = PointFast * (at.Hot ? 0.45f : 1f) * dt;
            Point = Vector2.Clamp(Point + new Vector2(Walk.X * speed / wide, -Walk.Y * speed), Vector2.Zero, Vector2.One);
            Pointed = true;
        }
        Vector2 way = (went & PadButtons.Right) != 0 ? new(1, 0) : (went & PadButtons.Left) != 0 ? new(-1, 0) : (went & PadButtons.Down) != 0 ? new(0, 1) : (went & PadButtons.Up) != 0 ? new(0, -1) : default;
        if (way == default || at.Spots == null) return;
        float best = float.PositiveInfinity;
        Vector2 to = Point;
        foreach (var s in at.Spots)
        {
            var d = (s - Point) * new Vector2(wide, 1f);
            float along = Vector2.Dot(d, way), aside = MathF.Abs(d.X * way.Y) + MathF.Abs(d.Y * way.X);
            if (along < 0.008f || aside > along * 2.5f + 0.01f) continue;
            float cost = along + aside * 2.2f;
            if (cost < best) (best, to) = (cost, s);
        }
        (Point, Pointed) = (to, true);
    }
}
