using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What every way of starting the game shares: the world, the quests, the rider and a bike that a script or the keyboard can stand in for.</summary>
public static class Start
{
    public static string? Option(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public static string Content => Path.Combine(AppContext.BaseDirectory, "Content");
    public static Play Game(string[] args, IPedals? legs, string? save, Person? person = null, string? rides = null)
    {
        // the finished level when it is there, the plain one otherwise: the same game on both
        string? asked = Option(args, "-world"), level = asked != null && asked != "gielinor" || args.Contains("-grey") ? null : Town.Find(Option(args, "-level"), "gielinor");
        var roads = new Roads(asked != null && asked != "gielinor" ? asked : Path.Combine(Content, "world", (level != null || asked != null ? "gielinor" : "grey") + ".world.json"));
        // only somebody's own ride looks for real devices: scripts have theirs made up
        var link = new BikeLink(new RiderProfile { Kilograms = float.TryParse(Option(args, "-kilograms"), out float kilograms) ? kilograms : person?.Kilograms ?? 75, Ftp = float.TryParse(Option(args, "-ftp"), out float ftp) ? ftp : person?.Ftp ?? 0 },
            person?.Bike ?? new BikeSettings(), person != null ? Radios.All() : []) { Pretend = person != null ? null : legs };
        var hero = save != null && File.Exists(save) ? Save.Load(save) : new Hero();
        return new(roads, hero, QuestText.Folder(Path.Combine(Content, "quests")), link, ulong.TryParse(Option(args, "-seed"), out ulong seed) ? seed : 1, save, new Clues(File.ReadAllText(Path.Combine(Content, "clues", Directory.GetFiles(Path.Combine(Content, "clues"))[0])), roads.Nodes), Diaries.Folder(Path.Combine(Content, "diary"), roads.Nodes), rides ?? (person != null ? Path.Combine(Path.GetDirectoryName(save!)!, "Rides") : null)) { Level = level, Plain = args.Contains("-plain") };
    }
}

/// <summary>`Rider try`: rides the first hour by itself, without a picture, and says what happened when. Fails when something of it can't be done. With `-on -minutes 240` it goes on to the next quests.</summary>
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

    public static int Run(string[] args)
    {
        string save = Path.Combine(Path.GetTempPath(), $"rider-try-{Environment.ProcessId}.save");
        var legs = new KeyLegs(); var play = Start.Game(args, legs, save); var robot = new Robot(play, legs) { Did = s => Say(play, s) };
        foreach (var w in new[] { ("mine", 10), ("smelt", 5), ("make", 1) }) robot.Wishes.Enqueue(w);
        var feet = args.Contains("-foot") ? new RobotFeet(play.Bike) : null; robot.OnFoot = feet != null;
        // -sound: everything that would be heard is counted, and nothing is
        var heard = new SortedDictionary<string, int>(); using var noise = args.Contains("-sound") ? new Noise(play, Path.Combine(Start.Content, "sound")) { Started = s => heard[s] = heard.GetValueOrDefault(s) + 1 } : null; noise?.OpenSilent();
        int seen = 0; double most = 60 * (double.TryParse(Start.Option(args, "-minutes"), out double m) ? m : 40);
        const float dt = 1 / 60f;
        while (play.Time < most && (args.Contains("-on") || !(play.Game.Journal.Finished("five_a_day") && robot.Wishes.Count == 0)))
        {
            play.Bike.Pump(play.Time); robot.Step(); if (args.Contains("-tell") && (int)(play.Time * 60) % 600 == 0) Console.WriteLine($"{play.Time:0} {play.Game.Doing} {play.Game.Work?.Job.Id} made {play.Game.Work?.Made} here {play.Here?.What} goal {play.Goal?.What} offer {play.Offer} speed {play.Speed:0.0} said {play.Said != null} choices {play.Choices.Length} room {play.Hero.Room} load {play.Hero.Load}"); feet?.Step(play.Time, legs, robot.Steer); play.Step(dt); noise?.Frame(play.Riding.At, play.Riding.Ahead, dt, false);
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
