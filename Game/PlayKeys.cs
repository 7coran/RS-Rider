using Rider.Rules;
using SDL;

namespace Rider.Game;

/// <summary>Talks and questions by keyboard: Space goes on, the numbers and the arrows answer, and A and D only ever steer.</summary>
public sealed partial class Play
{
    /// <summary>By keyboard somebody rides a bicycle instead of walking and running: only how it looks and sounds.</summary>
    public bool KeysRide;
    /// <summary>Whoever is shown goes on their own feet: before the camera, and by keyboard unless a bicycle was chosen. What is written down and paid goes by <see cref="Bike.BikeNow.OnFoot"/>.</summary>
    public bool Afoot => Now.OnFoot || ByKeys && !KeysRide && Company == null;

    /// <summary>A line, a question, a level or the scroll of a finished quest is there to be read.</summary>
    public bool Talks => Said != null || Choices.Length > 0 || Grown != null || Finished != null;
    /// <summary>It is A or D that steers: neither answers anything nor turns a page.</summary>
    public bool Letters { get; private set; }
    /// <summary>What left and right say to windows and questions.</summary>
    float Leant => Letters ? 0 : Now.Steer;

    Choice[]? _markedIn; int _marked;
    /// <summary>The answer that Enter gives. The arrows move it.</summary>
    public int Marked => _markedIn == Choices && Choices.Length > 0 ? Math.Clamp(_marked, 0, Choices.Length - 1) : 0;
    void Mark(int by) { int n = Choices.Length, at = Marked + by; (_markedIn, _marked, _chooseFor) = (Choices, (at + n) % n, 10); }

    static readonly SDL_Scancode[] s_ups = [SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_LEFT], s_downs = [SDL_Scancode.SDL_SCANCODE_DOWN, SDL_Scancode.SDL_SCANCODE_RIGHT];
    /// <summary>The first ride by keyboard asks once how somebody wants to get about; <see cref="KeysChosen"/> hears whether freely, and whether the way is shown.</summary>
    public bool AsksKeys; /// <summary>And later ones begin on one's own feet, not led off at once.</summary>
    public bool StartsFree; public Action<bool, bool>? KeysChosen;
    void AskKeys()
    {
        if (StartsFree && ByKeys) { StartsFree = false; if (KeysFree) Routes.Lets(); Ramble(); }
        if (!AsksKeys || !ByKeys || JustRiding || Said != null || Choices.Length > 0 || _lines.Count > 0 || Game.Doing != Doing.Riding || Company != null || Routes.Now == RouteRide.Stage.On || Walk1 == null) return; AsksKeys = false; Routes.Lets(); Ramble();
        (Choices, _chooseFor) = ([new("Walk freely with W, A, S and D", "", []), new("Walk freely, and nobody shows me the way", "", []), new("Follow the roads", "", [])], 30);
        _picks = i => { (KeysFree, Unguided) = (i < 2, i == 1); KeysChosen?.Invoke(KeysFree, Unguided); if (KeysFree) Ramble(); else { Routes.GoOn(); if (Tour.Held) Tour.GoOn(); } Put(KeysFree ? "W, A, S and D walk, Shift runs, the arrows or the middle mouse button turn the view. A click leads you there. Options, Game changes it." : "W goes, A and D steer, Shift runs. Options, Game changes it.", Channel.Game, "", 0x0000B0); };
    }
    /// <summary>A question from outside the quests, for trials.</summary>
    public void Asks(Choice[] answers) { Hush(); (Said, Choices, _chooseFor) = (null, answers, 10); }
    bool _spaced;
    /// <summary>Whether Space is taken by what is being read. The press that ended a talk doesn't run off with the rider until it is let go; in a fight Space also goes on being all the strength there is.</summary>
    public bool SpaceReads(Func<SDL_Scancode, bool> hit, Func<SDL_Scancode, bool> down)
    {
        const SDL_Scancode Space = SDL_Scancode.SDL_SCANCODE_SPACE; bool talks = Talks, fights = Game.Fight != null;
        if (!down(Space)) _spaced = false; if (talks && hit(Space)) { _spaced = !fights; Next(); }
        return _spaced || talks && !fights;
    }
    /// <summary>The numbers answer for everybody. Without legs the arrows go through the answers and Enter takes one; whoever rides answers with what is on the bars, as ever.</summary>
    /// <param name="left">How much the keys steer to each side; an arrow that goes through answers doesn't.</param>
    /// <returns>A key was an answer and is nothing else.</returns>
    public bool AnswerKeys(Func<SDL_Scancode, bool> hit, Func<SDL_Scancode, bool> down, ref float left, ref float right)
    {
        const SDL_Scancode A = SDL_Scancode.SDL_SCANCODE_A, D = SDL_Scancode.SDL_SCANCODE_D, L = SDL_Scancode.SDL_SCANCODE_LEFT, R = SDL_Scancode.SDL_SCANCODE_RIGHT, Up = SDL_Scancode.SDL_SCANCODE_PAGEUP, Down = SDL_Scancode.SDL_SCANCODE_PAGEDOWN;
        bool asks = Choices.Length > 0, arrows = down(L) || down(R);
        if (ByKeys && asks) { left = down(A) || down(Up) ? 1 : 0; right = down(D) || down(Down) ? 1 : 0; arrows = false; }
        Letters = ByKeys && (down(A) || down(D)) && !arrows && !down(Up) && !down(Down);
        if (!asks) return false;
        for (int i = 0; i < Choices.Length && i < Numbers.Length; i++) if (hit(Numbers[i])) { Choose(i); return true; }
        if (!ByKeys) return false;
        int by = s_downs.Any(hit) ? 1 : s_ups.Any(hit) ? -1 : 0; if (by != 0) Mark(by); return by != 0;
    }
    /// <summary>The keys of the answers.</summary>
    public static readonly SDL_Scancode[] Numbers = [.. Enumerable.Range(0, 9).Select(i => SDL_Scancode.SDL_SCANCODE_1 + i)];
}
