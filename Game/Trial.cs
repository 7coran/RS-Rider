using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What every way of starting the game shares: the world, the quests, the rider and a bike that a script or the keyboard can stand in for.</summary>
public static class Start
{
    public static float Number(string[] args, string key, float else_) => Option(args, key) is { } n ? float.Parse(n) : else_;
    public static string? Option(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public static string Content => Path.Combine(AppContext.BaseDirectory, "Content");
    public static Play Game(string[] args, IPedals? legs, string? save, Person? person = null, string? rides = null, IRadio? radio = null)
    {
        // the finished level when it is there, the plain one otherwise: the same game on both
        string? asked = Option(args, "-world"), level = asked != null && asked != "gielinor" || args.Contains("-grey") ? null : Town.Find(Option(args, "-level"), "gielinor");
        var roads = new Roads(asked != null && asked != "gielinor" ? asked : Path.Combine(Content, "world", (level != null || asked != null ? "gielinor" : "grey") + ".world.json"));
        // only somebody's own ride looks for real devices: scripts have theirs made up
        var link = new BikeLink(new RiderProfile { Kilograms = float.TryParse(Option(args, "-kilograms"), out float kilograms) ? kilograms : person?.Kilograms ?? 75, Ftp = float.TryParse(Option(args, "-ftp"), out float ftp) ? ftp : person?.Ftp ?? 0 },
            person?.Bike ?? new BikeSettings(), person != null ? Radios.All(Path.Combine(Path.GetDirectoryName(save!)!, "Bike")) : radio != null ? [radio] : []) { Pretend = person != null || radio != null ? null : legs };
        if (person != null) link.Felt();
        var hero = save != null && File.Exists(save) ? Save.Load(save) : new Hero();
        return new(roads, hero, QuestText.Folder(Path.Combine(Content, "quests")), link, ulong.TryParse(Option(args, "-seed"), out ulong seed) ? seed : 1, save, new Clues(File.ReadAllText(Path.Combine(Content, "clues", Directory.GetFiles(Path.Combine(Content, "clues"))[0])), roads.Nodes), Diaries.Folder(Path.Combine(Content, "diary"), roads.Nodes), rides ?? (person != null ? Path.Combine(Path.GetDirectoryName(save!)!, "Rides") : null)) { Level = level, Plain = args.Contains("-plain"), Light = Option(args, "-settled"), Rays = Option(args, "-light")?.Split(',').Any(l => !l.StartsWith("plain") && !l.StartsWith("still")) == true };
    }
}

/// <summary>`Rider try`: rides the first hour by itself, without a picture, and says what happened when. Fails when something of it can't be done. With `-on -minutes 240` it goes on to the next quests, with `-patient` it hears everybody out.</summary>
public static class Trial
{
    /// <summary>`Rider train`: somebody made up rides a workout as told, stops for a minute in the middle, and the file, the bests and the lessons are looked at. No picture.</summary>
    public static int Train(string[] args)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"rider-train-{Environment.ProcessId}"); var legs = new KeyLegs(); var play = Start.Game([.. args, "-ftp", "200"], legs, null, null, dir); var t = play.Training; t.KeepsPretend = true;
        var w = t.All[0]; double before = play.Hero.Points[(int)Skill.Strength], began = 0, waited = 0, asked = 0; bool good = true; const float dt = 1 / 60f;
        void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        t.Begin(w); var run = t.Run!;
        while (t.Run != null && play.Time < 3600)
        {
            bool rest = play.Time is > 300 and < 360; legs.Effort = rest ? 0 : MathF.Max(0.3f, run.Target); play.Bike.Pump(play.Time); play.Step(dt);
            if (play.Choices.Length > 0) play.Bike.Press(Press.Ok);
            if (rest && run.Waiting) waited += dt; if (began == 0 && !run.Waiting) began = play.Time; if (play.Now.FixedWatts > 0) asked += dt;
        }
        Good($"\"{w.Name}\" was ridden to its end in {play.Time / 60:0.0} minutes, {run.Score:P0} as asked", run.Done && run.Score > 0.85f);
        Good("it waited while nobody pedalled", waited > 50); Good("lessons were learnt", play.Hero.Points[(int)Skill.Strength] > before);
        string? file = t.End(); Good("the ride is a file", file != null && new FileInfo(file).Length > 10000); Good("and in the records", t.Records.Rides is [{ Seconds: > 1000, Watts: > 60 } r] && r.Bests.Any(b => b > 80));
        Good("they are there next time", new Training(play, dir).Records.Rides.Count == 1); Good("no journal is left", !File.Exists(Path.Combine(dir, "ride.journal")));
        foreach (var x in t.All.Take(12)) Console.WriteLine($"{x.Name}: {string.Join(" / ", Training.Told(x, 200, false))}");
        Directory.Delete(dir, true); return good ? 0 : 1;
    }

    /// <summary>`Rider keys`: nobody pedals. Clicks alone send somebody to the mine and to a fight, at the slow pace of a beginner and at the whole one of a master.</summary>
    public static int Keys(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        double Rides(bool master)
        {
            var legs = new KeyLegs(); var play = Start.Game(args, legs, null); play.ByKeys = play.BanksAlone = true; if (master) for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(Levels.Most);
            bool Until(Func<bool> done, double most) { double end = play.Time + most; while (!done() && play.Time < end) { (legs.Alone, legs.From, legs.To) = play.Unmoved(); play.Bike.Pump(play.Time); play.Step(1 / 60f); } return done(); }
            Until(() => false, 5); float still = play.Speed; string who = master ? "a master: " : "a beginner: ";
            Spot mine = play.Roads.Spots.First(s => s.What == "mine"), rat = play.Roads.Spots.First(s => s.What == "rat"); double began = play.Time; play.Do(mine);
            Good(who + $"stands until clicked ({still:0.0})", still < 0.1f); Good(who + "rides to the mine and digs by itself", Until(() => play.Game.Work?.Job.Skill == Skill.Mining, 1500)); double there = play.Time; Good(who + $"two pieces of ore", Until(() => play.Game.Work?.Made >= 2, 900));
            double took = play.Time - began;
            // bags that hold no more: to the bank and back to the same seam, without a hand
            while (play.Hero.Load + 3 < play.Hero.Room) Hero.Add(play.Hero.Bag, "ore0", 1);
            int banked = play.Hero.Bank.GetValueOrDefault("ore0");
            Good(who + "full bags are banked by themselves", Until(() => play.Hero.Bank.GetValueOrDefault("ore0") > banked + 2, 2400)); Good(who + "and the digging goes on", Until(() => play.Game.Work?.Job.Skill == Skill.Mining, 2400));
            play.Do(rat); Good(who + "a click on a rat fights it", Until(() => play.Hero.Killed.GetValueOrDefault("rat") > 0, 2400)); Good(who + "and then stands still", Until(() => play.Speed < 0.1f && play.Game.Doing == Doing.Riding, 60)); Console.WriteLine($"       pace {play.Quick:P0}, mine reached and dug in {took / 60:0.0} min, at the mine after {(there - began) / 60:0.0}"); return took;
        }
        Good("a master is at least three times as quick", Rides(false) > 3 * Rides(true)); return good ? 0 : 1;
    }

    public static int Run(string[] args)
    {
        string save = Path.Combine(Path.GetTempPath(), $"rider-try-{Environment.ProcessId}.save");
        var legs = new KeyLegs(); var play = Start.Game(args, legs, save); var robot = new Robot(play, legs) { Did = s => Say(play, s), Listens = args.Contains("-patient") };
        foreach (var w in new[] { ("mine", 10), ("smelt", 5), ("make", 1) }) robot.Wishes.Enqueue(w);
        var feet = args.Contains("-foot") ? new RobotFeet(play.Bike) : null; robot.OnFoot = feet != null;
        // -sound: everything that would be heard is counted, and nothing is
        var heard = new SortedDictionary<string, int>(); using var noise = args.Contains("-sound") ? new Noise(play, Path.Combine(Start.Content, "sound")) { Started = s => heard[s] = heard.GetValueOrDefault(s) + 1 } : null; noise?.OpenSilent();
        // -levels: once an hour, all that was learnt. That is what the needs of a quest are set by
        double hour = 3600; void Levelled() { if (!args.Contains("-levels") || play.Time < hour) return; hour += 3600; Say(play, $"  Levels: seals {play.Hero.Seals}, best {play.Hero.Best:0}, {string.Join(", ", Enum.GetValues<Skill>().Select(s => $"{s} {play.Hero[s]}"))}"); }
        int seen = 0; double most = 60 * (double.TryParse(Start.Option(args, "-minutes"), out double m) ? m : 40);
        const float dt = 1 / 60f;
        while (play.Time < most && (args.Contains("-on") || !(play.Game.Journal.Finished("five_a_day") && robot.Wishes.Count == 0)))
        {
            play.Bike.Pump(play.Time); robot.Step(); if (args.Contains("-tell") && (int)(play.Time * 60) % 600 == 0) Console.WriteLine($"{play.Time:0} {play.Game.Doing} {play.Game.Work?.Job.Id} made {play.Game.Work?.Made} here {play.Here?.What} goal {play.Goal?.What} offer {play.Offer} speed {play.Speed:0.0} said {play.Said != null} choices {play.Choices.Length} room {play.Hero.Room} load {play.Hero.Load}"); feet?.Step(play.Time, legs, robot.Steer); play.Step(dt); noise?.Frame(play.Riding.At, play.Riding.Ahead, dt, false);
            Levelled();
            if (play.Notes.Count > 0) foreach (var n in play.Notes.Where(n => n.At == play.Time)) { Say(play, "  " + n.Text); seen++; }
            if (play.Said is { } l && l != _said) { _said = l; Say(play, $"    {l.Who}: {l.Says}"); }
        }
        if (noise != null) Console.WriteLine(string.Join(", ", heard.Select(h => $"{h.Key} {h.Value}")));
        play.Keep();
        var back = Save.Load(save); var h = play.Hero;
        bool Good(string what, bool ok) { Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); return ok; }
        bool good = Good("the first quest is finished", play.Game.Journal.Finished("five_a_day")) & Good("a skill was trained", h.Points[(int)Skill.Mining] > 0 && h.Total > new Hero().Total) & Good("a creature was beaten", h.Killed.GetValueOrDefault("rat") >= 5)
            & Good("better gear is worn", h.Worn.Cast<Gear?>().Any(g => g is { Slot: Slot.Body or Slot.Helm })) & Good("the save brings it all back", Save.Text(back) == Save.Text(h)) & Good("a route was ridden", h.Metres > 1000);
        Console.WriteLine($"{play.Time / 60:0.0} minutes, {h.Metres / 1000:0.0} km, {h.Climbed:0} m up, levels together {h.Total}, {h.Style} {(int)h.Best}, {string.Join(", ", Enum.GetValues<Skill>().Where(s => h[s] > 1).Select(s => $"{s} {h[s]}"))}, wears {string.Join(", ", h.Worn.Cast<Gear?>().Where(g => g != null).Select(g => g!.Value.Name))}; next: {play.GoalName}, {play.GoalText}");
        if (Start.Option(args, "-keep") is { } keep) File.Copy(save, keep, true);
        foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f);
        return good ? 0 : 1;
    }
    static Line? _said;
    static void Say(Play p, string what) => Console.WriteLine($"{(int)p.Time / 60,3}:{(int)p.Time % 60:00} {what}");
}
