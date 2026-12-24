using Rider.Rules;
namespace Rider.Tests;

static class Checks
{
    static int s_bad;
    static void Is(bool good, string what) { if (good) return; s_bad++; Console.WriteLine("WRONG  " + what); }

    /// <summary>Only the chess.</summary>
    public static int Chess() { ChessChecks.Run(Is); PuzzleChecks.Run(Is); Console.WriteLine(s_bad == 0 ? "Chess holds." : $"{s_bad} wrong"); return s_bad; }

    /// <summary>Somebody of these levels and gear against a foe; how often they win.</summary>
    public static int Prayers;
    public static (float Won, double Seconds, float Left) Try(Foe f, int level, int tier, Style style, Person who, int times = 40, int lost = 0, bool all = false, Grade? grade = null, bool superior = false)
    {
        var ends = new (bool Fought, bool Won, double Time, float Left)[times];
        Parallel.For(0, times, i =>
        {
            var one = who.Again(i); var h = Equal(level, tier, style); h.Seals = f.Needs; h.Counts["grudge " + f.Id] = lost;
            if (all) { h.Warm = 1800; Hero.Add(h.Bank, "potion" + tier, 1); }
            var a = new Adventure(h, new Dictionary<string, Quest>(), (ulong)i * 77 + 5) { Grade = (grade ?? Grade.Elite) with { Superior = superior ? 1 : 0 } };
            a.Session.Seconds = 600;
            if (!a.Begin(f)) return;
            var fight = a.Fight!;
            while (a.Doing == Doing.Fighting && a.Session.Seconds < 6000) a.Step(one.Next(a));
            ends[i] = (true, fight.Won, fight.Time, fight.Won ? fight.Health / fight.MaxHealth : 0); if (fight.Prayed) Interlocked.Increment(ref Prayers);
        });
        if (!ends.All(e => e.Fought)) return (0, 0, 0);
        int won = ends.Count(e => e.Won);
        return (won / (float)times, ends.Sum(e => e.Time) / times, ends.Sum(e => e.Left) / Math.Max(1, won));
    }

    public static Hero Equal(int level, int tier, Style style)
    {
        var h = new Hero { Style = style, Seals = 8 };
        foreach (var s in Enum.GetValues<Skill>()) h.Points[(int)s] = Levels.Total(level);
        foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) h.Give(new(slot, tier, style));
        h.Bag.Clear(); Hero.Add(h.Bag, "food" + tier, 12);
        return h;
    }

    public static int Run(IReadOnlyDictionary<string, Quest> quests, Clues clues, string riddles, Diaries diaries, string folder, string old, string passers)
    {
        // levels
        for (int l = 1; l <= 99; l++) { Is(Levels.Of(Levels.Total(l)) == l, $"level {l}"); if (l > 1) Is(Levels.Of(Levels.Total(l) - 1) == l - 1, $"just short of level {l}"); }
        Is(Levels.Total(2) == 83 && Levels.Total(10) == 1154 && Levels.Total(92) == 6_517_253 && Levels.Total(99) == 13_034_431, "not RuneScape's own curve");
        for (int l = 1; l < 99; l++)
        {
            double takes = (Levels.Total(l + 1) - Levels.Total(l)) / Levels.Rate(l);
            Is(Math.Abs(takes / Levels.Minutes(l) - 1) < 0.02, $"level {l} takes {takes:0.0} minutes and not {Levels.Minutes(l):0.0}");
            Is(Levels.Rate(l + 1) / Levels.Rate(l) is > 1 and < 1.08 && Levels.Pays(l + 1, 50) > Levels.Pays(l, 50), $"what level {l} pays jumps");
        }
        Is(Levels.Of(0) == 1 && Levels.Of(1e15) == 99, "ends of the levels");
        for (float e = 0.1f; e < 2; e += 0.1f) Is(Ride.Worth(e) > Ride.Worth(e - 0.1f), "harder is worth more");
        Is(Ride.Worth(1.2f) / Ride.Worth(0.6f) < 1.6f, "twice as hard must not be worth twice as much");

        // no pattern may hurt anybody
        foreach (var w in Ways.All)
        {
            float mean = w.Round.Sum(s => (s.Low + s.High) / 2 * s.Seconds) / w.Seconds;
            Is(mean < 0.92f, $"{w.Name}: {mean:0.00} on average is no way to spend an evening");
            foreach (var s in w.Round) Is(s.Low < 1.1f || s.Seconds <= 15, $"{w.Name}: {s.Call} is too hard for {s.Seconds} s");
            foreach (var s in w.Round)
            {
                Is((s.Low + s.High) / 2 <= Ride.Push || s.Seconds <= Ride.PushMost, $"{w.Name}: {s.Call} asks too much for too long");
                Is(s.Call.Split(' ').Length <= 3 && s.CallOnFoot.Split(' ').Length <= 3, $"{w.Name}: {s.Call} is too long to read");
                Is(!Bikish(s.CallOnFoot + s.Ask(true)), $"{w.Name}: '{s.CallOnFoot}, {s.Ask(true)}' says nothing to feet");
            }
            Is(!Bikish(w.HowOnFoot), $"{w.Name}: '{w.HowOnFoot}' says nothing to feet");
            Is(w.Round.Any(s => s.Low <= 0.5f) || w.Round.All(s => s.High < 0.95f), $"{w.Name} has no rest");
        }

        // no two of them feel the same: what legs are asked for, how long at a time and how hard
        foreach (var a in Ways.All) foreach (var b in Ways.All) if (a.Skill < b.Skill) Is(Apart(a, b) > 0.09f, $"{a.Name} and {b.Name} are the same ride ({Apart(a, b):0.000})");
        foreach (var j in Jobs.List) Is(Ways.All.Any(w => w.Skill == j.Skill) && j.In.All(i => Items.All.ContainsKey(i.Item)) && Items.All.ContainsKey(j.Out.Item), $"{j.Id} has no way of riding, or items that there are not");
        Is(Jobs.List.Select(j => j.Id).Distinct().Count() == Jobs.List.Length, "two jobs of one name");

        // each style, ridden as asked, is worth about the same; equals win, those a step behind do not
        var usual = new Person("ordinary", 0.72f, 0.9f, 9);
        foreach (var f in Foes.List)
        {
            int tier = Tiers.For(f.Level); while (f.Boss && tier > 0 && Tiers.Seals(tier) > f.Needs) tier--;
            var rows = Enum.GetValues<Style>().Select(s => Try(f, f.Level, tier, s, usual)).ToArray();
            int low = Math.Max(1, Tiers.All[Math.Max(0, tier - 1)].Level);
            var under = Try(f, low, Math.Max(0, tier - 1), Style.Melee, usual, 40, 99, true);
            Console.WriteLine($"{f.Name,-28} level {f.Level,2}  equal: {string.Join("  ", rows.Select(r => $"{r.Won,4:P0} in {r.Seconds,3:0} s, {r.Left:P0} left"))}   a tier short (level {low}): {under.Won:P0} in {under.Seconds:0} s");
            Is(rows.All(r => r.Won >= (f.Boss ? 0.5f : 0.85f)), $"{f.Name} is too much for an equal");
            if (f.Boss && f.Seal > 1) foreach (var style in Enum.GetValues<Style>()) { var u = Try(f, low, Math.Max(0, tier - 1), style, usual, 40, 99, true); Is(u.Won <= 0.02f, $"{f.Name} falls to somebody a tier short with {style}: {u.Won:P0}"); }
            Is(f.Level < 10 || rows.Max(r => r.Seconds) / rows.Min(r => r.Seconds) < 1.45f, $"{f.Name}: one style is far better than another");
        }
        // easier asks less of the legs and never opens a door too early
        foreach (var g in Grade.All) foreach (var f in Foes.List.Where(f => f.Boss))
        {
            int tier = Tiers.For(f.Level); while (tier > 0 && Tiers.Seals(tier) > f.Needs) tier--;
            var equal = Enum.GetValues<Style>().Select(s => Try(f, f.Level, tier, s, usual, 24, 0, false, g).Won).Min(); float early = 0;
            if (f.Seal > 1) foreach (var s in Enum.GetValues<Style>()) early = MathF.Max(early, Try(f, Math.Max(1, Tiers.All[Math.Max(0, tier - 1)].Level), Math.Max(0, tier - 1), s, usual, 120, 99, true, g).Won);
            Is(equal >= 0.45f && early <= 0.05f, $"{f.Name} on {g.Name}: an equal wins {equal:P0}, somebody a tier short {early:P0}");
        }
        foreach (var f in Foes.List.Where(f => Foes.HasBetter(f.Id)))
        {
            var rows = Enum.GetValues<Style>().Select(s => Try(f, f.Level + 2, Tiers.For(f.Level), s, usual, 30, 0, false, null, true)).ToArray(); var b = Foes.Better(f);
            Console.WriteLine($"{b.Name,-28} level {f.Level,2}  equal: {string.Join("  ", rows.Select(r => $"{r.Won,4:P0} in {r.Seconds,3:0} s"))}"); Is(rows.All(r => r.Won >= 0.5f), $"{b.Name} is too much"); Is(b.Name != f.Name && Drops.Better(f).All(d => Items.All.ContainsKey(d.Item)), $"{f.Id} has no superior kind");
        }
        foreach (var b in Enum.GetValues<Blow>()) foreach (bool foot in new[] { false, true }) Is(Fight.Call(b, foot).Split(' ').Length <= 3 && (!foot || !Bikish(Fight.Call(b, true))), $"{b} is called badly");
        Feet(); Tired(); Fighting(quests); Trade(); Said(quests, passers); Riddles(clues, riddles, quests); Leaves(); ChessQuestChecks.Run(Is, quests);
        More.Run(Is, quests, diaries, folder, old); Charms.Run(Is); Keeping.Run(Is, old); ChessChecks.Run(Is); PuzzleChecks.Run(Is);

        var hero = Equal(99, 7, Style.Melee); hero.Seals = 3;
        Is(!new Adventure(hero, quests, 1).Begin(Foes.Of("gate8")), "the last boss opens without its seals");
        hero = new Hero(); Is(!hero.Give(new(Slot.Weapon, 5)) && hero.Attack < 10, "rune worn at level 1");
        hero.Points[(int)Skill.Attack] = Levels.Total(99); hero.WearBest(); Is(hero.Worn[0, 0]!.Value.Tier == 0, "rune worn without seals");
        hero.Seals = 4; hero.WearBest(); Is(hero.Worn[0, 0]!.Value.Tier == 5, "rune not worn with its seals");

        // the same pedalling, the same game
        string Once() { var h = Equal(40, 3, Style.Magic); foreach (var (i, n) in new[] { ("rune3", 900), ("potion3", 5), ("scroll1", 3) }) Hero.Add(h.Bank, i, n); var a = new Adventure(h, quests, 42, clues) { Depth = 30 }; a.Open(1); var w = new Person("x", 0.75f, 0.9f, 4); for (int i = 0; i < 40000; i++) { if (a.Doing == Doing.Riding && i % 400 == 0) a.Begin(Foes.Of("bear")); a.Step(w.Next(a), 0.4f, 0.004f); } return Save.Text(h); }
        Is(Once() == Once(), "two identical rides gave two games");

        // saving
        var kept = Equal(55, 5, Style.Ranged); kept.Marks.Add("x"); kept.Quests["a"] = 3; kept.Contract = "rat";
        kept.Stance = Stance.Defensive; kept.Warm = 12.5; kept.BoostLeft = 300; kept.Boost = 0.04f; kept.Scroll = clues.Write(1, kept, () => 0.3f) with { Count = 2 }; kept.Bought["ore1"] = 7; kept.BoughtIn = 3; Hero.Add(kept.Bank, "hat_cone", 1); kept.Show("hat_cone"); kept.Sweep();
        Is(Save.Text(Save.Read(Save.Text(kept))) == Save.Text(kept), "a save changes when it is read");
        Is(Save.Read(Save.Text(kept)) is { Stance: Stance.Defensive, Warm: 12.5, BoostLeft: 300, Boost: 0.04f, BoughtIn: 3, Scroll: { Kind: 1, Count: 2 } } read && read.Shown["hat"] == "hat_cone" && read.Bought["ore1"] == 7, "a save forgets something");
        string dir = Directory.CreateTempSubdirectory().FullName, file = Path.Combine(dir, "me.rider");
        Is(Save.Load(file) == null, "no save is no save");
        for (int i = 1; i <= 5; i++) { kept.Metres = i; Save.Write(file, kept); }
        File.WriteAllText(file, "half of a sav"); Is(Save.Load(file)!.Metres == 4, "a damaged save does not fall back to the one before");
        foreach (string f in Directory.GetFiles(dir)) File.WriteAllText(f, "");
        try { Save.Load(file); Is(false, "damaged saves are taken for a new rider"); } catch (InvalidDataException) { }
        Directory.Delete(dir, true);

        // every quest can be done to its end, by somebody with the levels it asks for
        foreach (var q in quests.Values)
        {
            var h = Equal(99, 7, Style.Melee); foreach (string b in q.After) h.Quests[b] = -1;
            var a = new Adventure(h, quests, 3);
            a.Journal.Begin(q);
            for (int i = 0; i < 100 && !a.Journal.Finished(q.Id); i++) { var (_, s, _) = a.Journal.Running.First(); if (s.Aim == Aim.Bring) Hero.Add(h.Bank, s.What, s.Count); a.Tell(s.Aim, s.What, s.Count); }
            Is(a.Journal.Finished(q.Id), $"{q.Id} cannot be finished");
        }
        var points = QuestText.Read("a", "giver Cook\ntier 4\nteaches Fishing 10\n\ntalk Cook Hello\n"); Is(points.Points == 3 && QuestText.Read("b", "points 5\n\ntalk Cook Hello\n").Points == 5, "quest points");
        var done = new Hero(); done.Quests["a"] = -1; Is(new Journal(done, new Dictionary<string, Quest> { ["a"] = points }).Points == 3, "finished quests give no points");
        // the recordings are filed under the same names by tools/voices; a rewritten line has none until it is recorded again, and is only read
        var lines = quests.Values.SelectMany(q => q.Steps).SelectMany(s => s.Lines.Concat(s.Choices.SelectMany(c => c.After.Prepend(new Line("You", c.Says))))).Where(l => l.Says.Any(char.IsLetter)).ToArray();
        string speech = Path.Combine(folder, "../sound/speech"); if (Directory.Exists(speech))
        {
            var silent = lines.Where(l => !File.Exists(Path.Combine(speech, Speech.Name(l.Who == "You" ? Speech.HisYou : l.Who, l.Says.Replace("{gap}", "2").Replace("{away}", "2")) + ".ogg"))).ToArray();
            Is(silent.Length * 10 < lines.Length, "the names of the recordings"); Console.WriteLine($"Of {lines.Length} spoken lines {silent.Length} have no recording{(silent.Length > 0 ? ", for one: " + silent[0].Who + ": " + silent[0].Says : "")}");
        }
        Console.WriteLine(s_bad == 0 ? $"All good, {quests.Count} quests" : $"{s_bad} wrong");
        return s_bad == 0 ? 0 : 1;
    }

    public static bool Bikish(string s) { string l = s.ToLowerInvariant(); return new[] { "rpm", "gear", "pedal", "seat", "saddle", "wheel", "slow legs" }.Any(l.Contains); }
    /// <summary>How differently two ways are ridden over ten minutes, in effort and legs.</summary>
    static float Apart(Way a, Way b)
    {
        float sum = 0;
        static float Spin(Stretch s) => s.Legs switch { Legs.Heavy => -0.3f, Legs.Quick => 0.3f, _ => 0 };
        for (int t = 0; t < 600; t++) { var (x, y) = (a.At(t), b.At(t)); sum += MathF.Abs((x.Low + x.High - y.Low - y.High) / 2) + MathF.Abs(Spin(x) - Spin(y)); }
        return sum / 600;
    }

    /// <summary>Everything that can be ridden can be jogged, and neither pays clearly better.</summary>
    static void Feet()
    {
        double Learns(Job j, bool feet)
        {
            double sum = 0;
            for (int seed = 0; seed < 4; seed++)
            {
                var h = Equal(j.Level, 0, Style.Melee); foreach (var (i, n) in j.In) Hero.Add(h.Bank, i, 9999 * n);
                var a = new Adventure(h, new Dictionary<string, Quest>(), 5); a.Session.Seconds = 600; Go();
                void Go() { if (j.Skill != Skill.Farming) a.Begin(j); else if (j.In.Length > 0) { h.Patches.Clear(); a.Plant("x", 0); } else { h.Patches["x"] = new(0, 1e9, 1 << 30); a.Harvest("x"); } }
                var who = new Person("", 0.72f, 0.9f, 20 + seed, feet);
                for (int i = 0; i < 20 * 60 * 15; i++) { if (a.Doing is not (Doing.Working or Doing.Hunting)) { a.PutAway(); Go(); } a.Step(who.Next(a)); if (a.Work is { In: true } || a.Hunt is { In: true }) sum++; }
                s_points += h.Points[(int)j.Skill] - Levels.Total(j.Level);
            }
            return sum / (4 * 20 * 60 * 15);
        }
        foreach (var w in Ways.All)
        {
            var job = Jobs.List.First(j => Ways.Of(j) == w && j.Level == 1);
            s_points = 0; double inBike = Learns(job, false), bike = s_points; s_points = 0; double inFeet = Learns(job, true), feet = s_points;
            Console.WriteLine($"{w.Name,-20} in it {inBike:P0} on the bike, {inFeet:P0} on foot; feet learn {feet / bike:0.00} of what wheels do");
            Is(feet / bike is > 0.88 and < 1.12 && inFeet > 0.6 && inBike > 0.6, $"{w.Name}: feet and wheels are not paid alike");
        }
        var runs = new Person("", 0.72f, 0.9f, 9, true); var rides = new Person("", 0.72f, 0.9f, 9);
        double most = 0, least = 9;
        foreach (var f in Foes.List) foreach (var style in Enum.GetValues<Style>())
        {
            int tier = Tiers.For(f.Level); while (f.Boss && tier > 0 && Tiers.Seals(tier) > f.Needs) tier--;
            var (a, b) = (Try(f, f.Level, tier, style, rides, 20), Try(f, f.Level, tier, style, runs, 20));
            Is(b.Won >= (f.Boss ? 0.5f : 0.85f), $"{f.Name} is too much for an equal on foot with {style}: {b.Won:P0}");
            if (f.Level < 5) continue;
            double takes = b.Seconds / a.Seconds; most = Math.Max(most, takes); least = Math.Min(least, takes);
            Is(takes is > 0.85 and < 1.18, $"{f.Name}, {style}: on foot it takes {takes:0.00} times as long");
        }
        Console.WriteLine($"Fights on foot take {least:0.00} to {most:0.00} of the bike's time");
        // and feet have to do it, not just be there
        var heavy = Ways.Mine.Round[0]; var quick = Ways.Craft.Round[0];
        Is(!heavy.Fits(new(0.8f, 80, OnFoot: true, Knees: 0.25f)) && heavy.Fits(new(0.8f, 80, OnFoot: true, Knees: 0.7f)) && !heavy.Fits(new(0.8f, 90)) && heavy.Fits(new(0.8f, 60)), "heavy work doesn't mind the knees");
        Is(!quick.Fits(new(0.65f, 78, OnFoot: true)) && quick.Fits(new(0.65f, 88, OnFoot: true)) && !quick.Fits(new(0.65f, 85)) && quick.Fits(new(0.65f, 100)), "quick work doesn't mind the feet");
    }
    static double s_points;

    /// <summary>A tired evening is no lost evening, and what helps then does nothing for those who do without.</summary>
    static void Tired()
    {
        var tired = new Person("", 0.62f, 0.75f, 4); var usual = new Person("", 0.72f, 0.9f, 9);
        float worst = 1; string to = "";
        foreach (var f in Foes.List.Where(f => !f.Boss)) { var t = Try(f, f.Level, Tiers.For(f.Level), Style.Melee, tired, 40); if (t.Won < worst) (worst, to) = (t.Won, f.Name); Is(t.Won >= 0.8f, $"{f.Name} beats a tired equal: {t.Won:P0}"); }
        Prayers = 0; int n = 0; foreach (var f in Foes.List.Where(f => !f.Boss)) { Try(f, f.Level, Tiers.For(f.Level), Style.Melee, usual, 40); n += 40; }
        Console.WriteLine($"Tired equals win at least {worst:P0}{(to == "" ? "" : " (" + to + ")")}; ordinary ones needed a prayer in {Prayers} of {n} fights");
        Is(Prayers < n / 20, "prayer wins ordinary riders their fights");
        foreach (var f in Foes.List.Where(f => f.Boss)) { int tier = Math.Min(Tiers.For(f.Level), f.Needs + 1); var t = Try(f, f.Level, tier, Style.Melee, tired, 20, 5, true); Is(t.Won >= 0.5f, $"{f.Name} never falls to a tired equal, whatever they learn: {t.Won:P0}"); }
    }

    static void Fighting(IReadOnlyDictionary<string, Quest> quests)
    {
        Is(new Hero().Combat == 3 && Equal(99, 7, Style.Melee).Combat == 126, $"combat levels go from {new Hero().Combat} to {Equal(99, 7, Style.Melee).Combat}");
        // the stance says who learns, and Hitpoints always get their third
        foreach (var style in Enum.GetValues<Style>()) foreach (var stance in Enum.GetValues<Stance>().Where(s => s != Stance.Balanced))
        {
            var h = Equal(30, 3, style); h.Stance = stance; var before = (double[])h.Points.Clone();
            var a = new Adventure(h, quests, 9); var who = new Person("", 0.72f, 0.9f, 1); a.Begin(Foes.Of("bear"));
            while (a.Doing == Doing.Fighting) a.Step(who.Next(a));
            var got = Enum.GetValues<Skill>().Where(s => s != Skill.Agility && h.Points[(int)s] > before[(int)s]).ToHashSet();
            Skill[] wants = style == Style.Melee ? [stance switch { Stance.Accurate => Skill.Attack, Stance.Aggressive => Skill.Strength, _ => Skill.Defence }] : stance == Stance.Defensive ? [Hero.Of(style), Skill.Defence] : [Hero.Of(style)];
            Is(got.SetEquals([.. wants, Skill.Hitpoints]), $"{style}, {stance} teaches {string.Join(", ", got)}");
            if (style == Style.Melee) Is(Math.Abs((h.Points[(int)Skill.Hitpoints] - before[(int)Skill.Hitpoints]) / (h.Points[(int)wants[0]] - before[(int)wants[0]]) - 1 / 3.0) < 0.02, "Hitpoints don't learn a third");
        }
        // attack is the gate, strength alone is not enough
        var arm = new Hero { Seals = 8 }; arm.Learn(Skill.Strength, 1e9); Is(!arm.MayWear(new(Slot.Weapon, 1)), "strength opens a sword"); arm.Learn(Skill.Attack, 1e9); Is(arm.MayWear(new(Slot.Weapon, 7)), "attack doesn't");
        Is(arm.Has("cape_Attack") == 1 && arm.Has("cape_Magic") == 0 && arm.Show("cape_Attack") && arm.Shown["cape"] == "cape_Attack" && !arm.Show("cape_Magic"), "no cape at 99");
        // a potion and a fire: felt, and not needed
        var plain = Equal(50, 4, Style.Melee); float was = plain.Attack; Hero.Add(plain.Bag, "potion4", 1); Is(plain.Drink() && plain.Attack / was is > 1.02f and < 1.08f && plain.Potion == null, "a potion does nothing or too much");
        var warm = Equal(1, 0, Style.Melee); Hero.Add(warm.Bank, "log0", 3); var w = new Adventure(warm, quests, 1); w.Begin(Jobs.Of("fire0")); var legs = new Person("", 0.72f, 0.9f, 1);
        for (int i = 0; i < 20 * 120 && w.Doing == Doing.Working; i++) w.Step(legs.Next(w)); Is(warm.Warm > 200 && warm.Warmth > 0 && warm.Has("log0") == 0, "a fire doesn't warm");
        // arrows are used up and are worth it
        var bow = Equal(50, 4, Style.Ranged); Hero.Add(bow.Bank, "arrow4", 500); var shoots = new Adventure(bow, quests, 9); shoots.Begin(Foes.Of("bear")); while (shoots.Doing == Doing.Fighting) shoots.Step(legs.Next(shoots)); Is(bow.Has("arrow4") is < 500 and > 400, $"{500 - bow.Has("arrow4")} arrows for one bear");
        // falling where it counts: three things stay, the rest is gone, and what is worn never
        var falls = Equal(20, 2, Style.Melee); falls.Bag.Clear(); foreach (var (i, n) in new[] { ("relic2", 2), ("relic1", 2), ("ore2", 9), ("coins", 5000), ("food2", 4) }) Hero.Add(falls.Bag, i, n); Hero.Add(falls.Bank, "ore2", 50);
        int worn = falls.Owned.Count, lost = falls.Fall(); Is(falls.Bag.Count == 2 && falls.Bag["relic2"] == 2 && falls.Bag["relic1"] == 1 && falls.Owned.Count == worn && falls.Bank["ore2"] == 50 && lost > 5000, $"falling leaves {string.Join(", ", falls.Bag)}");
        // contracts can be bought out of
        var clerk = Equal(40, 3, Style.Melee); clerk.Bank["coins"] = 100_000; var c = new Adventure(clerk, quests, 3); c.NewContract(); int price = c.SwapPrice; Is(price > 0 && c.SwapContract() && clerk.Has("coins") == 100_000 - price && clerk.Contract != null, "a contract can't be swapped");
    }

    /// <summary>What people know about the rider: conditions, numbers, the log of rides, and who calls out when.</summary>
    static void Said(IReadOnlyDictionary<string, Quest> quests, string passers)
    {
        var h = new Hero { Name = "Ann", Metres = 1_234_567 }; h.Marks.Add("cook_asked"); h.Quests["five_a_day"] = -1; h.Quests["spikes"] = 1;
        var monday = new DateTime(2026, 12, 21, 20, 0, 0); var told = new Hearsay(h, monday);
        Is(told.Fill("{name}: {km} on a {day}, {clock}") == "Ann: 1,234 on a Monday, 20:00", "numbers in lines: " + told.Fill("{name}: {km} on a {day}, {clock}"));
        foreach (var (when, yes) in new[] { ("", true), ("km 1234", true), ("km 1235", false), ("!km 1235", true), ("cook_asked", true), ("!cook_asked", false), ("done five_a_day", true), ("done spikes", false), ("wheels, cook_asked", true), ("foot", false), ("late", false) }) Is(told.Is(when) == yes, "condition: " + when);
        Is(Hearsay.Wrong(new("A", "{nobody}")) != null && Hearsay.Wrong(new("A", "x", "miles 3")) != null, "a wrong hole or condition passes");

        // an evening of twenty minutes, a short break, five days off, and a look in without riding
        void Ride(DateTime at, int minutes) { RideLog.Begin(h, at); for (int i = 0; i < minutes * 60; i++) RideLog.Second(h, at.AddSeconds(i)); }
        int Log(string what) => RideLog.Of(h, what);
        Ride(monday, 20); Ride(monday.AddMinutes(50), 10);
        Is(Log(RideLog.Rides) == 1 && Log(RideLog.Now) == 30 && Log(RideLog.Gap) == 0, "a break ended the ride");
        RideLog.Begin(h, monday.AddDays(5)); RideLog.Begin(h, monday.AddDays(6)); Ride(monday.AddDays(7), 12);
        Is(Log(RideLog.Rides) == 2 && Log(RideLog.Last) == 30 && Log(RideLog.Longest) == 30 && Log(RideLog.LastDay) == 1 && Log(RideLog.Gap) is 7 && Log(RideLog.Away) == 7, $"the log of rides: {Log(RideLog.Rides)} rides, gap {Log(RideLog.Gap)}, last {Log(RideLog.Last)}");

        var people = new Passers(passers);
        var marks = quests.Values.SelectMany(q => q.Steps).SelectMany(s => s.Choices).Select(c => c.Mark).ToHashSet();
        foreach (var p in people.All)
        {
            List<string> asked = [], done = []; Hearsay.Wrong(p.Line, asked, done);
            Is(asked.All(marks.Contains) && done.All(quests.ContainsKey), $"nobody will ever hear: {p.Line.When}: {p.Line.Says}");
        }
        // an hour of riding: a line about every minute and a quarter, none twice, none while others talk, and one at once for whoever stood still
        var dice = new Random(4); var heard = new List<string>(); told = new Hearsay(new Hero(), monday);
        for (int i = 0; i < 3600 * 4; i++) { bool talk = i % 400 < 100; if (people.Step(0.25f, true, !talk, "square", false, told, dice.NextSingle) is { } l) { heard.Add(l.Says); Is(!talk, "a passer-by talks into a talk"); } }
        Is(heard.Count is > 20 and < 60 && heard.Distinct().Count() == heard.Count, $"{heard.Count} passers-by in an hour, {heard.Distinct().Count()} different");
        for (int i = 0; i < 100; i++) Is(people.Step(0.25f, false, true, "square", false, told, dice.NextSingle) == null, "somebody talks while the city stands still");
        var back = people.Step(0.25f, true, true, "square", false, told, dice.NextSingle); Is(back != null && people.All.Any(p => p.Back && p.Line.Says.Split('{')[0].Length > 0 && back.Says.StartsWith(p.Line.Says.Split('{')[0])), "nobody minds a stop");
        Console.WriteLine($"{people.All.Length} passers-by, {heard.Count} heard in an hour");
    }

    static void Trade()
    {
        foreach (var i in Items.All.Values.Where(Exchange.Trades)) Is(Exchange.Bid(i.Id) < Exchange.Ask(i.Id) && i.Value > 0, $"{i.Id} is bought at {Exchange.Ask(i.Id)} and sold at {Exchange.Bid(i.Id)}");
        // nothing above anybody's level or seals, whatever they pay
        foreach (int level in new[] { 1, 15, 35, 55, 80, 99 }) for (int seals = 0; seals <= 8; seals += 2)
        {
            var h = Equal(level, 0, Style.Melee); h.Seals = seals; h.Bank["coins"] = 1_000_000_000;
            int best = Tiers.For(level); while (Tiers.Seals(best) > seals) best--;
            foreach (var i in Items.All.Values) if (i.Kind != Kind.Look && Exchange.Left(h, i.Id) > 0) Is(Tiers.For(i.Level) <= best || i.Level <= level && Tiers.Seals(Tiers.For(i.Level)) <= seals, $"level {level} with {seals} seals can buy {i.Id}");
            foreach (var slot in Enum.GetValues<Slot>()) foreach (var style in Enum.GetValues<Style>()) for (int t = 0; t < 8; t++) if (Exchange.Offers(h, new Gear(slot, t, style))) Is(t <= best && t < 7, $"level {level} with {seals} seals can buy tier {t}");
        }
        var rich = Equal(60, 0, Style.Melee); rich.Bank["coins"] = 1_000_000_000;
        int n = Exchange.Left(rich, "ore3"); Is(n == 30 && Exchange.Buy(rich, "ore3", n) && !Exchange.Buy(rich, "ore3"), "the limit doesn't hold"); rich.Seconds += 4 * 3600; Is(Exchange.Left(rich, "ore3") == 30, "the limit never ends");
        Is(Exchange.Buy(rich, new Gear(Slot.Weapon, 5)) && rich.Worn[0, 0]!.Value.Tier == 5 && !Exchange.Buy(rich, new Gear(Slot.Body, 5)), "more than one piece of gear in four hours"); Is(!Exchange.Buy(rich, "relic3") && !Exchange.Buy(rich, "scroll1") && !Exchange.Buy(rich, "hat_cone"), "what is found can be bought");
        var poor = new Hero(); Is(!Exchange.Buy(poor, "ore0") && !Exchange.Sell(poor, "ore0") && Exchange.Sell(poor, "food0", 2) && poor.Has("coins") == 2 * Exchange.Bid("food0"), "a poor rider trades wrongly");
        // no loop of buying, working and selling pays better than going to the rocks
        for (int t = 0; t < 8; t++)
        {
            float Wage(Job j) { float m = j.Out.Item == "coins" ? j.Out.Count : Exchange.Bid(j.Out.Item) * j.Out.Count; foreach (var (i, c) in j.In) m -= Exchange.Ask(i) * c; return m / j.Each * 60; }
            float rock = Wage(Jobs.Of("mine" + t));
            foreach (var j in Jobs.List.Where(j => j.Level == Tiers.All[t].Level && j.Skill != Skill.Prayer)) Is(Wage(j) < rock * 2.2f, $"{j.Id} pays {Wage(j):0} coins a minute, the rocks {rock:0}");
        }
    }

    static void Riddles(Clues clues, string text, IReadOnlyDictionary<string, Quest> quests)
    {
        ulong dice = 99; float Roll() { dice ^= dice << 13; dice ^= dice >> 7; dice ^= dice << 17; return (dice >> 40) / (float)(1 << 24); }
        int looks = 0, all = 0; long coins = 0;
        foreach (int level in new[] { 1, 25, 50, 90 }) for (int kind = 0; kind < 4; kind++) for (int i = 0; i < 50; i++)
        {
            var h = Equal(level, Tiers.For(level), Style.Melee); h.Seals = Math.Clamp(level / 12, 0, 8);
            var a = new Adventure(h, quests, (ulong)(i * 31 + kind), clues); Hero.Add(h.Bag, "scroll" + kind, 2);
            Is(a.Open(kind) && !a.Open(kind), "two scrolls at once"); var s = h.Scroll!;
            Is(s.Steps.Length is >= 3 and <= 5 && s.Steps.Distinct().Count() == s.Steps.Length, $"a scroll of {string.Join(", ", s.Steps)}");
            for (int k = 0; k < 6 && a.Riddle is { } r; k++)
            {
                Is(r.From <= kind && (r.Aim != Aim.Kill || a.MayFight(Foes.Of(r.What)) && Foes.Of(r.What).Level <= h.Best + 3), $"{r.Id} is too much for level {level}");
                if (r.Place != null && r.Aim != Aim.Ride) { for (int x = 0; x < r.Count; x++) a.Tell(r.Aim, r.What); Is(a.Riddle == r, $"{r.Id} can be done anywhere"); }
                if (r.Place != null) a.Arrive(r.Place);
                if (r.Aim != Aim.Ride) for (int x = 0; x < r.Count; x++) a.Tell(r.Aim, r.What);
                a.Arrive("");
            }
            Is(h.Scroll == null && h.Counts["caskets"] == 1, $"a scroll has no end: {string.Join(", ", s.Steps)}");
            foreach (var e in a.News.Where(e => e.What == What.Drop)) { Is(Items.All.ContainsKey(e.Who) && h.Has(e.Who) > 0, $"no such thing in a casket: {e.Who}"); if (Items.Of(e.Who).Kind == Kind.Look) looks++; if (e.Who == "coins") coins += e.Count; }
            all++;
        }
        Is(looks / (float)all is > 0.14f and < 0.27f, $"{looks} of {all} caskets hold something to be seen in");
        // another world: only what it has is asked for. A scroll with a riddle that is gone goes on without it
        var other = new Clues(text, ["harbour"]); Is(other.All.Values.All(r => r.Place == null), "riddles about places that aren't there");
        var old = new Hero { Scroll = new(0, ["gone", "up"]) }; var b = new Adventure(old, quests, 1, clues); Is(b.Riddle?.Id == "up", "a forgotten riddle stops everything"); b.Tell(Aim.Climb, "any", 15); Is(old.Scroll == null, "climbing isn't counted");
        foreach (string bad in new[] { "a kill nobody 3\n  Hm", "a hold Smithing 60\n  Hm", "a talk Cook\n  Hm", "a ride square\n", "a climb any x\n  Hm", "a climb any 5\n  Hm\na climb any 6\n  Hm" }) try { Clues.Read(bad); Is(false, $"'{bad}' is taken for a riddle"); } catch (InvalidDataException) { }
        Console.WriteLine($"{all} scrolls solved, {looks} looks, {coins / all} coins each; {clues.All.Count} riddles for this world");
    }

    static void Leaves()
    {
        foreach (var f in Foes.List)
        {
            var t = Drops.Of(f.Id);
            foreach (var d in t.Often.Concat(t.Seldom)) Is(Items.All.ContainsKey(d.Item) && d.Count > 0 && d.Chance is > 0 and <= 1, $"{f.Id} leaves {d.Count} {d.Item}");
            Is(t.Often.Length > 0 && t.Seldom.Length > 1 && (t.Rare != null ^ t.Wear != null) && (t.Rare == null || Items.Of(t.Rare).Kind == Kind.Look), $"{f.Id} has nothing to stay for");
            if (t.Wear is { } g) Is(g.Tier <= Tiers.For(f.Level) && g.Prize, $"{f.Id} leaves gear from further on: {g.Name}");
        }
        Is(Drops.List.Select(t => t.Rare ?? t.Wear!.Value.Name).Distinct().Count() == Foes.List.Length, "two foes have the same rare thing");
        // how long somebody waits for a rat's rare one, at worst
        var waits = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            var h = Equal(60, 5, Style.Melee); var a = new Adventure(h, new Dictionary<string, Quest>(), (ulong)i * 7 + 1); int n = 0;
            while (h.Has("bell_rat") == 0 && n < 1000) { a.Begin(Foes.Of("rat")); while (a.Doing == Doing.Fighting) a.Step(new(1, 90)); n++; }
            waits.Add(n);
        }
        waits.Sort(); Console.WriteLine($"A squeaky rat takes {waits.Average():0} rats, for the unluckiest of 60 {waits[^1]}");
        Is(waits.Average() is > 25 and < 65 && waits[^1] < 220, "rare things are too rare, or not");
    }
}
