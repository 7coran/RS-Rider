using System.Numerics;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Net;
using Sapien.Player;
using Sapien.Twists;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// The switchable rules (Rules/Twists) as a player meets them: a list to turn each on and off, and a word on the picture whenever one
/// did something. The list only asks: a wish rides along with the input until the server's own set, which comes with the kit, agrees.
/// </summary>
sealed class RuleList
{
    /// <summary>The edit number a wish travels under, clear of items, raids and trades. Its value: the rule's bit, and 256 for on.</summary>
    const byte Edit = 250;
    const int AskTicks = 90;
    public bool Open;
    int _row, _asked = -1, _left;
    bool _refused, _to;

    // ---------------------------------------------------------------- the server's side

    public static void Obey(Fight fight, in PlayerInput input)
    {
        if (input.EditIndex != Edit) return;
        var bit = (Twist)(1ul << (int)(input.EditValue & 63));
        foreach (var t in TwistCatalog.All) if (t.Bit == bit) fight.Twists = (input.EditValue & 256) != 0 ? fight.Twists | bit : fight.Twists & ~bit;
    }

    // ---------------------------------------------------------------- the player's side

    /// <summary>F2 shows and hides the list; the arrows choose, Enter turns.</summary>
    public void Read(Window w, Twist now)
    {
        if (w.Pressed.Contains(SDL_SCANCODE_F2)) Open = !Open;
        if (!Open) return;
        int n = TwistCatalog.All.Count;
        if (w.Pressed.Contains(SDL_SCANCODE_DOWN)) _row = (_row + 1) % n;
        if (w.Pressed.Contains(SDL_SCANCODE_UP)) _row = (_row + n - 1) % n;
        if (w.Pressed.Contains(SDL_SCANCODE_RETURN) || w.Pressed.Contains(SDL_SCANCODE_LEFT) || w.Pressed.Contains(SDL_SCANCODE_RIGHT)) Ask(TwistCatalog.All[_row].Bit, !now.Has(TwistCatalog.All[_row].Bit));
    }

    public void Ask(Twist bit, bool on) => (_asked, _to, _left, _refused) = (BitOperations.TrailingZeroCount((ulong)bit), on, AskTicks, false);

    /// <summary>Once for every input, after the item requests: those go first.</summary>
    public void Send(ref PlayerInput input, Twist now)
    {
        if (_asked < 0) return;
        if (now.Has((Twist)(1ul << _asked)) == _to) { _asked = -1; return; }
        if (--_left <= 0) { (_asked, _refused) = (-1, true); return; }
        if (input.EditIndex == 0) (input.EditIndex, input.EditValue) = (Edit, (uint)_asked | (_to ? 256u : 0u));
    }

    // ---------------------------------------------------------------- words

    struct Word { public string Text; public float Age; }
    readonly List<Word> _words = [];

    public void Say(string text)
    {
        // the same again while it still stands there: only fresh, not twice
        int i = _words.FindIndex(w => w.Text == text);
        if (i >= 0) _words.RemoveAt(i);
        if (_words.Count >= 4) _words.RemoveAt(0);
        _words.Add(new() { Text = text });
    }

    /// <summary>Nothing is said about how a hit was made.</summary>
    public bool Quiet;

    public void Did(FightMarks marks)
    {
        if (Quiet) return;
        foreach (var (mark, text) in Marks) if ((marks & mark) != 0) Say(text);
    }
    public void Did(TwistEvents events)
    {
        if (Quiet || events == TwistEvents.None) return;
        foreach (var (e, text) in Moves) if ((events & e) != 0) Say(text);
    }

    /// <summary>Said in words. Health won back is not among them: it stands at the health bar.</summary>
    static readonly (FightMarks, string)[] Marks =
    [
        (FightMarks.CloseCall, "Close call"), (FightMarks.Sharp, "Sharp hit"), (FightMarks.SkyShot, "Hit in the air"), (FightMarks.DropStrike, "Strike from above"), (FightMarks.Bounce, "Bounce"),
        (FightMarks.ChainLink, "Chain"), (FightMarks.ChainOpen, "Wide open"), (FightMarks.CloseFinish, "Finished up close"), (FightMarks.GotUp, "Up again"),
        (FightMarks.ShotDown, "Shot down"), (FightMarks.Airburst, "Set off in the air"), (FightMarks.Slam, "Into the wall"), (FightMarks.Bowled, "Into each other"),
        (FightMarks.SetOff, "Set off"), (FightMarks.Slowing, "Slowing rounds"), (FightMarks.Breaking, "Breaking rounds"), (FightMarks.Mending, "Mending rounds"), (FightMarks.Blinding, "Blinding rounds"),
    ];
    static readonly (TwistEvents, string)[] Moves =
    [
        (TwistEvents.LedgeKicked, "Ledge kick"), (TwistEvents.DashJumped, "Dash jump"), (TwistEvents.RailTaken, "On the rail"), (TwistEvents.SkimStarted, "Over the water"), (TwistEvents.Rolled, "Rolled"), (TwistEvents.LiftedOff, "Off their shoulders"),
    ];

    public void Draw(Hud hud, Twist now, float dt)
    {
        float W = Renderer.Width, H = Renderer.Height;
        for (int i = _words.Count - 1, line = 0; i >= 0; i--, line++)
        {
            var w = _words[i];
            w.Age += dt;
            if (w.Age > 1.6f) { _words.RemoveAt(i); line--; continue; }
            _words[i] = w;
            hud.Text(w.Text, W / 2, H * 0.66f + line * 24f, 20, new(1f, Quiet ? 1f : 0.87f, Quiet ? 1f : 0.55f, Math.Clamp(2f * (1.6f - w.Age), 0f, 1f)), 0.5f);
        }
        if (!Open) return;
        const float Row = 27f, Wide = 1130f;
        float x = 40f, y = 104f;
        hud.Box(x - 16, y - 58, Wide, TwistCatalog.All.Count * Row + 116, new(0.03f, 0.03f, 0.04f, 0.82f));
        hud.Text("Rules from other games", x, y - 48, 28, new(1, 1, 1, 0.95f));
        for (int i = 0; i < TwistCatalog.All.Count; i++)
        {
            var t = TwistCatalog.All[i];
            bool on = now.Has(t.Bit);
            float at = y + i * Row;
            if (i == _row) hud.Box(x - 8, at - 5, Wide - 16, Row - 2, new(1f, 1f, 1f, 0.12f));
            hud.Box(x, at + 2, 16, 16, on ? new(0.35f, 0.8f, 0.4f, 1f) : new(1f, 1f, 1f, 0.18f));
            hud.Text(t.Name, x + 28, at, 20, new(1, 1, 1, on ? 0.95f : 0.5f));
            hud.Text(t.From, x + 300, at + 2, 17, new(1, 1, 1, 0.45f));
        }
        float foot = y + TwistCatalog.All.Count * Row + 6;
        hud.Text(TwistCatalog.All[_row].Does, x, foot, 19, new(1f, 0.87f, 0.55f, 1f));
        hud.Text(_refused ? "This server does not let players change its rules." : "Up and down to choose, Enter to switch, F2 to close", x, foot + 26, 17, new(1, 1, 1, 0.55f));
    }
}
