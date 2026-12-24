using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// `Rider listen OUT.wav -world gielinor -at square -seconds 30`: what a player would hear, written into a file; no sound device is opened. Beside it OUT.txt says which sound began when.
/// -do rat: rides to the nearest spot of that name and begins there (a job, a foe, a talk); -skip 20: that many seconds pass unheard first, -skip there: until it begins; -effort 0.8; -still: nobody pedals;
/// -tracks DIR: the folder with the music, and which piece begins where is told; -route ID: a named route or a race is begun;
/// -foe ID (ID! is the superior one) or -job ID: begins it at once, wherever that is, with -level 50 and -style melee|ranged|magic; -lasts 9: the first big blow comes after 5 s and the foe falls after 9, or a piece is done then; -skip counts from its beginning;
/// -weather Storm, -season Winter: that all the time, whatever the clock says;
/// -by palace,church: rides there, one after the other; -foot; -say LINE@3,LINE@9: lines of the folder speech at these seconds; -coach LINE@5, or LINE!@5 when it cannot wait; -coached Key or All: the coach as in the game; -hour night: the places at that hour; -music, -world-sound, -bike, -deeds 0.5: loudness of each kind.
/// </summary>
static class Listen
{
    public static int Run(string[] args)
    {
        string to = args.Skip(1).FirstOrDefault() ?? "listen.wav"; var legs = new KeyLegs(); var play = Start.Game(args, legs, null); const float dt = 1 / 60f; float effort = args.Contains("-still") ? 0 : Start.Number(args, "-effort", 0.75f);
        if (Start.Option(args, "-at") is { } at) { int node = Array.IndexOf(play.Roads.Nodes, at); if (node < 0) { Console.WriteLine($"no place \"{at}\": {string.Join(' ', play.Roads.Nodes)}"); return 1; } play.Hero.At = at; play = Start.Game(args, legs, Kept(play.Hero)); }
        var feet = args.Contains("-foot") ? new RobotFeet(play.Bike) : null; if (args.Contains("-just")) play.JustRide();
        var wants = new Old.Wants(); wants.MusicLoud = Start.Number(args, "-music", wants.MusicLoud); wants.CityLoud = Start.Number(args, "-world-sound", 1); wants.BikeLoud = Start.Number(args, "-bike", 1); wants.DeedsLoud = Start.Number(args, "-deeds", 1);
        double heard = -1; var began = new List<string>(); using var noise = new Noise(play, Path.Combine(Start.Content, "sound"), Start.Option(args, "-tracks")) { Started = s => { if (heard >= 0) began.Add($"{heard,7:0.00} {s}"); } }; noise.OpenForFile(); noise.Volume(wants); if (Start.Option(args, "-hour") is { } hour) noise.At = Enum.Parse<Hour>(hour, true); if (args.Contains("-weather") || args.Contains("-season")) play.Sky.Choose(Enum.Parse<Weather>(Start.Option(args, "-weather") ?? "Clear", true), Enum.Parse<Season>(Start.Option(args, "-season") ?? "Summer", true)); if (args.Contains("-weather")) for (int i = 0; i < 4 * 60; i++) play.Sky.Step(1, 0, null); Thread.Sleep(1500);        // everything is read by then
        var coach = new Coach(Start.Content) { How = Enum.Parse<Talks>(Start.Option(args, "-coached") ?? "Off", true), Say = (line, urgent) => { if (heard >= 0) began.Add($"{heard,7:0.00} coach: {line}{(noise.Say(line, Talk.Coach, urgent) ? "" : ", not heard")}"); }, Quest = () => noise.SpeakingAs(Talk.Quest) || play.Said != null, Busy = () => noise.SpeakingAs(Talk.Coach) };
        var by = new Queue<string>((Start.Option(args, "-by") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries));
        void Lead()
        {
            if (!by.TryPeek(out string? next)) return; int node = Array.IndexOf(play.Roads.Nodes, next); if (node < 0) throw new ArgumentException($"no place \"{next}\"");
            if (System.Numerics.Vector3.Distance(play.Roads.At[node], play.Riding.At) < 8) by.Dequeue(); else { play.Riding.Lead(play.Roads.At[node]); if (play.Riding.GoalBehind) play.Riding.Around(); }
        }
        string? foe = Start.Option(args, "-foe"), job = Start.Option(args, "-job"); bool staged = foe != null || job != null; float lasts = Start.Number(args, "-lasts", 0);
        var robot = args.Contains("-route") ? new RouteRobot(play, legs, new("listen", 200, 75, 0.74f, 1, false), 4) : null;
        void Step() { Lead(); legs.Effort = play.Now.Effort < 0 ? 0 : effort; if (staged) Staged.Obey(play, legs, effort); robot?.Step(); play.Bike.Pump(play.Time); feet?.Step(play.Time, legs, 0); play.Step(dt); coach.Step(play, dt); noise.Frame(play.Riding.At + System.Numerics.Vector3.UnitY * 1.7f, play.Riding.Ahead, dt, false); }
        if (Start.Option(args, "-do") is { } what)
        {
            var spot = play.Roads.Spots.Where(s => s.What == what || s.Id == what).MinBy(s => System.Numerics.Vector3.Distance(s.At, play.Riding.At)); if (spot == null) { Console.WriteLine($"no spot \"{what}\""); return 1; } play.Do(spot);
        }
        if (staged)
        {
            Staged.Dress(play, (int)Start.Number(args, "-level", 50), Enum.Parse<Style>(Start.Option(args, "-style") ?? "melee", true)); for (int i = 0; i < 1200; i++) Step();        // a rider out of nothing has twenty things to be told first
            if (!(foe != null ? Staged.Meet(play, foe) : Staged.Toil(play, job!))) { Console.WriteLine($"{foe ?? job} can't be begun at this level"); return 1; }
            Step(); Thread.Sleep(700);        // its own sounds are read
            if (lasts > 0 && play.Game.Fight is { } f) f.Until = 5;
        }
        string skip = Start.Option(args, "-skip") ?? "0"; double end = skip == "there" ? 3600 : (staged ? play.Time : 0) + double.Parse(skip);
        while (play.Time < end && !(skip == "there" && play.Game.Doing != Doing.Riding)) { Step(); if (play.Choices.Length > 0) play.Choose(0); }
        if (Start.Option(args, "-route") is { } ride)
        {
            var route = play.Routes.All.First(r => r.Id == ride); (play.Hero.Points[(int)Skill.Agility], play.Hero.Seals) = (Levels.Total(90), 8); foreach (string q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
            if (route.Of != null) play.Hero.Counts["route " + route.Of] = 1; play.Routes.Begin(route);
        }
        var lines = new[] { ("-say", Talk.Quest), ("-coach", Talk.Coach) }.SelectMany(k => (Start.Option(args, k.Item1) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('@')).Select(l => (Name: l[0], At: double.Parse(l[1]), Who: k.Item2))).OrderBy(l => l.At).ToList();
        Step(); Thread.Sleep(700);        // what sounds here is read from disk only now, and a file is rendered quicker than that
        using var file = new WaveFile(to); var piece = new float[Mixer.Rate / 60 * 2]; double most = Start.Number(args, "-seconds", 30); Jukebox.Track? plays = null;
        for (heard = 0; heard < most; heard += dt)
        {
            while (lines.Count > 0 && lines[0].At <= heard) { Console.WriteLine($"{heard:0.0} {lines[0].Name}: {(noise.Say(lines[0].Name.TrimEnd('!'), lines[0].Who, lines[0].Name.EndsWith('!')) ? "said" : "not said")}"); lines.RemoveAt(0); }
            if (lasts > 0 && play.Game.Fight is { } fight) { fight.Health = MathF.Max(fight.Health, fight.MaxHealth * 0.6f); fight.FoeHealth = heard < lasts ? MathF.Max(fight.FoeHealth, fight.Foe.Health * 0.4f) : 0; }
            if (lasts > 0 && play.Game.Work is { } work) { if (heard < lasts) work.Done = MathF.Min(work.Done, 0.9f); else if (heard < lasts + dt) work.Done = 1; }
            Step(); noise.Render(piece); file.Add(piece);
            if (noise.Music.Now is { } tune && tune != plays) { plays = tune; Console.WriteLine($"{heard:0} s, {play.Riding.At.X:0} {play.Riding.At.Z:0}: {tune.Name}"); }
        }
        File.WriteAllLines(Path.ChangeExtension(to, ".txt"), began); Console.WriteLine($"{to}: {most:0} s, {began.Count} sounds: {string.Join(", ", began.GroupBy(b => b[8..]).Select(g => $"{g.Key} {g.Count()}"))}"); return 0;
    }
    static string Kept(Hero hero) { string path = Path.Combine(Path.GetTempPath(), $"rider-listen-{Environment.ProcessId}.save"); File.WriteAllText(path, Save.Text(hero)); return path; }

    sealed class WaveFile : IDisposable
    {
        readonly BinaryWriter _to; int _bytes;
        public WaveFile(string path) { _to = new(File.Create(path)); Head(); }
        void Head() { _to.BaseStream.Position = 0; _to.Write("RIFF"u8); _to.Write(36 + _bytes); _to.Write("WAVEfmt "u8); _to.Write(16); _to.Write((short)1); _to.Write((short)2); _to.Write(Mixer.Rate); _to.Write(Mixer.Rate * 4); _to.Write((short)4); _to.Write((short)16); _to.Write("data"u8); _to.Write(_bytes); }
        public void Add(float[] piece) { foreach (float x in piece) _to.Write((short)Math.Clamp((int)(x * 32767), -32768, 32767)); _bytes += piece.Length * 2; }
        public void Dispose() { Head(); _to.Dispose(); }
    }
}
