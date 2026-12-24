using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What is done at places beside fighting, work and talk: beds, the home, the sawmill, the Exchange, scrolls, lamps, and what is said of it all.</summary>
public sealed partial class Play
{
    double _placeAt, _lampAt; Action<int>? _picks;
    static readonly string[] s_preys = ["rabbit", "fox", "kebbit", "swamp lizard", "blue drake", "red salamander", "black drake", "hellhound"];

    /// <summary>Twice a second: where this is, for diaries and scrolls, and a scroll to follow when there is none.</summary>
    void Places()
    {
        // whoever works is where the work is, on whichever side of it they stopped
        var at = Game.Doing == Doing.Working && Bench is { } bench ? bench.At : Riding.At; int near = Roads.Nearest(at); string here = Vector3.Distance(Roads.At[near], at) < 16 ? Roads.Nodes[near] : "";
        Game.News.Clear(); Game.Arrive(here);
        if (Game.Doing == Doing.Riding && Speed > 1.5f) foreach (var s in Roads.Spots)
        {
            if (s.Kind is not ("job" or "talk" or "patch") || Vector3.Distance(s.At, Riding.At) > s.Reach + 3) continue;
            if (s.Kind == "patch") Game.PassPatch(s.What); else Game.Pass(s.Kind == "talk" ? "" : s.What);
        }
        if (Hero.Scroll == null && Game.Doing == Doing.Riding) for (int k = 0; k < 4; k++) if (Hero.Has("scroll" + k) > 0 && Game.Open(k)) break;
        foreach (var e in Game.News.ToArray()) Hear(e);
        Game.News.Clear();
    }
    /// <summary>The scroll being followed, in its own words, or null.</summary>
    public string? Scroll => Game.Riddle?.Says;

    /// <summary>At a bank everything found is opened, and a lamp may be rubbed.</summary>
    void Unpack()
    {
        Game.News.Clear();
        foreach (string item in Hero.Bag.Keys.Concat(Hero.Bank.Keys).Where(i => Items.Of(i).Kind == Kind.Find).Distinct().ToArray()) { Tell("Opened: " + Items.Of(item).Name, 1); while (Hero.Has(item) > 0 && Game.Open(item)) { } }
        foreach (var e in Game.News.ToArray()) Hear(e);
        Game.News.Clear();
        int lamp = Array.FindLastIndex(Hero.Lamps, n => n > 0); if (lamp < 0 || Choices.Length > 0 || Said != null || Time < _lampAt) return;
        // the skill at hand, or the one that lags behind the most
        var open = Enum.GetValues<Skill>().Where(s => Hero[s] < Levels.Most).OrderByDescending(s => Hero.Points[(int)s]).ToArray(); if (open.Length < 2) return;
        Skill a = _learnt is { } l && open.Contains(l) ? l : open[0], b = open.Last(s => s != a);
        Choices = [new($"{a} +{Lamps.Points(Hero, lamp, a):N0}", "", []), new($"{b} +{Lamps.Points(Hero, lamp, b):N0}", "", [])]; _chooseFor = 14; Shout(Lamps.Names[lamp] + ": choose a skill", 5);
        _picks = i => { Game.News.Clear(); if (Game.Rub(lamp, i == 0 ? a : b)) Tell($"{Lamps.Names[lamp]}: {(i == 0 ? a : b)}", 2); foreach (var e in Game.News.ToArray()) Hear(e); Game.News.Clear(); };
    }
    Skill? _learnt;

    /// <summary>The room worth building next: the one begun, or the cheapest this rider is good enough for.</summary>
    (Room Room, Cost Cost)? NextRoom()
    {
        if (Hero.Laid.Keys.FirstOrDefault() is { } begun) return (Home.Of(begun), Hero.Next(begun)!.Value);
        (Room, Cost)? best = null;
        foreach (var r in Home.Rooms) if (Hero.Next(r.Id) is { } c && Hero[Skill.Construction] >= c.Level && Hero.Seals >= c.Seals && (best is not { } b || c.Coins < b.Item2.Coins)) best = (r, c);
        return best;
    }
    int LoadsMissing(Room r, Cost c) => Math.Max(0, c.Loads - Hero.Laid.GetValueOrDefault(r.Id) - Hero.Has("load" + c.Tier));

    /// <summary>The dearest piece of gear that would help and can be paid.</summary>
    Gear? ToBuy()
    {
        Gear? best = null; float gain = 0;
        foreach (var slot in Enum.GetValues<Slot>()) for (int t = 0; t < Tiers.All.Length; t++)
        {
            var g = new Gear(slot, t, slot >= Slot.Frame ? Style.Melee : Hero.Style); if (!Exchange.Left(Hero, g)) continue;
            float more = g.Power - (Hero.Worn[(int)(slot >= Slot.Frame ? 0 : Hero.Style), (int)slot]?.Power ?? 0); if (more > gain) (best, gain) = (g, more);
        }
        return best;
    }

    string? OfferedMore(Spot s)
    {
        switch (s.Kind)
        {
            case "patch":
                var p = Game.Patch(s.What);
                return p.State == Growth.Ready ? $"Harvest the {Items.Of("crop" + p.Tier).Name.ToLowerInvariant()}" : p.State == Growth.Empty && Game.Seed is >= 0 and var t ? $"Plant {Items.Of("crop" + t).Name.ToLowerInvariant()}" : null;
            case "home":
                return NextRoom() is not { } n ? null : Hero.Has("load" + n.Cost.Tier) > 0 && (Hero.Laid.ContainsKey(n.Room.Id) || Hero.CanBuild(n.Room.Id)) ? $"Build: {n.Room.Name} {Hero.Grade(n.Room.Id) + 1}" : "See what your home needs";
            case "sawmill":
                if (NextRoom() is not { } w || LoadsMissing(w.Room, w.Cost) is not (> 0 and var many)) return null;
                int can = Sawn(w.Cost.Tier, many); return can > 0 ? $"Saw {can} {(can == 1 ? "load" : "loads")} for the {w.Room.Name.ToLowerInvariant()}, {Hero.SawPrice(w.Cost.Tier) * can:N0} coins" : "Ask for planks";
            case "exchange": return ToBuy() is { } g ? $"Buy {g.Name}, {Exchange.Ask(Hero, g):N0} coins" : null;
            default: return null;
        }
    }
    int Sawn(int tier, int most) { var load = Items.Of("load" + tier); return Math.Max(0, Math.Min(most, Math.Min(Hero.Has("log" + tier) / Hero.LogsEach, Math.Min(Hero.Has("coins") / Hero.SawPrice(tier), (int)((Hero.Room - Hero.Load) / load.Weight))))); }

    void UseMore(Spot s)
    {
        switch (s.Kind)
        {
            case "patch": if (!Game.Harvest(s.What)) Game.Plant(s.What, Game.Seed); break;
            case "home":
                if (NextRoom() is not { } n) break;
                if (Game.Build(n.Room.Id)) { Shout(n.Room.Name, 1.5f); break; }
                var c = n.Cost; bool begun = Hero.Laid.ContainsKey(n.Room.Id);
                Say([new("You", $"{n.Room.Name} {Hero.Grade(n.Room.Id) + 1}: {Home.Does(n.Room.Id, Hero.Grade(n.Room.Id) + 1).ToLowerInvariant()}."), new("You", $"That's {LoadsMissing(n.Room, c)} loads of {Items.Of("log" + c.Tier).Name.ToLowerInvariant()} from the sawmill{(begun ? "" : $", {c.Bars} {Items.Of("bar" + c.Tier).Name.ToLowerInvariant()}s and {c.Coins:N0} coins")}. And a builder. So, me.")]);
                _left = s; break;
            case "sawmill":
                if (NextRoom() is not { } w) break;
                int can = Sawn(w.Cost.Tier, LoadsMissing(w.Room, w.Cost));
                if (can > 0 && Hero.Saw(w.Cost.Tier, can)) Tell($"+{can} {Items.Of("load" + w.Cost.Tier).Name}", 1);
                else { Say([new("Sawmill operator", $"Bring me {Items.Of("log" + w.Cost.Tier).Name.ToLowerInvariant()}. {Hero.LogsEach} a load and {Hero.SawPrice(w.Cost.Tier)} coins. The finger was an accident.")]); _left = s; }
                break;
            case "exchange": if (ToBuy() is { } g && Exchange.Buy(Hero, g)) { Tell("New: " + g.Name, 2); Shout(g.Name + "!"); Keep(); } break;
        }
    }

    void HearMore(Event e)
    {
        switch (e.What)
        {
            case What.Learned: if (e.Skill != Skill.Agility && Game.Doing != Doing.Riding) _learnt = e.Skill; break;
            case What.Passed:
                string thing = Items.Of(e.Who).Name.ToLowerInvariant();
                Put(e.Skill == Skill.Prayer ? $"The {thing} bury themselves. Very considerate." : e.Count < 0 ? $"{thing[..1].ToUpperInvariant()}{thing[1..]}: thrown over your shoulder, and straight into the ground." : e.Who == "coins" ? $"You shake a hand at {Speed * 3.6f:0} km/h and keep {e.Count:N0} coins of it." : $"In passing you grab {(e.Count > 1 ? $"{e.Count} x {thing}" : "some " + thing)}.");
                break;
            case What.Drank: Tell("Drank " + Items.Of(e.Who).Name.ToLowerInvariant(), 1); break;
            case What.Scroll: Shout("A riddle", 3); Tell("A scroll. Its riddle stands under your goal", 2); break;
            case What.Riddle: Shout("Solved. One more", 3); break;
            case What.Casket: ChestAt = Time; Shout("The casket opens!", 4); Keep(); break;
            case What.Find: Tell($"Found: {Items.Of(e.Who).Name}. It opens at a bank", 2); break;
            case What.Sent: Shout("A parcel for you", 3); Tell("Somebody sent you a parcel. It opens at a bank", 2); break;
            case What.Pet: Shout($"{Items.Of(e.Who).Name} follows you home", 5); Tell("A pet: " + Items.Of(e.Who).Name, 2); Keep(); break;
            case What.Logged: if (Time > 5) Tell($"New for your collection: {Log.Of(e.Who).Name} ({e.Count} of {Log.All})", 1); break;
            case What.Rank: Shout("New rank: " + e.Who, 4); Tell($"Collector's rank {e.Count}: {e.Who}, and a lamp", 2); break;
            case What.Errand: Tell("Diary done: " + e.Who, 2); break;
            case What.Page: Shout("Diary page done: " + e.Who, 4); Keep(); break;
            case What.Ripe: Tell(Roads.Spots.FirstOrDefault(s => s.Kind == "patch" && s.What == e.Who) is { } bed ? bed.Say + " is ready to harvest" : "Something at home is ripe", 2); break;
            case What.Built: Shout($"{Home.Of(e.Who).Name} {e.Count}", 4); Tell(Home.Does(e.Who, e.Count), 2); Keep(); break;
            case What.Bagged: Shout("Got the " + s_preys[e.Who[^1] - '0'], 2.5f); break;
            case What.Away: Tell("It got away. It'll tell its friends", 1); break;
            case What.Drained: Put("You have run out of prayer points. Bury bones, find an altar or a bank.", Channel.Game, "", Loot); break;
            case What.Superior: var better = Foes.Better(Foes.Of(e.Who)); Shout("A superior foe has appeared!", 4); Put($"A superior foe has appeared: {better.Name}.", Channel.Game, "", 0xA00000); Put(better.Cry, Channel.Public, better.Name); break;
            case What.Points: Tell($"+{e.Count} bounty points", 1); break;
        }
    }
}
