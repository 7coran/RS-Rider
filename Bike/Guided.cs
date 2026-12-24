using System.Globalization;
using System.Text;

namespace Rider.Bike;

/// <summary>
/// The guided test of a trainer: four minutes in which a rider is told what to do, step by step, while everything worth knowing about a trainer none of us has is measured.
/// It only decides and measures: a window shows <see cref="Now"/> and puts <see cref="Ask"/> to the bike, so all of it passes the <see cref="Guard"/> as always.
/// Every word here is also read from the saddle. In the file no word may end in 's, or the report takes it for a name.
/// </summary>
public sealed class Guided(BikeLink bike)
{
    public enum Verdict : byte { NotTried, Works, NotRight }
    public enum Stage : byte { Ready, Riding, Question, Done }
    /// <summary>What a rider reads about: one line each at the end.</summary>
    public enum Part : byte { Connection, Legs, Hills, Answers, Holds, Stops, Light, Slow, Steers }
    enum Kind : byte { Ride, Still, Left, Right }
    /// <param name="Do">What to do, in very large letters.</param> <param name="Say">A little more about it.</param> <param name="Soon">How the phase before warns of this one.</param>
    /// <param name="Settled">Its last seconds, which are measured.</param> <param name="Back">Where it begins again when the legs stopped or the connection was lost: phases before this one.</param>
    sealed record Phase(int Step, Kind Kind, string Do, string Say, string Soon, float Seconds, float Settled, float Slope = 0, float Hold = 0, int Back = 0);

    public const float Small = .03f, Steep = .06f, Low = .35f, High = .5f; const float Slowly = .02f, Late = 4, Wait = 60;
    public static readonly string[] Steps = ["Your legs", "Small hill", "Bigger hill", "Held power", "Stopping", "Slow legs", "Steering"];
    static readonly Phase[] s_all =
    [
        new(0, Kind.Ride, "Pedal easily", "Even and relaxed, about 70 turns a minute. Stay in this gear from now on.", "", 24, 9),
        new(1, Kind.Ride, "Keep pedalling", "Same rhythm, same gear.", "easy pedalling", 8, 4.5f), new(1, Kind.Ride, "Small hill", "It gets heavier. Same gear. Slower legs are fine.", "a small hill. It gets heavier", 22, 7, Small, Back: 1), new(1, Kind.Ride, "Flat again", "It gets light. Same gear, easy legs.", "flat again. It gets light", 13, 5, Back: 2),
        new(2, Kind.Ride, "Keep pedalling", "Same rhythm, same gear.", "easy pedalling", 7, 4.5f), new(2, Kind.Ride, "Bigger hill", "It gets quite heavy. Same gear. Turn your legs as slowly as you like.", "a bigger hill. It gets quite heavy", 22, 7, Steep, Back: 1), new(2, Kind.Ride, "Flat again", "It gets light. Same gear, easy legs.", "flat again. It gets light", 12, 5, Back: 2),
        new(3, Kind.Ride, "Keep pedalling", "Same rhythm, same gear.", "easy pedalling", 6, 4), new(3, Kind.Ride, "Just keep turning", "The trainer sets the power by itself now. It stays easy.", "the trainer holds a low power", 15, 6, Hold: Low, Back: 1), new(3, Kind.Ride, "A little more", "Just keep turning at the same rhythm.", "a little more power", 15, 6, Hold: High, Back: 2),
        new(4, Kind.Ride, "Keep pedalling", "Soon you stop, but not yet.", "easy pedalling", 6, 4), new(4, Kind.Ride, "Pedal on", "A small hill. Stop only when the page says STOP.", "a small hill, and then you stop", 14, 5, Small, Back: 1), new(4, Kind.Still, "STOP", "Legs still! Wait for the page before you pedal again.", "STOP pedalling at once", 20, 0),
        new(4, Kind.Ride, "Pedal again", "Gently. It should start light, without a hill.", "gently pedal again", 14, 6),
        new(5, Kind.Ride, "Keep pedalling", "Soon your legs turn very slowly, but not yet.", "easy pedalling", 6, 4), new(5, Kind.Ride, "Very slow legs", "One turn each time the bar fills up. Same gear.", "turn your legs very slowly", 20, 10, Slowly, Back: 1),
        new(6, Kind.Left, "Steer left", "", "steering. You need not pedal", 15, 0), new(6, Kind.Right, "Steer right", "", "steer right", 15, 0),
    ];

    // ---------- where it is ----------
    public Stage Now { get; private set; }
    int at; float seconds, idle, lost, hard, time; bool pedalled, only, armed;
    Phase P => s_all[at]; Phase? After => at + 1 < s_all.Length && !(only && s_all[at + 1].Step != P.Step) ? s_all[at + 1] : null;
    public int Step1 => P.Step + 1;
    /// <summary>Whether bars and buttons steer just now instead of going through the window.</summary>
    public bool Steering => Now == Stage.Riding && !Lost && P.Kind is Kind.Left or Kind.Right;
    public bool Lost => Now == Stage.Riding && lost > 0;
    /// <summary>The legs rest where they should turn: the clock stands, and the pedals are light.</summary>
    public bool Idle => Now == Stage.Riding && lost <= 0 && P.Kind == Kind.Ride && (idle > 1.5f || !pedalled);
    public bool Halted { get; private set; }
    /// <summary>For how long it has stood still already.</summary>
    public float Idled => idle; public float LostFor => lost;
    public float Left => P.Seconds - seconds; public float Share => Math.Clamp(seconds / P.Seconds, 0, 1);
    public string Do => Lost ? "Connection lost" : Idle ? pedalled ? "Pedal again" : at == 0 ? "Start pedalling" : P.Do : Soon && After!.Kind == Kind.Still ? "Stop in " + Count : P.Do;
    public string Say => Lost ? $"It is being connected again, for {lost:0} seconds now. You need do nothing. Turning the pedals can wake it." : Idle ? idle > 15 ? $"No pedalling arrives here. If you do pedal, go on for {Math.Max(1, Most - idle):0} seconds and the report will say so." : at == 0 ? "Easy gear: small ring in front, a middle one at the back." : "The clock waits for your legs." : P.Kind is Kind.Left or Kind.Right ? With : P.Say;
    float Most => at == 0 ? 180 : Wait;
    bool Soon => After != null && Left <= 5 && P.Kind == Kind.Ride; string Count => $"{Math.Max(1, MathF.Ceiling(Left)):0}";
    /// <summary>What comes after this, said all the while, and counted down in the last five seconds.</summary>
    public string Next => Lost || Idle ? "Then this step begins again." : P.Kind != Kind.Ride ? "Next: " + (After?.Soon ?? "you are done") : After is { } a ? $"{(Left <= 5 ? $"In {Count}" : "Next")}: {a.Soon}" : "Next: you are done";
    public bool Warns => !Lost && !Idle && Soon;
    /// <summary>A turn every one and a half seconds: how far this one is, or nothing outside the slow step.</summary>
    public float? Turn => Now == Stage.Riding && !Idle && !Lost && P.Slope == Slowly ? time % 1.5f / 1.5f : null;
    /// <summary>What the last step found, told while the next one begins.</summary>
    public string News { get; private set; } = "";
    /// <summary>Seconds that are left, without anybody getting lost.</summary>
    public float Remaining { get { float s = Left; for (int i = at + 1; i < s_all.Length && !only; i++) s += s_all[i].Kind == Kind.Ride ? s_all[i].Seconds : 6; return s; } }

    public BikeAsk Ask => Now != Stage.Riding ? new() { Ease = true } : Lost || Idle || P.Kind != Kind.Ride && P.Kind != Kind.Still ? BikeAsk.Exactly(0) : P.Kind == Kind.Still ? BikeAsk.Exactly(Small) : P.Hold > 0 ? BikeAsk.Fixed(P.Hold) : BikeAsk.Exactly(P.Slope);

    // ---------- what is there ----------
    /// <summary>The trainer, or whatever else tells about the legs when there is none.</summary>
    public DeviceLine? Trainer => Pick(bike.Devices);
    DeviceLine? Pick(DeviceLine[] all) { DeviceLine? best = null; int top = 0; foreach (var d in all) { int r = (d.Can & (Parts.Slope | Parts.FixedPower)) != 0 ? 3 : (d.Can & Parts.Power) != 0 ? 2 : (d.Can & Parts.Cadence) != 0 ? 1 : 0; if (r > 0 && d.Address == mine) r = 9; if (r > top) (best, top) = (d, r); } return best; }
    string mine = ""; DeviceLine told;
    public bool May => Trainer is { Stage: DeviceStage.Ready } && !bike.Now.OnFoot && !bike.Calibration.Running;
    /// <summary>Set by the window while a key steers: nobody else can tell keys from the rest.</summary>
    public bool Keys;
    string By => Keys ? "the keyboard" : Name(Parts.Steering) ?? (bike.Lean != null ? "leaning before the camera" : Name(Parts.Buttons) ?? "a key or button");
    string? Name(Parts can) { foreach (var d in bike.Devices) if (d.Stage == DeviceStage.Ready && (d.Can & can) != 0) return d.Name; return null; }
    string With { get { string side = P.Kind == Kind.Left ? "left" : "right"; return (bike.Lean != null ? $"Lean to the {side}. " : Name(Parts.Steering | Parts.Buttons) != null ? $"Use your controller: {side}. " : $"Press {(side == "left" ? "A" : "D")} or the {side} arrow key, if you can reach it. ") + "Nothing there to steer with? Just wait."; } }

    // ---------- what the rider does ----------
    public void Start() { if (!May) return; Clear(); only = Halted = false; Begin(0); }
    void Begin(int phase) { Now = Stage.Riding; if (Trainer is { } t) { mine = t.Address; told = t; } (idle, lost, ready) = (0, 0, true); To(phase); }
    /// <summary>One step alone, from the page at the end.</summary>
    public void Only(int step) { if (Now != Stage.Done || !May) return; Forget(step); only = true; Halted = false; News = ""; Begin(First(step)); }
    static int First(int step) => Array.FindIndex(s_all, p => p.Step == step);
    int Repeats => Now == Stage.Riding && P.Step > 0 && !only && at == First(P.Step) ? P.Step - 1 : P.Step;
    /// <summary>Which step "again" means: the one before for as long as the next one has only begun.</summary>
    public string Again1 => Steps[Repeats];
    public void Again() { if (Now != Stage.Riding || Lost) return; int s = Repeats; Forget(s); News = ""; Mark("again: " + Steps[s]); To(First(s)); }
    public void Skip() { if (Now != Stage.Riding || Lost) return; int s = P.Step; Mark("skipped: " + Steps[s]); skipped.Add(s); News = ""; Leave(s + 1); }
    /// <summary>Ends it at once, and the trainer goes flat. What was measured stays.</summary>
    public void Halt(string why = "stopped by the rider") { if (Now is Stage.Riding or Stage.Question) { if (Now == Stage.Riding) { Mark(why); Halted = true; } Now = Stage.Done; } }
    /// <summary>Whether another program for the bike was open meanwhile.</summary>
    public void Answer(string other) { if (Now != Stage.Question) return; others = other; Now = Stage.Done; }

    void Leave(int step) { if (only || step >= Steps.Length) Now = only || others != "" ? Stage.Done : Stage.Question; else To(First(step)); }
    void To(int phase) { at = phase; (seconds, hard, pedalled, armed) = (0, 0, false, false); entered = time; if (P.Kind == Kind.Ride && phase > 0 && idle <= 1.5f && bike.Now.Pedalling) pedalled = true; idle = 0; (moved, since, found) = (float.NaN, float.NaN, float.NaN); if (P.Kind == Kind.Still) stop = new() { Tried = true }; Mark(Named(P)); }

    // ---------- what is measured ----------
    /// <summary>One moment. Rows are written when something new arrives, and once a second otherwise.</summary>
    readonly record struct Row(float At, float Slope, float Hold, float Watts, float Cadence, float Wheel, Easing Easing);
    readonly List<Row> rows = []; readonly List<(int Row, float At, string Say)> marks = []; readonly List<string> notes = []; readonly HashSet<int> skipped = []; readonly List<string> sources = [];
    /// <summary>What a settled stretch came to. Cadence below 0: not told.</summary>
    sealed record Level(float Slope, float Hold, float Watts, float Cadence, float Wheel, float Pull, float Gone, float Spread);
    readonly Level?[] levels = new Level?[s_all.Length]; readonly float?[] answers = new float?[s_all.Length]; const float Never = 99;
    sealed class Stopped { public bool Tried; public float Watts = -1, Cadence = -1, Slowing = -1, Light = -1, Wheel; public float End; }
    Stopped? stop; readonly (string By, float After, bool Wrong)?[] hands = new (string, float, bool)?[2]; readonly bool[] waited = new bool[2];
    float entered, moved, since, found, lostAll; int drops; bool ready, any; string others = "";

    void Clear() { rows.Clear(); marks.Clear(); notes.Clear(); sources.Clear(); for (int i = 0; i < Steps.Length; i++) Forget(i); (time, lostAll, drops, any, others, News) = (0, 0, 0, false, "", ""); }
    void Forget(int step) { for (int i = 0; i < s_all.Length; i++) if (s_all[i].Step == step) (levels[i], answers[i]) = (null, null); if (step == 4) stop = null; if (step == 6) (hands[0], hands[1], waited[0], waited[1]) = (null, null, false, false); skipped.Remove(step); }
    void Mark(string say) { if (marks.Count < 300) marks.Add((rows.Count, time, say)); bike.Note("test\t" + say); }
    static string Named(Phase p) => $"{Steps[p.Step]}: {p.Do.ToLowerInvariant()}" + (p.Hold > 0 ? $", held at {p.Hold * 100:0}%" : p.Kind == Kind.Ride ? $", slope {p.Slope * 100:0}%" : "");
    /// <summary>How hard the wheel is to turn, whatever the legs do: newtons where its speed is known, otherwise by the turn of the cranks.</summary>
    static float Pull(float watts, float cadence, float wheel) => wheel > 1 ? watts / wheel : cadence > 0 ? watts / cadence : watts;

    /// <summary>Everything between now and so many seconds ago, each row for as long as it was true.</summary>
    Level? Mean(float last)
    {
        float from = MathF.Max(entered, time - last), all = 0, slope = 0, hold = 0, watts = 0, cadence = 0, told = 0, wheel = 0, rolled = 0, gone = 0, square = 0; if (time - from < last * .6f) return null;
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            var r = rows[i]; float to = i + 1 < rows.Count ? rows[i + 1].At : time, span = to - MathF.Max(r.At, from); if (to <= from) break; if (span <= 0) continue;
            all += span; slope += r.Slope * span; hold += r.Hold * span; watts += r.Watts * span; square += r.Watts * r.Watts * span; if (r.Cadence >= 0) { told += span; cadence += r.Cadence * span; if (r.Cadence < 5 && r.Watts > 8) gone += span; } if (r.Wheel > 0) { rolled += span; wheel += r.Wheel * span; }
        }
        if (all <= 0) return null; watts /= all; float c = told > all / 2 ? cadence / told : -1, v = rolled > all / 2 ? wheel / rolled : 0;
        return new(slope / all, hold / all, watts, c, v, Pull(watts, c, v), told > 0 ? gone / told : 0, MathF.Sqrt(MathF.Max(0, square / all - watts * watts)) / MathF.Max(1, watts));
    }

    public void Step(float dt)
    {
        if (Now == Stage.Ready && Trainer is { } t0) told = t0; if (Now != Stage.Riding || !(dt > 0)) return;
        var b = bike.Now; var line = Pick(bike.Devices); time += dt; if (line is { Stage: DeviceStage.Ready } l) told = l;
        bool cadence = (b.Live & Parts.Cadence) != 0; var row = new Row(time, b.FeltSlope, b.FixedWatts, b.Watts, cadence ? b.Cadence : -1, b.WheelSpeed, b.Easing);
        if (rows.Count == 0 || rows.Count < 8000 && (time - rows[^1].At >= 1 || rows[^1] with { At = time } != row)) rows.Add(row);
        any |= b.Pedalling; if (cadence && b.Pedalling && bike.CadenceBy is { Length: > 0 } by && !sources.Contains(by)) sources.Add(by);

        // the connection comes first: whatever was being measured is worth nothing without it
        bool there = line is { Stage: DeviceStage.Ready } && b.Connected;
        if (!there) { if (lost <= 0) { drops++; Mark("connection lost"); } lost += dt; lostAll += dt; if (lost > 120) Halt("the connection did not come back in two minutes"); return; }
        if (lost > 0) { Mark($"connected again after {lost:0.0} s"); lost = 0; Restart(); return; }

        switch (P.Kind) { case Kind.Ride: Rides(b, dt); break; case Kind.Still: Stops(b, dt); break; default: Steers(b, dt); break; }
    }
    void Restart() { int back = at - P.Back; idle = 0; To(back); }

    void Rides(in BikeNow b, float dt)
    {
        if (!b.Pedalling) { idle += dt; if (idle > Most) Halt("no pedalling arrived"); return; }
        if (idle > 1.5f && pedalled) { Restart(); return; }
        idle = 0; pedalled = true; seconds += dt; Watch(b);
        // too hard for these legs in this gear: the hill ends before its time, and what was seen of it counts
        hard = P.Slope > 0 && b.Watts > MathF.Max(1.6f * b.Ftp, 220) ? hard + dt : 0; if (hard > 5 && seconds > 9 && Left > 1) { notes.Add($"{P.Do} ended after {seconds:0} s because it took {b.Watts:0} watts"); seconds = P.Seconds; }
        if (seconds < P.Seconds) return;
        levels[at] = Mean(P.Settled); if (at > 0 && s_all[at - 1].Step == P.Step && P.Hold == 0 && (P.Slope is Small or Steep || s_all[at - 1].Slope is Small or Steep) && s_all[at - 1].Kind == Kind.Ride) answers[at] = float.IsNaN(moved) ? null : float.IsNaN(found) ? Never : found;
        On();
    }
    /// <summary>When the slope that was told begins to change, and when the watts follow: more than they waver, for more than a second.</summary>
    void Watch(in BikeNow b)
    {
        if (at == 0 || levels[at - 1] is not { Pull: > 0 } was || s_all[at - 1].Step != P.Step || P.Hold > 0) return;
        if (float.IsNaN(moved)) { if (MathF.Abs(b.FeltSlope - was.Slope) > .0015f) moved = time; else return; }
        if (!float.IsNaN(found)) return;
        float pull = Pull(b.Watts, (b.Live & Parts.Cadence) != 0 ? b.Cadence : -1, b.WheelSpeed), by = pull / was.Pull - 1, least = Math.Clamp(was.Spread * 4, .15f, .3f); if (P.Slope <= was.Slope) by = -by;
        if (by < least) { since = float.NaN; return; } if (float.IsNaN(since)) since = time; if (time - since > 1.15f) found = since - moved;
    }

    void Stops(in BikeNow b, float dt)
    {
        var s = stop ??= new(); if (seconds == 0) s.Wheel = b.WheelSpeed; seconds += dt; s.End = seconds; bool cadence = (b.Live & Parts.Cadence) != 0;
        // zero counts from its beginning, and only if it stays
        s.Watts = b.Watts > 5 ? -1 : s.Watts < 0 ? seconds : s.Watts; s.Cadence = cadence && b.Cadence > 5 ? -1 : cadence && s.Cadence < 0 ? seconds : s.Cadence; s.Light = b.FeltSlope > .002f ? -1 : s.Light < 0 ? seconds : s.Light;
        if (s.Slowing < 0 && s.Wheel > 1 && b.WheelSpeed < s.Wheel * .9f) s.Slowing = seconds;
        bool still = s.Watts >= 0 && (!cadence || s.Cadence >= 0) && s.Light >= 0; if (still && seconds > MathF.Max(6, MathF.Max(s.Watts, s.Cadence) + 1.5f) || seconds >= P.Seconds) On();
    }

    void Steers(in BikeNow b, float dt)
    {
        seconds += dt; waited[P.Kind == Kind.Left ? 0 : 1] = true; if (MathF.Abs(b.Steer) < .2f) armed = true; else if (armed && MathF.Abs(b.Steer) > .5f) { Hand(b.Steer < 0); return; }
        if (seconds >= P.Seconds) On();
    }
    void Hand(bool left) { if (!Steering || seconds <= 0) return; hands[P.Kind == Kind.Left ? 0 : 1] = (By, seconds, left != (P.Kind == Kind.Left)); On(); }
    /// <summary>A button while it is asked to steer. True when it was one for that.</summary>
    public bool Pressed(Press p) { if (!Steering || p is not (Press.Left or Press.Right or Press.ShiftUp or Press.ShiftDown)) return false; Hand(p is Press.Left or Press.ShiftDown); return true; }

    /// <summary>One phase on, and the word about the step that ended with it.</summary>
    void On()
    {
        int step = P.Step; if (After is { } a && a.Step == step) { To(at + 1); return; }
        var (is_, say) = Judge(s_parts[step][0]); News = $"{Steps[step]}: {Word(is_).ToLowerInvariant()}. {say}"; if (is_ == Verdict.NotTried && step != 6) News += " You can do it again."; Leave(step + 1);
    }

    // ---------- what it comes to ----------
    static readonly Part[][] s_parts = [[Part.Legs], [Part.Hills, Part.Answers], [Part.Hills, Part.Answers], [Part.Holds], [Part.Stops, Part.Light], [Part.Slow], [Part.Steers]];
    public static string Word(Verdict v) => v switch { Verdict.Works => "Works", Verdict.NotRight => "Not right", _ => "Not tried" };
    public static string Title(Part p) => p switch { Part.Connection => "Connection", Part.Legs => "Watts and cadence", Part.Hills => "Hills", Part.Answers => "Quick to change", Part.Holds => "Holds a power", Part.Stops => "Sees you stop", Part.Light => "Light after a stop", Part.Slow => "Slow legs", _ => "Steering" };
    /// <summary>Which step finds out about a part, to do it once more; the connection has none of its own.</summary>
    public static int StepOf(Part p) => p == Part.Connection ? 0 : Array.FindIndex(s_parts, s => s.Contains(p));
    public static readonly Part[] Parts1 = Enum.GetValues<Part>();
    public bool AllGood => Parts1.All(p => Judge(p).Is == Verdict.Works);
    /// <summary>The hill, the flat before it and the flat after it.</summary>
    (Level? Before, Level? Hill, Level? Behind) Of(int step) { int f = First(step); return (levels[f], levels[f + 1], levels[f + 2]); }
    static bool Heavier(Level hill, Level flat) => flat.Pull > 0 && hill.Pull > flat.Pull * 1.25f;
    /// <summary>The kilograms of bike and rider the trainer must have in mind, so that a hill weighs this much. 0: can't be known.</summary>
    static float Kilos(Level? hill, Level? flat) => hill is { Wheel: > 1 } h && flat is { Wheel: > 1 } f && h.Slope - f.Slope > .01f ? (h.Pull - f.Pull) / (9.80665f * (h.Slope - f.Slope)) : 0;

    /// <summary>One part in a word and a few more. Nothing that wasn't seen to work is ever said to.</summary>
    public (Verdict Is, string Say) Judge(Part part)
    {
        const Verdict Yes = Verdict.Works, No = Verdict.NotRight, None = Verdict.NotTried; var can = told.Can; bool follows = (can & Parts.Slope) != 0; string Untried(int step) => skipped.Contains(step) ? "Skipped." : Now == Stage.Done ? "Not reached." : "";
        switch (part)
        {
            case Part.Connection:
                if (!ready) return (None, "No trainer was connected.");
                string soft = told.Firmware != "" ? "Firmware " + told.Firmware : "Firmware not told";
                if (drops > 0) return (No, $"Lost {(drops == 1 ? "once" : drops + " times")}, for {lostAll:0} seconds in all.");
                return (can & (Parts.Slope | Parts.FixedPower)) == 0 ? (No, "It takes no orders from here.") : (Yes, told.Control == "Wahoo" ? $"{soft}, Wahoo control only." : $"{soft}, standard control.");
            case Part.Legs:
                if (levels[0] is not { } e) return (None, ready && !any ? "No pedalling arrived. If you did pedal, that is the fault." : Untried(0));
                if (bike.Now.PowerEstimated || e.Watts < 5) return (No, "No watts are told.");
                if (e.Cadence < 0) return (No, $"{e.Watts:0} watts, but no cadence is told.");
                if (e.Gone > .1f) return (No, $"{e.Watts:0} watts, but the cadence jumps to 0.");
                return e.Cadence is < 25 or > 150 ? (No, $"{e.Watts:0} watts, but {e.Cadence:0} turns a minute can't be true.") : (Yes, $"{e.Watts:0} watts at {e.Cadence:0} turns a minute.");
            case Part.Hills:
            {
                var (f3, h3, b3) = Of(1); var (f6, h6, b6) = Of(2); if ((h3 == null || f3 == null) && (h6 == null || f6 == null)) return ready && !follows ? (No, "Its resistance can't be changed from here.") : (None, Untried(1));
                if (!follows) return (No, "Its resistance can't be changed from here.");
                foreach (var (f, h, back, name) in new[] { (f3, h3, b3, "small"), (f6, h6, b6, "bigger") })
                {
                    if (f == null || h == null) continue; if (h.Slope < .015f) return (None, "The hill was held back, see the report.");
                    if (!Heavier(h, f)) return (No, $"The {name} hill did not get heavier."); if (back != null && back.Pull > h.Pull * .85f) return (No, $"It stayed heavy after the {name} hill.");
                    if (Kilos(h, f) is > 0 and < 28) return (No, $"The {name} hill is far too light.");
                }
                if (h3 != null && h6 != null && h6.Slope > h3.Slope + .012f && h6.Pull < h3.Pull * 1.15f) return (No, "Both hills feel the same.");
                if (h3 != null && f3 != null && h6 != null) return (Yes, $"{(h3.Pull / f3.Pull - 1) * 100:0}% heavier, then {(h6.Pull / f3.Pull - 1) * 100:0}%.");
                { var (h, f) = h3 != null && f3 != null ? (h3, f3) : (h6!, f6!); return (Yes, $"{(h.Pull / f.Pull - 1) * 100:0}% heavier than the flat."); }
            }
            case Part.Answers:
            {
                int a = First(1), z = First(2); float up = MathF.Max(answers[a + 1] ?? 0, answers[z + 1] ?? 0), down = MathF.Max(answers[a + 2] ?? 0, answers[z + 2] ?? 0); bool ups = (answers[a + 1] ?? answers[z + 1]) != null, downs = (answers[a + 2] ?? answers[z + 2]) != null;
                if (ready && !follows) return (None, "It makes no hills."); if (!ups || !downs && up < Late) return (None, Untried(1));
                if (up >= Never) return (No, "No change came when it should get heavier."); if (down >= Never) return (No, "No change came when it should get light.");
                string both = $"Heavier after {up:0.0} s" + (downs ? $", lighter after {down:0.0} s." : "."); return up > Late || down > Late ? (No, both + " That is late.") : (Yes, both);
            }
            case Part.Holds:
            {
                int f = First(3); if (levels[f + 1] is not { } low || levels[f + 2] is not { } high) return ready && (can & Parts.FixedPower) == 0 ? (No, "It can't hold a power.") : (None, Untried(3));
                if ((can & Parts.FixedPower) == 0) return (No, "It can't hold a power."); if (low.Hold < 10 || high.Hold < low.Hold + 8) return (None, "It was let go because your legs slowed down.");
                bool Near(Level l) => MathF.Abs(l.Watts - l.Hold) < MathF.Max(12, l.Hold * .12f); string says = $"Asked {low.Hold:0} and {high.Hold:0}, got {low.Watts:0} and {high.Watts:0} W.";
                return Near(low) && Near(high) && high.Watts - low.Watts > (high.Hold - low.Hold) / 2 ? (Yes, says) : (No, says);
            }
            case Part.Stops:
            {
                if (stop is not { Tried: true } s || s.End < 6) return (None, Untried(4)); bool tells = levels[First(4) + 1] is { Cadence: >= 0 };
                if (s.Watts < 0 || tells && s.Cadence < 0) return s.End < s_all[First(4) + 2].Seconds - .1f ? (None, "It was ended too early.") : (No, $"Pedalling was still told {s.End:0} s after STOP. Did you stop?");
                float after = MathF.Max(s.Watts, s.Cadence); string text = $"Seen {after:0.0} s after the word STOP.";
                return after <= 5 || Judge(Part.Answers).Is == Yes ? (Yes, after <= 5 ? text : text + " You may have stopped late.") : (None, text + " Too late to tell why.");
            }
            case Part.Light:
            {
                int f = First(4); if (levels[f] is not { } flat || levels[f + 1] is not { } hill || levels[f + 3] is not { } again) return (None, Untried(4));
                if (!Heavier(hill, flat)) return (None, "It never got heavy, so nobody can tell."); return again.Pull < hill.Pull * .75f ? (Yes, $"{(1 - again.Pull / hill.Pull) * 100:0}% lighter than the hill before.") : (No, "It was still heavy when you began again.");
            }
            case Part.Slow:
            {
                int f = First(5); if (levels[f] is not { } was || levels[f + 1] is not { } slow) return (None, Untried(5)); if (was.Cadence < 0 && slow.Cadence < 0) return (None, "No cadence is told, so nothing to check.");
                if (slow.Cadence < 0 || slow.Gone > .15f) return (No, "The cadence jumps to 0 when legs turn slowly.");
                // the wheel knows how fast the legs really are, as long as the gear stays
                if (was.Wheel > 1 && slow.Wheel > .5f && was.Cadence > 0)
                {
                    float real = slow.Wheel / (was.Wheel / was.Cadence), off = slow.Cadence / real; if (off > 1.6f) return (No, $"It tells {slow.Cadence:0} turns a minute, about twice too many."); if (off < .7f) return (No, $"It tells {slow.Cadence:0} turns a minute, too few.");
                    if (real > 60) return (None, $"Your legs turned at {real:0}, too quick to tell."); return off > 1.3f ? (No, $"It tells {slow.Cadence:0} turns a minute, too many.") : (Yes, $"It still tells {slow.Cadence:0} turns a minute.");
                }
                return slow.Cadence > 60 ? (None, $"It told {slow.Cadence:0} turns a minute. Too quick, or doubled.") : (Yes, $"It still tells {slow.Cadence:0} turns a minute.");
            }
            default:
            {
                if (!waited[0] && !waited[1] || skipped.Contains(6)) return (None, Untried(6)); if (hands[0] is null && hands[1] is null) return Name(Parts.Steering) is { } it ? (No, $"Nothing came from {it}.") : (None, "Nothing to steer with.");
                if (hands[0] is { Wrong: true } || hands[1] is { Wrong: true }) return (No, "Left and right are mixed up."); if (hands[0] is { } le && hands[1] is { } ri) return (Yes, $"Left after {le.After:0.0} s, right after {ri.After:0.0} s."); return (waited[0] && waited[1] ? No : None, hands[0] != null ? "Left came, right did not." : "Right came, left did not.");
            }
        }
    }

    // ---------- the file ----------
    /// <summary>All of it for whoever wrote the connection: the verdicts first, then what was measured, then every row.</summary>
    public string Text()
    {
        var s = new StringBuilder(); void L(string line = "") => s.Append(line).Append('\n'); static string F(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture); static string Sec(float v) => v < 0 ? "never" : F(v) + " s";
        L("TRAINER TEST"); L(Now switch { Stage.Ready => "It was not started.", Stage.Done => Halted ? "It was ended before its end." : "It was ridden to its end.", _ => "It was still running." }); L();
        foreach (var p in Parts1) { var (is_, say) = Judge(p); L($"{Title(p),-20}{Word(is_),-11}{say}"); }
        L(); L("THE CONNECTION"); if (!ready && bike.Devices.Length == 0) L("No device is paired.");
        foreach (var d in bike.Devices) { var o = d.Address == mine ? told : d; L($"{o.Name}: {d.Stage}, firmware {(o.Firmware == "" ? "not told" : o.Firmware)}, control {o.Control switch { "standard" => "standard (fitness machine)", "Wahoo" => "only the one of Wahoo", _ => "none" }}, offers {(o.Can == 0 ? "nothing yet" : o.Can)}{(o.Battery >= 0 ? $", battery {o.Battery}%" : "")}"); L("  " + d.Words); }
        if (bike.Trouble is { } trouble) L("Bluetooth: " + trouble); L($"Lost {drops} times, {F(lostAll)} s in all. Another bike app open: {(others == "" ? "not asked" : others)}. Between two signals: {F(bike.Now.Delay, "0.00")} s");
        L("Cadence came from: " + (sources.Count == 0 ? "nobody" : string.Join(", then ", sources.Select(a => bike.Devices.FirstOrDefault(d => d.Address == a) is { Name: { } n } d ? $"{n} ({((d.Can & (Parts.Slope | Parts.FixedPower)) != 0 ? "the trainer" : (d.Can & Parts.Power) != 0 ? "a power meter" : "a sensor")})" : a)))); L();
        L("SECONDS FROM A CHANGED SLOPE TO CHANGED WATTS (from the first order with another slope, which then moves by 1.5% a second up and 5% down; watts for the same wheel speed, 15% or more off)");
        foreach (int i in new[] { First(1) + 1, First(1) + 2, First(2) + 1, First(2) + 2 }) L($"  {Named(s_all[i]),-54}{(answers[i] is not { } a ? "not measured" : a >= Never ? "no change seen" : Sec(a))}"); L();
        L("AFTER THE WORD STOP (counted from the word on the screen, so the time the rider took is in it)");
        L(stop is not { Tried: true } t ? "  not measured" : $"  wheel begins to slow {Sec(t.Slowing)}, watts at 0 {Sec(t.Watts)}, cadence at 0 {Sec(t.Cadence)}, told to go flat {Sec(t.Light)}, watched for {F(t.End)} s"); L();
        L("STEADY STRETCHES (last seconds of each; pull is newtons at the wheel where its speed is known; gear is wheel turns for one of the pedals, wheel of 2.1 m)"); L("  what                                                    slope   held  watts    rpm   km/h   pull   gear  rpm at 0");
        for (int i = 0; i < s_all.Length; i++) if (levels[i] is { } l) L($"  {Named(s_all[i]),-54}{F(l.Slope * 100) + "%",6}{F(l.Hold, "0"),7}{F(l.Watts, "0"),7}{(l.Cadence < 0 ? "-" : F(l.Cadence, "0")),7}{F(l.Wheel * 3.6f),7}{F(l.Pull),7}{(l.Cadence > 0 && l.Wheel > 0 ? F(l.Wheel / 2.105f / l.Cadence * 60, "0.00") : "-"),7}{F(l.Gone * 100, "0") + "%",10}");
        var kilos = new[] { Kilos(Of(1).Hill, Of(1).Before), Kilos(Of(2).Hill, Of(2).Before) }; if (kilos.Any(k => k > 0)) L($"  By these hills the trainer reckons with {string.Join(" and ", kilos.Where(k => k > 0).Select(k => F(k, "0")))} kg of bike and rider.");
        L("  The held watts are 35% and 50% of the one-hour power in the options. The weight of the rider is not in this file."); L();
        L("STEERING"); for (int i = 0; i < 2; i++) L($"  {(i == 0 ? "left" : "right")}: {(hands[i] is { } h ? $"{(h.Wrong ? "the other side came" : "came")} from {h.By} after {F(h.After)} s" : waited[i] ? "nothing came" : "not asked")}"); L();
        if (notes.Count > 0) { L("NOTES"); foreach (string n in notes) L("  " + n); L(); }
        L("EVERYTHING THAT ARRIVED (seconds; told slope in % or held watts as w; watts; rpm; km/h; why it was light)"); int m = 0;
        for (int i = 0; i <= rows.Count; i++)
        {
            for (; m < marks.Count && marks[m].Row <= i; m++) L($"# {F(marks[m].At)} {marks[m].Say}"); if (i == rows.Count) break;
            var r = rows[i]; L($"{F(r.At, "0.00")};{(r.Hold > 0 ? F(r.Hold, "0") + "w" : F(r.Slope * 100))};{F(r.Watts, "0")};{(r.Cadence < 0 ? "-" : F(r.Cadence, "0"))};{F(r.Wheel * 3.6f)}{(r.Easing == Easing.None ? "" : ";" + r.Easing)}");
        }
        return s.ToString();
    }
}
