using System.Text.RegularExpressions;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Puts a rider straight into a fight or a job, with everything it takes: for listening and for the test of the sounds.</summary>
static class Staged
{
    /// <summary>A rider of this level in all skills, dressed and armed for it.</summary>
    public static void Dress(Play play, int level, Style style)
    {
        var h = play.Hero; for (int i = 0; i < Levels.Count; i++) h.Points[i] = Levels.Total(level); h.Seals = 8; h.Style = style; int tier = Math.Min(7, Tiers.For(level));
        foreach (var s in Enum.GetValues<Style>()) foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) h.Worn[(int)s, (int)slot] = new(slot, tier, s);
        // supplies wait in the bank, where they weigh nothing: a full bag would end the work
        h.Bag.Clear(); h.Bank.Clear(); Hero.Add(h.Bag, "food" + tier, 12); Hero.Add(h.Bank, "arrow" + tier, 5000); Hero.Add(h.Bank, "rune" + tier, 5000); play.Game.Calm(); play.Game.News.Clear();
    }
    /// <param name="foe">Its id, with a ! for the superior one.</param>
    public static bool Meet(Play play, string foe)
    {
        bool better = foe.EndsWith('!'); var f = Foes.Of(foe.TrimEnd('!')); if (better) f = Foes.Better(f);
        play.Game.Calm(); play.Game.News.Clear(); if (!play.Game.Begin(f)) return false; if (better) play.Heard?.Invoke(new(What.Superior, f.Id)); play.FoeAt = 14; return true;
    }
    public static bool Toil(Play play, string job)
    {
        var j = Jobs.Of(job); var h = play.Hero; var g = play.Game; int tier = job[^1] - '0'; g.Calm(); g.News.Clear(); if (j.In.Length > 0) Hero.Add(h.Bank, j.In[0].Item, 20);
        if (j.Id.StartsWith("sow")) { h.Patches.Remove("test"); return g.Plant("test", tier); }
        if (j.Id.StartsWith("reap")) { h.Patches["test"] = new(tier, Farm.Needs(tier)); return g.Harvest("test"); }
        if (!j.Id.StartsWith("build")) return g.Begin(j);
        // a room whose next grade is made of just this
        foreach (var room in Home.Rooms) for (int grade = 1; grade <= room.Grades; grade++) if (Home.Cost(room.Id, grade) is var c && c.Tier == tier)
        {
            h.Home[room.Id] = grade - 1; h.Laid.Remove(room.Id); Hero.Add(h.Bank, "bar" + tier, c.Bars); Hero.Add(h.Bank, "coins", c.Coins); Hero.Add(h.Bank, "load" + tier, 20); return g.Build(room.Id);
        }
        return false;
    }
    /// <summary>Legs that do as they are asked, in a fight and at work.</summary>
    public static void Obey(Play play, KeyLegs legs, float effort)
    {
        var n = play.Asked(0.8f); bool bow = play.Game.Fight?.Style == Style.Ranged; (legs.From, legs.To, legs.Effort) = (bow ? 100 : 0, bow ? 104 : 0, effort);
        if (n.Must) { legs.Effort = n.High <= 0.45f ? 0 : n.Aim; if (n.Cadence > 0) (legs.From, legs.To) = (n.Cadence, n.Cadence); }
        play.Bike.Steer(n.Steer != 0 && play.Game.Fight is { Until: < 0.8f } ? n.Steer : 0);
    }
}

/// <summary>
/// `Rider sounds`: every foe is met, the superior ones too, and every job is done, without a sound card; each has to make the sounds that are its own. Fails when one of them stays silent, when a name in
/// the code has no file, or when something the rules tell is neither heard nor known to be silent on purpose.
/// </summary>
static class SoundTrial
{
    public static int Run(string[] args)
    {
        const float dt = 1 / 60f; int bad = 0; var clock = System.Diagnostics.Stopwatch.StartNew(); void Wrong(string s) { bad++; Console.WriteLine("WRONG  " + s); } string folder = Path.Combine(Start.Content, "sound");
        // ---- names against files
        var files = new HashSet<string>(StringComparer.Ordinal); long bytes = 0; int deeds = 0;
        foreach (string f in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
        {
            files.Add(Path.GetFileNameWithoutExtension(f)); if (Path.GetFileName(Path.GetDirectoryName(f)) == "deeds") { deeds++; bytes += new FileInfo(f).Length; }
        }
        bool Is(string name) => files.Contains(name) || files.Contains(name + "1");
        foreach (string n in DeedNoise.Names.Where(n => !Is(n))) Wrong($"no file for \"{n}\"");
        // the rest of the code can only be read where its source lies: names given straight to the calls that play them
        int read = 0; if (Up("Game") is { } game) foreach (string f in Directory.GetFiles(game, "*Noise.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "\\b(?:Own|Bed|At|There|Falls)\\(([^;]*?);")) foreach (Match name in Regex.Matches(m.Groups[1].Value, "(?<![+] )\"([A-Z][A-Za-z]+[0-9]*)\"")) { read++; if (!Is(name.Groups[1].Value) && !Kinds.Contains(name.Groups[1].Value)) Wrong($"no file for \"{name.Groups[1].Value}\" ({Path.GetFileName(f)})"); }
        foreach (string stem in files.Where(f => Directory.Exists(Path.Combine(folder, "deeds")) && f.EndsWith('1')).Select(f => f[..^1])) for (int i = 2; i <= 9; i++) if (files.Contains(stem + i) && !files.Contains(stem + (i - 1))) Wrong($"{stem}: take {i - 1} is missing");
        Console.WriteLine($"names   {DeedNoise.Names.Count()} of fights, work and news, {read} more read in the code; {deeds} files, {bytes / 1e6:0.0} MB");

        // ---- every foe and every job
        foreach (var f in Foes.List) if (!DeedNoise.Beings.ContainsKey(f.Id)) Wrong(f.Id + " has no voice");
        var legs = new KeyLegs(); var play = Start.Game(args, legs, null); var began = new HashSet<string>(); using var noise = new Noise(play, folder) { Started = s => began.Add(Regex.Replace(s, "[0-9]+$", "")) }; noise.OpenForFile(); play.Game.Quiet = true; var piece = new float[Sapien.Sound.Mixer.Rate / 60 * 2]; Thread.Sleep(1500);
        void Step(float effort) { Staged.Obey(play, legs, effort); play.Bike.Pump(play.Time); play.Step(dt); noise.Frame(play.Riding.At + System.Numerics.Vector3.UnitY * 1.7f, play.Riding.Ahead, dt, false); noise.Render(piece); if (play.Choices.Length > 0) play.Choose(0); }
        // loops are no strokes: whoever looks after the deeds writes them down
        bool Heard(string s) => began.Contains(s) || noise.Looping.Contains(s);
        int foes = 0, jobs = 0, turn = 0;
        foreach (string id in Foes.List.SelectMany(f => f.Boss ? new[] { f.Id } : [f.Id, f.Id + "!"]))
        {
            var foe = Foes.Of(id.TrimEnd('!')); var style = (Style)(turn++ % 3); Staged.Dress(play, Math.Clamp(foe.Level, 20, 99), style); began.Clear(); if (!Staged.Meet(play, id)) { Wrong(id + " can't be met"); continue; }
            // whoever is as strong as this would be done too soon to be heard: it lasts until it has shown everything
            var fight = play.Game.Fight!; var b = DeedNoise.Beings[foe.Id]; string spell = "Spell" + DeedNoise.Spells[Math.Min(7, Tiers.For(Math.Clamp(foe.Level, 20, 99)))]; string[] own = [b.Voice + "Talk", b.Voice + "Wind", b.Voice + "Hurt", b.Strikes, b.On, .. style switch { Style.Melee => ["SwordSwing"], Style.Ranged => ["BowPull", "BowLoose", "ArrowStick"], _ => new[] { spell + "Cast", spell + "Fly", spell + "Hit" } }];
            for (float t = 0; t < 150 && play.Game.Fight == fight; t += dt) { fight.Health = fight.MaxHealth; fight.FoeHealth = own.All(began.Contains) && fight.Met + fight.Missed > 0 ? 0 : fight.Foe.Health; Step(0.8f); if (t % 0.5f < dt) Thread.Sleep(1); }
            for (float t = 0; t < 1; t += dt) Step(0.5f);
            foreach (string s in own.Append(b.Voice + "Fall")) if (!began.Contains(s)) Wrong($"{id}: no {s} ({style})"); foes++;
        }
        // the same work sounds the same at every tier but for its pitch: all are begun, one of each kind is listened to until it has shown everything
        var kinds = new HashSet<DeedNoise.Craft>();
        foreach (var j in Jobs.List)
        {
            Staged.Dress(play, 99, Style.Melee); began.Clear(); noise.Looping.Clear(); if (!Staged.Toil(play, j.Id)) { Wrong(j.Id + " can't be begun"); continue; }
            jobs++; if (!kinds.Add(DeedNoise.Of(j.Id))) { for (float t = 0; t < 0.2f; t += dt) Step(0.75f); continue; }
            bool hunt = j.Skill == Skill.Hunter; var craft = DeedNoise.Of(j.Id); string[] own = hunt ? ["BushRustles", "TwigSnaps", "TrapSnaps"] : [.. craft.Beats.Values.SelectMany(b => b).Select(b => b.Sound).Append(craft.Piece).Append("PieceDone").Concat(craft.Turns?.Values ?? Enumerable.Empty<string>()).Concat(craft.Goes != null ? [craft.Goes] : []).Distinct()];
            for (float t = 0; t < 240 && !own.All(Heard); t += dt) { if (play.Game.Doing is not (Doing.Working or Doing.Hunting) && t % 1 < dt) Staged.Toil(play, j.Id); Step(0.75f); if (t % 0.5f < dt) Thread.Sleep(1); }
            foreach (string s in own) if (!Heard(s)) Wrong($"{j.Id}: no {s} (at the end {play.Game.Doing}, effort {play.Now.Effort:0.00}, {play.Now.Cadence:0} a minute, {play.Game.Work?.Way.At(play.Game.Work.Time).Call} after {play.Game.Work?.Time:0} s)");
        }
        Console.WriteLine($"heard   {foes} foes (the superior ones among them) and {jobs} jobs, each with its own sounds");

        // ---- everything the rules tell
        play.Game.Calm(); int told = 0;
        foreach (var w in Enum.GetValues<What>())
        {
            if (DeedNoise.Elsewhere.Contains(w)) continue; for (float t = 0; t < 1.5f; t += dt) Step(0);
            began.Clear(); play.Heard!(new(w, w is What.Drop or What.Passed ? "ore0" : "rat", 1, Told: Told.Struck)); for (float t = 0; t < 0.6f; t += dt) Step(0); told++;
            if (began.Count(s => !s.StartsWith("Air")) == 0) Wrong($"{w} is told and nothing is heard");
        }
        Console.WriteLine($"news    {told} kinds are heard; elsewhere or silent on purpose: {string.Join(", ", DeedNoise.Elsewhere)}");
        foreach (string s in noise.Missing) Wrong($"asked for \"{s}\", which has no file");
        Console.WriteLine($"        {clock.Elapsed.TotalSeconds:0} s for {play.Time / 60:0} minutes of riding");
        Console.WriteLine(bad == 0 ? "ok" : $"{bad} wrong"); return bad == 0 ? 0 : 1;
    }
    /// <summary>What stands between quotes in these calls and isn't a sound: names of spells and stretches.</summary>
    static readonly string[] Kinds = ["Teleport", "Alchemy", "Bananas", "Superheat", "Cast", "Fly", "Hit"];
    static string? Up(string folder) { for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, folder, "Noise.cs"))) return Path.Combine(d.FullName, folder); return File.Exists(Path.Combine(folder, "Noise.cs")) ? folder : null; }
}
