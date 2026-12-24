using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Bike.Training;

namespace Rider.Game;

/// <summary>`Rider film-files OUT -grey`: somebody with one ride and one run saves them from the options, with the buttons of a bike alone. Fails when a file isn't where the page says.</summary>
static class FilmFiles
{
    [Verb("film-files")]
    static int Run(string[] args)
    {
        string dir = args[1], home = Path.Combine(Path.GetTempPath(), $"rider-files-{Environment.ProcessId}"), rides = Path.Combine(home, "rides"); Directory.CreateDirectory(dir); Directory.CreateDirectory(rides); bool good = true; void Must(bool so, string what) { if (!so) { good = false; Console.WriteLine("WRONG: " + what); } }
        RideFiles.Under = home;
        try
        {
            // what the disk has of an evening before
            Outings had = new(rides, new()); var at = DateTime.UtcNow.AddHours(-20);
            foreach (bool foot in new[] { false, true })
            {
                var log = new RideLog(at = at.AddHours(1), 200); for (int i = 0; i < 600; i++) log.Samples.Add(new(RideLog.Seconds(at) + (uint)i, (ushort)(foot ? 0 : 180), 85, 140, foot ? 2.8f : 9, i * (foot ? 2.8 : 9), 50, float.NaN, float.NaN));
                string name = foot ? "b RS Rider on foot.fit" : "a RS Rider.fit"; File.WriteAllBytes(Path.Combine(rides, name), FitFile.Write(log, foot));
                var (leg, power, lines) = Outing.Of(log, true, false); had.Add(foot ? new() { Start = at, Foot = leg, FootFile = name } : new() { Start = at, Bike = leg, Power = power, Lines = lines, File = name });
            }
            using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, rides); var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike); begin.Show();
            var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Letters = Old.Asked.Wants(args).Letters }; var view = new View(gpu, play, 0, null, begin, wants); var screen = view.Screen; void Wait(int n) { for (int i = 0; i < n; i++) view.Frame(0.05f, null); }
            // the interface is painted beside the pictures, in its own time
            void Press(params Press[] all) { foreach (var p in all) { screen.PressFirst(p); for (int i = 0; i < 5; i++) { Thread.Sleep(20); Wait(1); } } } void Picture(string name) { Wait(3); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
            bool There(string name) => File.Exists(Path.Combine(RideFiles.Folder, name)) && File.ReadAllBytes(Path.Combine(RideFiles.Folder, name)).SequenceEqual(File.ReadAllBytes(Path.Combine(rides, name)));
            Wait(5); screen.ShowSection("Game", "Ride files"); Picture("files-before"); void Until(Func<bool> done, string what) { for (int i = 0; i < 24 && !done(); i++) { Press(Bike.Press.Ok); if (!done()) { screen.ShowSection("Game", "Ride files"); Wait(2); Press([.. Enumerable.Repeat(Bike.Press.Right, i + 1)]); } } Must(done(), what); }
            Until(() => There("b RS Rider on foot.fit"), "the last run wasn't saved"); Must(!There("a RS Rider.fit"), "the ride came along unasked"); Picture("files-last");
            Press(Bike.Press.Right, Bike.Press.Ok); Must(There("a RS Rider.fit"), "not all were saved"); Picture("files-all");
            Press(Bike.Press.Right, Bike.Press.Ok); Must(wants.SavesRides, "saving by itself wasn't switched on"); Picture("files-alone");
        }
        finally { RideFiles.Under = null; Directory.Delete(home, true); }
        return good ? 0 : 1;
    }
}
