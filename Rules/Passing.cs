namespace Rider.Rules;

/// <summary>What perks do that belongs to no single piece of work: things picked up in passing, fresh legs, the second of everything.</summary>
public sealed partial class Adventure
{
    readonly double[] _passed = new double[Levels.Count]; readonly int[] _pieces = new int[Levels.Count];
    /// <summary>How long legs stay fresh after work or a fight.</summary>
    public const double FreshFor = 180;

    /// <summary>Counts pieces of a skill, and says whether this is the one that comes double.</summary>
    bool Doubles(Skill s) => Perks.Best(Hero, Does.Nth, s) is > 0 and var n && ++_pieces[(int)s] % n == 0;
    bool Chance(Does what, Skill? of = null) => Hero.Perk(what, of) is > 0 and var much && Roll() < much;

    /// <summary>Done here, and off again: some legs are better for it.</summary>
    void Freshen(Skill of)
    {
        float by = Hero.Perk(Does.Fresh, Skill.Agility) + (of == Skill.Agility ? 0 : Hero.Perk(Does.Fresh, of));
        if (by > 0) (Hero.Fresh, Hero.FreshBy) = (FreshFor, by);
    }

    bool Ready(Skill s)
    {
        if (Perks.Best(Hero, Does.Pass, s) is not (> 0 and var every) || Hero.Seconds < _passed[(int)s]) return false;
        _passed[(int)s] = Hero.Seconds + every; return true;
    }
    void Gets(string item, int n, Skill s)
    {
        if (Hero.Load + Items.Of(item).Weight * n > Hero.Room) Hero.Add(Hero.Bank, item, n); else Hero.Add(Hero.Bag, item, n);
        News.Add(new(What.Passed, item, n, Skill: s)); Note(item); if (item != "coins") Tell(Aim.Make, item, n);
    }

    /// <summary>The rider goes by a place without stopping. Told as often as one likes: each skill has its own pause.</summary>
    /// <param name="what">What the place's work begins with ("mine", "chop3"), or "" for somebody with pockets.</param>
    public void Pass(string what)
    {
        if (Doing != Doing.Riding) return;
        if (what == "") { if (Ready(Skill.Thieving)) { var hand = Jobs.List.Last(j => j.Id.StartsWith("steal") && j.Level <= Hero[Skill.Thieving]); Gets("coins", Math.Max(1, (int)(hand.Out.Count * (1 + Hero.Perk(Does.Coins)))), Skill.Thieving); } return; }
        Job? best = null;
        foreach (var j in Jobs.List) if (j.In.Length == 0 && j.Out.Item != "coins" && j.Id.StartsWith(what) && j.Level <= Hero[j.Skill] && (best == null || j.Level > best.Level)) best = j;
        if (best is { Skill: not (Skill.Farming or Skill.Hunter) } job && Ready(job.Skill)) Gets(job.Out.Item, 1, job.Skill);
    }

    /// <summary>The rider goes by a patch: what is ripe comes along, and what is empty may be sown.</summary>
    public void PassPatch(string patch)
    {
        if (Doing != Doing.Riding || _patch != null || Hero.Perk(Does.Reaps) == 0 || !Mine(patch)) return;
        if (Hero.Patches.TryGetValue(patch, out var p) && Patch(patch).State == Growth.Ready)
        {
            string n = p.Tier.ToString(); Hero.Patches.Remove(patch);
            Gets("crop" + n, p.Left, Skill.Farming); int herbs = p.Left / Farm.HerbEvery; if (herbs > 0) Gets("herb" + n, herbs, Skill.Farming);
            if (Roll() < Hero.Gift(Skill.Farming, Gift.Seed)) Gets("seed" + n, 1, Skill.Farming);
            Learn(Skill.Farming, Levels.Pays(Tiers.All[p.Tier].Level, Hero[Skill.Farming]) * Farm.Teaches); Say((int)Skill.Farming); Did(Deed.Harvest, n);
        }
        if (Hero.Perk(Does.Sows) > 0 && !Hero.Patches.ContainsKey(patch) && Seed is >= 0 and var t && Hero.Take("seed" + t, 1))
        {
            Hero.Patches[patch] = new(t, 0); News.Add(new(What.Passed, "seed" + t, -1, Skill: Skill.Farming)); Did(Deed.Plant, t.ToString());
            Learn(Skill.Farming, Levels.Pays(Tiers.All[t].Level, Hero[Skill.Farming]) * 0.5); Say((int)Skill.Farming);
        }
    }
}
