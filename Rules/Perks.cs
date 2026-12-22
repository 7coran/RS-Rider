using System.Globalization;

namespace Rider.Rules;

/// <summary>What a perk does. Each is asked for in one place of the rules, so what the page says is what happens.</summary>
public enum Does : byte
{
    // at work
    Start, Wide, Nth, Bank, Also, Chain, Quick, Rests,
    // on the road
    Pass, Fresh, Roll, Light, Room, Calm, Reaps, Sows,
    // in a fight
    Ready, Mends, Shield, Leech, Hits, Double, Bites, Fed, Tough, Health,
    // and everywhere else
    Dose, Lasts, Warm, Twice, Coins, Sells, Cheap, Luck, Points, Clues, Grows, Free, Buries, Eases, Learns, Pets,
}

/// <summary>One of six big steps of a skill: something that changes how it is ridden, not one more per cent.</summary>
/// <param name="Much">How much of it. Perks of a kind add up, but for those that count to a number or to seconds, where the best one stands.</param>
/// <param name="With">Another skill that has to do with it.</param>
public sealed record Perk(Skill Skill, int Level, string Name, Does Does, float Much, Skill? With = null)
{
    public string Says
    {
        get
        {
            string p = (Much * 100).ToString("0", CultureInfo.InvariantCulture) + "%", n = Much.ToString("0", CultureInfo.InvariantCulture), piece = Perks.Piece(Skill);
            return Does switch
            {
                Does.Start => $"Work begins with {p} of the groove", Does.Wide => $"The target band is {n1(Much * 200)} points wider", Does.Nth => $"Every {Perks.Count((int)Much)} {piece} comes double",
                Does.Bank => $"{p} goes straight to the bank", Does.Also => $"{Skill} teaches {With} too, at {p}", Does.Chain => $"{p} is {(Skill == Skill.Mining ? "smelted" : "cooked")} on the spot", Does.Quick => $"Everything here goes {p} quicker", Does.Rests => $"Easy stretches of any work pay {p} more",
                Does.Pass => Skill == Skill.Thieving ? $"Ride past people, empty a pocket, every {n} seconds" : $"Ride past, get a piece, every {n} seconds", Does.Fresh => $"After {(Skill == Skill.Agility ? "work or a fight" : "work here")}, {p} faster for three minutes", Does.Roll => $"You roll {p} faster, always",
                Does.Light => $"Bags feel {p} lighter uphill", Does.Room => $"Bags hold {n} kg more", Does.Calm => $"Hunters come {p} less often", Does.Reaps => "Ride past a ripe patch and it's harvested", Does.Sows => "And your best seed goes straight in",
                Does.Ready => $"Fights begin with {p} spirit", Does.Mends => $"A blow met heals {p}, half of it with bosses", Does.Shield => Much == 1 ? "One big blow a fight does nothing" : $"{n} big blows a fight do nothing", Does.Leech => $"{p} of what you deal heals you",
                Does.Hits => Skill is Skill.Ranged or Skill.Fletching ? $"Your bow hits {p} harder" : Skill is Skill.Magic or Skill.Runecraft ? $"Your staff hits {p} harder" : Skill is Skill.Strength or Skill.Attack ? $"Your sword hits {p} harder" : $"You hit {p} harder",
                Does.Double => $"Every {Perks.Count((int)Much)} {(Skill == Skill.Magic ? "spell" : "arrow")} hits twice", Does.Bites => $"You pack {n} more to eat", Does.Fed => $"Food heals {p} more", Does.Tough => $"Everything hurts {p} less", Does.Health => $"{p} more health",
                Does.Dose => $"{p} of potions aren't used up", Does.Lasts => $"Potions last {n1(Much / 60)} minutes longer", Does.Warm => $"A fire's warmth gives {p} more health", Does.Twice => $"Foes drop their things twice, {p} of the time", Does.Coins => $"{p} more coins from everybody",
                Does.Sells => $"Loot sells for {p} more at banks", Does.Cheap => $"Bought gear is {p} cheaper", Does.Luck => $"Rare things come {p} more often", Does.Points => $"Contracts pay {p} more points", Does.Clues => $"Scrolls drop {p} more often", Does.Grows => $"Crops grow {p} faster",
                Does.Free => $"{p} of spells cost no runes", Does.Buries => $"Dropped bones bury themselves, {p} of them", Does.Eases => $"Easy legs give {n} prayer points a minute", Does.Learns => $"Everything teaches {p} more", Does.Pets => $"Pets come {p} sooner", _ => "",
            };
            static string n1(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>
/// Six perks for every skill, at the levels in <see cref="At"/>, the last one worth the way there. A skill has a character: Prayer looks after easy legs, Agility after the
/// road, Strength after hills, gathering skills bring something to whoever only rides past.
/// </summary>
public static class Perks
{
    public static readonly int[] At = [10, 25, 45, 65, 85, 99];
    public static readonly Perk[] List = Make();
    static readonly Perk[][] s_of = [.. Enum.GetValues<Skill>().Select(s => List.Where(p => p.Skill == s).ToArray())];
    static readonly Perk[][] s_does = [.. Enum.GetValues<Does>().Select(d => List.Where(p => p.Does == d).ToArray())];
    public static IReadOnlyList<Perk> Of(Skill s) => s_of[(int)s];
    public static Perk? Of(Skill s, int level) => Array.IndexOf(At, level) is >= 0 and var i ? s_of[(int)s][i] : null;
    /// <summary>All of this kind that the rider has, added up; of one skill, if one is named.</summary>
    public static float Sum(Hero h, Does what, Skill? of = null) { float sum = 0; foreach (var p in s_does[(int)what]) if ((of == null || p.Skill == of) && h[p.Skill] >= p.Level) sum += p.Much; return sum; }
    /// <summary>For those that count (every fifth, every ninety seconds): the best one the rider has, or 0.</summary>
    public static int Best(Hero h, Does what, Skill of) { float best = 0; foreach (var p in s_does[(int)what]) if (p.Skill == of && h[of] >= p.Level && (best == 0 || p.Much < best)) best = p.Much; return (int)best; }
    /// <summary>What a skill teaches besides itself.</summary>
    public static (Skill Skill, float Share)? Also(Hero h, Skill of) { foreach (var p in s_does[(int)Does.Also]) if (p.Skill == of && h[of] >= p.Level) return (p.With!.Value, p.Much); return null; }
    /// <summary>The next one, or null for whoever has them all.</summary>
    public static Perk? Next(Hero h, Skill s) { foreach (var p in s_of[(int)s]) if (h[s] < p.Level) return p; return null; }

    internal static string Count(int n) => n switch { 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", 6 => "sixth", 7 => "seventh", 8 => "eighth", _ => n + "th" };
    internal static string Piece(Skill s) => s switch { Skill.Mining => "ore", Skill.Woodcutting => "log", Skill.Fishing => "fish", Skill.Smithing => "bar", Skill.Cooking => "meal", Skill.Runecraft => "batch", Skill.Fletching => "bundle", Skill.Farming => "pick", Skill.Hunter => "catch", _ => "piece" };

    static Perk[] Make()
    {
        List<Perk> all = [];
        void Of(Skill s, params (string Name, Does Does, float Much, Skill? With)[] six) { for (int i = 0; i < At.Length; i++) all.Add(new(s, At[i], six[i].Name, six[i].Does, six[i].Much, six[i].With)); }
        static (string, Does, float, Skill?) P(string name, Does does, float much, Skill? with = null) => (name, does, much, with);
        // who fights
        Of(Skill.Attack, P("Already annoyed", Does.Ready, 0.25f), P("That all you got", Does.Mends, 0.04f), P("Sharp end first", Does.Hits, 0.05f), P("Woke up angry", Does.Ready, 0.35f), P("Thanks, I needed that", Does.Mends, 0.06f), P("Name on the blade", Does.Hits, 0.12f));
        Of(Skill.Strength, P("Carries both shoppings", Does.Room, 1), P("Doors fear you", Does.Hits, 0.05f), P("What hill", Does.Light, 0.25f), P("Carries the shop", Does.Room, 2), P("Arms like legs", Does.Hits, 0.08f), P("Gravity apologises", Does.Light, 0.5f));
        Of(Skill.Defence, P("First one's free", Does.Shield, 1), P("Emotionally unavailable", Does.Tough, 0.05f), P("More of you", Does.Health, 0.05f), P("Second one too", Does.Shield, 1), P("Load-bearing", Does.Tough, 0.07f), P("Furniture", Does.Shield, 1));
        Of(Skill.Hitpoints, P("Snack pocket", Does.Bites, 2), P("Chews properly", Does.Fed, 0.1f), P("Built for winter", Does.Health, 0.06f), P("Healthy grudge", Does.Leech, 0.04f), P("Second snack pocket", Does.Bites, 4), P("Too stubborn", Does.Health, 0.12f));
        Of(Skill.Ranged, P("Two for one", Does.Double, 8), P("Quick little legs", Does.Roll, 0.02f), P("Two for less", Does.Double, 6), P("Reads the wind", Does.Hits, 0.07f), P("Machine, basically", Does.Double, 4), P("Nobody saw that", Does.Hits, 0.12f));
        Of(Skill.Magic, P("On the house", Does.Free, 0.2f), P("Said it twice", Does.Double, 8), P("Borrowed runes", Does.Free, 0.2f), P("Loud Latin", Does.Hits, 0.07f), P("Echo", Does.Double, 5), P("The universe owes you", Does.Free, 0.4f));
        Of(Skill.Prayer, P("Breathe out", Does.Eases, 2), P("Drive-by funeral", Does.Buries, 0.5f), P("Blessed are the lazy", Does.Rests, 0.2f), P("Express cemetery", Does.Buries, 0.5f), P("Holy coasting", Does.Rests, 0.3f), P("Somebody up there", Does.Learns, 0.05f));
        Of(Skill.Slayer, P("Itemised invoice", Does.Points, 0.25f), P("Checks both pockets", Does.Twice, 0.1f), P("Reads their mail", Does.Clues, 0.5f), P("Danger money", Does.Points, 0.5f), P("Checks the other coat", Does.Twice, 0.15f), P("Things find you", Does.Luck, 0.25f));
        // who rides
        Of(Skill.Agility, P("Tyre pressure, finally", Does.Roll, 0.03f), P("Not worth chasing", Does.Calm, 0.25f), P("Leaves dramatically", Does.Fresh, 0.1f), P("Shaved legs", Does.Roll, 0.04f), P("Rumour on wheels", Does.Calm, 0.35f), P("The road moves instead", Does.Roll, 0.08f));
        Of(Skill.Thieving, P("Friendly handshake", Does.Pass, 180), P("Rounding errors", Does.Coins, 0.15f), P("Very friendly", Does.Pass, 90), P("Staff discount", Does.Cheap, 0.05f), P("Creative accounting", Does.Coins, 0.25f), P("Everybody's best friend", Does.Pass, 40));
        // who gathers
        Of(Skill.Mining, P("Kicks a rock", Does.Pass, 150), P("Buy seven", Does.Nth, 8), P("Runaway cart", Does.Bank, 0.3f), P("Hot hands, hot rocks", Does.Chain, 0.25f), P("Buy four", Does.Nth, 5), P("The mountain gives up", Does.Chain, 0.5f));
        Of(Skill.Woodcutting, P("Found a stick", Does.Pass, 150), P("Tree had a friend", Does.Nth, 8), P("Smells of smoke", Does.Also, 0.2f, Skill.Firemaking), P("Floats home", Does.Bank, 0.5f), P("Whole family tree", Does.Nth, 5), P("Forest pays rent", Does.Pass, 45));
        Of(Skill.Fishing, P("It jumped in", Does.Pass, 150), P("Pan by the river", Does.Also, 0.2f, Skill.Cooking), P("Caught medium rare", Does.Chain, 0.3f), P("Brought its cousin", Does.Nth, 6), P("Served at the table", Does.Chain, 0.4f), P("Golden fish, honest", Does.Luck, 0.2f));
        Of(Skill.Farming, P("Harvests at speed", Does.Reaps, 1), P("Talks to plants", Does.Grows, 0.2f), P("Suspicious marrow", Does.Nth, 5), P("Seeds out the window", Does.Sows, 1), P("Plants answer", Does.Grows, 0.4f), P("Two of everything", Does.Nth, 2));
        Of(Skill.Hunter, P("Close enough", Does.Wide, 0.02f), P("Hunts the hunters", Does.Calm, 0.15f), P("Smells friendly", Does.Pets, 0.3f), P("It had a twin", Does.Nth, 4), P("Snow White business", Does.Pets, 0.5f), P("They queue up", Does.Nth, 2));
        // who makes
        Of(Skill.Smithing, P("Fire's still on", Does.Start, 0.4f), P("Roughly there", Does.Wide, 0.02f), P("Spare bar", Does.Nth, 7), P("Forearms of doom", Does.Also, 0.2f, Skill.Strength), P("Delivery included", Does.Bank, 0.5f), P("Metal volunteers", Does.Nth, 4));
        Of(Skill.Crafting, P("Handmade, apparently", Does.Sells, 0.1f), P("Artistic licence", Does.Wide, 0.02f), P("Knows a guy", Does.Cheap, 0.05f), P("Vintage", Does.Sells, 0.2f), P("Is the guy", Does.Cheap, 0.05f), P("Pockets in the pockets", Does.Room, 3));
        Of(Skill.Cooking, P("Actual seasoning", Does.Fed, 0.1f), P("Leftovers", Does.Nth, 8), P("Packed lunch", Does.Bites, 3), P("Grandmother's recipe", Does.Fed, 0.15f), P("Five a day", Does.Health, 0.05f), P("Revenge, served cold", Does.Leech, 0.05f));
        Of(Skill.Runecraft, P("Altar's warm", Does.Start, 0.4f), P("Altar likes you", Does.Nth, 8), P("Postal runes", Does.Bank, 0.5f), P("Runes on tap", Does.Free, 0.2f), P("Altar loves you", Does.Nth, 4), P("Is the altar", Does.Hits, 0.1f));
        Of(Skill.Firemaking, P("Extra jumper", Does.Warm, 0.03f), P("Never went out", Does.Start, 0.5f), P("Runs from the smoke", Does.Fresh, 0.08f), P("Central heating", Does.Warm, 0.04f), P("Barbecue rights", Does.Also, 0.3f, Skill.Cooking), P("Own small sun", Does.Warm, 0.08f));
        Of(Skill.Fletching, P("Spare bundle", Does.Nth, 8), P("Knife does the work", Does.Quick, 0.1f), P("Tests them all", Does.Also, 0.15f, Skill.Ranged), P("Spare spare bundle", Does.Nth, 5), P("Straight, for once", Does.Hits, 0.06f), P("Forest of arrows", Does.Nth, 3));
        Of(Skill.Herblore, P("Slow release", Does.Lasts, 120), P("Licks the lid", Does.Dose, 0.2f), P("Roadside pharmacy", Does.Pass, 150), P("Very slow release", Does.Lasts, 300), P("Bottomless bottle", Does.Dose, 0.3f), P("Doctors hate it", Does.Lasts, 600));
        Of(Skill.Construction, P("Read the manual", Does.Quick, 0.1f), P("Good chair", Does.Learns, 0.02f), P("Threw it away", Does.Quick, 0.15f), P("Better chair", Does.Learns, 0.03f), P("Mates' rates", Does.Cheap, 0.05f), P("Throne, basically", Does.Learns, 0.05f));
        return [.. all];
    }
}
