using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Which tab of the chatbox a line belongs to.</summary>
public enum Channel : byte { Game, Public, Private, Route, Clan, Trade }
/// <summary>Not said aloud (or cut off), being said, or said to its end.</summary>
public enum Aloud : byte { Unheard, Speaking, Finished }
/// <param name="Who">Whoever says it, or nothing for the game itself.</param><param name="Colour">0xRRGGBB, or -1 for the channel's own.</param>
public sealed record Told1(Channel In, string Who, string Text, int Colour, double At);
/// <summary>Something for the chatbox to stop for: a level, told until somebody clicks it away or it has been read.</summary>
public sealed record LevelUp(Skill Skill, int Level, string Brings);

/// <summary>What the chatbox holds, and what can be done to the bag, the prayers and the spells by hand.</summary>
public sealed partial class Play
{
    const int MostLines = 200; const int Loot = 0xEF1020, Good = 0x7F0000;
    public readonly List<Told1> Chat = []; public int Lines { get; private set; }
    public void Put(string text, Channel to = Channel.Game, string who = "", int colour = -1) { if (JustRiding && to != Channel.Game) return; Chat.Add(new(to, who, text, colour, Time)); Lines++; if (Chat.Count > MostLines) Chat.RemoveAt(0); }

    /// <summary>What somebody calls out in passing: over their head for a moment, and in the chat.</summary>
    public Line? Called { get; private set; } public double CalledUntil;
    void Passing(Line l) { Called = l; CalledUntil = Time + 3.5 + 0.12 * l.Says.Split(' ').Length; Put(l.Says, Channel.Public, l.Who); }

    public LevelUp? Grown => _grown.TryPeek(out var g) && Said == null && Choices.Length == 0 && Game.Fight == null ? g : null;
    readonly Queue<LevelUp> _grown = []; float _grownFor;
    public void Read() { if (_grown.TryDequeue(out _)) _grownFor = 0; }
    /// <summary>The scroll of a finished quest, for as long as it is shown.</summary>
    public Quest? Finished; public double FinishedUntil;
    void Reads(float dt) { if (Grown != null && (_grownFor += dt) > 7) Read(); if (Finished != null && Time > FinishedUntil) Finished = null; }

    /// <summary>The game's own words for a piece of work, as they have always been.</summary>
    static string Worked(string item, int n)
    {
        var i = Items.Of(item); string name = i.Name.ToLowerInvariant(); string some = n > 1 ? $"{n:N0} {name}" : name;
        return item.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7') switch
        {
            "ore" or "essence" => $"You manage to mine some {name}.", "log" => $"You get some {name}.", "fish" => $"You catch some {name.Replace("raw ", "")}.", "bar" => $"You retrieve {(name.StartsWith('i') || name.StartsWith('a') ? "an" : "a")} {name}.",
            "food" or "dish" or "pie" => $"You successfully cook: {some}.", "rune" => $"You bind the temple's power into {some}{(n > 1 ? "s" : "")}.", "arrow" => $"You attach the tips: {some}.", "potion" => $"You mix it well. A {name}.",
            "herb" => $"You pick a {name}.", "crop" => $"You harvest {some}.", "coins" => $"You earn {n:N0} coins.", "hide" => $"You take {some}.", _ => $"You get {some}.",
        };
    }

    // ---- by hand

    void Hears(Action does) { Game.News.Clear(); does(); foreach (var e in Game.News.ToArray()) Hear(e); Game.News.Clear(); }
    /// <summary>One bite, chosen by hand. In a fight it is the next one's; outside of it nobody is hurt.</summary>
    public void Eat(string item)
    {
        if (Game.Fight != null) { _eat = true; return; }
        if (!Hero.Bag.ContainsKey(item)) return;
        Hero.Add(Hero.Bag, item, -1); Put($"You eat the {Items.Of(item).Name.ToLowerInvariant()}. It heals nothing, since nothing hurts."); Heard?.Invoke(new(What.Blow, "", 0, Told.Ate));
    }
    /// <summary>What was done by hand last, for the sounds: a kind of spell, "bury" or "lamp".</summary>
    public (string What, double When) ByHand { get; private set; } = ("", -1);
    public void Drink() { bool did = false; Hears(() => did = Game.Drink()); if (!did) Put(Hero.BoostLeft > 0 ? "The last one still works. The team doctor would be proud." : "You have nothing to drink."); }
    public void Bury(string bone) { Put("You dig a hole in the ground..."); Hears(() => { if (Game.Bury(bone)) { Put("You bury the bones."); ByHand = ("bury", Time); } }); }
    public void Drop(string item, int n) { n = Math.Min(n, Hero.Bag.GetValueOrDefault(item)); if (n > 0) { Hero.Add(Hero.Bag, item, -n); Put($"You drop {(n > 1 ? $"{n:N0} x " : "")}{Items.Of(item).Name}. Somebody else's problem now."); } }
    public void Open(string item)
    {
        if (item.StartsWith("scroll")) { if (Hero.Scroll != null) Put("You are already on a trail. Finish that one first."); else Hears(() => Game.Open(item[^1] - '0')); return; }
        Put($"You open the {Items.Of(item).Name.ToLowerInvariant()}."); Hears(() => Game.Open(item));
    }
    /// <summary>Lamps are rubbed for one skill of one's own choice.</summary>
    public bool Rub(int lamp, Skill skill) { bool did = false; Hears(() => did = Game.Rub(lamp, skill)); if (did) { ByHand = ("lamp", Time); Put($"You rub the lamp: {Lamps.Names[lamp]}, for {skill}."); Keep(); } return did; }
    public void Pray(string id)
    {
        var p = Prayers.Of(id);
        if (Hero[Skill.Prayer] < p.Level) Put($"You need a Prayer level of {p.Level} to use {p.Name}.", Channel.Game);
        else if (Hero.PrayerLeft <= 0) Put("You have run out of prayer points. Bury bones, find an altar or a bank.");
        else { Game.Pray(id); Heard?.Invoke(new(What.Blow, "", 0, Told.Prayed)); }
    }

    /// <summary>Deeper than this no spell takes anybody out of the Wilderness.</summary>
    public const int Blocks = 20;
    public void Cast(Spell s, string on = "")
    {
        if (s.Kind == Casts.Strike)
        {
            if (Hero[Skill.Magic] < s.Level) Put("Your Magic level is not high enough for this spell."); else { Hero.Style = Style.Magic; Put($"You take up your staff. It throws what its runes are good for."); }
            return;
        }
        if (Spells.Lacks(Hero, s) is { } why) { Put(why); return; }
        if (s.Kind == Casts.Teleport)
        {
            if (Game.Doing == Doing.Hunted) { Put("A teleport block has been cast on you!", Channel.Game, "", Loot); return; }
            if (Game.Doing is Doing.Down) return;
            if (Game.Depth > Blocks) { Put($"You can't teleport above level {Blocks} Wilderness."); return; }
            if (Routes.Now == RouteRide.Stage.On) { Put("Not in the middle of a route. That would be a taxi."); return; }
        }
        (string Item, int Count)? made = null; Hears(() => made = Game.Cast(s, on));
        if (made is not { } got) { Put("Nothing interesting happens."); return; } ByHand = (s.Kind.ToString(), Time);
        switch (s.Kind)
        {
            case Casts.Teleport:
                int node = s.Where switch { "home" => Roads.Start, "wild" => Enumerable.Range(0, Roads.At.Length).Where(i => !Roads.Wild(Roads.At[i])).MaxBy(i => Roads.At[i].Z), var w => Array.IndexOf(Roads.Nodes, w) }; if (node < 0) node = Roads.Start;
                Game.Leave(); _again = null; Riding.Put(node); Shout(Roads.Signs[node]); Put($"You arrive at the {Roads.Signs[node]}."); Moved++; Fresh(); break;
            default: Put(s.Kind == Casts.Alchemy ? $"The {Items.Of(on).Name.ToLowerInvariant()} turns into {got.Count:N0} coins." : s.Kind == Casts.Bananas ? $"{got.Count} bones turn into something to eat." : $"You hold a {Items.Of(got.Item).Name.ToLowerInvariant()}. It's warm."); break;
        }
    }
    /// <summary>Counts jumps to somewhere else, for whoever draws them.</summary>
    public int Moved { get; private set; } public void Jumped() => Moved++;

    /// <summary>To be led somewhere by hand: a spot, or the junction nearest to a point of the map. Nothing calls it off.</summary>
    public void Lead(Spot? to) { Tour.Hold(); if (to != null && KeysFree && ByKeys && Routes is { Now: RouteRide.Stage.Waits, Kept: false }) Routes.Leave(); Wish = to; _reached = null; Fresh(); if (to != null && Game.Doing is Doing.Working or Doing.Hunting) { _left = Here; Game.Leave(); } if (to != null && Routes.Now is RouteRide.Stage.On or RouteRide.Stage.ToStart) Put("The route comes first. Leave it to be led elsewhere."); }
    public void Lead(Vector3 to) { int node = Roads.Nearest(to); Lead(new Spot("flag", "place", "", Roads.At[node], 0, Roads.Signs[node])); }
    /// <summary>The offer, a line or a level: whatever a click or Enter on it means.</summary>
    public void Go() { if (Offer != null) Use(); }
    public void Next() { if (Said != null) Skip(); else if (Grown != null) Read(); else if (Finished != null) Finished = null; }
    public void Choose(int i) { if (i >= 0 && i < Choices.Length) Pick(i); }
    public void Special() { if (Game.Fight?.Spirit >= 1) _special = true; }
}
