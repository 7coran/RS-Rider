using System.Text;
using System.Text.Json;

namespace Rider.Bike.Training;

/// <summary>What moved the rider. Never added up with each other: a metre by keyboard is no metre ridden.</summary>
public enum Way : byte { Bike, Foot, Keys }

/// <summary>What one way of moving came to in one outing. 0 stands for "nobody told", never for a guess.</summary>
/// <param name="Seconds">Only while something moved; standing about isn't counted.</param>
public sealed record Went(int Seconds, double Metres, float Climbed, float Cadence = 0, float Heart = 0, int TopHeart = 0);

/// <summary>What the watts of a ride say. Only from a trainer or a power meter, or worked out from wheel speed: then <see cref="Estimated"/>.</summary>
/// <param name="Known">The one-hour power was the rider's own, not the gentle guess everybody starts with.</param>
/// <param name="Zones">Seconds in each of the seven zones.</param>
public sealed record Power(float Watts, float Weighted, int Top, double Kilojoules, float Load, float Ftp, bool Known, bool Estimated, float[] Bests, int[] Zones);

/// <summary>The lines of a ride for a picture, a couple of hundred points at most.</summary>
/// <param name="Every">Seconds that one point is the mean of.</param>
public sealed record Lines(int Every, int[] Watts, int[] Cadence, int[] Heart, float[] Height)
{
    public const int Most = 200;
    public static Lines? Of(RideLog log)
    {
        int n = log.Samples.Count; if (n < 2) return null; int every = (n + Most - 1) / Most, points = (n + every - 1) / every; var l = new Lines(every, new int[points], new int[points], new int[points], new float[points]);
        for (int p = 0; p < points; p++)
        {
            double w = 0, c = 0, h = 0, y = 0; int k = 0, hk = 0;
            for (int i = p * every; i < Math.Min(n, (p + 1) * every); i++) { var s = log.Samples[i]; w += s.Watts; c += s.Cadence; y += s.Height; k++; if (s.Heart > 0) { h += s.Heart; hk++; } }
            (l.Watts[p], l.Cadence[p], l.Heart[p], l.Height[p]) = ((int)Math.Round(w / k), (int)Math.Round(c / k), hk > 0 ? (int)Math.Round(h / hk) : 0, MathF.Round((float)(y / k), 1));
        }
        return l;
    }
}

/// <summary>A named route that was finished. <paramref name="Medal"/> 1 to 3, <paramref name="Place"/> 0 outside races, <paramref name="Best"/>: no clean time was faster before.</summary>
public sealed record RouteDone(string Id, string Name, float Seconds, int Medal, int Place, bool OnFoot, bool Clean, bool Best);

/// <summary>What an outing brought in the game, by the game's own names.</summary>
public sealed record Earned
{
    public Dictionary<string, double> Points { get; init; } = [];
    /// <summary>From which level to which.</summary>
    public Dictionary<string, int[]> Levels { get; init; } = [];
    public Dictionary<string, int> Beaten { get; init; } = [];
    public long Coins { get; init; } public int Made { get; init; }
    public List<string> Finds { get; init; } = []; public List<string> Quests { get; init; } = []; public List<RouteDone> Routes { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public bool Nothing => Points.Count == 0 && Beaten.Count == 0 && Coins == 0 && Made == 0 && Finds.Count == 0 && Quests.Count == 0 && Routes.Count == 0;
}

/// <summary>The part of a ride that was ridden in a group, by bike.</summary>
/// <param name="Sheltered">Seconds of it with at least a fifth of the wind kept off.</param><param name="Saved">Share of the wind that the others kept off, the mean over all of it.</param>
public sealed record InGroup(int Seconds, int Sheltered, float Saved);

/// <summary>Everything from getting on to getting off, however often the rider changed between bike, feet and keyboard.</summary>
public sealed record Outing
{
    public DateTime Start { get; init; } public Went? Bike { get; init; } public Went? Foot { get; init; } public Went? Keys { get; init; }
    public Power? Power { get; init; } public Lines? Lines { get; init; } public Earned Earned { get; init; } = new();
    /// <summary>The ride's own file, for other programs.</summary>
    public string File { get; init; } = "";
    /// <summary>What was run or walked has a file of its own: no site takes both in one.</summary>
    public string FootFile { get; init; } = "";

    /// <summary>The rules by which its watts became metres, a number of <see cref="Pack.Physics.History"/>. Outings from before that was kept were ridden by the first.</summary>
    public int Physics { get; init; } = 1;
    /// <summary>Null when nobody kept the wind off.</summary>
    public InGroup? Group { get; init; }
    /// <summary>Metres are easier in a group, so its distance and speed are held only against others of its kind. A tenth of the ride makes it one.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Grouped => Chief == Way.Bike && Group is { } g && g.Seconds * 10 >= (Bike?.Seconds ?? 0);

    public Went? this[Way w] => w switch { Way.Bike => Bike, Way.Foot => Foot, _ => Keys };
    /// <summary>What it mostly was. Riding and running come before the keyboard, however short.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Way Chief => (Bike?.Seconds ?? 0) >= (Foot?.Seconds ?? 0) && Bike != null ? Way.Bike : Foot != null ? Way.Foot : Way.Keys;
    [System.Text.Json.Serialization.JsonIgnore] public Went Main => this[Chief] ?? new(0, 0, 0);
    [System.Text.Json.Serialization.JsonIgnore] public DateTime Day => Outings.Here(Start).Date;

    /// <summary>The bike's part of an outing out of its log.</summary>
    public static (Went, Power, Lines?) Of(RideLog log, bool known, bool estimated)
    {
        // the zones are those of its line as it is drawn, so that a list and the picture never say different things
        var s = log.Sum(); var lines = Lines.Of(log); var zones = lines == null ? new int[7] : Statistics.Settled(Statistics.Zoned(lines, log.Ftp).Zone, lines.Every).Seconds;
        // the line's last piece may reach beyond the end
        if (zones.Sum() - s.Seconds is > 0 and var over) { int most = Array.IndexOf(zones, zones.Max()); zones[most] = Math.Max(0, zones[most] - over); }
        return (new(s.Seconds, s.Metres, s.Climbed, s.Cadence, s.Heart, s.TopHeart), new(s.Watts, s.Weighted, s.TopWatts, s.Kilojoules, s.Load, log.Ftp, known, estimated, log.Bests(), zones), lines);
    }
    /// <summary>A ride from before outings were kept: what its note says, and no more.</summary>
    public static Outing Of(RideNote n) => new() { Start = n.Day, File = n.File, Bike = new(n.Seconds, n.Metres, n.Climbed), Power = new(n.Watts, n.Weighted, 0, n.Kilojoules, n.Load, n.Ftp, false, false, n.Bests, []) };
}

/// <summary>
/// All outings, a line each in one file that only ever grows: a crash can spoil the last line and nothing else, and a spoilt line is passed over. Rides from
/// before there was this file are taken from <see cref="Records"/> and from their own files every time, so nothing is lost and nothing is written twice.
/// </summary>
public sealed class Outings
{
    /// <summary>Oldest first.</summary>
    public List<Outing> All { get; } = [];
    readonly string? _file, _folder;
    public static DateTime Here(DateTime utc) => utc.Kind == DateTimeKind.Local ? utc : utc.ToLocalTime();

    /// <param name="folder">Where the rides lie, or null: then nothing is kept.</param>
    public Outings(string? folder, Records records)
    {
        _folder = folder; if (folder == null) return; _file = Path.Combine(folder, "outings.jsonl");
        if (File.Exists(_file)) foreach (var line in File.ReadLines(_file)) if (Read(line) is { } o) All.Add(o);
        var known = All.Select(o => o.File).Where(f => f != "").ToHashSet();
        int lines = All.Count; foreach (var r in records.Rides)
        {
            if (r.File != "" && known.Contains(r.File)) continue;
            // the same ride to the last digit, only that its line lost the name of the file
            int same = All.FindIndex(0, lines, o => o.File == "" && o.Bike is { } b && b.Seconds == r.Seconds && b.Metres == r.Metres); if (same >= 0) All[same] = All[same] with { File = r.File };
            else if (r.File != "" || All.All(o => Math.Abs((o.Start - r.Day).TotalSeconds) > 5)) All.Add(Outing.Of(r));
        }
        All.Sort((a, b) => a.Start.CompareTo(b.Start));
    }
    static Outing? Read(string line)
    {
        try { var o = JsonSerializer.Deserialize<Outing>(line); return o is { Earned: not null } && o.Start > new DateTime(2020, 1, 1) && o.Power is null or { Bests.Length: 10, Zones: not null } && (o.File == "" || o is { Bike: not null, Power: not null }) ? o : null; } catch (JsonException) { return null; }
    }

    /// <summary>Kept in memory at once, and in the file if the disk lets it; it throws what the disk says.</summary>
    public void Add(Outing o)
    {
        int at = All.Count; while (at > 0 && All[at - 1].Start > o.Start) at--; All.Insert(at, o); if (_file == null) return;
        using var f = new FileStream(_file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        // a line that was cut off stays alone on its line
        bool cut = false; if (f.Length > 0) { f.Seek(-1, SeekOrigin.End); cut = f.ReadByte() != '\n'; } f.Seek(0, SeekOrigin.End);
        f.Write(Encoding.UTF8.GetBytes((cut ? "\n" : "") + JsonSerializer.Serialize(o) + "\n")); f.Flush(true);
    }

    /// <summary>The same outing with its lines, zones and pulse: those of old rides are read from their own files when somebody looks.</summary>
    public Outing Whole(Outing o)
    {
        if (o.Lines != null || o.File == "" || _folder == null || Path.GetFileName(o.File) != o.File) return o; int at = All.IndexOf(o); Outing whole = o;
        try { if (File.Exists(Path.Combine(_folder, o.File)) && FitFile.Read(File.ReadAllBytes(Path.Combine(_folder, o.File))) is { } log) { var (leg, power, lines) = Outing.Of(log, o.Power?.Known ?? false, o.Power?.Estimated ?? false);
            // the file is rounded, so what was noted at the time stays: a total doesn't change because somebody looks
            if (o.Bike is { } b) leg = leg with { Seconds = b.Seconds, Metres = b.Metres, Climbed = b.Climbed }; if (o.Power is { } p) power = power with { Watts = p.Watts, Weighted = p.Weighted, Kilojoules = p.Kilojoules, Load = p.Load, Ftp = p.Ftp, Bests = p.Bests };
            whole = o with { Bike = leg, Power = power, Lines = lines }; } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (at >= 0) All[at] = whole; return whole;
    }

    /// <summary>Files of rides that the records know nothing of, because the records were damaged once. Returns how many came back.</summary>
    public static int Find(string folder, Records records)
    {
        int n = 0; var known = records.Rides.Select(r => r.File).ToHashSet();
        foreach (var path in Directory.GetFiles(folder, "* RS Rider.fit").Order())
        {
            string name = Path.GetFileName(path); if (known.Contains(name)) continue;
            try { if (FitFile.Read(File.ReadAllBytes(path)) is { } log)
            {
                // a note without a file's name may be this very ride
                int same = records.Rides.FindIndex(r => r.File == "" && Math.Abs((r.Day - log.Start).TotalSeconds) < 60); if (same >= 0) records.Rides[same] = records.Rides[same] with { File = name }; else records.Rides.Add(Records.Note(log, name)); n++;
            } } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return n;
    }
}
