using SDL;

namespace Rider.Game;

/// <summary>X puts the chessboard before the rider and away again, and the men make a sound on it.</summary>
sealed class ChessKeys : Extra
{
    public override IEnumerable<Shortcut> Keys => [new(SDL_Scancode.SDL_SCANCODE_X, "X", "play chess", () => S.Screen.Chess())];
    int _turn = -1;
    public override void Frame(float dt)
    {
        var c = S.Play.Chess; if (_turn != c.Turn) { if (_turn >= 0 && c is { Open: true, Last: { } last } && S.Play.Time - last.At < 1) S.Noise.Knock(c.Match.Moves.Count > 0 && c.Match.Moves[^1].San.Contains('x')); _turn = c.Turn; }
    }
    public override void Rode() => S.Play.Chess.Keep();
    public override void Close() => S.Play.Chess.Keep();
}
