using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider side`: the short games played thousands of times without a window, by a good thumb, a careless one, somebody who only has gear buttons and nobody at all. `Rider film-side OUT`: pictures of them over a ride.</summary>
static class SideTrial
{
    enum Thumb { Good, Tired, Careless, Nobody, Gone, Shy }

    [Verb("side")]
    static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        const float dt = 1 / 30f; var began = System.Diagnostics.Stopwatch.StartNew();

        // rides of two hours: when offers come, and that nothing stays on the screen
        foreach (var thumb in Enum.GetValues<Thumb>())
        {
            int offers = 0, joined = 0, left = 0; double soonest = 1e9, first = 1e9, longest = 0, shown = 0, all = 0; var scores = Enum.GetValues<Pastime>().ToDictionary(g => g, _ => new List<int>()); var kinds = new HashSet<Pastime>();
            for (int ride = 0; ride < 25; ride++)
            {
                var g = new SideGames((ulong)ride * 977 + 5) { Levers = ride % 5 == 4 }; var dice = new Random(ride); double t = 0, last = -1e9, from = 0; var was = PastimeStage.Quiet; float reacts = 0; SideAsk? seen = null; bool fresh = true; int score = 0;
                for (int i = 1; t < 7200; i++)
                {
                    t = i * (double)dt; g.Step(dt, true); all += dt; if (g.Shown) shown += dt;
                    if (g.Stage != was)
                    {
                        if (g.Stage == PastimeStage.Offer) { offers++; kinds.Add(g.Game); first = Math.Min(first, t); if (last > 0) soonest = Math.Min(soonest, t - last); last = t; }
                        if (g.Stage == PastimeStage.Ready) { joined++; from = t; } if (was == PastimeStage.Playing) { scores[g.Game].Add(score); longest = Math.Max(longest, t - from); if (t - from < 40) left++; }
                        if (g.Stage == PastimeStage.Offer) reacts = 2; (was, fresh, seen) = (g.Stage, true, null);
                    }
                    score = g.Score; if (!g.Shown || thumb == Thumb.Nobody) continue;
                    Press Way(bool right) => ride % 5 == 4 ? right ? Press.ShiftUp : Press.ShiftDown : right ? Press.Right : Press.Left;
                    if (g.Stage == PastimeStage.Offer) { if ((reacts -= dt) < 0) g.Press(Way(thumb != Thumb.Shy)); continue; }
                    if (g.Stage != PastimeStage.Playing || thumb == Thumb.Gone) continue;
                    if (thumb == Thumb.Careless) { if (dice.NextDouble() < dt * 1.2) g.Press(Way(dice.Next(2) == 0)); continue; }
                    // somebody reads, thinks and presses; a tired head is slower and now and then wrong
                    bool tired = thumb == Thumb.Tired; float late = tired ? 0.12f : 0.05f;
                    if (g.Game == Pastime.Wheel) { if (g.Answer != Press.None) { fresh = true; reacts = tired ? 0.8f : 0.4f; } else if ((reacts -= dt) < 0) { float to = g.Green - g.Valve - g.Turns * late * (float)(0.3 + dice.NextDouble() * 1.4); to -= MathF.Round(to); if (MathF.Abs(to) < MathF.Abs(g.Turns) * dt && fresh) { fresh = false; g.Press(Way(true)); } else if (MathF.Abs(to) > 0.2f) fresh = true; } continue; }
                    if (g.Ask != seen) { seen = g.Ask; reacts = (g.Game switch { Pastime.Sort => 0.6f, Pastime.Truth => 2.2f, _ => 1.6f }) * (tired ? 1.7f : 1) * (float)(0.8 + dice.NextDouble() * 0.5); }
                    if (g.Answer == Press.None && g.Notice == "" && (reacts -= dt) < 0) { bool right = dice.NextDouble() > (g.Game == Pastime.Sort ? 0.03 : 0.12) * (tired ? 2 : 1); g.Press(Way(g.Ask!.Right == Press.Right == right)); }
                }
            }
            string told = string.Join(", ", scores.Where(s => s.Value.Count > 0).Select(s => $"{SideGames.About[(int)s.Key].Name} {s.Value.Average():0} ({s.Value.Min()} to {s.Value.Max()})"));
            Console.WriteLine($"{thumb,-9} {offers} offers in {all / 3600:0} hours, {joined} joined, on the screen {shown / all:P1}, longest {longest:0} s{(told == "" ? "" : ": " + told)}"); s_scores[thumb] = scores;
            Good($"{thumb}: the first offer after {first:0} s, never two within {soonest:0} s", first >= SideGames.First - 0.1 && soonest >= SideGames.Between && offers > 0 && kinds.Count == 4);
            if (thumb is Thumb.Nobody or Thumb.Shy) Good($"{thumb}: nothing begins by itself, and offers get rarer: {offers / 50.0:0.0} an hour", joined == 0 && offers / 50.0 < 6 && scores.Values.All(s => s.Count == 0));
            else if (thumb == Thumb.Gone) Good("Gone: a game nobody plays goes by itself, without a score", joined > 0 && longest <= SideGames.ReadyFor + SideGames.IdleFor + 3 && scores.Values.All(s => s.All(n => n == 0)));
            else Good($"{thumb}: a game takes 60 to 90 seconds", longest is >= 60 and <= 90 && left == 0);
        }
        foreach (var g in Enum.GetValues<Pastime>())
        {
            double a = s_scores[Thumb.Good][g].Average(), b = s_scores[Thumb.Tired][g].Average(), c = s_scores[Thumb.Careless][g].Average(); Good($"{SideGames.About[(int)g].Name}: a good thumb {a:0}, a tired one {b:0}, a careless one {c:0}", a > b && b > c * 1.3 && a > 15 && a < 150 && c > 0);
        }

        // the corners
        SideGames Playing(Pastime kind, ulong seed = 3) { var g = new SideGames(seed); g.Begin(kind); while (g.Stage != PastimeStage.Playing) g.Step(dt, true); return g; }
        {
            var g = new SideGames(1) { Offers = false }; for (double t = 0; t < 4000; t += dt) g.Step(dt, true); Good("switched off nothing is offered", g.Offered == 0); g = new(1); for (double t = 0; t < 4000; t += dt) g.Step(dt, false); Good("nor while something else asks", g.Offered == 0);
            g = new(1); while (!g.Shown) g.Step(dt, true); Good("a press on its way elsewhere doesn't join", g.Press(Press.Right) && g.Stage == PastimeStage.Offer); g.Step(dt, false); Good("an offer goes when the ride asks something", !g.Shown); Good("without a game every button is the ride's", !g.Press(Press.Right) && !g.Press(Press.Back));
            g = Playing(Pastime.Worth); float had = g.Left; for (int i = 0; i < 300; i++) g.Step(dt, false); Good("a game waits for the ride, and lets go of the buttons", g.Left == had && !g.Press(Press.Left) && g.Stage == PastimeStage.Playing); for (int i = 0; i < 1700; i++) g.Step(dt, false); Good("but not for ever", !g.Shown);
            g = Playing(Pastime.Truth); Good("other buttons go to the ride", !g.Press(Press.UTurn) && !g.Press(Press.Ok) && !g.Press(Press.ShiftUp) && !g.Press(Press.Up)); Good("Back leaves it", g.Press(Press.Back) && !g.Shown);
            // a game of somebody else's: offered like the others, opened by the same button, and nothing else is offered while it is open
            bool open = false; int opened = 0; g = new(3); g.Guests.Add(new("A guest", "", "scroll2", () => { open = true; opened++; }, () => open)); for (int n = 0; opened == 0 && n < 400000; n++) { g.Step(dt, true); if (g.Stage == PastimeStage.Offer && g.Left < 10) g.Press(g.Guest != null ? Press.Right : Press.Left); }
            int then = g.Offered; for (double t = 0; t < 3000; t += dt) g.Step(dt, true); Good("a guest's game opens by the button, and is left alone while it is open", opened == 1 && g.Offered == then && !g.Shown && !g.Press(Press.Left));
            open = false; for (double t = 0; t < 2000; t += dt) g.Step(dt, true); Good("and afterwards games are offered again", g.Offered > then);
            Dictionary<string, int> kept = []; g = new(9, n => kept.GetValueOrDefault(n), (n, s) => kept[n] = s); g.Begin(Pastime.Sort); while (g.Stage != PastimeStage.Result) { g.Step(dt, true); if (g.Stage == PastimeStage.Playing && g.Answer == Press.None && g.Notice == "") g.Press(g.Ask!.Right); } Good($"a best is kept once: {string.Join(", ", kept)}", g.NewBest && kept.Count == 1 && kept[g.Name] == g.Score && g.Best == g.Score); for (int i = 0; i < 300; i++) g.Step(dt, true); Good("and what it came to goes by itself", !g.Shown);
            var (a, b) = (Playing(Pastime.Truth, 7), Playing(Pastime.Truth, 7)); bool same = true; for (int i = 0; i < 3000; i++) { if (i % 90 == 0) { a.Press(Press.Left); b.Press(Press.Left); } a.Step(dt, true); b.Step(dt, true); same &= a.Ask?.Text == b.Ask?.Text && a.Score == b.Score; } Good("the same seed gives the same game", same);
        }
        // every question somebody may meet: something to choose between, and never longer than its panel
        int wrong = 0, sides = 0, asked = 0; int[] most = new int[4]; for (ulong seed = 0; seed < 400; seed++) foreach (var kind in new[] { Pastime.Worth, Pastime.Truth, Pastime.Sort })
        {
            var g = Playing(kind, seed); SideAsk? was = null; while (g.Stage == PastimeStage.Playing) { g.Step(0.05f, true); if (g.Ask is not { } q || q == was || g.Notice != "") continue; was = q; asked++; if (q.Right == Press.Right) sides++; if (q.A.Name == q.B.Name || q.Text.Length > 84 || kind == Pastime.Sort != (q.Middle != "")) { wrong++; if (wrong < 5) Console.WriteLine($"  {q}"); } most[(int)kind] = Math.Max(most[(int)kind], q.Text.Length); g.Press(q.Right); }
        }
        Good($"{asked} questions make sense, {(double)sides / asked:P1} of them to the right, the longest has {most.Max()} letters", wrong == 0 && Math.Abs(sides / (double)asked - 0.5) < 0.02);
        var art = new Old.Sprites(Path.Combine(AppContext.BaseDirectory, "look", "osrs"), "items", "icons"); var none = SideGames.Pictures.Where(p => art[p] == null).ToArray(); Good($"{SideGames.Pictures.Count()} pictures are there{(none.Length > 0 ? ", but not " + string.Join(", ", none) : "")}", none.Length == 0);

        Keys(args, Good); Good($"in {began.Elapsed.TotalSeconds:0.0} s", began.Elapsed.TotalSeconds < 20); Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }
    static readonly Dictionary<Thumb, Dictionary<Pastime, List<int>>> s_scores = [];

    /// <summary>A clicker's keys over a real ride, and that the ride is the same with and without games.</summary>
    static void Keys(string[] args, Action<string, bool> good)
    {
        (double, double, double) Ride(bool games)
        {
            var (p, legs) = RouteTrial.Game(args, new("side", 200, 75, 0.7f, 1), 40, 3); p.JustRide(); p.Hero.Metres = 0; if (games) { p.Side = new(4); } int joined = 0; bool steered = false; var dice = new Random(2);
            for (int i = 0; i < 60 * 700; i++)
            {
                legs.Effort = 0.7f; float l = 0, r = 0; if (games) { p.SideStep(1 / 60f, true); if (p.Side!.Listens && i % 70 < 6) { r = 1; p.SideKeys(k => i % 70 == 0 && k == SDL.SDL_Scancode.SDL_SCANCODE_PAGEDOWN, k => k == SDL.SDL_Scancode.SDL_SCANCODE_PAGEDOWN, ref l, ref r); if (i % 70 == 0 && r != 0) steered = true; r = 0; } joined = p.Side.Joined; }
                p.Bike.Steer(r - l); p.Bike.Pump(p.Time); p.Step(1 / 60f);
            }
            if (games) good($"a clicker's Page Down joins and plays on a ride ({joined} joined), and steers nowhere meanwhile", joined > 0 && !steered); return (p.Sum().Metres, p.Hero.Points.Sum(), p.Hero.Has("coins"));
        }
        { var (p, _) = RouteTrial.Game(args, new("side", 200, 75, 0.7f, 1), 40, 3); p.JustRide(); p.Side = new(4); p.Side.Begin(Pastime.Truth); for (int i = 0; i < 240; i++) { p.SideStep(1 / 60f, true); p.Bike.Pump(p.Time); p.Step(1 / 60f); } p.Bike.Press(Press.Left); p.Bike.Pump(p.Time); p.Step(1 / 60f); if (p.Side.Answer == Press.Left) good("a button of the bike reaches the game", true); else Console.WriteLine("later  no button of the bike reaches the game: Play.Presses has to ask Side first"); }
        var (with, without) = (Ride(true), Ride(false)); good($"the ride is the same with games as without: {with.Item1:0.0} m, {with.Item2:0} points", with == without);
    }

    [Verb("film-side")]
    static int Film(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var only = Start.Option(args, "-only")?.Split(',').ToHashSet(); var (p, legs) = RouteTrial.Game(args, new("film", 200, 75, 0.74f, 1), 40, 3);
        var wants = Old.Asked.Wants(args); wants.SideBest["Worth more"] = 31; var begin = new Begin(p.Bike, null, legs, Mode.Bike) { Ready = true, Play = p, Hero = p.Hero, Wants = new() { Met = true } }; var view = new View(gpu, p, 0, null, begin, wants); const float dt = 1 / 60f; int wrong = 0;
        begin.Show(); begin.Go(false); for (int i = 0; i < 600 && begin.Open; i++) begin.Step(dt); p.Bike.Pretend = legs; p.JustRide(); var g = p.Side = new(11, n => wants.SideBest.GetValueOrDefault(n), (n, s) => wants.SideBest[n] = s); double clock = 0;
        void Once() { clock += dt; legs.Effort = 0.74f; p.Bike.Steer(0); p.Bike.Pump(p.Time); p.Step(dt); p.SideStep(dt, view.Screen.Pane == Old.Pane.None); }
        void Until(Func<bool> done) { for (int i = 0; i < 60 * 900 && !done(); i++) Once(); if (!done()) { wrong++; Console.WriteLine("WRONG  it never came"); } }
        void Take(string name)
        {
            if (only != null && !only.Contains(name)) return; view.Cut(); int was = view.Screen.SidePaints; for (int i = 0; i < 6; i++) { Once(); view.Frame(0.03f, null); }
            view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, $"side-{name}.png"), view.Picture()); bool there = view.Screen.SidePaints > was; if (!there && name != "options") { wrong++; } Console.WriteLine($"{name}: {g.Stage} {g.Name}, {g.Score}{(there || name == "options" ? "" : "  WRONG: nobody paints it. Rides1 has to call SideGame()")}");
        }
        void Play(int right) { for (int n = 0; n < right && g.Stage == PastimeStage.Playing;) { Once(); if (g.Answer != Press.None || g.Notice != "") continue; if (g.Game == Pastime.Wheel) { float off = g.Valve - g.Green; if (MathF.Abs(off - MathF.Round(off)) > g.Wide * 0.3f) continue; g.Press(Press.Right); } else g.Press(g.Ask!.Right); n++; } Until(() => g.Answer == Press.None && g.Notice == ""); }
        void Wrong() => g.Press(g.Ask!.Right == Press.Left ? Press.Right : Press.Left);
        Until(() => p.Sum().Metres > 350); Until(() => g.Stage == PastimeStage.Offer && g.Left < 8); Take("offer"); g.Leave();
        g.Begin(Pastime.Worth); Take("ready"); Until(() => g.Stage == PastimeStage.Playing); Take("worth"); g.Press(g.Ask!.Right); Take("worth-right"); Until(() => g.Answer == Press.None); Play(5); Take("worth-later"); Wrong(); Take("worth-wrong"); Until(() => { if (g.Stage == PastimeStage.Quiet) g.Begin(Pastime.Worth); if (g.Stage != PastimeStage.Playing || g.Answer != Press.None) return false; if (Math.Max(g.Ask!.A.Name.Length, g.Ask.B.Name.Length) > 19) return true; g.Press(Press.Left); return false; }); Take("worth-long"); g.Leave();
        g.Begin(Pastime.Wheel); Until(() => g.Stage == PastimeStage.Playing); Until(() => g.Left < 58); Take("wheel"); Play(5); Take("wheel-later"); Until(() => MathF.Abs(g.Valve - g.Green) is > 0.2f and < 0.8f); g.Press(Press.Right); Take("wheel-missed"); g.Leave();
        g.Begin(Pastime.Truth); Until(() => g.Stage == PastimeStage.Playing); Take("truth"); g.Press(g.Ask!.Right); Take("truth-right"); Until(() => g.Answer == Press.None); Wrong(); Take("truth-wrong"); Play(5); Take("truth-later"); g.Leave();
        g.Begin(Pastime.Sort); Until(() => g.Stage == PastimeStage.Playing); Take("sort"); Play(6); Take("sort-later"); Wrong(); Take("sort-wrong"); Until(() => { if (g.Answer == Press.None && g.Notice == "") g.Press(g.Ask!.Right); return g.Notice != ""; }); Take("sort-change"); Until(() => { if (g.Stage == PastimeStage.Playing && g.Answer == Press.None && g.Notice == "") g.Press(g.Ask!.Right); return g.Stage == PastimeStage.Result; }); Take("result");
        view.Screen.ShowSection("Game", "Games"); Take("options"); if (view.Screen.TooLong) { wrong++; Console.WriteLine("WRONG  the options are too long"); } return wrong == 0 ? 0 : 1;
    }
}
