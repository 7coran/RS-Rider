using System.Diagnostics;
using System.Globalization;
using Rider.Voice;

// `hear FILE.wav... -to DIR [-asked] [-chess | -list FILE] [-tell] [Name=number...]`: what the ears make of recordings, one FILE.hits each: seconds, what was said, how sure. -asked: commands count without the name.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; int kept = Array.IndexOf(args, "-models");
// the nets are fetched once, as in the game: into the folder after -models, or where the game keeps them
string models = kept >= 0 ? args[kept + 1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RS Rider", "Voice"); var files = new Fetched(models); if (!files.Ready) { Console.WriteLine($"Fetching {Fetched.Megabytes} from {Fetched.Makers}"); files.Get(); SpinWait.SpinUntil(() => !files.Comes); }
// -microphone: also the computer's own, or what is said when it has none. Only for computers without anybody in front of them
if (args.FirstOrDefault() != "hear") return Math.Max(Checks.Run(files), args.Contains("-microphone") ? Checks.Microphone(files) : 0);
foreach (string a in args.Where(a => a.Contains('=') && !a.EndsWith(".wav"))) { var p = a.Split((char)61); var f = typeof(Mind).GetField(p[0]) ?? typeof(Search).GetField(p[0]) ?? typeof(Words).GetField(p[0])!; f.SetValue(null, f.FieldType == typeof(int) ? (object)int.Parse(p[1]) : (object)float.Parse(p[1])); }
int put = Array.IndexOf(args, "-to"); string? to = put > 0 ? args[put + 1] : null; if (to != null) Directory.CreateDirectory(to); bool asked = args.Contains("-asked"), tell = args.Contains("-tell"), chess = args.Contains("-chess");
// -list: what could be said at one moment of the game, as `Rider voice -lists DIR` writes it
Phrase[]? own = Array.IndexOf(args, "-list") is >= 0 and var list ? [.. File.ReadAllLines(args[list + 1]).Select(l => l.Split('\t')).Select(l => new Phrase(l[0], l[2].Split('|')) { Guess = l[1] == "1" })] : null;
float minutes = args.Contains("-minutes") ? float.Parse(args[Array.IndexOf(args, "-minutes") + 1]) : 99; double heard = 0; var clock = Stopwatch.StartNew(); var sounds = new Queue<string>(args.Where(a => a.EndsWith(".wav")));
Task.WaitAll([.. Enumerable.Range(0, Math.Min(sounds.Count, 4)).Select(_ => Task.Run(() =>
{
    while (true)
    {
        string file; lock (sounds) if (!sounds.TryDequeue(out file!)) return;
        var sound = Checks.Read(file); if (minutes < 90) sound = sound[..Math.Min(sound.Length, (int)(minutes * 960000))]; using var mind = new Mind(models) { OnlyAsked = asked }; mind.Phrases(own ?? (chess ? Checks.Chess : Checks.Game)); var lines = new List<string>(); if (tell) mind.Tells = s => { lock (sounds) lines.Add("# " + s); };
        for (int i = 0; i < sound.Length; i += 1600) { if (asked) mind.Attend(3); mind.Take(sound.AsSpan(i, Math.Min(1600, sound.Length - i)), h => { if (h.Id != "") lines.Add($"{mind.Time:0.00}\t{h.Said}\t{h.Sure:0.000}"); }); }
        File.WriteAllLines(Path.Combine(to ?? ".", Path.GetFileNameWithoutExtension(file) + ".hits"), lines); lock (sounds) heard += sound.Length / 16000.0;
    }
}))]);
Console.WriteLine($"{heard / 60:0} minutes in {clock.Elapsed.TotalSeconds:0} s"); return 0;
