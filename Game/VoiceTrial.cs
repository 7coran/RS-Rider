using Rider.Bike;
using Rider.Rules;
using Rider.Voice;
using Sapien.Engine;
using Bend = Rider.Game.Turn;

namespace Rider.Game;

/// <summary>`Rider voice [OUT -ui 0,1,2]`: every spoken command as if it had been heard, by a made-up rider in the world: what it does, how it is taken back, and what a no stops. No microphone is opened. With OUT, pictures of the pages and of the sign.</summary>
static class VoiceTrial
{
    [Verb("voice")]
    public static int Run(string[] args)
    {
        string? dir = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : null; bool good = true; if (dir != null) Directory.CreateDirectory(dir);
        if (dir != null && Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        if (dir == null) good = Commands(args); else foreach (string ui in (Start.Option(args, "-ui") ?? "0,1,2").Split(',')) Pictures(args, dir, int.Parse(ui));
        return good ? 0 : 1;
    }

    /// <summary>Somebody who rides, and whom the game hears.</summary>
    sealed class Rider1 : IDisposable
    {
        public readonly KeyLegs Legs = new(); public readonly Play Play; public readonly Spoken Voice; public readonly Old.Wants Wants = new(); public bool Rides; public string Window = ""; public int Left, Asked; public readonly List<string> Tones = [], Kept = []; const float Dt = 1 / 60f;
        public Rider1(string[] args)
        {
            Play = Start.Game([.. args, "-ftp", "200"], Legs, null); Play.Guided = false; Legs.Effort = 0.6f;
            // without a screen its windows are names
            Quick[] deeds = []; Voice = new(Play, Wants, ears => ears.Pretend(true)) { Window = () => Play.Menu.Shown ? "routes" : Window, Leaves = () => Left++, Changed = () => Kept.Add("changed"), Tone = Tones.Add };
            Voice.Offers = () => deeds.Length; Voice.Take = i => { Window = ""; deeds[i].Go(); }; Voice.Open = w => { if (w == "ask") Asked++; if (w == "next") { Play.Adventure(); deeds = Play.QuickDeeds(); } Window = w; }; Voice.Shut = () => { if (Play.Menu.Shown) { Play.Menu.Close(); return true; } bool was = Window != ""; Window = ""; return was; };
        }
        public void Step() { Voice.Step(Dt, Rides); if (!Rides) return; Play.Bike.Pump(_t += Dt); Play.Step(Dt); Play.Chess.Step(); if (Quiet && Play.Said != null) Play.Next(); if (Quiet && Play.Choices.Length > 0) Play.Choose(0); if (Play.Grown != null) Play.Read(); } double _t; public bool Quiet = true;
        public void Go(double seconds) { for (double s = 0; s < seconds; s += Dt) Step(); }
        public bool Until(Func<bool> done, double most) { for (double s = 0; !done() && s < most; s += Dt) Step(); return done(); }
        public void Say(string id) { Voice.Ears.Pretend(new Heard(id, id, 0.9f)); Step(); }
        public void Dispose() { Voice.Dispose(); Play.Bike.DisposeAsync().AsTask().Wait(1000); }
    }

    static bool Commands(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        using var r = new Rider1(args); var (p, v, w) = (r.Play, r.Voice, r.Wants); var ears = v.Ears;

        // ---- on and off
        r.Go(1); Good("off at the start", !v.On && !ears.Listening); v.Toggle(); Good("the first time it asks, and is still off", r.Asked == 1 && !v.On); r.Window = "";
        v.Yes(); r.Go(0.5); Good("yes on the first page opens nothing yet", v.On && !ears.Listening && w.VoiceYes && r.Kept.Count == 1); r.Rides = true; r.Go(0.1); Good("the ride does", ears.Listening);
        v.Toggle(); r.Go(0.1); Good("the switch closes it", !ears.Listening && !v.On); v.Button(); Good("and the button then only says so", v.Said.Contains("off") && !ears.Listening); v.Toggle(); r.Go(0.1); Good("after one yes it opens straight away", ears.Listening && r.Asked == 1);
        r.Rides = false; r.Step(); Good("the first page closes it", !ears.Listening && !v.On); r.Say("stop"); Good("and nothing said there counts", !p.Paused); r.Rides = true; r.Go(0.5); Good("the next ride begins without it", !v.On && !ears.Listening);
        r.Rides = false; r.Step(); w.VoiceAlone = true; r.Rides = true; r.Go(0.1); Good("unless it may turn on by itself", ears.Listening);
        w.VoiceByButton = true; r.Step(); Good("by button the name doesn't count", ears.OnlyAsked); v.Button(); Good("and the button does", ears.Attends); w.VoiceByButton = false;
        r.Step(); Good("a tone says that it listens", r.Tones.Contains("listens")); r.Say(""); Good("what wasn't clear is said so", v.Said == "Didn't catch that" && v.Wrong && r.Tones[^1] == "missed");

        // ---- left and right: far ahead, and with the fork reached
        Good("the ride rolls", r.Until(() => p.Speed > 4, 20)); var roads = p.Roads;
        // stands them on a road whose end fits, so many metres before it
        bool Fork(float before, Func<Bend[], bool> fits)
        {
            r.Until(() => p.Game.Doing == Doing.Riding, 60); p.Wish = null;
            for (int i = 0; i < roads.All.Length * 2; i++) { float whole = roads.All[i / 2].Length; if (whole < before + 5) continue; p.Riding.Put(i / 2, i % 2 == 0, whole - before); if (fits(p.Riding.Ways())) { r.Go(0.1); return true; } }
            return false;
        }
        bool Both(Bend[] ways) => ways.Any(q => q.Angle < -28) && ways.Any(q => q.Angle > 28);
        foreach (var (id, side) in new[] { ("left", -1), ("right", 1) }) foreach (bool far in new[] { true, false })
        {
            if (!Fork(far ? 60 : 12, Both)) { Good($"a fork for {id}", false); continue; } float off = p.Riding.ToNext; r.Say(id); var to = p.Riding.Next; int road = p.Riding.Road; string says = v.Said;
            Good($"{id}, {off:0} m before the fork: \"{says}\"", p.Riding.Picked && to.Angle * side > 28); bool there = r.Until(() => p.Riding.Road != road, 300); Good("and that is the road that is ridden", there && p.Riding.Road == to.Road && p.Riding.Called == null);
        }
        if (Fork(30, Both)) { var led = p.Riding.Next; r.Say("left"); r.Say("undo"); Good("a chosen road is let go again", !p.Riding.Picked && p.Riding.Called == null && v.Said == "Taken back"); r.Say("straight"); Good("straight on", p.Riding.Picked && MathF.Abs(p.Riding.Next.Angle) == p.Riding.Ways().Min(q => MathF.Abs(q.Angle))); }
        // the first junction has nothing to the left, and the one behind it does
        bool Later(Bend[] ways) { if (ways.Any(q => q.Angle < -12) || ways.Length < 2) return false; var on = ways.MinBy(q => MathF.Abs(q.Angle)); var (road, forward, along) = (p.Riding.Road, p.Riding.Forward, p.Riding.Along); p.Riding.Put(on.Road, on.Forward, 0); bool then = p.Riding.Ways().Any(q => q.Angle < -28); p.Riding.Put(road, forward, forward ? along : roads.All[road].Length - along); return then; }
        if (Fork(20, Later)) { r.Say("left"); Good($"no road to the left at this one: it stands for the next that has one", !p.Riding.Picked && p.Riding.Called == -1); Good("and is taken there", r.Until(() => p.Riding.Called == null, 900)); }

        // ---- turn, stop, go on
        r.Go(3); bool forward = p.Riding.Forward; r.Say("round"); Good("turn round", p.Riding.Forward != forward); r.Say("undo"); Good("and back", p.Riding.Forward == forward);
        r.Until(() => p.Speed > 3, 20); r.Say("stop"); double from = p.Time; r.Until(() => p.Speed == 0, 5); Good($"stop, after {p.Time - from:0.0} s", p.Paused && p.Speed == 0); double stood = p.Time; var at = p.Riding.At; r.Go(4); Good("the world waits, also while the legs still spin out", p.Time == stood && p.Riding.At == at && p.Paused); Good("and the pedals are light", p.Now.Easing == Easing.RiderStopped);
        r.Say("on"); r.Go(3); Good("go on", !p.Paused && p.Speed > 1); r.Say("stop"); r.Go(1); r.Say("undo"); Good("stop, taken back", !p.Paused); r.Say("stop"); r.Go(2); r.Legs.Effort = 0; r.Go(4); Good("whoever rests stays standing", p.Paused); r.Legs.Effort = 0.6f; r.Go(4); Good("and pedalling again goes on without a word", !p.Paused);
        r.Say("stop"); r.Go(2); p.Bike.Press(Press.Ok); r.Go(0.1); Good("so does Enter", !p.Paused);

        // ---- windows
        foreach (string s in new[] { "map", "statistics", "say" }) { r.Say(s); Good($"{s} opens", r.Window == s); r.Say(s == "map" ? "undo" : "close"); Good("and shuts", r.Window == ""); } r.Say("routes"); int row = p.Menu.At; r.Say("right"); r.Go(0.1); Good("routes, and right goes on in the list", p.Menu.Shown && p.Menu.At != row); r.Say("close"); Good("and shuts", !p.Menu.Shown);
        float music = w.MusicLoud; r.Say("louder"); Good($"music louder: {v.Said}", w.MusicLoud > music); r.Say("quieter"); r.Say("quieter"); Good($"and quieter: {v.Said}", w.MusicLoud < music); float low = w.MusicLoud; r.Say("quieter"); r.Say("undo"); Good("and back", w.MusicLoud == low);

        // ---- the bank
        r.Until(() => p.Game.Doing == Doing.Riding && p.Wish == null, 60); r.Say("bank"); Good("to the bank at once when nothing is dropped for it", p.Wish?.Kind == "bank" && v.Coming == ""); r.Say("undo"); Good("and the wish is taken back", p.Wish == null);
        var mine = p.Roads.Spots.First(s => s.What == "mine"); p.Lead(mine); r.Say("bank"); r.Say("undo"); Good("with the one that was there before", p.Wish == mine);
        p.Do(mine); r.Voice.Do("on"); p.Travel(true, false); Good("at work", r.Until(() => p.Game.Work != null, 2400)); r.Say("bank"); r.Go(1); Good($"from work it says so first: \"{v.Coming}\"", v.Coming != "" && p.Game.Work != null && ears.Phrases.Select(q => q.Id).SequenceEqual(["yes", "no"])); r.Say("no"); r.Go(4); Good("no, and the work goes on", v.Coming == "" && p.Game.Work != null);
        r.Say("bank"); p.Bike.Press(Press.Back); r.Go(4); Good("Back is a no as well", p.Game.Work != null); r.Say("bank"); r.Go(3.3); Good("silence, and three seconds later it happens", p.Game.Work == null && p.Wish?.Kind == "bank");
        r.Say("undo"); p.Do(mine); r.Until(() => p.Game.Work != null, 2400); r.Say("bank"); r.Say("yes"); Good("yes, and it happens at once", p.Game.Work == null && p.Wish?.Kind == "bank"); p.Lead((Spot?)null);
        p.Do(mine); r.Until(() => p.Game.Work != null, 2400); r.Say("away"); r.Go(3.3); Good("leave this", p.Game.Work == null);

        // ---- what next
        r.Say("next"); Good($"what next opens the list: {string.Join(", ", ears.Phrases.Take(4).Select(q => q.Says[0]))}", r.Window == "next" && ears.Attends); r.Say("1"); Good("and a number begins it", r.Window == "" && p.Tour.On); r.Go(1); p.Tour.Hold(); r.Say("on"); Good("a trip that waits goes on", p.Tour.Goes); r.Say("undo"); Good("and waits again", p.Tour.Held); r.Say("9"); Good("a number that isn't there does nothing", v.Wrong); p.Tour.Clear();

        // ---- the two doors
        r.Until(() => p.Game.Doing == Doing.Riding, 60); r.Say("ride"); r.Go(1); r.Say("no"); r.Go(4); Good("just ride, and no", !p.JustRiding); r.Say("ride"); r.Go(3.3); Good("just ride", p.JustRiding); r.Say("undo"); Good("and back", !p.JustRiding); r.Say("ride"); r.Say("yes"); r.Say("adventure"); r.Go(3.3); Good("adventure", !p.JustRiding);

        // ---- a fight
        p.Do(p.Roads.Spots.First(s => s.What == "rat")); Good("a fight", r.Until(() => p.Game.Fight != null, 2400)); if (p.Game.Fight is { } f)
        {
            f.Health = f.MaxHealth; f.FoeHealth = f.Foe.Health; r.Step(); Good("no road, no bank and no door in a fight", !v.May("bank") && !v.May("ride") && !v.May("finish") && v.May("left"));
            (f.Next, f.Until) = (Blow.SweepLeft, 3.5f); r.Say("right"); float steer = p.Now.Steer; Good("a dodge that is said early holds until the blow has landed", steer > 0.9f && r.Until(() => f.Met + f.Missed > 0, 6) && f.Met == 1); r.Go(1); Good("and then lets go", p.Now.Steer == 0);
            (f.Next, f.Until) = (Blow.Ease, 8); f.FoeHealth = f.Foe.Health; r.Say("left"); r.Go(0.3); steer = p.Now.Steer; r.Go(1); Good("else it is a moment", steer < -0.9f && p.Now.Steer == 0);
            f.Food = 2; f.Health = f.MaxHealth * 0.6f; r.Step(); Good("eat can be said", v.May("eat")); r.Say("eat"); r.Go(0.3); Good("and is done", f.Food == 1); f.Spirit = 1; f.FoeHealth = f.Foe.Health; r.Step(); Good("so can the special attack", v.May("special")); r.Say("special"); r.Go(0.3); Good("which spends the spirit", f.Spirit < 1);
            f.Health = f.MaxHealth; float health = f.Health; r.Say("stop"); r.Go(8); Good("stop in a fight: the foe waits too", p.Game.Fight == f && f.Health >= health - 0.5f && p.Paused); r.Say("on"); r.Go(0.5); Good("and goes on", !p.Paused);
        }
        r.Legs.Effort = 1; r.Until(() => p.Game.Doing == Doing.Riding, 600); r.Legs.Effort = 0.6f;

        // ---- a question of the game
        r.Quiet = false; var asks = typeof(Play).GetProperty(nameof(Play.Choices))!; asks.SetValue(p, new Choice[] { new("Yes, I'll do it", "", []), new("What's in it for me?", "", []), new("No", "", []) }); int picked = -1; typeof(Play).GetField("_picks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(p, (Action<int>)(i => picked = i));
        typeof(Play).GetField("_chooseFor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(p, 60f); r.Step(); Good("an answer has a number", v.May("3") && !v.May("4") && v.Hints.SequenceEqual(["one", "two", "three"])); r.Say("2"); Good($"and is given: \"{v.Said}\"", picked == 1); r.Quiet = true;

        // ---- a route
        r.Until(() => p.Game.Doing == Doing.Riding, 60); p.Routes.Begin(p.Routes.All.First(o => o.Riders == 0 && p.Routes.Open(o))); if (r.Until(() => p.Routes.Now == RouteRide.Stage.On, 2400))
        {
            r.Go(2); r.Say("left"); r.Go(1); Good("on a route left only moves over", p.Routes.Now == RouteRide.Stage.On && !p.Riding.Picked); r.Say("round"); r.Say("no"); Good("turning round there is asked first", p.Routes.Now == RouteRide.Stage.On); r.Say("stop"); r.Go(15); r.Say("on"); r.Go(1); Good("a long stop costs the time and not the route", p.Routes is { Now: RouteRide.Stage.On, Clean: false }); r.Say("away"); r.Go(3.3); Good("leave this", p.Routes.Now == RouteRide.Stage.None);
        }
        else Good("a route", false);

        // ---- another way to play, plugged in
        var own = (v.Others, v.OthersDo); string moved = ""; Phrase[] moves = [new("e2e4", "pawn to e four"), new("left", "left")]; v.Others = () => moves; v.OthersDo = (id, _) => { if (!moves.Any(m => m.Id == id)) return false; moved = id; return true; }; r.Go(0.5); Good("a chess board takes the place of the steering words", v.May("e2e4") && !v.May("round") && ears.Phrases.Count(q => q.Says.Contains("left")) == 1 && v.May("stop")); r.Say("e2e4"); Good("and gets what is its own", moved == "e2e4"); (v.Others, v.OthersDo) = own; r.Go(0.5); Good("then they are back", v.May("round") && !v.May("e2e4"));

        // ---- chess: only what is legal, shown and named first
        var c = p.Chess; c.Colour = 0; c.Shows = () => c.Open = true; c.Shuts = () => c.Open = false; c.Begin(Rules.Chess.Players.All[0]); r.Until(() => p.Game.Doing == Doing.Riding && p.Choices.Length == 0, 60); r.Say("chess"); r.Go(0.5); Good("play chess shows the board", c.Open && c.MyTurn);
        void Call(string says, bool sure = true) { var q = ears.Phrases.FirstOrDefault(q => q.Says.Contains(says)); if (q == null) { Good($"\"{says}\" can be said", false); return; } v.Ears.Pretend(new Heard(q.Id, says, sure ? 0.9f : 0.2f)); r.Step(); }
        bool Can1(string says) => ears.Phrases.Any(q => q.Says.Contains(says));
        Good("the twenty first moves, and none of the others", Can1("knight to eff three") && Can1("ee four") && !Can1("ee five") && !Can1("queen to dee four") && !Can1("round") && Can1("stop") && !Can1("castle"));
        Call("knight to eff three"); Good($"a move is named and shown first: \"{v.Coming}\"", v.Coming == "Knight to f3" && !v.Asks && c.Shown != null && c.Match.Moves.Count == 0); r.Say("no"); Good("no, and it never was", c.Shown == null && c.Match.Moves.Count == 0); r.Go(4); Good("nor does it come later", c.Match.Moves.Count == 0);
        Call("ee four", false); Good($"what was only guessed asks: \"{v.Coming}\"", v.Asks && c.Shown != null); r.Go(9); Good("and silence is a no", c.Match.Moves.Count == 0 && c.Shown == null); Call("ee four"); Call("dee four"); Good("another move takes its place", v.Coming == "Pawn to d4"); r.Go(3.3); Good("silence, and it is made", c.Match.Moves.Count == 1);
        r.Say("undo"); Good("undo", c.Match.Moves.Count == 0); r.Go(0.5); Call("ee four"); r.Say("yes"); Good("yes makes it at once", c.Match.Moves.Count == 1);
        r.Say("resign"); Good("giving up asks", v.Asks && c.Going); r.Say("no"); Good("and a no plays on", c.Going); r.Say("close"); r.Go(0.5);
        Good("close puts the board away, and the road's words are back", !c.Open && Can1("turn round"));
        // positions that are rare enough to be made up: the words alone
        List<(string, string, char, char, char)> few = [("b1", "d2", 'N', '\0', '\0'), ("f3", "d2", 'N', '\0', '\0'), ("e1", "g1", 'K', '\0', '\0'), ("e1", "c1", 'K', '\0', '\0'), ("d4", "e5", 'P', 'P', '\0'), ("f3", "e5", 'N', 'P', '\0'), ("g7", "g8", 'P', '\0', 'Q'), ("g7", "g8", 'P', '\0', 'N')];
        var words = ChessWords.Phrases(few, "e5"); string Fits(string says) => string.Join(" or ", ChessWords.Of(words.Find(q => q.Says.Contains(says))?.Id ?? "", few).Select(q => ChessWords.Shown(q, true)));
        foreach (var (says, means) in new[] { ("knight to dee two", "Knight b1 to d2 or Knight f3 to d2"), ("knight bee to dee two", "Knight b1 to d2"), ("castle", "Castle king side or Castle queen side"), ("castle long", "Castle queen side"), ("take the pawn", "Pawn d4 takes e5 or Knight f3 takes e5"), ("take it", "Pawn d4 takes e5 or Knight f3 takes e5"), ("dee takes ee five", "Pawn d4 takes e5"), ("gee eight", "Pawn g7 to g8, queen"), ("gee eight knight", "Pawn g7 to g8, knight") }) Good($"\"{says}\": {Fits(says)}", Fits(says) == means);
        Good("no words stand twice", words.SelectMany(q => q.Says).GroupBy(q => q).All(g => g.Count() == 1) && ChessWords.Written("knight to eff three") == "knight to f3");

        good &= Evening(r, Call, Can1, Start.Option(args, "-lists"));

        // ---- the list costs nothing while nothing changes
        r.Step(); long before = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 1000; i++) v.Step(0, true); long bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000; Good($"{bytes} bytes a frame while nothing changes", bytes < 64);
        var twice = Spoken.All.SelectMany(c => c.Says).GroupBy(s => s).Where(g => g.Count() > 1).Select(g => g.Key).ToArray(); Good("no words belong to two commands" + string.Concat(twice.Select(t => " " + t)), twice.Length == 0);

        // ---- the end
        r.Say("finish"); r.Go(9); Good("finish the ride, and silence is a no", r.Left == 0 && v.Coming == ""); r.Say("finish"); r.Say("no"); Good("so is no", r.Left == 0); r.Say("finish"); r.Say("yes"); Good("only a yes ends it", r.Left == 1);
        r.Say("stop"); v.Leave(); r.Step(); Good("whoever leaves standing still has their pedals back", !p.Paused && p.Now.Easing != Easing.RiderStopped || !p.Paused); Good("nobody listens afterwards", !ears.Listening || w.VoiceAlone);
        return good;
    }

    /// <summary>An evening at the board by voice alone: open, puzzles, help, the next one, a game of three minutes, once more, close. Whoever plays it only speaks and pedals.</summary>
    /// <param name="lists">A folder for all that could be said at four moments of it, for `Tests/Voice hear -list`.</param>
    static bool Evening(Rider1 r, Action<string, bool> call, Func<string, bool> can, string? lists)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        var (p, v, ears) = (r.Play, r.Voice, r.Voice.Ears); var c = p.Chess; List<string> aloud = []; bool talks = false; string page = "ChessFirst"; c.Says1 = w => aloud.Add(string.Join(' ', w)); c.Speaks = () => talks;
        // the pages of the board, as the screen turns them
        c.StopPuzzles(); c.Shows = () => (c.Open, c.Page) = (c.Going || c.Mode == ChessMode.Puzzles, c.Going || c.Mode == ChessMode.Puzzles ? null : page); c.Shuts = () => (c.Open, c.Page) = (false, null); c.Turns = to => (c.Open, c.Page) = (to == "", to switch { "" => null, "first" => "ChessFirst", "people" => "ChessPeople", "fast" => "ChessMinutes", "kinds" => "ChessKinds", _ => "ChessSays" }); c.Sit = q => { c.Begin(q); c.Turns(""); };
        void List(string name) { if (lists == null) return; r.Go(0.4); Directory.CreateDirectory(lists); File.WriteAllLines(Path.Combine(lists, name + ".txt"), ears.Phrases.Select(q => $"{q.Id}\t{(q.Guess ? 1 : 0)}\t{string.Join('|', q.Says)}")); }
        void Say(string says, bool sure = true) { r.Go(0.4); call(says, sure); r.Go(0.4); } string Way((string From, string To, char Piece, char Taken, char Promotes) w) => ears.Phrases.Where(q => ChessWords.Of(q.Id, c.Ways).Count == 1 && ChessWords.Of(q.Id, c.Ways)[0] == w).Select(q => q.Says[0]).FirstOrDefault() ?? "";
        void Solves() { for (int i = 0; i < 8 && !c.PuzzleOver; i++) { r.Until(() => c.MyTurn, 5); if (c.PuzzleOver) break; r.Go(0.4); var m = c.Puzzle!.Moves[c.Match.Moves.Count]; var way = c.Ways.First(w => w.From == Rules.Chess.Move.Name(m.From) && w.To == Rules.Chess.Move.Name(m.To) && w.Promotes == "\0PNBRQK"[(int)m.Promotes]); call(Way(way), true); r.Go(0.3); } }

        // ---- hands-free: what is clear is done at once, what isn't is asked aloud
        c.HandsFree = true; r.Until(() => p.Game.Doing == Doing.Riding && p.Choices.Length == 0, 60); c.Resign(); r.Go(1); Good("nobody listens for chess on the road", !can("take back") && can("chess puzzles"));
        r.Say("chess"); r.Go(0.5); Good("play chess opens the first page, and its words need no name", c.Page == "ChessFirst" && ears.Attends && can("puzzles") && can("three minutes") && can("play gunther") && can("play the duck five minutes") && !can("knight to eff three"));
        List("page"); Say("puzzles"); List("puzzle"); Good($"puzzles: {c.Puzzle?.Kind}", c is { Open: true, Mode: ChessMode.Puzzles, MyTurn: true } && can("skip") && can("show me") && can("hint") && !can("i resign")); aloud.Clear();
        Say("hint"); Good($"a hint says which man: \"{string.Join(", ", aloud)}\"", c.Nudge != null && aloud.Count == 1 && !aloud[0].Contains(' ')); aloud.Clear(); Say("hint"); Good($"and once more the move: \"{string.Join(", ", aloud)}\"", c.Hinted != null && aloud.Count == 1 && !can("hint"));
        var first = c.Puzzle; Solves(); Good($"solved by voice, {first!.Moves.Length} moves", c.PuzzleState == PuzzleState.Solved && c.Puzzle == first); r.Go(3); Good("the next one comes by itself", c.Puzzle != first && c.MyTurn); first = c.Puzzle; Say("next puzzle"); Good("skip, and another lies there", c.Puzzle != first && c.MyTurn);
        Say("show me"); Good("show me plays the answer", r.Until(() => c.PuzzleOver, 15) && c.PuzzleState == PuzzleState.Shown); first = c.Puzzle; Say("next"); Good("next", c.Puzzle != first && c.PuzzleState == PuzzleState.Asks); Say("puzzles forks"); Good("only forks", c.Kind == "fork" && c.Puzzle?.Kind == "fork"); aloud.Clear(); Say("say it again"); Good($"say it again: \"{string.Join(", ", aloud)}\"", aloud.Count == 1);

        // ---- a fast game
        Say("three minutes"); Good($"a game of three minutes against {c.Other?.Name}", c is { Mode: ChessMode.Game, Going: true, Timed: 3, Open: true }); r.Until(() => c.MyTurn, 30); r.Go(0.5);
        int n = c.Match.Moves.Count; Call1("ee four", "ee five"); Good("a move that was clear is made at once", c.Match.Moves.Count > n && v.Coming == ""); r.Until(() => c.MyTurn, 30); r.Go(0.3); List("game"); Good("and on the rider's move nobody has to say the name", ears.Attends && c.MyTurn);
        n = c.Match.Moves.Count; aloud.Clear(); var some = c.Ways.First(w => w.Piece == 'N'); string said = Way(some); call(said, false); r.Go(0.1); Good($"half heard, it asks: \"{string.Join(", ", aloud)}\"", v.Asks && c.Match.Moves.Count == n && aloud.Count == 1 && aloud[0].StartsWith("did_you_say") && c.Shown != null);
        talks = true; r.Go(2); Good("while it speaks nobody listens, and the question waits", ears.Deaf && v.Left > 0.95f); talks = false; r.Go(0.5); Good("then the ears are open again", !ears.Deaf && ears.Attends); r.Say("no"); Good("no, and the move never was", c.Match.Moves.Count == n && c.Shown == null); call(said, false); r.Say("yes"); Good("yes, and it is made", c.Match.Moves.Count > n);
        r.Until(() => c.MyTurn, 30); r.Go(0.4); Say("whose move"); Good($"whose move: {v.Said}", v.Said.StartsWith("Your move")); aloud.Clear(); Say("say it again"); Good($"their last move once more: \"{string.Join(", ", aloud)}\", {v.Said}", aloud.Count == 1); Say("how much time"); Good($"the clock: {v.Said}", v.Said.Contains("for you"));
        n = c.Match.Moves.Count; Say("take back"); Good("take back", c.Match.Moves.Count < n); var with = c.Other; Say("puzzles"); Good("puzzles in the middle of a game", c is { Mode: ChessMode.Puzzles, Waits: true }); Say("play reldo"); Good("another game asks first, because one waits", v.Asks && c.Other == with); r.Say("no"); Say("back to the game"); Good("and the game goes on as it was", c is { Going: true, Timed: 3 } && c.Other == with);
        Say("what can i say"); Good("the list of words lies on the board", c.Page == "ChessSays"); Say("go on"); Good("and goes away", c.Open && c.Going); int moves = 0; double from = p.Time;
        // to its end, every move by its words
        while (c.Going && p.Time - from < 900) { if (!c.MyTurn) { r.Step(); continue; } r.Go(0.3); if (!c.MyTurn) continue; var ways = c.Ways; var way = ways.OrderByDescending(w => "PNBRQ".IndexOf(w.Taken) * 10 + (w.Promotes == 'Q' ? 50 : 0) + w.To[1] % 3).FirstOrDefault(w => Way(w) != ""); if (way.From == null) { c.Resign(); break; } call(Way(way), true); moves++; r.Go(0.1); }
        Good($"played to the end, {moves} moves called out: {c.Match.Outcome} by {c.Match.Why}", !c.Going && moves > 0); aloud.Clear(); r.Go(0.5); List("over"); Good("once it is over: again, somebody else, or puzzles", can("again") && can("play the banker") && can("puzzles")); Say("again"); Good("again", c is { Going: true, Timed: 3 } && c.Other == with && c.Match.Moves.Count <= 1);
        Say("i resign"); Good($"giving up asks aloud: \"{string.Join(", ", aloud)}\"", v.Asks && aloud.Contains("give_up")); r.Say("yes"); Good("and only a yes does it", !c.Going); Say("play gunther five minutes"); Good("somebody else, for longer", c is { Going: true, Timed: 5, Other.Id: "gunthor" }); Say("close"); Good("close, and the road is back", !c.Open && c.Page == null && can("turn round")); r.Go(3);

        // ---- by hand as well: without hands-free nothing changes
        c.HandsFree = false; r.Say("chess"); r.Go(0.5); r.Until(() => c.MyTurn, 30); Good("play chess goes back to the game that waits", c is { Open: true, Going: true }); n = c.Match.Moves.Count; Call1("ee four", "ee five"); Good("without hands-free there is a moment for a no", v.Coming != "" && c.Match.Moves.Count == n); r.Say("no"); Say("show the menu"); Say("fast game"); Good("the pages, one after the other", c.Page == "ChessMinutes"); Say("another player"); Say("romeo"); bool waited = v.Asks; if (waited) r.Say("yes"); Good($"a name on the page of people{(waited ? ", after a yes" : "")}", c is { Going: true, Timed: 0, Other.Id: "romeo" }); r.Say("close"); r.Go(1);
        c.Says1 = null; c.Speaks = null; return good;
        void Call1(params string[] any) { foreach (string s in any) if (can(s)) { call(s, true); return; } call(any[0], true); }
    }

    static void Pictures(string[] args, string dir, int ui)
    {
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.6f }; var play = Start.Game([.. args, "-ftp", "200"], legs, null); play.Guided = false; string? only = Start.Option(args, "-only");
        using var foot = new OnFoot(play.Bike, Path.Combine(dir, "jog.json"), _ => throw new IOException("a trial has no camera")); var wants = new Old.Wants { Size = ui, Met = true }; var begin = new Begin(play.Bike, foot, legs, Mode.Bike) { Wants = wants, Hero = play.Hero, Grey = play.Level == null, Ready = true, Play = play }; begin.Show();
        var view = new View(gpu, play, 0, foot, begin, wants); view.Frame(0.1f, null); view.Load(); var screen = view.Screen; using var voice = new Spoken(play, wants, ears => ears.Pretend(true, 0.55f)); screen.Listen(voice); double t = 0; const float dt = 1 / 60f;
        void Step() { legs.Effort = 0.6f; play.Bike.Pump(t += dt); foot.Step(dt); begin.Step(dt); voice.Step(dt, !begin.Open); if (!begin.Open) { play.Step(dt); if (play.Said != null) play.Next(); } } void Go(double s) { for (double e = t + s; t < e;) Step(); }
        void Shot(string name) { if (only != null && !only.Split(',').Contains(name)) return; view.Cut(); for (int i = 0; i < 3; i++) view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir, $"voice-{name}-{ui}.png"), view.Picture()); Console.WriteLine($"{name}-{ui}"); }
        void Say(string id) { voice.Ears.Pretend(new Heard(id, id, 0.9f)); Step(); }

        screen.ShowSection("Game", "Voice"); Shot("options-first"); voice.Toggle(); Shot("ask-first"); screen.PressFirst(Press.Back); begin.Go(true); Go(6); screen.ShowSection("Game", "Voice"); Shot("options"); voice.Toggle(); Shot("ask"); voice.Yes(); screen.Escape(); Go(0.2); Shot("options-on"); if (screen.TooLong) Console.WriteLine("WRONG  the voice options have more lines than there is room for"); screen.ShowSection("Help", "More keys"); Shot("options-help"); screen.Escape();
        Go(6); Shot("idle"); voice.Ears.Attend(1e6f); Go(0.1); Shot("listening"); screen.AllStatistics(0); Go(0.1); Shot("listening-window"); screen.Escape(); Say("say"); Shot("help"); screen.Escape(); Go(5);
        Say("next"); Shot("next"); screen.Escape(); Say("left"); Shot("understood"); Say(""); Shot("missed"); Say("map"); Shot("map"); screen.AllStatistics(0); Say("finish"); Shot("finish-window"); Say("no"); screen.Escape(); Say("ride"); Go(1); Shot("coming"); Say("no"); Go(4); Say("finish"); Shot("finish"); Say("no");
        void Look() { for (int i = 0; i < 3; i++) { view.Frame(1 / 30f, null); Go(0.3); } } void Call(string says) { voice.Ears.Pretend(new Heard(voice.Ears.Phrases.First(q => q.Says.Contains(says)).Id, says, 0.9f)); Step(); } var chess = play.Chess;
        view.Frame(1 / 30f, null); wants.ChessColour = chess.Colour = 0; Say("chess"); Look(); chess.Begin(Rider.Rules.Chess.Players.All[0]); foreach (string m in new[] { "e2e4", "e7e5", "g1f3", "b8c6", "d2d4", "e5d4" }) chess.Match.Play(new((byte)Rider.Rules.Chess.Move.Square(m[..2]), (byte)Rider.Rules.Chess.Move.Square(m[2..]), Rider.Rules.Chess.Man.None));
        Say("close"); Say("chess"); Look(); voice.Ears.Attend(1e6f); Shot("chess"); Call("bishop to see four"); Shot("chess-move"); Say("no"); Call("take the pawn"); Shot("chess-which"); Say("2"); Shot("chess-made"); Say("close"); Look();
        // the evening again, on the screen's own pages; what is wrong here is a page that didn't turn
        void On(string what, bool ok) { if (!ok) Console.WriteLine($"WRONG  {what}: page \"{screen.ChessOpen}\", {chess.Mode}, {chess.Match.Moves.Count} moves"); } void Said(string says) { Look(); if (voice.Ears.Phrases.Any(q => q.Says.Contains(says))) Call(says); else On($"\"{says}\" can't be said", false); Look(); }
        if (only == null || only.Contains("evening"))
        {
            wants.ChessHands = true; Say("chess"); Look(); On("the game that waits", chess is { Open: true, Going: true }); Said("show the menu"); On("the first page", screen.ChessOpen == "ChessFirst"); Shot("evening-first"); Said("what can i say"); On("the list", screen.ChessOpen == "ChessSays"); Shot("evening-says"); Said("go on"); On("back at the board", chess.Open);
            Said("puzzles"); On("puzzles", chess is { Open: true, Mode: ChessMode.Puzzles }); Said("hint"); Shot("evening-puzzle"); var had = chess.Puzzle; Said("next puzzle"); On("the next one", chess.Puzzle != had && chess.Open); Said("play gunther three minutes"); On("a question first", voice.Asks); Shot("evening-asks"); Say("yes"); Look();
            On("a game of three minutes", chess is { Open: true, Going: true, Timed: 3, Other.Id: "gunthor" }); if (chess.MyTurn) { Said("ee four"); On("a move at once", chess.Match.Moves.Count > 0); } Shot("evening-game"); Said("i resign"); Say("yes"); Look(); On("given up", !chess.Going); Shot("evening-over"); Said("again"); On("again", chess is { Going: true, Timed: 3 }); Said("show the menu"); Said("fast game"); On("the minutes", screen.ChessOpen == "ChessMinutes"); Said("another player"); On("the people", screen.ChessOpen == "ChessPeople"); Said("which puzzles"); On("the kinds", screen.ChessOpen == "ChessKinds"); Said("forks"); On("forks", chess is { Open: true, Kind: "fork" }); Said("close"); On("shut", !screen.SheetOpen("chess")); wants.ChessHands = false;
        }
        Say("stop"); Go(6); Shot("standing"); Say("on"); Go(3); foot.Jogger.Who = new() { Ready = true }; foot.Jogger.Pretend(new Rider.Body.Sim.MadeUp { Middle = new(320, 215), PixelsAMetre = 190 }.Step(0, 1 / 30f), 640, 480); Go(0.2); Shot("camera"); foot.Leave(); Say("ride"); Say("yes"); Go(8); Shot("just");
        typeof(Ears).GetProperty(nameof(Ears.Trouble))!.SetValue(voice.Ears, "No microphone was found. Plug one in, or turn voice commands off."); Go(4); Shot("trouble"); Say("adventure"); Say("yes"); play.Do(play.Roads.Spots.First(s => s.What == "rat")); play.Travel(true, false); typeof(Ears).GetProperty(nameof(Ears.Trouble))!.SetValue(voice.Ears, null);
        for (double e = t + 1500; play.Game.Fight == null && t < e;) Step(); Go(4); Shot("fight"); play.Bike.DisposeAsync().AsTask().Wait(1000);
    }
}
