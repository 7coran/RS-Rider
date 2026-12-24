using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;
using SDL;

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
            person?.Bike ?? new BikeSettings(), radio != null ? [radio] : person != null ? Radios.All(Path.Combine(Path.GetDirectoryName(save!)!, "Bike")) : []) { Pretend = person != null || radio != null ? null : legs };
        if (person != null) link.Felt();
        var hero = (save != null ? Save.Load(save) : null) ?? new Hero();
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

    /// <summary>`Rider keys`: nobody pedals. Clicks alone send somebody to the mine and to a fight, as a beginner and as a master, both at the pace of a walk; Shift sprints, and it earns a share.</summary>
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
            play.Do(rat); Good(who + "a click on a rat fights it", Until(() => play.Hero.Killed.GetValueOrDefault("rat") > 0, 2400)); Good(who + "and then stands still", Until(() => play.Speed < 0.1f && play.Game.Doing == Doing.Riding, 60)); Console.WriteLine($"       mine reached and dug in {took / 60:0.0} min, at the mine after {(there - began) / 60:0.0}"); return took;
        }
        Rides(false); Rides(true);
        // away from routes a walk, a jog and the keys get about as fast as a bike, and Shift runs faster still; on a route the keys keep the pace of a walk; whoever pedals is as fast as ever, and paid in full
        {
            var legs = new KeyLegs(); var play = Start.Game(args, legs, null); float Goes(double s) { float most = 0, all = 0; int n = 0; for (double end = play.Time + s; play.Time < end;) { play.Bike.Pump(play.Time); play.Step(1 / 60f); if (play.Time > end - s / 2) { most = MathF.Max(most, play.Speed); all += play.Speed * play.Swift; n++; } } return all / n; }
            legs.Effort = 0.7f; float bike = Goes(30); Good($"a bike rides ({bike:0.0} m/s) and is paid in full", bike > 4 && play.Game.Share == 1);
            float Foot(bool walks) { float v = 0; for (int i = 0; i < 600; i++) v = Body.RunModel.Step(v, 1 / 60f, 0.65f, 0, walks); return v; }
            play.ByKeys = true; float walk = Goes(30); Good($"the keys go as fast as a bike ({walk:0.0} m/s, a bike {bike:0.0}, a walk {Foot(true) * play.Swift:0.0})", MathF.Abs(walk / bike - 1) < 0.15f); Good("and look like somebody on foot", play.Afoot && !play.Now.OnFoot); play.KeysRide = true; Good("unless a bicycle was chosen", !play.Afoot); play.KeysRide = false; Good($"and earn {play.Game.Share:P0}", play.Game.Share == Play.Keyed);
            play.Runs = true; float jog = Goes(20); Good($"Shift runs faster ({jog:0.0} m/s)", jog > walk * 1.15f); play.Runs = false; float again = Goes(20); Good($"and lets go again ({again:0.0} m/s)", again < jog * 0.9f);
            // a race that waits a little for the keys keeps everybody's clock, and its riders glide, also to the side
            {
                var on = play.Routes.All.First(t => t.Riders > 0); play.Routes.Begin(on); var race = new Race(play.Routes.Track!, play.Roads, new Mover(200, 75, 1, false), on.Riders, 0.9f, 0, 7); race.Go(6); double t = 0; float aside = 0, most = 0, least = 9; var was = race.Field.ToDictionary(o => o, race.Seen);
                for (; t < 60; t += 1 / 60d) { race.Step(1 / 60f, 0, 0, 5, play.Raced); foreach (var o in race.Field) { var now = race.Seen(o); float far = now.Metres - was[o].Metres; if (t > 1) { aside = MathF.Max(aside, MathF.Abs(now.Across - was[o].Across)); (most, least) = (MathF.Max(most, far), MathF.Min(least, far)); } was[o] = now; } }
                Good($"a race by keyboard has the true time ({race.Clock:0.0} s after {t:0.0})", Math.Abs(race.Clock - t) < 0.3); Good($"and its riders glide: {aside * 100:0.0} cm aside in a frame at most, {least * 100:0.0} to {most * 100:0.0} cm ahead", aside < 0.07f && least >= 0 && most < 0.3f); play.Routes.Leave();
            }
            legs.Effort = 0; Goes(6); Good("no key, no way", play.Speed < 0.1f); legs.Effort = 0.7f; play.ByKeys = false; float after = Goes(30); Good("a bike is never helped along", play.Swift is > 0.999f and < 1.001f); Good($"pedals are as fast as before ({after:0.0} m/s), and paid in full", MathF.Abs(after / bike - 1) < 0.15f && play.Game.Share == 1);
        }
        // talks: Space goes on and doesn't run, letters never answer, numbers do, and the arrows go through the answers to Enter
        {
            var legs = new KeyLegs(); var play = Start.Game(args, legs, null); play.ByKeys = true; HashSet<SDL_Scancode> down = [], hit = []; float left = 0, right = 0; bool space = false;
            void Frame() { play.ByKeys = true; space = play.SpaceReads(hit.Contains, down.Contains); left = down.Contains(SDL_Scancode.SDL_SCANCODE_A) || down.Contains(SDL_Scancode.SDL_SCANCODE_LEFT) ? 1 : 0; right = down.Contains(SDL_Scancode.SDL_SCANCODE_D) || down.Contains(SDL_Scancode.SDL_SCANCODE_RIGHT) ? 1 : 0; play.AnswerKeys(hit.Contains, down.Contains, ref left, ref right); play.Bike.Steer(right - left, 0); play.Bike.Pump(play.Time); play.Step(1 / 60f); hit.Clear(); }
            void Hold(SDL_Scancode k, int frames) { down.Add(k); hit.Add(k); for (int i = 0; i < frames; i++) Frame(); down.Remove(k); Frame(); }
            void Ask(int answers) => play.Asks([.. Enumerable.Range(0, answers).Select(i => new Choice($"answer {i + 1}", "", []))]);
            string Said() { for (int i = 0; i < 300 && play.Said == null; i++) Frame(); return play.Said?.Says ?? "nothing"; }
            Ask(3); Frame(); Hold(SDL_Scancode.SDL_SCANCODE_D, 60); Hold(SDL_Scancode.SDL_SCANCODE_A, 60); Good("two letters held for a second answer nothing", play.Choices.Length == 3);
            Hold(SDL_Scancode.SDL_SCANCODE_DOWN, 2); Good($"an arrow goes to the second answer ({play.Marked + 1})", play.Marked == 1); play.Bike.Press(Rider.Bike.Press.Ok); Frame(); Good($"and Enter gives it ({Said()})", Said() == "answer 2");
            down.Add(SDL_Scancode.SDL_SCANCODE_SPACE); hit.Add(SDL_Scancode.SDL_SCANCODE_SPACE); Frame(); Good("Space goes on with the talk and doesn't run", space); for (int i = 0; i < 20; i++) Frame(); Good("the line is gone", play.Said == null); Good("nor does it run before it is let go", space); down.Clear(); Frame(); Good("afterwards it is free again", !space);
            Ask(3); Frame(); Hold(SDL_Scancode.SDL_SCANCODE_3, 1); Good($"3 gives the third answer ({Said()})", Said() == "answer 3");
        }
        return good ? 0 : 1;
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
