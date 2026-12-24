using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Training;
using Rider.Rules;
using RideLog = Rider.Bike.Training.RideLog;

namespace Rider.Game;

/// <summary>
/// The training side of a ride: a workout that holds the trainer at a power while the city goes by, the file of every ride with real numbers, and the bests and form that come of them.
/// Work, fights and chases come first: the workout waits meanwhile, because easing off is how a blow is dodged.
/// </summary>
public sealed class Training
{
    readonly Play _play; readonly string? _folder; RideLog? _log, _steps; bool _footAside; double _began, _metres, _stepped, _walked; float _height, _rise, _climb, _was; int _block;
    public WorkoutRun? Run { get; private set; } public Records Records { get; } = new();
    public IReadOnlyList<Workout> All => Library.All;
    /// <summary>Lessons a finished workout is worth, as a share of its minutes.</summary>
    public const float Pays = 0.4f;

    /// <summary>For the check: a made-up rider's ride is written too.</summary>
    public bool KeepsPretend;

    /// <param name="folder">Where the files of rides go, or null for scripts: then nothing is kept.</param>
    public Training(Play play, string? folder)
    {
        (_play, _folder) = (play, folder); Ledger = new(play, null, new(null, Records));
        if (folder == null) return;
        Directory.CreateDirectory(folder);
        try { if (File.Exists(Book)) Records = JsonSerializer.Deserialize<Records>(File.ReadAllText(Book)) is { Rides: not null, Stretches: not null } read ? read : throw new JsonException(); Records.Rides.RemoveAll(r => r?.Bests?.Length != Records.Spans.Length); }
        catch (JsonException) { File.Move(Book, Book + ".damaged", true); }
        if (Outings.Find(folder, Records) > 0) Try(() => Save.Put(Book, JsonSerializer.Serialize(Records)));
        foreach (string aside in Directory.GetFiles(folder, "ride.*.journal")) if (RideLog.Recover(aside) is not { } old || Try(() => Write(old))) File.Delete(aside);
        // the last ride ended with a power cut: what the journal has is a ride all the same, and so is what the ledger wrote down of the game
        string? file = null; var lost = RideLog.Recover(Journal); if (lost is { Samples.Count: >= 120 }) { file = Name(lost); if (!Try(() => Write(lost))) Aside(); }
        foreach (string aside in Directory.GetFiles(folder, "foot.*.journal")) if (RideLog.Recover(aside) is not { } old || Try(() => WriteFoot(old))) File.Delete(aside);
        string? footFile = null; var lostSteps = RideLog.Recover(FootJournal); if (lostSteps is { Samples.Count: >= Ledger.Least } steps) { footFile = FootName(steps); if (!Try(() => WriteFoot(steps))) FootAside(); }
        Ledger = new(play, folder, new(folder, Records));
        if (Ledger.Cut() is { } half)
        {
            // the crash may have come right after the outing was kept
            if (Ledger.Outings.All.Any(o => o.Start == half.Start)) Ledger.Forget();
            else { var said = half.Power; half = half with { Power = null, FootFile = footFile ?? "" }; if (footFile != null) half = half with { Foot = Longer(half.Foot, lostSteps!.Sum()) }; if (file != null) { Ledger.Outings.All.RemoveAll(o => o.File == file); half = Ledger.With(half, lost!, said?.Known ?? false, said?.Estimated ?? false) with { File = file }; } Ledger.Keep(half); }
        }
        File.Delete(Journal); File.Delete(FootJournal);
    }
    /// <summary>The account is written once a minute, the journal every ten seconds.</summary>
    static Went Longer(Went? told, RideSum s) => told != null && told.Seconds >= s.Seconds ? told : new(s.Seconds, s.Metres * Rider.Body.RunModel.Reach, told?.Climbed ?? s.Climbed * Rider.Body.RunModel.Reach, s.Cadence, s.Heart, s.TopHeart);
    /// <summary>What this outing came to so far, and all that were before it.</summary>
    public Ledger Ledger { get; }
    public Outing? Now => Ledger.Now(_log);
    string Book => Path.Combine(_folder!, "records.json"); string Journal => Path.Combine(_folder!, "ride.journal"); string FootJournal => Path.Combine(_folder!, "foot.journal");

    /// <summary>What the last weeks speak for today: easy after hard, harder when rested.</summary>
    public Workout Today => Library.Today(Records.FormOn(DateTime.Today), 60, Records.Rides.Any(r => r.Day.ToLocalTime().Date == DateTime.Today.AddDays(-1) && r.Load > 70));
    public bool Waits => Run is { } r && (r.Waiting || Busy);
    bool Busy => _play.Game.Doing != Doing.Riding;

    public void Begin(Workout w) { Run = new(w); _block = -1; _play.Loud(w.Name, 3); _log?.Lap(); }
    public void Leave() { if (Run == null) return; Run = null; _play.Note("The workout is over. What you rode counts all the same."); }

    /// <summary>What the trainer is asked for: the workout's power, or the road when there is none or it waits.</summary>
    public BikeAsk Ask(in BikeAsk road) => Run == null || Busy ? road : Run.Ask(road);

    /// <param name="metres">Ridden in this step.</param>
    public void Step(float dt, float metres)
    {
        var now = _play.Now;
        if (Run is { } run && !Busy)
        {
            run.Step(dt, now);
            if (run.Index != _block && !run.Waiting) { _block = run.Index; if (!run.Done) { _log?.Lap(); if (run.Block.Say.Length > 0) _play.Loud(run.Block.Say, 3); } }
            if (run.Done) Finished(run);
        }
        float y = _play.Riding.At.Y; _climb = _play.Routes.Now == RouteRide.Stage.On || _play.Loose ? _play.Routes.Slope * metres : metres > 0 ? Math.Clamp(y - _was, -1, 1) : 0; _was = y;
        Ledger.Step(dt, metres, _log);
        if (_folder != null && now is { Connected: true, OnFoot: true } && !_play.ByKeys) Steps(dt, metres, now);
        // only what a trainer or a meter measured is a ride for the file: a keyboard has no legs, and on foot nobody counts watts
        if (_folder == null || !now.Connected || now.OnFoot || _play.ByKeys || _play.Bike.Pretend != null && !KeepsPretend) return;
        if (_log == null) { if (!now.Pedalling) return; _log = new(DateTime.UtcNow, now.Ftp, Journal); _began = _play.Time; _metres = 0; }
        _metres += metres; _height += _climb; _log.Step(dt, _play.Time - _began, now, dt > 0 ? metres / dt : 0, _metres, _height, _play.Riding.At.Z, _play.Riding.At.X);
    }

    /// <summary>A run or a walk, second by second. The city counts a metre on foot several times over, and good shoes and perks add to it; the file has the metres that were really run, and the hills made smaller with them.</summary>
    void Steps(float dt, float metres, in BikeNow now)
    {
        const float Reach = Rider.Body.RunModel.Reach; if (_steps == null) { if (!now.Pedalling) return; _steps = new(DateTime.UtcNow, 0, FootJournal); (_stepped, _walked, _rise) = (_play.Time, 0, 0); }
        float real = metres / Reach / _play.Hero.Roll; _walked += real; _rise += _climb / Reach; _steps.Step(dt, _play.Time - _stepped, now with { Watts = 0, Ftp = 0 }, dt > 0 ? real / dt : 0, _walked, _rise);
    }

    void Finished(WorkoutRun run)
    {
        Run = null; var h = _play.Hero; float minutes = run.Workout.Seconds / 60 * Pays * MathF.Min(1, run.Score + 0.1f);
        foreach (var s in Lessons) { int up = h.Learn(s, minutes / Lessons.Length * Levels.Rate(h[s])); if (up > 0) _play.Note($"{s} {h[s]}", 2); }
        h.Counts["workouts"] = h.Counts.GetValueOrDefault("workouts") + 1;
        _play.Loud($"{run.Workout.Name}: {run.Score * 100:0}% as asked", 5); _play.Note($"{minutes:0} minutes of lessons in {string.Join(" and ", Lessons)}", 1); _play.Keep();
    }
    public static readonly Skill[] Lessons = [Skill.Agility, Skill.Strength];

    /// <summary>The ride is over: its file is written, as every other cycling program reads it. A ride of under two minutes is none.</summary>
    /// <returns>The file, or null.</returns>
    public string? End()
    {
        var steps = _steps; string? foot = EndFoot(); void Over(string? file) { Last = Ledger.End(_log, file, foot); if (foot != null && !_footAside) Try(steps!.Saved); } // the journal goes last, or a crash in between parts the run from its outing
        if (_log is not { } log) { Over(null); return null; }
        if (log.Samples.Count < 120) { _log = null; log.Saved(); Over(null); return null; }
        // a full disk or a guarded folder: the journal stays, and the next start makes the file of it
        string name = Name(log), to = Path.Combine(_folder!, name); bool written = Try(() => Write(log)); Over(name); _log = null;
        if (written && Try(log.Saved)) return to; Try(log.Dispose); if (!written) Aside(); return written ? to : null;
    }
    /// <returns>The name of the file, also when the disk refused it: then the next start makes it.</returns>
    string? EndFoot()
    {
        if (_steps is not { } log) return null; _steps = null; if (log.Samples.Count < Ledger.Least) { log.Saved(); return null; }
        string name = FootName(log); _footAside = !Try(() => WriteFoot(log)); if (_footAside) { Try(log.Dispose); FootAside(); } return name;
    }
    /// <summary>Whether there is something in this outing that other programs can read: what was ridden or run for two minutes, not what the keyboard did.</summary>
    public bool HasFile(Outing o) => Goes(o) ? _log?.Samples.Count >= Ledger.Least || _steps?.Samples.Count >= Ledger.Least : o.File != "" || o.FootFile != "";
    bool Goes(Outing o) => Ledger.Now(_log)?.Start == o.Start;
    /// <summary>Puts the files of an outing where the player finds them, to upload them to Strava, Garmin Connect and the like. One that still goes on is written as it stands.</summary>
    /// <returns>What to say, and the folder for <see cref="RideFiles.Show"/>.</returns>
    public (string Said, string? Folder) SaveFiles(Outing o, string? to = null)
    {
        if (_folder == null) return ("There is no ride to save.", null); List<string> names = [];
        if (!Goes(o)) names.AddRange(new[] { o.File, o.FootFile }.Where(f => f != ""));
        else
        {
            if (_log is { Samples.Count: >= Ledger.Least } log) { names.Add(Name(log)); if (!Try(() => Whole(Name(log), FitFile.Write(log)))) return ("The disk refused the file of this ride.", null); }
            if (_steps is { Samples.Count: >= Ledger.Least } steps) { names.Add(FootName(steps)); if (!Try(() => WriteFoot(steps))) return ("The disk refused the file of this run.", null); }
        }
        return RideFiles.Save(_folder, names, to);
    }
    /// <summary>The same with everything that was ever ridden or run and has a file.</summary>
    public (string Said, string? Folder) SaveAllFiles(string? to = null) => _folder == null ? ("There is no ride to save.", null) : RideFiles.Save(_folder, [.. Ledger.Outings.All.SelectMany(o => new[] { o.File, o.FootFile }).Where(f => f != "")], to);
    /// <summary>The outing that ended last since the start of the program.</summary>
    public Outing? Last { get; private set; }
    /// <summary>What the disk refuses is told and not fatal.</summary>
    bool Try(Action act) { try { act(); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _play.Note("The file of a ride couldn't be written: " + e.Message, 2); return false; } }
    /// <summary>The next ride needs the journal's place, and the next start of the game makes the file of what is laid aside.</summary>
    void Aside() => Try(() => File.Move(Journal, Path.Combine(_folder!, $"ride.{DateTime.UtcNow:yyyyMMddHHmmssfff}.journal")));
    /// <summary>One name for one ride, also when it is written again after a crash. When the clocks go back, the same minute comes twice.</summary>
    string Name(RideLog log)
    {
        var at = log.Start.ToLocalTime(); string name = $"{at:yyyy-MM-dd HH.mm} RS Rider.fit";
        return Records.Rides.Any(r => r.File == name && Math.Abs((r.Day - log.Start).TotalSeconds) >= 60) ? $"{at:yyyy-MM-dd HH.mm.ss} RS Rider.fit" : name;
    }
    /// <summary>The bike's files are looked for by the end of their name, so these end otherwise.</summary>
    string FootName(RideLog log)
    {
        var at = log.Start.ToLocalTime(); string name = $"{at:yyyy-MM-dd HH.mm} RS Rider on foot.fit", there = Path.Combine(_folder!, name);
        try { if (!File.Exists(there) || FitFile.Read(File.ReadAllBytes(there)) is not { } other || Math.Abs((other.Start - log.Start).TotalSeconds) < 60) return name; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return $"{at:yyyy-MM-dd HH.mm.ss} RS Rider on foot.fit";
    }
    void WriteFoot(RideLog log) => Whole(FootName(log), FitFile.Write(log, true));
    void FootAside() => Try(() => File.Move(FootJournal, Path.Combine(_folder!, $"foot.{DateTime.UtcNow:yyyyMMddHHmmssfff}.journal")));
    /// <summary>All of a file or nothing: half a one would take the place of a sound one.</summary>
    void Whole(string name, byte[] file) { string to = Path.Combine(_folder!, name); using (var f = File.Create(to + ".part")) { f.Write(file); f.Flush(true); } File.Move(to + ".part", to, true); }
    void Write(RideLog log)
    {
        string name = Name(log); Records.Rides.RemoveAll(r => r.File == name); Whole(name, FitFile.Write(log));
        foreach (var b in Records.Add(Records.Note(log, name))) _play.Note($"Best {Span(b.Seconds)}: {b.Watts:0} watts", 2);
        Save.Put(Book, JsonSerializer.Serialize(Records));
    }
    public static string Span(int seconds) => seconds < 60 ? $"{seconds} seconds" : seconds == 60 ? "minute" : $"{seconds / 60} minutes";
    /// <summary>A workout in a few words a line: blocks that come back are told once.</summary>
    public static List<string> Told(Workout w, float ftp, bool onFoot)
    {
        string One(Block b) => (b.Seconds < 60 ? $"{b.Seconds:0} s" : $"{b.Seconds / 60:0.#} min") + (b.Free ? " as hard as you like" : MathF.Abs(b.From - b.To) < 0.01f ? " at " + Much(b.From) : $" from {Much(b.From)} to {Much(b.To)}") + (b.Cadence > 0 && !onFoot ? $", {b.Cadence:0} rpm" : "");
        string Much(float e) => onFoot ? $"{e * 100:0}% effort" : $"{e * ftp:0} W";
        var lines = new List<string>(); var all = w.Blocks.Select(One).ToArray();
        for (int i = 0; i < all.Length;)
        {
            int best = 1, times = 1;
            for (int n = 1; n <= 6 && i + 2 * n <= all.Length; n++) { int k = 1; while (i + (k + 1) * n <= all.Length && Enumerable.Range(0, n).All(j => all[i + j] == all[i + k * n + j])) k++; if (k > 1 && k * n > best * times) (best, times) = (n, k); }
            lines.Add((times > 1 ? $"{times} times: " : "") + string.Join(", then ", all.Skip(i).Take(best))); i += best * times;
        }
        return lines;
    }
}
