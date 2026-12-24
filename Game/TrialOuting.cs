using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game;

using Way = Rider.Bike.Training.Way;

/// <summary>`Rider outing`: somebody made up rides, goes on by keyboard, jogs, and rides again. What the statistics say is held against what was added up here, step by step; then the same with a crash in the middle and with a disk that refuses. No picture.</summary>
public static class TrialOuting
{
    /// <summary>What really happened, added up without the game's own account.</summary>
    sealed class Truth
    {
        public readonly double[] Metres = new double[3], Seconds = new double[3], Climbed = new double[3]; readonly double[] _up = new double[3]; public long Coins; public int Purse = -1; public double[]? Points;
        public void Step(Play p, Way way, float dt, float up)
        {
            double real = way == Way.Foot ? 1 / (Rider.Body.RunModel.Reach * p.Hero.Roll) : 1, metres = p.Speed * dt * p.Hero.Roll * p.Quick * real; up *= (float)real; if (metres > 0.0001 || p.Now.Pedalling || p.Now.Cadence > 1) Seconds[(int)way] += dt; Metres[(int)way] += metres; 
            // bumps of less than half a metre are no hill
            if (metres > 0) { ref double u = ref _up[(int)way]; u = Math.Max(0, u + Math.Clamp(up, -1, 1)); if (u > 0.5) { Climbed[(int)way] += u; u = 0; } }
            int has = p.Hero.Has("coins"); Coins += Math.Max(0, has - Purse); Purse = has;
        }
    }
    sealed class Somebody
    {
        public readonly Play Play; public readonly KeyLegs Legs = new(); public readonly Truth Did = new(); const float dt = 1 / 60f; RobotFeet? _feet;
        public Somebody(string[] args, string dir) { Play = Start.Game([.. args, "-ftp", "200"], Legs, null, null, dir); Play.Training.KeepsPretend = Play.BanksAlone = true; Did.Points = [.. Play.Hero.Points]; Did.Purse = Play.Hero.Has("coins"); }
        public bool Go(Way way, double seconds, Func<bool>? done = null)
        {
            var bike = Play.Bike; (Play.ByKeys, Legs.Effort) = (way == Way.Keys, way == Way.Keys ? 0 : 0.7f); (Legs.Alone, Legs.From, Legs.To) = (0, 0, 0);
            if (way == Way.Foot) _feet = new(bike); else { bike.Body = null; bike.Pretend = Legs; }
            for (double end = Play.Time + seconds; Play.Time < end && done?.Invoke() != true;)
            {
                if (way == Way.Keys) { (Legs.Alone, Legs.From, Legs.To) = Play.Unmoved(); if (done == null) Legs.Alone = 0.7f; }
                bike.Pump(Play.Time); if (way == Way.Foot) _feet!.Step(Play.Time, Legs, 0); float y = Play.Riding.At.Y; Play.Step(dt); Did.Step(Play, Play.Now.OnFoot ? Way.Foot : way == Way.Foot ? Way.Bike : way, dt, Play.Riding.At.Y - y);
                if (Play.Choices.Length > 0) bike.Press(Press.Ok);
            }
            return done?.Invoke() ?? true;
        }
    }

    public static int Run(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), $"rider-outing-{Environment.ProcessId}"); bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        try { Whole(Path.Combine(root, "whole"), args, Good); Grouped(Path.Combine(root, "group"), args, Good); Short(Path.Combine(root, "short"), args, Good); Crash(Path.Combine(root, "crash"), args, Good); Refused(Path.Combine(root, "refused"), args, Good); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        return good ? 0 : 1;
    }

    /// <summary>Each way against the truth. A log keeps whole seconds and no standing still, so the bike may miss a few metres where it changes over.</summary>
    static void Held(string when, Outing? o, Truth t, Action<string, bool> Good, double late = 0)
    {
        foreach (Way w in Enum.GetValues<Way>())
        {
            var went = o?[w]; double m = t.Metres[(int)w], s = t.Seconds[(int)w]; bool bike = w == Way.Bike; double metres = (bike ? 25 : 0.5) + late * 12, seconds = (bike ? 6 : 1.1) + late;
            Good($"{when}: {w} {went?.Metres:0.0} m of {m:0.0}, {went?.Seconds} s of {s:0.0}, {went?.Climbed:0.0} m up of {t.Climbed[(int)w]:0.0}", went != null && went.Metres <= m + 0.5 && went.Metres >= m - metres && went.Seconds <= s + 1.1 && went.Seconds >= s - seconds && Math.Abs(went.Climbed - t.Climbed[(int)w]) < (bike ? 1.5 : 0.1) + late / 20);
        }
    }

    static void Whole(string dir, string[] args, Action<string, bool> Good)
    {
        var s = new Somebody(args, dir); var play = s.Play; var t = play.Training; Good("nobody has moved: no outing yet", t.Now == null);
        s.Go(Way.Bike, 420); s.Go(Way.Keys, 200); s.Go(Way.Foot, 240); s.Go(Way.Bike, 150);
        var (_, going) = t.SaveFiles(t.Now!, dir + "-early"); Good("files of an outing that still goes on", going != null && t.HasFile(t.Now!) && Directory.GetFiles(going).Length == 2 && Directory.GetFiles(going).All(f => FitFile.Read(File.ReadAllBytes(f)) != null));
        // something to earn: by click to the mine, and then to a rat
        var spots = play.Roads.Spots; s.Go(Way.Keys, 1, () => true); play.Do(spots.First(x => x.What == "mine")); Good("ore was dug by keyboard", s.Go(Way.Keys, 2400, () => play.Game.Work?.Made >= 3)); play.Do(spots.First(x => x.What == "rat")); Good("a rat was beaten", s.Go(Way.Keys, 2400, () => play.Hero.Killed.GetValueOrDefault("rat") > 0));
        // coins that come in the very last step count too, and what is spent takes nothing off
        Hero.Add(play.Hero.Bank, "coins", 500); s.Go(Way.Keys, 0.1); play.Hero.Take("coins", 200); s.Go(Way.Keys, 0.1); Hero.Add(play.Hero.Bank, "coins", 7); s.Did.Coins += 7;
        string? file = t.End(); var o = t.Last; Held("ended", o, s.Did, Good);
        Good("the ride has its file", file != null && File.Exists(file) && o?.File == Path.GetFileName(file)); Good($"the keyboard's metres are in no ride: {t.Records.Rides[0].Metres:0} m, and the file the same", t.Records.Rides.Count == 1 && t.Records.Rides[0].Metres == o!.Bike!.Metres && Math.Abs(FitFile.Read(File.ReadAllBytes(file!))!.Sum().Metres - o.Bike.Metres) < 0.1);
        string foot = Path.Combine(dir, o!.FootFile); var ran = File.Exists(foot) ? FitFile.Read(File.ReadAllBytes(foot)) : null; Good($"the run has its own file, in real metres: {ran?.Sum().Metres:0} m", ran != null && o.FootFile != o.File && Math.Abs(ran.Sum().Metres - o.Foot!.Metres) < 40 && Math.Abs(ran.Samples.Count - o.Foot.Seconds) < 8);
        // `-files DIR` keeps them, for tools/ridefiles/check.py
        string there = Start.Option(args, "-files") ?? dir + "-saved"; var (said, folder) = t.SaveFiles(o, there); Good($"the player gets both: {said}", t.HasFile(o) && folder == there && new[] { o.File, o.FootFile }.All(f => File.ReadAllBytes(Path.Combine(there, f)).SequenceEqual(File.ReadAllBytes(Path.Combine(dir, f)))));
        Good("and with all of them", t.SaveAllFiles(dir + "-all") is { Folder: { } every } && Directory.GetFiles(every).Length == 2);
        Good("nobody told a pulse, or how the keyboard was turned", o is { Bike.Heart: 0, Foot.Heart: 0, Keys: { Heart: 0, Cadence: 0 }, Power: { Known: true, Estimated: false, Ftp: 200, Zones.Length: 7 } } && o.Power.Zones.Sum() <= o.Bike.Seconds);
        var up = new Dictionary<string, double>(); var levels = new Dictionary<string, int[]>(); foreach (var k in Enum.GetValues<Skill>()) { double was = s.Did.Points![(int)k], now = play.Hero.Points[(int)k]; if (now - was >= 1) up[k.ToString()] = Math.Floor(now - was); if (Levels.Of(now) > Levels.Of(was)) levels[k.ToString()] = [Levels.Of(was), Levels.Of(now)]; }
        var e = o!.Earned; Good($"points: {string.Join(", ", up.Select(p => $"{p.Key} {p.Value}"))}", up.Count > 0 && up.Count == e.Points.Count && up.All(p => e.Points.GetValueOrDefault(p.Key) == p.Value)); Good($"levels: {string.Join(", ", levels.Select(p => $"{p.Key} {p.Value[0]} to {p.Value[1]}"))}", levels.Count == e.Levels.Count && levels.All(p => e.Levels.GetValueOrDefault(p.Key)?.SequenceEqual(p.Value) == true));
        Good($"coins {e.Coins} of {s.Did.Coins}", e.Coins == s.Did.Coins && e.Coins >= 507); Good($"beaten {string.Join(", ", e.Beaten.Select(b => $"{b.Value} {b.Key}"))}, made {e.Made}", e.Beaten.Count == play.Hero.Killed.Count && e.Beaten.All(b => play.Hero.Killed[b.Key] == b.Value) && e.Made >= 3);
        var kept = t.Ledger.Outings; Good("kept once, and over", kept.All.Count == 1 && t.Now == null && t.End() == null && t.Last == null && kept.All.Count == 1);
        for (int i = 0; i < 2; i++) { var back = new Training(play, dir); Good(i == 0 ? "there next time, once" : "and the time after", back.Ledger.Outings.All is [var b] && b.Bike == o.Bike && b.Foot == o.Foot && b.Keys == o.Keys && back.Records.Rides.Count == 1); }
        // the records are damaged, and then the line too: the ride's own file has it all
        File.WriteAllText(Path.Combine(dir, "records.json"), "{\"Rides\":[{\"Day\""); var again = new Training(play, dir); Good("damaged records come back from the files", again.Records.Rides.Count == 1 && again.Ledger.Outings.All is [{ Foot: not null }]); File.WriteAllText(Path.Combine(dir, "records.json"), "{\"Rides\":null}"); Good("empty ones too", new Training(play, dir).Records.Rides.Count == 1);
        File.WriteAllText(Path.Combine(dir, "outings.jsonl"), "{\"Start\":"); Good("a damaged line leaves the ride", new Training(play, dir).Ledger.Outings.All is [{ Bike: { } leg }] && Math.Abs(leg.Metres - o.Bike!.Metres) < 0.1);
    }

    /// <summary>Part of a ride in a group: it says so, and by which rules, also after a crash; the next one is ridden alone again.</summary>
    static void Grouped(string dir, string[] args, Action<string, bool> Good)
    {
        var s = new Somebody(args, dir); var t = s.Play.Training; s.Go(Way.Bike, 150); Good("alone: the first rules, no group", t.Now is { Physics: 1, Group: null }); s.Play.Automatic(Bike.Pack.Level.Steady); double with = 0, saved = 0;
        for (int i = 0; i < 400 * 10; i++) { s.Go(Way.Bike, 0.1); if (s.Play.Company is { } c) { with += 0.1; saved += 0.1 * (1 - c.You.Share); } }
        t.End(); var o = t.Last; int now = Bike.Pack.Physics.Version; Good($"in a group: rules {o?.Physics}, {o?.Group?.Seconds} s of {with:0}, {o?.Group?.Sheltered} s sheltered, {o?.Group?.Saved:P1} less wind, here {saved / with:P1}", o is { Group: { } g, Grouped: true } && o.Physics == now && Math.Abs(g.Seconds - with) < 10 && g.Sheltered <= g.Seconds && g.Sheltered > 60 && Math.Abs(g.Saved - saved / with) < 0.02);
        Good("and on the disk", new Training(s.Play, dir).Ledger.Outings.All is [{ } kept] && kept.Physics == now && kept.Group == o!.Group);
        s.Play.Routes.Leave(); s.Go(Way.Bike, 150); Good("the next one alone is under the first rules again", s.Play.Company == null && t.Now is { Physics: 1, Group: null });
    }

    static void Short(string dir, string[] args, Action<string, bool> Good)
    {
        var s = new Somebody(args, dir); s.Go(Way.Bike, 60); s.Play.Training.End(); Good("one minute is no outing", new Training(s.Play, dir) is { Records.Rides.Count: 0 } t && t.Ledger.Outings.All.Count == 0 && Directory.GetFiles(dir).Length == 0);
        s.Go(Way.Keys, 150); s.Play.Training.End(); var o = s.Play.Training.Last; Good("by keyboard alone: no ride, no watts", o is { Bike: null, Foot: null, Power: null, Lines: null, File: "", FootFile: "", Keys.Seconds: >= 145 } && !s.Play.Training.HasFile(o) && s.Play.Training.Records.Rides.Count == 0 && Total.Of(s.Play.Training.Ledger.Outings.All, Way.Bike) == default);
    }

    static void Crash(string dir, string[] args, Action<string, bool> Good)
    {
        // no End, as when the power goes. The copy is what the disk had at that moment
        var s = new Somebody(args, dir); s.Go(Way.Bike, 200); s.Go(Way.Foot, 130); s.Go(Way.Keys, 150); s.Go(Way.Bike, 135); string had = dir + "2", early = dir + "3"; void Copy(string from, string to) { Directory.CreateDirectory(to); foreach (string f in Directory.GetFiles(from)) { using var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var b = File.Create(Path.Combine(to, Path.GetFileName(f))); a.CopyTo(b); } }
        if (OperatingSystem.IsWindows()) Copy(dir, had); else System.Diagnostics.Process.Start("cp", ["-r", dir, had])!.WaitForExit(); Copy(had, early);
        var t = new Training(s.Play, had); var all = t.Ledger.Outings.All; Good("after a crash: one outing", all.Count == 1); Held("after a crash", all[0], s.Did, Good, 65); Good("whose watts they were is still known", all[0].Power is { Known: true, Estimated: false } && all[0].File != "" && File.Exists(Path.Combine(had, all[0].File)));
        Good("the run too", all[0].FootFile != "" && FitFile.Read(File.ReadAllBytes(Path.Combine(had, all[0].FootFile)))?.Samples.Count > 110); Good("nothing is left of it, the run's journal neither", Directory.GetFiles(had, "*.journal").Length == 0 && !File.Exists(Path.Combine(had, "outing.json"))); t = new Training(s.Play, had); Good("and once only next time", t.Ledger.Outings.All.Count == 1 && t.Records.Rides.Count == 1);
        // the power goes a second time, right after everything was written and before the traces were cleared
        foreach (string f in new[] { "ride.journal", "outing.json" }) File.Copy(Path.Combine(early, f), Path.Combine(had, f)); t = new Training(s.Play, had); Good("a crash while tidying up counts nothing twice", t.Ledger.Outings.All is [{ Foot: not null }] && t.Records.Rides.Count == 1 && File.ReadAllLines(Path.Combine(had, "outings.jsonl")).Length == 1 && !File.Exists(Path.Combine(had, "outing.json")));
        // the watts were only worked out from the wheel: they don't become a best because of a crash
        string half = Path.Combine(early, "outing.json"); var o = JsonSerializer.Deserialize<Outing>(File.ReadAllText(half))!; File.WriteAllText(half, JsonSerializer.Serialize(o with { Power = o.Power! with { Estimated = true, Known = false } })); t = new Training(s.Play, early); Good("estimated stays estimated", t.Ledger.Outings.All is [{ Power: { Estimated: true, Known: false } }]);
    }

    static void Refused(string dir, string[] args, Action<string, bool> Good)
    {
        // a folder stands where the ride's file should go, so that it can't be written
        var s = new Somebody(args, dir); var t = s.Play.Training; s.Go(Way.Bike, 150); var now = DateTime.Now; var walls = Enumerable.Range(-3, 5).Select(m => Path.Combine(dir, $"{now.AddMinutes(m):yyyy-MM-dd HH.mm} RS Rider.fit")).ToList(); foreach (string w in walls) Directory.CreateDirectory(w);
        string? file = t.End(); double first = t.Last?.Bike?.Metres ?? 0; Good("a file that can't be written is told, and the outing kept", file == null && first > 100 && t.Ledger.Outings.All.Count == 1);
        s.Go(Way.Bike, 60); Good("and the next ride goes on", t.Now?.Bike?.Seconds > 50); foreach (string w in walls) Directory.Delete(w);
        var next = new Training(s.Play, dir + "x"); Good("another folder knows nothing of it", next.Ledger.Outings.All.Count == 0); t.End();
        t = new Training(s.Play, dir); var all = t.Ledger.Outings.All; Good($"next time it is there with its file: {string.Join(", ", all.Select(o => $"{o.Bike?.Metres:0} m {o.File}"))}", all.Count == 1 && all[0].Bike!.Metres == first && t.Records.Rides.Count == 1 && all.All(o => File.Exists(Path.Combine(dir, o.File))) && Directory.GetFiles(dir, "*.journal").Length == 0);
    }
}
