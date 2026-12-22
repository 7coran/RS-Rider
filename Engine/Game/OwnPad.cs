using System.Numerics;
using SDL;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Interface;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// Lets a controller play: what <see cref="PadReader"/> makes of it is written into the window's keys and mouse, where windows, skills and
/// movement look for them anyway. Whatever was used last decides whether the picture shows keys or buttons.
/// </summary>
sealed class OwnPad(Pad pad)
{
    readonly PadReader _reader = new();
    readonly HashSet<SDL_Scancode> _held = [];
    readonly List<SDL_Scancode> _now = [];
    bool _used;

    /// <summary>First place on the bar that LB or RB reach while held, or -1.</summary>
    public int Reach => _used ? _reader.Reach : -1;

    static SDL_Scancode Of(PadKey k) => k switch
    {
        PadKey.Jump => SDL_SCANCODE_SPACE, PadKey.Dash => SDL_SCANCODE_LCTRL, PadKey.Sprint => SDL_SCANCODE_LSHIFT, PadKey.Use => SDL_SCANCODE_E, PadKey.Load => SDL_SCANCODE_R, PadKey.Swap => SDL_SCANCODE_X, PadKey.Lock => SDL_SCANCODE_TAB,
        PadKey.Style => SDL_SCANCODE_Y, PadKey.Bags => SDL_SCANCODE_I, PadKey.Book => SDL_SCANCODE_K, PadKey.Map => SDL_SCANCODE_M, PadKey.People => SDL_SCANCODE_O, PadKey.Person => SDL_SCANCODE_J, PadKey.No => SDL_SCANCODE_BACKSPACE,
        PadKey.Tend => SDL_SCANCODE_B, PadKey.Lantern => SDL_SCANCODE_L, PadKey.Menu => SDL_SCANCODE_ESCAPE, PadKey.Before => SDL_SCANCODE_Q, PadKey.Next => SDL_SCANCODE_E, PadKey.Keep => SDL_SCANCODE_F, PadKey.Turn => SDL_SCANCODE_R,
        PadKey.Tab => SDL_SCANCODE_TAB, PadKey.Shift => SDL_SCANCODE_LSHIFT, PadKey.Ctrl => SDL_SCANCODE_LCTRL, _ => SDL_SCANCODE_UNKNOWN,
    };

    /// <summary>After <see cref="Window.Read"/>, before anybody looks at the keys.</summary>
    /// <param name="view">Null before the game, where there are only screens.</param>
    public void Read(Window w, GameView? view, float dt)
    {
        var c = view?.Controls;
        if (c != null) (c.PadMove, c.PadLook, c.PadSkills, c.PadKeys) = (default, default, 0, false);
        bool there = pad.Read(out var state);
        var windows = view?.Screens.Windows;
        bool window = windows == null || windows.Cover;
        // opening a window puts the pointer in the middle: that was no mouse
        if (window != _window) (_window, _point) = (window, null);
        // mouse and keys are read before anything of the pad is added to them
        if (_used && (!there || w.Pressed.Count > 0 || w.FirePressed || w.AimPressed || MathF.Abs(w.LookX) + MathF.Abs(w.LookY) > 3f || _point is { } p && Vector2.Distance(w.Point, p) > 0.012f)) Use(false, w);
        if (!there && !_used) return;
        var place = new PadPlace
        {
            Window = window, Inside = windows?.Raid is { Inside: true }, Asked = windows?.Company.Invited == true, Choices = windows?.Company.Asks == true, Hot = Interface.Touch.Hot, Spots = Interface.Touch.Spots,
            Speed = c?.MouseFactor ?? 1f, InvertLook = c?.InvertLook == true, OnFoe = view?.OnFoe ?? 0f,
        };
        _reader.Step(in state, in place, (float)Renderer.Width / Renderer.Height, dt);
        (Interface.Touch.Hot, Interface.Touch.Asked) = (false, _used && window);
        Interface.Touch.Spots.Clear();
        if (!_used && _reader.Touched) { Use(true, w); _reader.Point = w.Point; }
        if (!_used) return;

        _now.Clear();
        for (int k = 0; k <= (int)PadKey.Ctrl; k++) if ((_reader.Held >> k & 1) != 0) _now.Add(Of((PadKey)k));
        if (_reader.Digit > 0) _now.Add(SDL_SCANCODE_1 + (_reader.Digit - 1));
        foreach (var k in _now) if (_held.Add(k)) w.Pressed.Add(k);
        _held.RemoveWhere(k => !_now.Contains(k));
        w.Down.Clear();
        w.Down.UnionWith(_held);

        if (_reader.FireWent) w.FirePressed = true;
        if (_reader.FireLet) w.FireReleased = true;
        if (_reader.AimWent) w.AimPressed = true;
        (w.Fire, w.Aim) = (_reader.Fire, _reader.Aim);
        w.Wheel += _reader.Wheel;
        if (window && _reader.Pointed) w.Warp(_reader.Point); else if (window) _reader.Point = w.Point;
        _point = window ? w.Point : null;
        if (c == null) return;
        (c.PadMove, c.PadLook, c.PadSkills, c.PadKeys) = (_reader.Walk, _reader.Look, _reader.SkillsHeld, true);
        if (_reader.SkillsWent != 0) c.PadPressed |= _reader.SkillsWent;
    }
    Vector2? _point;
    bool _window;

    void Use(bool on, Window w)
    {
        _used = on;
        KeyNames.Use(on);
        if (on) return;
        foreach (var k in _held) w.Down.Remove(k);
        _held.Clear();
        _point = null;
        if (!w.FirePressed) w.Fire = false;
        if (!w.AimPressed) w.Aim = false;
    }
}
