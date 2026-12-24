using Rider.Bike;
using Rider.Bike.Sim;
using static Rider.Bike.Guided;

/// <summary>The guided test on make-believe trainers, good ones and broken ones, with a rider who does what the page says, or doesn't.</summary>
public static class GuidedTests
{
    static readonly RiderProfile Rider = new() { Ftp = 200, Kilograms = 75 };
    /// <summary>Legs that read the page.</summary>
    sealed class Reader : IPedals
    {
        public Guided? Test; public float StopsLate = 1.0f, Slow = 40, Normal = 72; public bool Never; float c, at, late;
        public void Step(float dt, float ftp, out float w, out float cadence, out float h)
        {
            at += dt; string says = Test is { Now: Stage.Riding } t ? t.Do : ""; late = says == "STOP" ? late + dt : 0; bool rests = Never || says == "" || says.StartsWith("Steer") || late > StopsLate;
            c = rests ? 0 : c + ((says.StartsWith("Very slow") ? Slow : Normal) - c) * MathF.Min(1, dt * 1.5f); w = c * .8f; cadence = c * (1 + .015f * MathF.Sin(at * 1.7f) + .01f * MathF.Sin(at * 4.1f)); h = 0;
        }
    }
    sealed class Run
    {
        public readonly Reader Legs = new(); public readonly SimTrainer Trainer; public readonly Ride R; public readonly Guided T; public float MostSlope, MostWatts; public double Took; public readonly HashSet<string> Seen = [];
        public Run(SimKind kind = SimKind.Kickr, Action<SimTrainer>? with = null)
        {
            Trainer = new(kind, "sim:1", Legs) { Rolls = 80, Ratio = 1.7f, Firmware = kind == SimKind.Kickr ? "3.6.2" : "3.2.41" }; with?.Invoke(Trainer); R = new(Rider, Trainer); T = new(R.Link); Legs.Test = T; Go(4); T.Start();
        }
        public void Go(double seconds, Func<bool>? until = null) { for (double end = R.Time + seconds; R.Time < end && until?.Invoke() != true;) R.Go(.02, () => { T.Step(.02f); R.Wish = T.Ask; MostSlope = MathF.Max(MostSlope, Trainer.Now.Slope); MostWatts = MathF.Max(MostWatts, Trainer.Now.Watts); if (T.Now == Stage.Riding) Seen.Add(T.Do); if (T.Steering && T.Left < 13.5f) { T.Keys = true; T.Pressed(T.Do.EndsWith("left") ? Press.Left : Press.Right); } }); }
        public Run Whole() { double from = R.Time; Go(900, () => T.Now != Stage.Riding); Took = R.Time - from; if (T.Now == Stage.Question) T.Answer("no"); Check.That(T.Now == Stage.Done, "it ends"); if (Environment.GetEnvironmentVariable("TELL") != null) Console.WriteLine(T.Text()[..Math.Min(T.Text().Length, 4600)]); return this; }
        public void Is(params (Part Part, Verdict Want)[] all) { foreach (var p in Parts1) { var want = all.Where(a => a.Part == p).Select(a => a.Want).FirstOrDefault(Verdict.Works); var (got, say) = T.Judge(p); Check.That(got == want, $"{p}: {got} \"{say}\", expected {want}"); } }
    }
    static (Part, Verdict) No(Part p) => (p, Verdict.NotRight); static (Part, Verdict) Not(Part p) => (p, Verdict.NotTried);
    static float Answer(Run r, string line) { string l = r.T.Text().Split('\n').First(x => x.Contains(line) && x.EndsWith(" s")); return float.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^2]); }

    public static void AGoodKickr()
    {
        var r = new Run().Whole(); r.Is(); Check.That(r.Took is > 180 and < 330, $"four or five minutes, took {r.Took:0} s"); Check.That(r.T.AllGood, "all good");
        Check.That(r.MostSlope is > .058f and < .0605f && r.MostWatts <= 100, $"never above 6% and half: {r.MostSlope}, {r.MostWatts} W"); Check.That(r.R.MostSlopeStep < .011f, "slowly");
        string t = r.T.Text(); foreach (string s in new[] { "3.6.2", "standard (fitness machine)", "the trainer", "TRAINER TEST", "wheel begins to slow", "# " }) Check.That(t.Contains(s), "the file holds " + s); Check.That(!t.Contains("'s "), "nothing the report would take for a name"); Check.That(t.Length < 200_000, "not too long: " + t.Length);
        Check.Near(Answer(r, "Small hill: small hill"), 1, 1, "seconds up"); Check.Near(Answer(r, "Small hill: flat again"), .8, .8, "seconds down"); Check.That(t.Contains("reckons with 8") || t.Contains("reckons with 7"), "the weight it reckons with");
        foreach (string s in new[] { "Stop in 5", "Stop in 1", "STOP", "Steer left" }) Check.That(r.Seen.Contains(s), "the page says " + s); r.Go(3); Check.Near(r.Trainer.Now.Slope, 0, .001, "flat at the end");
    }
    public static void WahooControlOnly() { var r = new Run(SimKind.KickrOldFirmware).Whole(); r.Is(); Check.That(r.T.Judge(Part.Connection).Say.Contains("3.2.41, Wahoo control only") && r.T.Text().Contains("only the one of Wahoo"), "says which control"); }
    public static void NoResistance() { var r = new Run(with: t => t.Mishaps.Limp = true).Whole(); r.Is(No(Part.Hills), No(Part.Answers), No(Part.Holds), Not(Part.Light)); }
    public static void NoResistanceAndOldFirmware() { var r = new Run(SimKind.KickrOldFirmware, t => t.Mishaps.Limp = true).Whole(); r.Is(No(Part.Hills), No(Part.Answers), No(Part.Holds), Not(Part.Light)); }
    public static void VeryLate() { var r = new Run(with: t => t.Mishaps.Late = 7).Whole(); r.Is(No(Part.Answers)); Check.Near(Answer(r, "Small hill: small hill"), 7.8, 1, "it says how late"); }
    public static void FarTooLate() { var r = new Run(with: t => t.Mishaps.Late = 14).Whole(); foreach (var p in new[] { Part.Hills, Part.Answers, Part.Holds }) Check.That(r.T.Judge(p).Is == Verdict.NotRight, p + " " + r.T.Judge(p)); }
    public static void NoCadence() { var r = new Run(with: t => t.Mishaps.NoCadence = true).Whole(); r.Is(No(Part.Legs), Not(Part.Slow)); }
    public static void CadenceDoubled() { var r = new Run(with: t => t.Mishaps.DoublesBelow = 52).Whole(); r.Is(No(Part.Slow)); Check.That(r.T.Judge(Part.Slow).Say.Contains("twice"), r.T.Judge(Part.Slow).Say); }
    public static void OnlyPowerNoControl() { var r = new Run(SimKind.PowerMeter).Whole(); r.Is(No(Part.Connection), No(Part.Hills), Not(Part.Answers), No(Part.Holds), Not(Part.Light)); }

    public static void ConnectionDrops()
    {
        var r = new Run(); r.Go(200, () => r.T.Do == "Bigger hill" && r.T.Left < 12); r.Trainer.Mishaps.Gone = true; r.Trainer.Drop(); r.Go(1); Check.That(r.T.Lost && r.T.Do == "Connection lost" && r.T.Ask.Slope == 0, "says so at once"); r.Go(8); r.Trainer.Mishaps.Gone = false; r.Go(20, () => !r.T.Lost); Check.That(!r.T.Lost && r.T.Do == "Keep pedalling" && r.T.Step1 == 3, "goes on with the step it was in: " + r.T.Do);
        r.Whole(); r.Is(No(Part.Connection)); Check.That(r.T.Judge(Part.Connection).Say.Contains("once") && r.T.Text().Contains("# ") && r.T.Text().Contains("connection lost"), "and keeps it");
    }
    public static void ConnectionNeverComesBack() { var r = new Run(); r.Go(40); r.Trainer.Mishaps.Gone = true; r.Trainer.Drop(); r.Whole(); Check.That(r.T.Halted && r.T.Judge(Part.Legs).Is == Verdict.Works && r.T.Judge(Part.Connection).Is == Verdict.NotRight && r.T.Judge(Part.Holds).Is == Verdict.NotTried, "keeps what it had"); Check.That(r.T.Text().Contains("did not come back"), "and why"); }
    public static void SilentTrainer() { var r = new Run(); r.Go(20); r.Trainer.Mishaps.Mute = true; r.Go(6); Check.That(r.T.Lost, "connected, but silent, counts as lost"); }

    public static void NobodyPedals()
    {
        var r = new Run(); r.Legs.Never = true; r.Go(20); Check.That(r.T is { Idle: true, Do: "Start pedalling" } && r.T.Say.Contains("No pedalling arrives"), r.T.Do + ", " + r.T.Say); r.Whole(); Check.That(r.Took < 250, "it doesn't wait for ever"); foreach (var p in Parts1) Check.That(r.T.Judge(p).Is == (p == Part.Connection ? Verdict.Works : Verdict.NotTried), $"{p} {r.T.Judge(p)}"); Check.That(r.T.Judge(Part.Legs).Say.Contains("that is the fault"), "says what it may be");
    }
    public static void StopsLate()
    {
        var r = new Run(); r.Legs.StopsLate = 7; r.Whole(); r.Is(); Check.That(r.T.Judge(Part.Stops).Say.Contains("may have stopped late") && r.T.Text().Contains("counted from the word"), r.T.Judge(Part.Stops).Say);
        r = new Run(); r.Legs.StopsLate = 99; r.Whole(); r.Is(No(Part.Stops)); Check.That(r.T.Judge(Part.Stops).Say.Contains("Did you stop?"), "asks");
        // without the hills nobody knows whether it was the rider or the trainer
        r = new Run(); r.Legs.StopsLate = 7; for (int i = 0; i < 4; i++) { r.Go(1); r.T.Skip(); } r.Whole(); Check.That(r.T.Judge(Part.Stops).Is == Verdict.NotTried && r.T.Judge(Part.Hills) == (Verdict.NotTried, "Skipped."), "says that it can't tell");
    }
    public static void LegsRestInTheMiddle() { var r = new Run(); r.Go(200, () => r.T.Do == "Small hill" && r.T.Left < 10); r.Legs.Never = true; r.Go(6); Check.That(r.T.Idle && r.Trainer.Now.Slope < .002f, "light, and the clock stands"); r.Legs.Never = false; r.Go(2); Check.That(r.T.Do == "Keep pedalling" && r.T.Step1 == 2, "begins again: " + r.T.Do); r.Whole(); r.Is(); }
    public static void TurnsTooFastWhenAskedToGoSlow() { var r = new Run(); r.Legs.Slow = 72; r.Whole(); r.Is(Not(Part.Slow)); }

    public static void QuitsHalfway()
    {
        var r = new Run(); r.Go(200, () => r.T.Do == "Bigger hill" && r.T.Left < 9); Check.That(r.Trainer.Now.Slope > .05f, "on the hill"); r.T.Halt(); r.Go(1); Check.That(r.T is { Now: Stage.Done, Halted: true }, "over"); Check.That(r.Trainer.Now.Slope < .002f, "flat within a second: " + r.Trainer.Now.Slope);
        Check.That(r.T.Judge(Part.Legs).Is == Verdict.Works && r.T.Judge(Part.Hills) is (Verdict.Works, _) && r.T.Judge(Part.Holds).Is == Verdict.NotTried && !r.T.AllGood, "keeps what was measured"); Check.That(r.T.Text().Contains("ended before its end") && r.T.Text().Contains("stopped by the rider"), "the file says so");
        // one step alone from the page at the end, and it ends by itself
        r.T.Only(3); r.Go(120, () => r.T.Now != Stage.Riding); Check.That(r.T.Now == Stage.Done && r.T.Judge(Part.Holds).Is == Verdict.Works && r.T.Judge(Part.Stops).Is == Verdict.NotTried, "one step alone");
    }
    public static void StepsAreRepeatedAndSkipped()
    {
        var r = new Run(); r.Go(200, () => r.T.Step1 == 3); Check.That(r.T.Again1 == "Small hill" && r.T.News.StartsWith("Small hill: works"), "just after it, again means the one before: " + r.T.News); r.T.Again(); Check.That(r.T.Step1 == 2 && r.T.Judge(Part.Hills).Is == Verdict.NotTried, "forgotten and begun again"); r.Go(200, () => r.T.Step1 == 3); r.Go(12); r.T.Again(); Check.That(r.T.Step1 == 3, "later it means this one");
        r.T.Skip(); Check.That(r.T.Step1 == 4, "skipped"); r.T.Skip(); r.T.Skip(); r.T.Skip(); r.T.Skip(); Check.That(r.T.Now == Stage.Question, "to the end"); r.T.Answer("yes"); Check.That(r.T.Judge(Part.Steers) == (Verdict.NotTried, "Skipped.") && r.T.Text().Contains("open: yes"), "told");
    }
    public static void NothingToSteerWith() { var r = new Run(); r.Go(400, () => r.T.Step1 == 7); for (double end = r.R.Time + 40; r.R.Time < end && r.T.Now == Stage.Riding;) r.R.Go(.02, () => r.T.Step(.02f)); Check.That(r.T.Now == Stage.Question && r.T.Judge(Part.Steers) == (Verdict.NotTried, "Nothing to steer with."), "goes on by itself: " + r.T.Judge(Part.Steers)); }
    public static void SteersTheWrongWay() { var r = new Run(); r.Go(400, () => r.T.Step1 == 7); r.R.Go(1, () => r.T.Step(.02f)); r.R.Link.Steer(1); r.R.Go(1, () => r.T.Step(.02f)); r.R.Link.Steer(0); r.R.Go(1, () => r.T.Step(.02f)); r.R.Link.Steer(1); r.R.Go(1, () => r.T.Step(.02f)); Check.That(r.T.Judge(Part.Steers).Is == Verdict.NotRight, "mixed up: " + r.T.Judge(Part.Steers)); }
    public static void WithoutATrainer() { var link = new BikeLink(Rider, new()); var t = new Guided(link); t.Start(); t.Step(.1f); Check.That(t.Now == Stage.Ready && !t.May && t.Trainer == null && t.Text().Contains("No device is paired"), "doesn't begin, and the file says why"); }
    public static void AWeakRiderIsLetOffTheHill()
    {
        var r = new Run(with: t => t.Ratio = 4.5f).Whole(); Check.That(r.T.Text().Contains("because it took") && r.T.Judge(Part.Hills).Is == Verdict.Works, "too hard a gear ends the hill early");
    }
}
