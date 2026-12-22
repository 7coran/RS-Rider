using System.Numerics;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.Net;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// Races as a player sees them: gates standing in the world, the clock while running, the one raced against, and the keys to lay out a
/// course while playing. All of it is what the server said (<see cref="Doings"/>); requests ride along with the input.
/// </summary>
sealed class RaceScreen(uint post, uint ahead, uint done, uint ghost)
{
    public Doings News;
    readonly ItemRequests _line = new();
    bool _keys;
    string _title = "", _under = "";
    string? _fault;
    int _titled = -1;
    ShortText _named;
    const int LapsOfALoop = 3;

    // ---------------------------------------------------------------- keys and requests

    /// <summary>F3 shows the keys. F4 puts a gate down here, F5 takes the last one back, F6 finishes from first to last, F7 as a loop, F8 gives up.</summary>
    public void Read(Window w)
    {
        if (w.Pressed.Contains(SDL_SCANCODE_F3)) _keys = !_keys;
        if (w.Pressed.Contains(SDL_SCANCODE_F4)) { _keys = true; Ask(RaceEdit.Gate); }
        if (w.Pressed.Contains(SDL_SCANCODE_F5)) Ask(RaceEdit.Back);
        if (w.Pressed.Contains(SDL_SCANCODE_F6)) Ask(RaceEdit.Finish);
        if (w.Pressed.Contains(SDL_SCANCODE_F7)) Ask(RaceEdit.Finish, LapsOfALoop);
        if (w.Pressed.Contains(SDL_SCANCODE_F8)) Ask(RaceEdit.Stop);
    }

    public void Ask(byte what, int a = 0) => _line.Ask(what, a, 0);

    public void Send(ref PlayerInput input)
    {
        if (_line.Count == 0) return;
        if (_line.Answered(News.Ack) != 0 && News.Fault != DoingFault.None) _fault = Say(News.Fault);
        _line.Send(News.Ack, ref input.EditIndex, ref input.EditValue);
    }

    static string Say(DoingFault f) => f switch
    {
        DoingFault.TooFewGates => "A race needs two gates or more.", DoingFault.TooManyGates => "No more than 64 gates.", DoingFault.TooClose => "Gates need 4 metres between them.",
        DoingFault.TooFar => "That is too far from the last gate.", DoingFault.TooMany => "You have five races already. Take one away first.", DoingFault.NotYours => "That race is not yours.", _ => "That does not work as a race.",
    };

    static string Clock(int thousandths) => thousandths < 60000 ? $"{thousandths / 1000}.{thousandths / 10 % 100:00}" : $"{thousandths / 60000}:{thousandths / 1000 % 60:00}.{thousandths / 10 % 100:00}";

    /// <summary>The number of the gate to go through next, among those of the course; -1 = none.</summary>
    int Next => News.Laying || News.GateCount == 0 ? -1 : News.Run.Passed > 0 && News.Run.Last is not (RunEvent.Finished or RunEvent.Lost or RunEvent.HandedOn) ? News.Run.Passed % News.GateCount : 0;
    /// <summary>The clock or how a race ended is on the picture: nothing else may use its place.</summary>
    public bool Busy { get; private set; }
    /// <summary>What E does here, or null.</summary>
    public string? Prompt => Running && News.Run.CanHand ? "Hand your run on" : null;
    bool Running => News.Run.Passed > 0 && News.Run.Last is RunEvent.Started or RunEvent.Gate;

    /// <summary>A script runs races.</summary>
    public bool Scripted;
    bool _lined;
    /// <summary>Where a script should run: the next gate, or a few steps in front of the nearest start and then through it.</summary>
    public Vector3? Goal(Vector3 feet)
    {
        if (Running && Next >= 0)
        {
            _lined = false;
            var g = News.Gates[Next];
            // past it but not through: round to the front again
            var through = Maths.Turn(g.Yaw, Vector3.UnitZ);
            return g.Foot + through * (Vector3.Dot(feet - g.Foot, through) > 0f ? -4f : 1.5f);
        }
        if (News.Near[0].Id == 0) return null;
        var s = News.Near[0].Start;
        Vector3 ahead = Maths.Turn(s.Yaw, Vector3.UnitZ), before = s.Foot - ahead * 5f;
        if (Vector3.DistanceSquared(feet, before) < 2.5f) _lined = true;
        return _lined ? s.Foot + ahead * 3f : before;
    }

    // ---------------------------------------------------------------- in the world

    /// <param name="tick">This player's own time: the clock and the ghost run by it.</param>
    public void Draw(Boxes boxes, Vector3 from, double tick)
    {
        int next = Next, shown = 0;
        for (int k = 0; k < News.GateCount && shown < 24; k++)
        {
            // from the next one on, so that a long course shows what lies ahead
            int i = (Math.Max(next, 0) + k) % News.GateCount;
            var g = News.Gates[i];
            if (Vector3.DistanceSquared(g.Foot, from) > 220f * 220f) continue;
            Stand(boxes, in g, i == next ? ahead : Running && i < next && News.Laps == 0 ? done : post, i == next ? 0.22f : 0.13f);
            shown++;
        }
        for (int i = 0; i < CourseSigns.Size; i++) if (News.Near[i].Id != 0 && News.Near[i].Id != News.Course) Stand(boxes, in News.Near[i].Start, post, 0.13f);

        if (Running && News.Ghost.Count > 0 && News.Ghost.At((float)((tick - News.Run.StartTick - News.Run.StartPart) / 60.0), out var place) && Vector3.DistanceSquared(place, from) > 1.5f)
        {
            boxes.Put(Pose.Still with { At = place + Vector3.UnitY * 0.45f }, new(0.22f, 0.8f, 0.22f), ghost);
            boxes.Put(Pose.Still with { At = place + Vector3.UnitY * 1.15f }, new(0.42f, 0.55f, 0.26f), ghost);
            boxes.Put(Pose.Still with { At = place + Vector3.UnitY * 1.62f }, new(0.24f), ghost);
        }
    }

    static void Stand(Boxes boxes, in Gate g, uint tone, float thick)
    {
        Vector3 side = Maths.Turn(g.Yaw, Vector3.UnitX) * g.HalfWidth, up = Vector3.UnitY * g.Height;
        boxes.Stick(g.Foot - side, g.Foot - side + up, thick, tone);
        boxes.Stick(g.Foot + side, g.Foot + side + up, thick, tone);
        boxes.Stick(g.Foot - side + up, g.Foot + side + up, thick, tone);
        // an arrow head on the bar: the way through
        var ahead = Maths.Turn(g.Yaw, Vector3.UnitZ);
        boxes.Stick(g.Foot + up - side * 0.25f, g.Foot + up + ahead * 0.9f, thick * 0.6f, tone);
        boxes.Stick(g.Foot + up + side * 0.25f, g.Foot + up + ahead * 0.9f, thick * 0.6f, tone);
    }

    // ---------------------------------------------------------------- on the picture

    /// <summary>The clock while running, how it ended, the way to the next gate, and the name of a start one stands at.</summary>
    /// <param name="find">Where a place in the world lies on the picture, in panel units.</param>
    public void Interface(DoingsScreen on, WorldSigns.Place find, Vector3 eye, Vector3 right, Vector3 feet, double tick)
    {
        ref readonly var run = ref News.Run;
        double since = (tick - run.LastTick) / 60.0;
        int next = Next, side = 0;

        if (Running)
        {
            bool gate = run.Last == RunEvent.Gate && since < 2.5 && run.Behind != 0;
            if (gate && _behindOf != run.Behind) (_behindOf, _behind) = (run.Behind, (run.Behind > 0 ? "+" : "-") + Clock(Math.Abs(run.Behind)));
            on.SetRace(Math.Max(0, (int)((tick - run.StartTick - run.StartPart) / 6.0)), gate ? _behind : "", run.Behind > 0 ? DoingsScreen.Tone.Bad : DoingsScreen.Tone.Good);
        }
        else if (run.Last == RunEvent.Finished && since < 6)
        {
            if (_titled != -run.LastTick)
            {
                _titled = -run.LastTick;
                _title = Clock(run.Time);
                _under = run.Hands > 1 ? (run.Place == 0 ? $"{run.Hands} runners, not faster than the best relay" : $"{run.Hands} runners, the best relay so far") : run.Place == 0 ? "Not faster than before" : run.Better > 0 ? $"Place {run.Place}, {Clock(run.Better)} better than before" : $"Place {run.Place}";
            }
            on.SetRaceOver(_title, _under, run.Place > 0);
        }
        else if (run.Last is RunEvent.Lost or RunEvent.HandedOn && since < 3) on.SetRaceOver(run.Last == RunEvent.Lost ? "Race over" : "Handed on", "", run.Last == RunEvent.HandedOn);
        else if (News.Errands.Carries == ParcelKind.None) on.SetRace(-1, "", DoingsScreen.Tone.Plain);
        Busy = Running || run.Last == RunEvent.Finished && since < 6 || run.Last is RunEvent.Lost or RunEvent.HandedOn && since < 3;

        if (Running && next >= 0)
        {
            var g = News.Gates[next];
            var at = g.Foot + Vector3.UnitY * (g.Height + 0.6f);
            if (find(at, out var p)) on.Point(p, "", DoingsScreen.Metres(Vector3.Distance(at, eye)));
            else side = Vector3.Dot(at - eye, right) > 0 ? 1 : -1;      // out of the picture: which way to turn
        }
        else if (!News.Laying)
            // whose start one stands at
            for (int i = 0; i < CourseSigns.Size; i++)
            {
                var s = News.Near[i];
                if (s.Id == 0 || !(Vector3.DistanceSquared(s.Start.Foot, feet) < 20f * 20f) || !find(s.Start.Foot + Vector3.UnitY * (s.Start.Height + 1f), out var p)) continue;
                if (!_named.Is(in s.Name) || _titled != s.Id * 1000 + s.Of + s.Mine + s.Relay)
                {
                    (_named, _titled) = (s.Name, s.Id * 1000 + s.Of + s.Mine + s.Relay);
                    _title = s.Name.ToString();
                    _under = (s.Best > 0 ? $"To beat {Clock(s.Best)}" : "Finish it once to open it to others") + (s.Mine > 0 ? $", yours {Clock(s.Mine)}, place {s.Place} of {s.Of}" : "") + (s.Relay > 0 ? $", best relay {Clock(s.Relay)}" : "") + (s.Counts ? "" : ". Made under other movement rules: times do not count");
                }
                on.Point(p, _title, _under, false);
                break;
            }
        on.SetSide(side);
        on.SetKeys(_keys || News.Laying, News.Laying ? GateWords() : "");
    }

    /// <summary>What was refused since the last time this was asked, or null.</summary>
    public string? Fault() { var f = _fault; _fault = null; return f; }

    public static readonly (string key, string what)[] Help = [("F4", "A gate here, across the way you go"), ("F5", "Take the last gate back"), ("F6", "Finish: from the first gate to the last"), ("F7", $"Finish: a loop, {LapsOfALoop} laps"), ("F8", "Give up, or throw the gates away")];
    int _gatesSaid = -1, _behindOf; string _gates = "", _behind = "";
    string GateWords() { if (_gatesSaid != News.GateCount) (_gatesSaid, _gates) = (News.GateCount, News.GateCount == 1 ? "1 gate so far" : $"{News.GateCount} gates so far"); return _gates; }
}
