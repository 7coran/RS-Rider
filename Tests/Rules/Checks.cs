using Rider.Rules;
namespace Rider.Tests;

static class Checks
{
    static int s_bad;
    static void Is(bool good, string what) { if (good) return; s_bad++; Console.WriteLine("WRONG  " + what); }

    /// <summary>Somebody of these levels and gear against a foe; how often they win.</summary>
    public static (float Won, double Seconds, float Left) Try(Foe f, int level, int tier, Style style, Person who, int times = 40, int lost = 0)
    {
        int won = 0; double time = 0; float left = 0;
        for (int i = 0; i < times; i++)
        {
            var h = Equal(level, tier, style); h.Seals = f.Needs; h.Counts["grudge " + f.Id] = lost;
            var a = new Adventure(h, new Dictionary<string, Quest>(), (ulong)i * 77 + 5);
            a.Session.Seconds = 600;
            if (!a.Begin(f)) return (0, 0, 0);
            var fight = a.Fight!;
            while (a.Doing == Doing.Fighting && a.Session.Seconds < 6000) a.Step(who.Next(a));
            if (fight.Won) { won++; left += fight.Health / fight.MaxHealth; }
            time += fight.Time;
        }
        return (won / (float)times, time / times, left / Math.Max(1, won));
    }

    public static Hero Equal(int level, int tier, Style style)
    {
        var h = new Hero { Style = style, Seals = 8 };
        foreach (var s in Enum.GetValues<Skill>()) h.Points[(int)s] = Levels.Total(level);
        foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) h.Give(new(slot, tier, style));
        h.Bag.Clear(); Hero.Add(h.Bag, "food" + tier, 12);
        return h;
    }

    public static int Run(IReadOnlyDictionary<string, Quest> quests)
    {
        // levels
        for (int l = 1; l <= 99; l++) { Is(Levels.Of(Levels.Total(l)) == l, $"level {l}"); if (l > 1) Is(Levels.Of(Levels.Total(l) - 1) == l - 1, $"just short of level {l}"); }
        Is(Levels.Of(0) == 1 && Levels.Of(1e15) == 99, "ends of the levels");
        for (float e = 0.1f; e < 2; e += 0.1f) Is(Ride.Worth(e) > Ride.Worth(e - 0.1f), "harder is worth more");
        Is(Ride.Worth(1.2f) / Ride.Worth(0.6f) < 1.6f, "twice as hard must not be worth twice as much");

        // no pattern may hurt anybody
        foreach (var w in Ways.All)
        {
            float mean = w.Round.Sum(s => (s.Low + s.High) / 2 * s.Seconds) / w.Seconds;
            Is(mean < 0.92f, $"{w.Name}: {mean:0.00} on average is no way to spend an evening");
            foreach (var s in w.Round) Is(s.Low < 1.1f || s.Seconds <= 15, $"{w.Name}: {s.Call} is too hard for {s.Seconds} s");
            Is(w.Round.Any(s => s.Low <= 0.5f) || w.Round.All(s => s.High < 0.95f), $"{w.Name} has no rest");
        }

        // each style, ridden as asked, is worth about the same; equals win, those a step behind do not
        var usual = new Person("ordinary", 0.72f, 0.9f, 9);
        foreach (var f in Foes.List)
        {
            int tier = Tiers.For(f.Level); while (f.Boss && tier > 0 && Tiers.Seals(tier) > f.Needs) tier--;
            var rows = Enum.GetValues<Style>().Select(s => Try(f, f.Level, tier, s, usual)).ToArray();
            int low = Math.Max(1, Tiers.All[Math.Max(0, tier - 1)].Level);
            var under = Try(f, low, Math.Max(0, tier - 1), Style.Melee, usual, 40, 99);
            Console.WriteLine($"{f.Name,-28} level {f.Level,2}  equal: {string.Join("  ", rows.Select(r => $"{r.Won,4:P0} in {r.Seconds,3:0} s, {r.Left:P0} left"))}   a tier short (level {low}): {under.Won:P0} in {under.Seconds:0} s");
            Is(rows.All(r => r.Won >= (f.Boss ? 0.5f : 0.85f)), $"{f.Name} is too much for an equal");
            if (f.Boss && f.Seal > 1) Is(under.Won <= 0.02f, $"{f.Name} falls to somebody a tier short");
            Is(f.Level < 10 || rows.Max(r => r.Seconds) / rows.Min(r => r.Seconds) < 1.45f, $"{f.Name}: one style is far better than another");
        }
        var hero = Equal(99, 7, Style.Melee); hero.Seals = 3;
        Is(!new Adventure(hero, quests, 1).Begin(Foes.Of("chaos")), "the last boss opens without its seals");
        hero = new Hero(); Is(!hero.Give(new(Slot.Weapon, 5)) && hero.Attack < 10, "rune worn at level 1");
        hero.Points[(int)Skill.Strength] = Levels.Total(99); hero.WearBest(); Is(hero.Worn[0, 0]!.Value.Tier == 0, "rune worn without seals");
        hero.Seals = 4; hero.WearBest(); Is(hero.Worn[0, 0]!.Value.Tier == 5, "rune not worn with its seals");

        // the same pedalling, the same game
        string Once() { var h = Equal(40, 3, Style.Magic); var a = new Adventure(h, quests, 42) { Depth = 30 }; var w = new Person("x", 0.75f, 0.9f, 4); for (int i = 0; i < 40000; i++) { if (a.Doing == Doing.Riding && i % 400 == 0) a.Begin(Foes.Of("bear")); a.Step(w.Next(a), 0.4f, 0.004f); } return Save.Text(h); }
        Is(Once() == Once(), "two identical rides gave two games");

        // saving
        var kept = Equal(55, 5, Style.Ranged); kept.Marks.Add("x"); kept.Quests["a"] = 3; kept.Contract = "rat";
        Is(Save.Text(Save.Read(Save.Text(kept))) == Save.Text(kept), "a save changes when it is read");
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
        Console.WriteLine(s_bad == 0 ? $"All good, {quests.Count} quests" : $"{s_bad} wrong");
        return s_bad == 0 ? 0 : 1;
    }
}
