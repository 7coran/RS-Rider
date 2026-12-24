using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// The music: which piece belongs where stands in Content/world/NAME.music, the pieces themselves lie in the folder Music beside the game or beside
/// the saves, where players put their own. A piece is unlocked where it plays first, as ever. Nothing there, nothing plays.
/// </summary>
sealed class Jukebox
{
    /// <summary>Auto follows the rider, Manual plays what was picked and then goes on through the list, Loop repeats it.</summary>
    public enum Way : byte { Auto, Manual, Loop }
    public sealed class Track { public required string Name, Path; public string Hint = ""; public float Gain = 1; /// <summary>Put there by the player.</summary>
        public bool Own; }
    sealed record Circle(string Tune, Vector2 At, float Within);
    sealed class Kept { public Way Way { get; set; } public List<string> Open { get; set; } = []; }

    /// <summary>A piece is not cut short sooner than this only because the rider went round a corner; and how long somewhere else has to last to count.</summary>
    const float Least = 60, Settles = 2.5f, Fade = 3;
    readonly SoundEngine _sound; readonly Play _play; readonly string? _file; Kept _kept = new();
    readonly List<Circle> _places = []; readonly List<(string Tune, float From, float To)> _wild = []; readonly Dictionary<string, List<string>> _when = new(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, string> _jingles = [];
    readonly Dictionary<string, Track> _of = []; readonly Dictionary<string, List<Track>> _ownAt = [];
    Track? _now, _picked; string _here = "", _there = ""; float _since, _for, _tick; int _turn; bool _loud; float _jingle; Clip? _short; Task<Clip>? _reads; string _shortName = "";

    public IReadOnlyList<Track> All { get; private set; } = [];
    public Track? Now => _now;
    public Way How { get => _kept.Way; set { _kept.Way = value; if (value == Way.Auto) (_picked, _here) = (null, ""); else _picked ??= _now; Keep(); } }
    public bool Unlocked(Track t) => t.Own || _kept.Open.Contains(t.Name);
    /// <summary>Where players put music of their own.</summary>
    public static string Folder => Path.Combine(Report.Home, "Music");

    public Jukebox(SoundEngine sound, Play play, string? folder = null)
    {
        (_sound, _play, _file) = (sound, play, play.SaveTo == null ? null : play.SaveTo + ".music");
        string list = play.Roads.RouteFile[..^".routes".Length] + ".music"; if (File.Exists(list)) Read(list);
        try { if (_file != null && File.Exists(_file)) _kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(_file)) ?? new(); } catch (Exception e) when (e is JsonException or IOException) { }
        foreach (string dir in folder != null ? [folder] : new[] { Path.Combine(AppContext.BaseDirectory, "Music"), Folder }) if (Directory.Exists(dir)) Find(dir);
        All = [.. _of.Values.OrderBy(t => t.Own).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];
    }

    // ---- what there is

    readonly Dictionary<string, (string Name, string Hint)> _known = [];
    void Read(string file)
    {
        string name = ""; int n = 0;
        foreach (string raw in File.ReadLines(file))
        {
            n++; string line = raw.Trim(); if (line.Length == 0 || line[0] == '#') continue; int gap = line.IndexOf(' '); string what = gap < 0 ? line : line[..gap], rest = gap < 0 ? "" : line[(gap + 1)..].Trim();
            Exception Wrong(string why) => new InvalidDataException($"{file}, line {n}: {why}");
            float[] Numbers(int many) { var w = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries); return w.Length == many && w.All(x => float.TryParse(x, System.Globalization.CultureInfo.InvariantCulture, out _)) ? [.. w.Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture))] : throw Wrong($"{many} numbers, please"); }
            switch (what)
            {
                case "track": var both = rest.Split('|'); name = both[0].Trim(); _known[Bare(name)] = (name, both.Length > 1 ? both[1].Trim() : ""); break;
                case "at": var at = Numbers(3); _places.Add(new(name, new(at[0], at[1]), at[2])); break;
                case "wild": var deep = Numbers(2); _wild.Add((name, deep[0], deep[1])); break;
                case "when": foreach (string w in rest.Split(' ', StringSplitOptions.RemoveEmptyEntries)) (_when.TryGetValue(w, out var l) ? l : _when[w] = []).Add(name); break;
                case "jingle": var j = rest.Split('|'); if (j.Length != 2) throw Wrong("jingle EVENT | FILE"); _jingles[j[0].Trim().ToLowerInvariant()] = Bare(j[1]); break;
                default: throw Wrong($"what is {what}?");
            }
        }
    }
    /// <summary>Only its letters and digits, so that "03 - Sea Shanty 2.mp3" and "sea_shanty_2" are one piece.</summary>
    static string Bare(string name) => string.Concat(name.ToLowerInvariant().Where(char.IsLetterOrDigit)); static string Numberless(string name) => name.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ', '-', '_', '.');

    readonly Dictionary<string, string> _shorts = [];
    void Find(string dir)
    {
        var gains = new Dictionary<string, float>(); string table = Path.Combine(dir, "tracks.tsv");        // written by tools/music.py: file, how much to turn it up, where it is from
        if (File.Exists(table)) foreach (string line in File.ReadLines(table)) if (line.Split('\t') is [var file, var gain, ..] && float.TryParse(gain, System.Globalization.CultureInfo.InvariantCulture, out float g)) gains[file] = g;
        foreach (string path in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories).Where(p => Path.GetExtension(p).ToLowerInvariant() is ".ogg" or ".mp3" or ".wav").Order())
        {
            string title = Path.GetFileNameWithoutExtension(path), under = Path.GetRelativePath(dir, Path.GetDirectoryName(path)!), key = Bare(title); if (under == "Jingles") { _shorts.TryAdd(key, path); continue; }
            var known = _known.TryGetValue(key, out var k) || _known.TryGetValue(key = Bare(Numberless(title)), out k); if (!known) key = "own " + Bare(under) + " " + Bare(title);
            if (_of.ContainsKey(key)) continue;
            var t = _of[key] = new() { Name = known ? k.Name : Numberless(title) is { Length: > 0 } nice ? nice.Replace('_', ' ') : title, Path = path, Hint = k.Hint ?? "", Own = !known, Gain = gains.GetValueOrDefault(Path.GetFileName(path), 1) }; _sound.Knows(path, path);
            // a folder with the name of a place or of a moment: what lies in it plays there
            if (!known && under != ".") { string place = Bare(under.Split('/', '\\')[0]); (_ownAt.TryGetValue(place, out var l) ? l : _ownAt[place] = []).Add(t); }
        }
    }
    Track? Named(string name) => _of.GetValueOrDefault(Bare(name));

    // ---- what plays

    /// <summary>What the place or the moment asks for, by the key of the file or of the player's folders; the first with music wins.</summary>
    IEnumerable<string> Asks(Vector3 at, bool front)
    {
        if (front) { yield return "menu"; yield break; }
        if (_play.Game.Fight is { Foe.Boss: true }) yield return "boss"; if (_play.Routes.Race is { } race && race.Pack is null or { Level: Bike.Pack.Level.Race } && _play.Routes.Now == RouteRide.Stage.On) yield return "race";
        if (_play.Game.Fight != null) yield return "fight";
        // a folder of the player's own for the whole town or the whole Wilderness goes before the game's places
        string side = _play.Roads.Wild(at) ? "wilderness" : "varrock"; if (_ownAt.ContainsKey(side)) yield return side;
        foreach (var c in _places.Where(c => Vector2.Distance(c.At, new(at.X, at.Z)) < c.Within).OrderBy(c => c.Within)) yield return "=" + c.Tune;
        float deep = at.Z - _play.Roads.WildFrom; if (deep > 0) foreach (var w in _wild) if (deep >= w.From && deep < w.To) yield return "=" + w.Tune;
        yield return side;
        yield return "anywhere";
    }
    Track? For(string ask, int turn)
    {
        if (ask[0] == '=') return Named(ask[1..]);
        var all = _ownAt.TryGetValue(ask, out var own) ? own : _when.TryGetValue(ask, out var some) ? [.. some.Select(Named).OfType<Track>()] : []; return all.Count == 0 ? null : all[turn % all.Count];
    }
    /// <summary>The player's own folder for the place that stands on the nearest sign.</summary>
    string Sign(Vector3 at) => _ownAt.Count == 0 ? "" : Bare(_play.Roads.Signs[_play.Roads.Nearest(at)]);

    /// <param name="under">How far the music steps back for a voice.</param>
    public void Frame(Vector3 at, float loud, float under, float dt, bool front)
    {
        Short(loud, dt); _since += dt; _for += dt;
        if (All.Count == 0) return;
        if (loud <= 0) { if (_loud) _sound.Music(null, 0, 1); _loud = false; return; } _loud = true;
        // where the rider is is looked at four times a second, not in every frame
        if ((_tick -= dt) <= 0) { _tick = 0.25f; Choose(at, front); }
        if (_now != null) _sound.Music(_now.Path, loud * _now.Gain * under * (_jingle > 0 ? 0 : 1), Fade);
    }
    void Choose(Vector3 at, bool front)
    {
        var (heard, whole) = _sound.Mixer.Music.Way; bool ends = whole > 0 && heard > whole - 0.5f, broken = _sound.Mixer.Music.Broken;
        if (How != Way.Auto && _picked != null && !front)
        {
            if (_picked != _now) Begin(_picked); else if (broken || ends && How == Way.Manual) { var open = All.Where(Unlocked).ToList(); Begin(_picked = open[(open.IndexOf(_picked) + 1) % open.Count]); }
        }
        else
        {
            string sign = front ? "" : Sign(at); var asks = Asks(at, front); if (sign != "" && _ownAt.ContainsKey(sign)) asks = asks.Prepend(sign); string there = ""; Track? want = null;
            foreach (string a in asks) if (For(a, _turn) is { } t) { (there, want) = (a, t); break; }
            if (there != _there) (_there, _for) = (there, 0);
            // the first page, a boss and a race come at once; a place has to last a little, and lets a piece that has just begun be heard
            bool strong = there is "menu" or "boss" or "race" || _here is "menu" or "boss" or "race" or "", moves = there != _here && want != null && (strong || _for > Settles && (_since > Least || whole > 0 && heard > whole));
            if (moves) { _here = there; if (want != _now) Begin(want!); }
            else if ((ends && _since > 1 || broken) && _here != "") { _turn++; if (For(_here, _turn) is { } next && next != _now) Begin(next); else if (broken) _here = ""; else if (_since > whole * 2.5f && whole > 0) Begin(Else(at) ?? _now!); }
        }
    }
    /// <summary>Somebody who stays in one place for long hears the others of that side of the wall as well, as long as they were unlocked.</summary>
    Track? Else(Vector3 at)
    {
        bool wild = _play.Roads.Wild(at); var all = (wild ? _wild.Select(w => w.Tune) : _places.Where(c => c.At.Y < _play.Roads.WildFrom).Select(c => c.Tune)).Distinct().Select(Named).OfType<Track>().Where(t => t != _now && Unlocked(t)).ToList(); return all.Count == 0 ? null : all[_turn % all.Count];
    }
    void Begin(Track t)
    {
        (_now, _since) = (t, 0); if (Unlocked(t)) return;
        _kept.Open.Add(t.Name); Keep(); if (t.Hint != "") _play.Put($"You have unlocked a new music track: {t.Name}.", colour: 0xEF1020);
    }
    /// <summary>A press on its name. In Auto it is heard until the rider comes somewhere else.</summary>
    public void Pick(Track t) { if (!Unlocked(t)) return; if (How == Way.Auto) { Begin(t); (_here, _there) = (_there, _there); } else _picked = t; }
    void Keep() { if (_file == null) return; try { File.WriteAllText(_file, JsonSerializer.Serialize(_kept)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    // ---- the short ones: a level, a quest

    /// <summary>The short piece for this moment instead of the game's own sound; the music holds its breath meanwhile. False when there is none.</summary>
    public bool Jingle(string what, float loud)
    {
        if (loud <= 0 || !_jingles.TryGetValue(what.ToLowerInvariant(), out string? name) || !_shorts.TryGetValue(name, out string? path)) return false;
        // two levels at once are told once
        if (_jingle > 0) return true;
        (_shortName, _reads, _jingle) = (name, Task.Run(() => Clip.Load(path)), 1); return true;
    }
    void Short(float loud, float dt)
    {
        if (_reads is { IsCompleted: true } r) { _reads = null; if (r.IsCompletedSuccessfully) { _short = r.Result; _sound.Speak(_short, loud); _jingle = _short.Seconds; } else _jingle = 0; }
        else if (_reads == null && _jingle > 0) _jingle = MathF.Max(0, _jingle - dt);
    }
}
