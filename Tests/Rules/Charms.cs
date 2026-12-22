using Rider.Rules;
namespace Rider.Tests;

/// <summary>Prayers and spells: what they ask, what they give, what can't be had together, and that a save keeps them.</summary>
static class Charms
{
    static Hero Of(int level) { var h = new Hero(); foreach (var s in Enum.GetValues<Skill>()) h.Points[(int)s] = Levels.Total(level); Prayers.Fill(h); return h; }

    public static void Run(Action<bool, string> Is)
    {
        // prayers
        Is(Prayers.List.Select(p => p.Id).Distinct().Count() == Prayers.List.Length && Prayers.List.Zip(Prayers.List.Skip(1)).All(p => p.First.Level <= p.Second.Level), "the prayers are out of order or there twice");
        foreach (var p in Prayers.List)
        {
            var low = Of(p.Level > 1 ? p.Level - 1 : 1); if (p.Level > 1) Is(!Prayers.Switch(low, p.Id), $"{p.Name} is said below its level");
            var h = Of(p.Level); Is(Prayers.Switch(h, p.Id) && h.Praying.Contains(p.Id), $"{p.Name} can't be said at its level");
            foreach (var (what, much) in p.Does) { Is(Math.Abs(Prayers.Of(h, what) - much) < 1e-6f, $"{p.Name} gives {Prayers.Of(h, what)} {what}"); if (what is Helps.Attack or Helps.Strength or Helps.Ranged or Helps.Magic or Helps.Defence) Is(much <= 0.04f, $"{p.Name} would beat a boss by itself"); }
            float before = h.PrayerLeft; Prayers.Drain(h, 60); Is(before <= p.Drains || Math.Abs(before - h.PrayerLeft - p.Drains) < 0.01f, $"{p.Name} costs {before - h.PrayerLeft} a minute");
            Is(!h.Praying.Contains(p.Id) || Prayers.Switch(h, p.Id) && h.Praying.Count == 0, $"{p.Name} can't be ended");
        }
        var all = Of(99); foreach (var p in Prayers.List) Prayers.Switch(all, p.Id);
        foreach (string group in Prayers.List.SelectMany(p => p.Group.Split(',')).Distinct()) Is(all.Praying.Count(id => Prayers.Of(id).Group.Split(',').Contains(group)) <= 1, $"two prayers of {group} at once");
        all.PrayerLeft = 0.01f; Is(Prayers.Drain(all, 10) && all.Praying.Count == 0 && all.PrayerLeft == 0, "prayers go on without points"); Is(!Prayers.Switch(all, "thick_skin"), "a prayer begins without points");

        // spells
        Is(Spells.List.Select(s => s.Id).Distinct().Count() == Spells.List.Length, "a spell is there twice");
        foreach (var s in Spells.List)
        {
            var h = Of(s.Level); h.Seconds = 5000; foreach (var (rune, n) in s.Costs) h.Bag[rune] = n; string on = s.Kind switch { Casts.Alchemy => "bar0", Casts.Superheat => "ore0", _ => "" }; h.Bag["bones"] = 12; h.Bag["bar0"] = 1; h.Bag["ore0"] = 2;
            Is(Spells.Can(h, s) && Spells.Lacks(h, s) == null, $"{s.Name} can't be cast with all it asks: {Spells.Lacks(h, s)}"); if (s.Kind == Casts.Strike) { Is(Spells.Cast(h, s) == null, $"{s.Name} is cast by hand"); continue; }
            Is(Spells.Cast(h, s, on) != null, $"{s.Name} does nothing"); foreach (var (rune, _) in s.Costs) Is(h.Bag.GetValueOrDefault(rune) == 0, $"{s.Name} leaves {rune}");
            Is(!Spells.Can(h, s), $"{s.Name} is there again at once"); Is(Spells.Lacks(h, s) != null, $"{s.Name}: nobody is told why not");
            if (s.Level > 1) { var low = Of(s.Level - 1); foreach (var (rune, n) in s.Costs) low.Bag[rune] = n; Is(!Spells.Can(low, s), $"{s.Name} is cast below its level"); }
        }
        // nobody turns a thing into more than it is worth
        var rich = Of(99); foreach (var (r, n) in Spells.Of("high_alchemy").Costs) rich.Bag[r] = n; rich.Bag["bar7"] = 1; int coins = rich.Bag.GetValueOrDefault("coins"); Spells.Cast(rich, Spells.Of("high_alchemy"), "bar7"); Is(rich.Bag.GetValueOrDefault("coins") - coins <= Items.Of("bar7").Value && !rich.Bag.ContainsKey("bar7"), "alchemy makes money out of nothing");

        // bags full of ore are no reason not to smelt
        var full = Of(1); full.Bag.Clear(); while (full.Load + Items.Of("ore0").Weight <= full.Room) Hero.Add(full.Bag, "ore0", 1); int had = full.Bag["ore0"]; var a = new Adventure(full, new Dictionary<string, Quest>(), 3, null, null); a.Begin(Jobs.List.First(j => j.Out.Item == "bar0")); for (int i = 0; i < 60 * 60 && a.Work != null; i++) a.Step(new(0.8f, 85)); Is(full.Bag.GetValueOrDefault("bar0") > 0 && full.Bag.GetValueOrDefault("ore0") < had, "full bags of ore can't be smelted");

        // kept in the save
        var keeps = Of(70); Prayers.Switch(keeps, "piety"); keeps.PrayerLeft = 12.5f; keeps.HomeAt = 321; keeps.Seconds = 400; var back = Save.Read(Save.Text(keeps)); Is(back.Praying.SetEquals(["piety"]) && back.PrayerLeft == 12.5f && back.HomeAt == 321, "a save loses prayers or the way home");
    }
}
