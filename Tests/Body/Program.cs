using System.Globalization;
using Rider.Body.Eyes;
using Rider.Body.Tests;

// The camera side's tests, without a camera: dotnet run -c Release --project Tests/Body [part of a name]
// Which cameras this computer has, turning none of them on, and how fast the nets run on it: cameras
// With real films: films OUT FILE... (saves joints only), then tracks FILE... (counts steps in them)
// What each skill asks, done by people on foot: play [1, or less for an easier grade]
// Steering by leaning, a table by camera place and trouble: lean [hours for each rider]
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
return args.FirstOrDefault() switch { "tracks" => Tracks.Run(args[1..]), "films" => Films.Run(args[1..]), "cameras" => Cameras(), "obs" => Obs(args.Length > 1 ? double.Parse(args[1]) : 20), "even" => PlayTests.Even(), "play" => PlayTests.Table(args.Length > 1 ? float.Parse(args[1]) : 1), "lean" => BikeTests.Table(args.Length > 1 ? double.Parse(args[1]) : 1), var only => Check.All(only ?? "") };

static int Cameras()
{
    var all = SdlCamera.List(); Console.WriteLine(all.Length == 0 ? "No camera, or no access to one." : string.Join('\n', all));
    var folder = Path.Combine(AppContext.BaseDirectory, "Content", "body"); var p = new Picture(); p.Size(640, 480); new Random(1).NextBytes(p.Rgb);
    using var pose = new PoseNet(Path.Combine(folder, "pose.onnx"), 2); using var person = new PersonNet(Path.Combine(folder, "person.onnx"));
    person.Look(p, []); pose.Look(p, new(new(200, 40), new(440, 460))); var t = System.Diagnostics.Stopwatch.StartNew();
    for (var i = 0; i < 100; i++) pose.Look(p, new(new(200, 40), new(440, 460)));
    Console.WriteLine($"The nets run here: {t.Elapsed.TotalMilliseconds / 100:0.0} ms a picture"); return 0;
}

// The picture of an OBS that runs now with its virtual camera on: obs [seconds to wait for it]
static int Obs(double wait)
{
    // behind a camera that OBS has: black pictures for ever, as SDL gives them
    using var obs = new AnyCamera([() => new Taken(), () => new ObsCamera()], static () => SDL.SDL3.SDL_GetTicksNS() * 1e-9); var p = new Picture(); var t = System.Diagnostics.Stopwatch.StartNew(); int got = 0; double first = 0;
    while (t.Elapsed.TotalSeconds < wait && got < 60) { if (obs.Read(p)) { if (got++ == 0) first = t.Elapsed.TotalSeconds; } else Thread.Sleep(3); }
    Console.WriteLine($"{got} pictures of {p.Wide} x {p.High}, the first after {first:0.0} s, sixty in {t.Elapsed.TotalSeconds - first:0.0} s. From {obs.Name}, red {p.Rgb[0]}, green {p.Rgb[1]}, blue {p.Rgb[2]}. {obs.Trouble}"); return got >= 60 && obs.Name == "OBS" ? 0 : 1;
}

sealed class Taken : ICamera { public string Name => "Webcam"; public string? Trouble => null; public double Now => SDL.SDL3.SDL_GetTicksNS() * 1e-9; public bool Read(Picture p) { p.Size(640, 480); Array.Clear(p.Rgb); p.Time = Now; return true; } public void Dispose() { } }
