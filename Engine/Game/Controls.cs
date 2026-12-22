using System.Numerics;
using Sapien.Engine;
using Sapien.Net;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>What the player wants right now, from the keys or from a script.</summary>
struct Wish
{
    public Vector2 Move;
    /// <summary>Degrees to the right and down, and notches of the wheel.</summary>
    public float Right, Down, Zoom;
    public bool Sprint, Jump, Dash, Aim, Fire, Swap, Reload, Interact, Style, Lock;
    /// <summary>Held skill keys, bit i = place i on the bar.</summary>
    public uint Keys;
}

/// <summary>
/// Turns wishes into one input a tick. A press shorter than a tick is kept until a tick has taken it, so nothing is lost however
/// fast or slow the pictures come.
/// </summary>
sealed class Controls
{
    /// <summary>Degrees a count of the mouse turns.</summary>
    public float Sensitivity = 0.12f;
    public bool AutoHop = true;
    public bool Shooter;
    public ushort Target;
    /// <summary>Something can be used from here: E uses it and is no skill key.</summary>
    public bool CanUse;
    /// <summary>What lies here can be taken up at once: the key that changes weapons does that and changes none.</summary>
    public bool CanTakeUp;
    bool _tookUp;
    /// <summary>Asked once a picture: that key went down.</summary>
    public bool TakesUp()
    {
        if (!Now.Swap) _tookUp = false;
        if (!CanTakeUp || !_swap || _tookUp) return false;
        _swap = false;
        return _tookUp = true;
    }
    /// <summary>A window is open: only walking is left. While something is typed, not even that.</summary>
    public bool Away, Typing;
    /// <summary>The number keys answer something on the picture and are no skill keys, until they are let go.</summary>
    public bool Numbers;
    bool _numbers;
    bool _wasAway;
    public Wish Now;
    Wish _before;
    uint _pressed;
    bool _jump, _dash, _fire, _swap, _reload, _use;

    /// <summary>The keys of the bar's places.</summary>
    public readonly Keys Keys = new();
    /// <summary>The player's own mouse speed, and up for down.</summary>
    public float MouseFactor = 1f;
    public bool InvertLook;

    // a controller: how far the stick is pushed, degrees the view turns, places on the bar that are held or went down (OwnPad)
    public Vector2 PadMove, PadLook;
    public uint PadSkills, PadPressed;
    public bool PadKeys;

    public void Read(Window w)
    {
        uint pad = PadPressed;
        PadPressed = 0;
        float On(SDL.SDL_Scancode k) => w.Down.Contains(k) ? 1 : 0;
        bool Is(SDL.SDL_Scancode k) => w.Down.Contains(k);
        if (Typing) { Take(default); return; }
        if (Away)
        {
            Take(new() { Move = new(On(SDL_SCANCODE_D) - On(SDL_SCANCODE_A), On(SDL_SCANCODE_W) - On(SDL_SCANCODE_S)), Sprint = Is(SDL_SCANCODE_LSHIFT), Jump = Is(SDL_SCANCODE_SPACE) });
            _wasAway = true;
            return;
        }
        // the click that closed a window is no shot
        if (_wasAway && (w.Fire || w.Aim || w.FirePressed)) { Take(new() { Move = Now.Move, Sprint = Now.Sprint }); return; }
        _wasAway = false;
        var wish = new Wish
        {
            Move = new(On(SDL_SCANCODE_D) - On(SDL_SCANCODE_A), On(SDL_SCANCODE_W) - On(SDL_SCANCODE_S)), Right = w.LookX * Sensitivity * MouseFactor, Down = w.LookY * Sensitivity * (InvertLook ? -MouseFactor : MouseFactor), Zoom = w.Wheel,
            Sprint = Is(SDL_SCANCODE_LSHIFT), Jump = Is(SDL_SCANCODE_SPACE), Dash = Is(SDL_SCANCODE_LCTRL), Aim = w.Aim, Fire = w.Fire, Swap = Is(SDL_SCANCODE_X), Reload = Is(SDL_SCANCODE_R),
            Style = Is(SDL_SCANCODE_Y), Interact = Is(SDL_SCANCODE_E), Lock = Is(SDL_SCANCODE_TAB) || w.MiddlePressed,
        };
        if (PadKeys)
        {
            // the buttons that are keys here belong to jumping and the like; skills come by their place
            (wish.Move, wish.Right, wish.Down, wish.Keys) = (PadMove, PadLook.X, PadLook.Y, PadSkills);
            Take(wish);
            _pressed |= pad;
            if (w.FirePressed) { _fire = true; _pressed |= 1; }
            _jump |= w.Pressed.Contains(SDL_SCANCODE_SPACE);
            _dash |= w.Pressed.Contains(SDL_SCANCODE_LCTRL);
            return;
        }
        bool digit = false;
        for (var k = SDL_SCANCODE_1; k <= SDL_SCANCODE_0; k++) digit |= Is(k);
        _numbers = Numbers || _numbers && digit;
        bool Skill(int place) => !(_numbers && Keys[place] is >= SDL_SCANCODE_1 and <= SDL_SCANCODE_0);
        for (int i = 1; i < Keys.Places; i++) if (Is(Keys[i]) && Skill(i)) wish.Keys |= 1u << i;
        if (w.Pressed.Contains(SDL_SCANCODE_H)) AutoHop = !AutoHop;
        Take(wish);
        // pressed and let go again between two pictures
        if (w.FirePressed) { _fire = true; _pressed |= 1; }
        _jump |= w.Pressed.Contains(SDL_SCANCODE_SPACE);
        _dash |= w.Pressed.Contains(SDL_SCANCODE_LCTRL);
        for (int i = 1; i < Keys.Places; i++) if (w.Pressed.Contains(Keys[i]) && Skill(i)) _pressed |= 1u << i;
    }

    /// <summary>Another picture's worth of wishes. True once for a press of the style key or of the lock.</summary>
    public void Take(in Wish wish)
    {
        _before = Now;
        Now = wish;
        if (wish.Fire) Now.Keys |= 1;
        _pressed |= Now.Keys & ~_before.Keys;
        _jump |= wish.Jump && !_before.Jump;
        _dash |= wish.Dash && !_before.Dash;
        _fire |= wish.Fire && !_before.Fire;
        _swap |= wish.Swap && !_before.Swap;
        _reload |= wish.Reload && !_before.Reload;
        _use |= wish.Interact && !_before.Interact;
        if (StylePressed) Shooter = !Shooter;
    }

    /// <summary>A press that no tick has taken yet.</summary>
    public bool Waiting => _jump || _dash || _fire || _swap || _reload || _use || _pressed != 0;
    /// <summary>The skill keys that are down, or were pressed since the last tick.</summary>
    public uint Asked => Now.Keys | _pressed;
    public bool StylePressed => Now.Style && !_before.Style;
    public bool LockPressed => Now.Lock && !_before.Lock;

    /// <param name="take">False to look only: the presses stay for the next tick.</param>
    /// <param name="holdsGun">R loads a gun and is a skill key otherwise; the first key is the trigger.</param>
    public PlayerInput Input(float yaw, float pitch, Vector3 eye, double shown, bool holdsGun, bool take)
    {
        var i = new PlayerInput { Target = Target };
        i.SetMove(Now.Move); i.SetYaw(yaw); i.SetPitch(pitch); i.SetAimOrigin(eye);
        int tick = Math.Max(0, (int)Math.Ceiling(shown));
        i.InterpolationTick = (uint)tick;
        i.SetInterpolationFraction((float)(shown - (tick - 1)));
        void Hold(uint button, bool on) { if (on) i.Held |= button; }
        Hold(Buttons.Sprint, Now.Sprint); Hold(Buttons.Aim, Now.Aim); Hold(Buttons.Fire, Now.Fire); Hold(Buttons.Jump, Now.Jump); Hold(Buttons.AutoHop, AutoHop);
        Hold(Buttons.Swap, (Now.Swap || _swap) && !_tookUp); Hold(Buttons.Interact, Now.Interact); Hold(Buttons.Shooter, Shooter); Hold(Buttons.Reload, holdsGun && (Now.Reload || _reload));
        i.Hotbar = Now.Keys | _pressed;
        if (holdsGun) i.Hotbar &= ~(1u | Keys.Load);
        if (CanUse) { i.Hotbar &= ~Keys.Use; if (_use) i.Interact.Set(); } else i.Held &= ~Buttons.Interact;
        if (_jump) i.Jump.Set();
        if (_dash) i.Dash.Set();
        if (_fire) i.Fire.Set();
        if (take) (_jump, _dash, _fire, _swap, _reload, _use, _pressed) = (false, false, false, false, false, false, 0);
        return i;
    }
}
