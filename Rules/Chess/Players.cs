namespace Rider.Rules.Chess;

/// <summary>Somebody of Varrock who plays chess. Who is their name in the world, Level counts from 1, Line is what they say when they sit down.</summary>
public sealed record Player(string Id, string Who, string Name, int Level, string Line, Manner Manner);

/// <summary>Everybody who plays, the weakest first.</summary>
public static class Players
{
    public static readonly Player[] All =
    [
        new("chicken", "Chicken", "The champion", 1, "Bk-bk-bk. (It has a small brass medal. Nobody knows what for.)",
            new(1) { Plain = true, Mates = false, Wild = 0.22f, Blind = 0.65f, Greed = 0.5f, Luck = 90 }),
        new("charlie", "Charlie", "Charlie the Tramp", 2, "Spare a pawn, guv? No? Then I'll just take it.",
            new(1) { Plain = true, Blind = 0, Greed = 0.35f, Luck = 15 }),
        new("romeo", "Romeo", "Romeo", 3, "My queen shall ride out first! Is she not fair?",
            new(1, 40000) { Plain = true, Blind = 0.4f, Luck = 56, Queen = 1 }),
        new("gunthor", "Gunthor", "Gunthor the Brave", 4, "Gunthor not know word for backwards! Your king, he runs now!",
            new(2, 80000) { Plain = true, Blind = 0.27f, Luck = 40, Storm = 1.6f, Retreat = 22, Book = 6, Openings = "bold" }),
        new("banker", "Banker", "The banker", 5, "Good day. I should tell you that I never make a loss.",
            new(3, 200000) { Plain = true, Blind = 0.16f, Luck = 28, Trade = 2.5f, Book = 8, Openings = "quiet" }),
        new("lawrence", "Lawrence", "Father Lawrence", 6, "Bless you, my child. A little sip for the nerves, and we begin.",
            new(24, 14000) { Luck = 12, Slips = 0.013f, SlipsLate = 0.045f, Book = 8 }),
        new("reldo", "Reldo", "Reldo", 7, "There are four hundred books on this opening. I am on the last.",
            new(40, 17000) { Luck = 20, Book = 40 }),
        new("duck", "Duck", "The duck", 8, "Quack.",
            new(60, 70000) { Luck = 3, Book = 16 }),
    ];
    /// <summary>A strong, plain manner for hints.</summary>
    public static readonly Manner Helper = new(40, 250000);
    public static Player? Of(string id) => Array.Find(All, p => p.Id == id);
}
