using SDL;
using Sapien.Interface;
using static SDL.SDL3;

namespace Sapien.Engine;

/// <summary>The controller that is plugged in, if there is one: Xbox, PlayStation and most others, by where a button lies. Needs an open <see cref="Window"/>, whose reading keeps it up to date.</summary>
sealed unsafe class Pad : IDisposable
{
    static readonly (SDL_GamepadButton, PadButtons)[] Buttons =
    [
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH, PadButtons.A), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST, PadButtons.B), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST, PadButtons.X), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH, PadButtons.Y),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP, PadButtons.Up), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT, PadButtons.Right), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN, PadButtons.Down), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT, PadButtons.Left),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, PadButtons.LB), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, PadButtons.RB), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK, PadButtons.L3), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK, PadButtons.R3),
        (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, PadButtons.Menu), (SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK, PadButtons.View),
    ];
    readonly bool _works = SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    SDL_Gamepad* _pad;

    /// <summary>False when none is plugged in.</summary>
    public bool Read(out PadState s)
    {
        s = default;
        if (!_works) return false;
        if (_pad != null && !SDL_GamepadConnected(_pad)) { SDL_CloseGamepad(_pad); _pad = null; }
        if (_pad == null)
        {
            if (!SDL_HasGamepad()) return false;
            int n;
            var all = SDL_GetGamepads(&n);
            if (all != null) { if (n > 0) _pad = SDL_OpenGamepad(all[0]); SDL_free(all); }
            if (_pad == null) return false;
        }
        foreach (var (button, its) in Buttons) if (SDL_GetGamepadButton(_pad, button)) s.Buttons |= its;
        float Axis(SDL_GamepadAxis a) => Math.Clamp(SDL_GetGamepadAxis(_pad, a) / 32767f, -1f, 1f);
        s.Walk = new(Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX), -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY));
        s.Look = new(Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX), -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY));
        (s.Aim, s.Fire) = (Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER), Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER));
        return true;
    }

    public void Dispose() { if (_pad != null) SDL_CloseGamepad(_pad); _pad = null; }
}
