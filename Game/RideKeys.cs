using SDL;

namespace Rider.Game;

/// <summary>The keys of the ride that belong to no other part.</summary>
sealed class RideKeys : Extra
{
    public override IEnumerable<Shortcut> Keys =>
    [
        new(SDL_Scancode.SDL_SCANCODE_N, "N", "what next?", () => S.Screen.Next()),
        new(SDL_Scancode.SDL_SCANCODE_G, "G", "ride, adventure", () => S.Play.Change()),
        new(SDL_Scancode.SDL_SCANCODE_V, "V", "auto-travel", () => S.Play.Travel(!S.Play.Travels), () => !S.Play.JustRiding),
        new(SDL_Scancode.SDL_SCANCODE_J, "J", "go on foot", () => S.Foot.Toggle()),
        new(SDL_Scancode.SDL_SCANCODE_J, "Shift, J", "measure me again", () => S.Foot.Again(), Shift: true),
        new(SDL_Scancode.SDL_SCANCODE_K, "K", "walk or jog", () => S.Foot.Swap()),
        new(SDL_Scancode.SDL_SCANCODE_L, "L", "steer by leaning", () => S.Foot.ToggleLean()),
        new(SDL_Scancode.SDL_SCANCODE_T, "T", "statistics", () => S.Screen.ToggleStatistics()),
    ];
}
