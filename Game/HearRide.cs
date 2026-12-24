using System.Globalization;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// `Rider ride-sound OUT.wav`: a ride as a script says, and what would be heard on it, through the game's own mixer and without a sound card. OUT.csv beside it has speed, legs and ground 50 times a second.
/// `-do tour` (the default) goes over every ground, sprints, rolls out, brakes to a stand and shifts; anything else is one of <see cref="FilmRide"/>'s, on the ground that is there. `-route once_round -at 20 -seconds 78`,
/// `-over grass` one ground everywhere, `-kmh 30` a speed that is simply so, `-still` the bike without the city, `-foot`.
/// </summary>
static class HearRide
{
    /// <summary>From this second on: what lies there and what the legs do. Below 0 is the brake.</summary>
    static readonly (float From, Surface On, float Legs)[] s_tour = [(0, Surface.Cobbles, 0.5f), (8, Surface.Cobbles, 0.9f), (16, Surface.Dirt, 0.85f), (26, Surface.Wood, 0.85f), (28, Surface.Grass, 0.85f), (36, Surface.Cobbles, 1.9f), (45, Surface.Cobbles, 0), (57, Surface.Cobbles, -0.5f), (66, Surface.Cobbles, 0.7f)];

    public static int Run(string[] args)
    {
        string file = args[1], does = Start.Option(args, "-do") ?? "tour"; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!); bool tour = does == "tour";
        float seconds = Start.Number(args, "-seconds", tour ? 78 : 30), fps = Start.Number(args, "-fps", 60), at = Start.Number(args, "-at", 20) / 100, kmh = Start.Number(args, "-kmh", -1);
        var who = new Somebody("film", 220, 75, 0.8f, 1, args.Contains("-foot")); var (play, legs) = RouteTrial.Game([.. args, "-ftp", "220"], who, 60, 4); var robot = new RouteRobot(play, legs, who, 4);
        foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
        var route = play.Routes.All.First(r => r.Id == (Start.Option(args, "-route") ?? "once_round")); void Once(float dt) { robot.Step(); play.Bike.Pump(play.Time); play.Step(dt); }
        for (int i = 0; i < 300; i++) Once(1 / 60f); play.Routes.Begin(route);
        while (play.Routes.Last == null && (play.Routes.Now != RouteRide.Stage.On || play.Routes.Metres < at * play.Routes.Track!.Length)) Once(1 / 60f);
        using var noise = new Noise(play, Path.Combine(Start.Content, "sound")); var ride = noise.OpenForFile(); if (args.Contains("-still")) noise.Volume(new() { CityLoud = 0, DeedsLoud = 0 });
        if (Enum.TryParse<Surface>(Start.Option(args, "-over"), true, out var over)) ride.Over = over;
        float dt = 1 / fps, t = 0; var bit = new float[(int)(48000 * dt) * 2]; var all = new List<float>(); var rows = new List<string> { "t,kmh,cadence,push,brake,surface" }; int shifts = 0;
        while (t < seconds)
        {
            t += dt; robot.Step(); float want;
            if (tour) { var now = s_tour.Last(s => t >= s.From); want = now.Legs; if (over == default) ride.Over = now.On; } else want = FilmRide.Want(does, t);
            if (!who.Feet) { legs.Effort = MathF.Max(0, want); legs.Coast = want <= 0; legs.Sprint = want > 1.6f; } play.Bike.Steer(0, tour ? MathF.Max(0, -want) : does == "stop" && t is > 4 and < 8 ? 1 : 0);
            if (tour && shifts < 3 && t > 11 + shifts) { play.Bike.Gears.On = true; play.Bike.Press(Press.ShiftUp); shifts++; }
            play.Bike.Pump(play.Time); play.Step(dt); if (kmh >= 0) play.Speed = kmh / 3.6f; noise.Frame(play.Riding.At, play.Riding.Ahead, dt, false); noise.Render(bit); all.AddRange(bit);
            if (rows.Count <= t * 50) rows.Add(string.Create(CultureInfo.InvariantCulture, $"{t:0.000},{play.Speed * 3.6f:0.00},{play.Now.Cadence:0.0},{play.Now.Push:0.00},{play.Now.Brake:0.0},{ride.Under()}"));
        }
        using (var w = new BinaryWriter(File.Create(file)))
        {
            int bytes = all.Count * 2; w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
            foreach (float x in all) w.Write((short)Math.Clamp(x * 32767, -32767, 32767));
        }
        File.WriteAllLines(Path.ChangeExtension(file, ".csv"), rows); Console.WriteLine($"{t:0} s in {file}"); return 0;
    }
}
