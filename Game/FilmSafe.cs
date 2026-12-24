using System.IO.Compression;
using System.Text.Json.Nodes;
using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// `Rider film-safe OUT -grey [-ui 0|1|2]`: the page with the rider's backups, gone through with the buttons of a bike alone: a made-up rider with a month of backups is taken
/// along, damaged files are refused in words, and another rider and an earlier day come in with two presses and not with one. Everything lies in a folder of its own, which
/// goes at the end. Fails when one of it doesn't work.
/// </summary>
static class FilmSafe
{
    [Verb("film-safe")]
    public static int Run(string[] args)
    {
        string dir = args[1], tmp = Directory.CreateTempSubdirectory("rider-safe-").FullName; Directory.CreateDirectory(dir);
        try { return Film(args, dir, tmp); } finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }

    static Hero Made(string name, int points, double hours) { var h = new Hero { Name = name, Seconds = hours * 3600, Metres = hours * 24000 }; for (int i = 0; i < h.Points.Length; i++) h.Points[i] = Math.Max(h.Points[i], points * (1 + i % 5) / 3d); return h; }
    /// <summary>The same file, made at another time: only what it says about itself changes.</summary>
    static void Aged(string file, DateTime when)
    {
        using var zip = ZipFile.Open(file, ZipArchiveMode.Update); var e = zip.GetEntry("about.json")!; JsonNode about; using (var from = e.Open()) about = JsonNode.Parse(from)!; about["When"] = when; e.Delete(); using var to = new StreamWriter(zip.CreateEntry("about.json").Open()); to.Write(about.ToJsonString());
    }

    static int Film(string[] args, string dir, string tmp)
    {
        string save = Path.Combine(tmp, "Game", "rider.save"), desk = Path.Combine(tmp, "Desktop"), papers = Path.Combine(tmp, "Documents"), loads = Path.Combine(tmp, "Downloads"), other = Path.Combine(tmp, "Other", "rider.save"), coming = Path.Combine(tmp, "Game", "Backups", "coming.next");
        foreach (string d in new[] { Path.GetDirectoryName(save)!, desk, papers, loads, Path.GetDirectoryName(other)! }) Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(tmp, "Game", "person.json"), "{\"Kilograms\":81}");
        // a month in which somebody rode on most days, and somebody else on another computer
        var safe = new Keepsafe(save, null, Console.WriteLine); int day = 0; foreach (int ago in new[] { 380, 60, 50, 43, 36, 29, 22, 15, 12, 11, 9, 8, 6, 5, 3, 2, 1, 0 })
        {
            Save.Write(save, Made("Steve", 300 + 420 * day * day, 1.4 + 2.7 * day++)); var had = Directory.Exists(Path.GetDirectoryName(coming)) ? Directory.GetFiles(Path.GetDirectoryName(coming)!) : []; safe.Keep(); safe.Wait();
            Aged(Directory.GetFiles(Path.GetDirectoryName(coming)!, "*" + Keepsafe.Ending).Except(had).Single(), DateTime.UtcNow.AddDays(-ago).AddMinutes(-ago * 37 % 200 - 3));
        }
        Save.Write(other, Made("Bertha Brown", 60000, 120)); string broken = new Keepsafe(other).Export(desk); Aged(broken, DateTime.UtcNow.AddDays(-4)); Save.Write(other, Made("Bertha Brown", 90000, 141)); string bertha = new Keepsafe(other).Export(loads); Aged(bertha, DateTime.UtcNow.AddDays(-1));
        // so damaged that only somebody who reads all of it can tell
        using (var zip = ZipFile.Open(broken, ZipArchiveMode.Update)) { zip.GetEntry("rider.save")!.Delete(); using var to = new StreamWriter(zip.CreateEntry("rider.save").Open()); to.Write("nothing"); }
        string junk = Path.Combine(papers, "holiday.rider"); File.WriteAllText(junk, "not a rider at all");

        var radio = new SimRadio(new SimTrainer(SimKind.Kickr, "sim:1", new SimRider("0.6 at 0")) { Rolls = 75, Ratio = 2.27f }); using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, save, null, Path.Combine(tmp, "Game", "Rides"), radio);
        var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Letters = Old.Asked.Wants(args).Letters }; var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike) { Play = play, Wants = wants, Hero = play.Hero, Grey = play.Level == null, Ready = true }; begin.Show(); var view = new View(gpu, play, 0, null, begin, wants); var screen = view.Screen;
        int again = 0; (screen.Safe, screen.Restarts, screen.Reports) = (safe, () => again++, () => "RS Rider report.zip"); screen.Folders = () => [(desk, "on your desktop"), (papers, "in your Documents"), (loads, "in your Downloads")]; double t = 0; var wrong = new List<string>(); string? chosen = null; screen.ChoosesFile = () => Old.OldScreen.Hand1(chosen ?? "");
        void Wait(int frames) { for (int i = 0; i < frames; i++) { t += 0.05; radio.Step(t); play.Bike.Pump(t); begin.Step(0.05f); view.Frame(0.05f, null); } }
        // files are read beside the picture
        void Settle() { Wait(2); for (int i = 0; i < 400 && screen.Busy; i++) { Thread.Sleep(20); Wait(1); } Must(!screen.Busy, "Reading files never ends"); Wait(2); }
        void Picture(string name) { Wait(3); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(params Bike.Press[] all) { foreach (var p in all) { if (!screen.PressFirst(p)) wrong.Add($"{p} went to the first page"); Wait(2); } }
        void Right(int times) => Press([.. Enumerable.Repeat(Bike.Press.Right, times)]);
        void To(string what) { for (int i = 0; i < 60 && screen.D.Under != what; i++) Press(Bike.Press.Right); Must(screen.D.Under == what, $"The bars never come to \"{what}\""); }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }
        bool Staged() => File.Exists(coming);

        // the first page with something to tell, once short and once as long as it gets, and gone after a press
        screen.Say("Your rider's file was damaged. A backup from 23 December, 20:14 took its place."); Wait(20); Picture("first-told"); screen.Say("Your rider's file is damaged and there is no backup of it. The damaged file was kept: save a report and ask whoever gave you the game."); Picture("first-told-long");
        To("Open backups, and the way to another computer");
        Picture("first-walked"); Press(Bike.Press.Ok); Settle(); Must(screen.Pane == Old.Pane.Own, $"The button on the first page opened {screen.Pane}"); if (screen.Pane != Old.Pane.Own) screen.YourRider(); Settle();

        // three pages on the left, then the button
        Right(3); Picture("safe-take"); Press(Bike.Press.Ok); Settle(); Picture("safe-taken"); var out1 = Directory.GetFiles(desk, "RS Rider Steve*"); Must(out1.Length == 1, $"{out1.Length} files lie on the desktop");
        foreach (string f in out1) try { var k = Keepsafe.Look(f); Must(k is { Name: "Steve", Whole: true } && k.Total == play.Hero.Total, $"The file holds {k}"); } catch (Exception e) { wrong.Add("The saved file can't be read: " + e.Message); }
        // no desktop: the next folder takes it
        Directory.Move(desk, desk + "-gone"); Press(Bike.Press.Ok); Settle(); Must(Directory.GetFiles(papers, "RS Rider*").Length == 1, "Without a desktop nothing was saved in Documents"); Must(!Directory.Exists(desk), "A desktop was made up"); foreach (string f in Directory.GetFiles(papers, "RS Rider*")) File.Delete(f); Directory.Move(desk + "-gone", desk); 

        screen.YourRider(1); Settle(); Picture("safe-bring"); Right(4); Press(Bike.Press.Ok); Wait(10); Must(!Staged() && again == 0 && screen.Sure == bertha, $"One press is enough for another rider, or asks nothing: {screen.Sure}"); Picture("safe-bring-sure");
        Press(Bike.Press.Right); Must(screen.Sure == null, "It still waits for a yes after somebody went on"); Press(Bike.Press.Ok); Wait(10); Must(screen.Sure == broken, $"The damaged file isn't next: {screen.Sure}"); Press(Bike.Press.Ok); Settle(); Must(!Staged() && again == 0 && screen.Told?.Contains("damaged") == true, $"The damaged file was taken, or nothing is said: {screen.Told}"); Picture("safe-damaged");
        // the file window: nothing, nonsense, no such file, then a good one
        Press(Bike.Press.Right, Bike.Press.Ok); Settle(); Must(screen.Told == null, $"Choosing nothing says {screen.Told}"); chosen = junk; Press(Bike.Press.Ok); Settle(); Must(screen.Told?.Contains("damaged") == true, $"Nonsense was taken: {screen.Told}"); chosen = Path.Combine(tmp, "nowhere.rider"); Press(Bike.Press.Ok); Settle(); Must(screen.Told?.Contains("can't be read") == true, $"No such file: {screen.Told}");
        string stick = Path.Combine(tmp, "Stick"); Directory.CreateDirectory(stick); File.Copy(bertha, chosen = Path.Combine(stick, "b.rider")); Press(Bike.Press.Ok); Settle(); Picture("safe-chosen"); Must(screen.Told?.Contains("Bertha") == true, $"The chosen rider isn't named: {screen.Told}");
        screen.YourRider(1); Settle(); Right(4); Press(Bike.Press.Ok); Wait(10); Press(Bike.Press.Ok); Settle(); Must(Staged() && again == 1, "Two presses didn't bring the other rider"); if (Staged()) Must(Keepsafe.Look(coming).Name == "Bertha Brown", "Somebody else comes in"); safe.Unstage(); Picture("safe-coming");
        return Later();

        int Later()
        {
            // a page that is on its way to the next start takes no more presses, so the rest is a new one
            begin.Show(); view = new View(gpu, play, 0, null, begin, wants); var before = screen; screen = view.Screen; (screen.Safe, screen.Restarts, screen.Folders, screen.Reports) = (safe, () => again++, before.Folders, before.Reports);
            screen.ShowSection("Game", "Your rider"); Wait(2); To("Open Take along"); Picture("options-help-rider"); Press(Bike.Press.Ok); Settle(); Must(screen.Pane == Old.Pane.Own, $"The row in the options opened {screen.Pane}"); Press(Bike.Press.Map, Bike.Press.Map); Settle(); Picture("safe-earlier");
            var all = safe.List(); Must(all.Length > 11, $"Only {all.Length} backups"); Right(3); Press(Bike.Press.Left); Right(3); Press(Bike.Press.Ok); Wait(10); Must(!Staged() && again == 1 && screen.Sure == all[2].File, $"One press went back, or another day asks: {screen.Sure}"); Picture("safe-earlier-sure");
            // to the older ones: past the nine lines
            Right(7); Press(Bike.Press.Ok); Picture("safe-earlier-older"); screen.YourRider(2); Settle(); Right(3); Press(Bike.Press.Ok); Wait(10); Press(Bike.Press.Ok); Settle(); Must(Staged() && again == 2, "Two presses didn't go back"); if (Staged()) Must(Keepsafe.Look(coming).Mark == all[0].Mark, "Another day comes back"); safe.Unstage();
            Press(Bike.Press.Back); Must(!screen.OverFirst || screen.Pane == Old.Pane.Options, "Back didn't shut the page"); screen.ShutFirst();
            // whoever has never ridden has nothing to take along, and nothing falls over
            begin.Meet(); var empty = new Keepsafe(Path.Combine(tmp, "Empty", "rider.save")); view = new View(gpu, play, 0, null, begin, wants); screen = view.Screen; (screen.Safe, screen.Folders) = (empty, () => []); screen.YourRider(); Settle(); Right(3); Press(Bike.Press.Ok); Settle(); Must(screen.Told != null, "Nobody is told that there is no rider"); Picture("safe-nobody"); Press(Bike.Press.Map); Picture("safe-bring-none"); Press(Bike.Press.Map); Picture("safe-earlier-none"); Must(!Directory.Exists(Path.Combine(tmp, "Empty")), "Something was written for nobody");
            foreach (string w in wrong) Console.WriteLine("WRONG: " + w); return wrong.Count == 0 ? 0 : 1;
        }
    }
}
