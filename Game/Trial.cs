using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What every way of starting the game shares: the world, the quests, the rider and a bike that a script or the keyboard can stand in for.</summary>
public static class Start
{
    public static string? Option(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public static string Content => Path.Combine(AppContext.BaseDirectory, "Content");
    public static Play Game(string[] args, IPedals? legs, string? save, Person? person = null)
    {
        // the finished level when it is there, the plain one otherwise: the same game on both
        string? asked = Option(args, "-world"), level = asked != null && asked != "gielinor" || args.Contains("-grey") ? null : Town.Find(Option(args, "-level"), "gielinor");
        var roads = new Roads(asked != null && asked != "gielinor" ? asked : Path.Combine(Content, "world", (level != null || asked != null ? "gielinor" : "grey") + ".world.json"));
        // only somebody's own ride looks for real devices: scripts have theirs made up
        var link = new BikeLink(new RiderProfile { Kilograms = float.TryParse(Option(args, "-kilograms"), out float kilograms) ? kilograms : person?.Kilograms ?? 75, Ftp = float.TryParse(Option(args, "-ftp"), out float ftp) ? ftp : person?.Ftp ?? 0 },
            person?.Bike ?? new BikeSettings(), person != null ? Radios.All() : []) { Pretend = person != null ? null : legs };
        var hero = save != null && File.Exists(save) ? Save.Load(save) : new Hero();
        return new(roads, hero, QuestText.Folder(Path.Combine(Content, "quests")), link, ulong.TryParse(Option(args, "-seed"), out ulong seed) ? seed : 1, save, new Clues(File.ReadAllText(Path.Combine(Content, "clues", Directory.GetFiles(Path.Combine(Content, "clues"))[0])), roads.Nodes), Diaries.Folder(Path.Combine(Content, "diary"), roads.Nodes)) { Level = level, Plain = args.Contains("-plain") };
    }
}

/// <summary>`Rider try`: rides the first hour by itself, without a picture, and says what happened when. Fails when something of it can't be done. With `-on -minutes 240` it goes on to the next quests.</summary>
public static class Trial
{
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
            play.Bike.Pump(play.Time); robot.Step(); feet?.Step(play.Time, legs, robot.Steer); play.Step(dt); noise?.Frame(play.Riding.At, play.Riding.Ahead, dt, false);
            if (play.Notes.Count > 0) foreach (var n in play.Notes.Where(n => n.At == play.Time)) { Say(play, "  " + n.Text); seen++; }
            if (play.Said is { } l && l != _said) { _said = l; Say(play, $"    {l.Who}: {l.Says}"); }
        }
        if (noise != null) Console.WriteLine(string.Join(", ", heard.Select(h => $"{h.Key} {h.Value}")));
        play.Keep();
        var back = Save.Load(save); var h = play.Hero;
        bool Good(string what, bool ok) { Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); return ok; }
        bool good = Good("the first quest is finished", play.Game.Journal.Finished("five_a_day")) & Good("a skill was trained", h[Skill.Mining] > 1) & Good("a creature was beaten", h.Killed.GetValueOrDefault("rat") >= 5)
            & Good("better gear is worn", h.Worn.Cast<Gear?>().Any(g => g is { Slot: Slot.Body or Slot.Helm })) & Good("the save brings it all back", Save.Text(back) == Save.Text(h)) & Good("a route was ridden", h.Metres > 1000);
        Console.WriteLine($"{play.Time / 60:0.0} minutes, {h.Metres / 1000:0.0} km, {h.Climbed:0} m up, levels together {h.Total}, {h.Style} {(int)h.Best}, {string.Join(", ", Enum.GetValues<Skill>().Where(s => h[s] > 1).Select(s => $"{s} {h[s]}"))}, wears {string.Join(", ", h.Worn.Cast<Gear?>().Where(g => g != null).Select(g => g!.Value.Name))}; next: {play.GoalName}, {play.GoalText}");
        if (Start.Option(args, "-keep") is { } keep) File.Copy(save, keep, true);
        foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f);
        return good ? 0 : 1;
    }
    static Line? _said;
    static void Say(Play p, string what) => Console.WriteLine($"{(int)p.Time / 60,3}:{(int)p.Time % 60:00} {what}");
}
