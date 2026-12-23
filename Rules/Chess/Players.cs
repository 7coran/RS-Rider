namespace Rider.Rules.Chess;

/// <summary>Somebody of Varrock who plays chess. Who is their name in the world, Level counts from 1, Line is what they say when they sit down.</summary>
public sealed record Player(string Id, string Who, string Name, int Level, string Line, Manner Manner);

/// <summary>Everybody who plays, the weakest first.</summary>
public static class Players
{
    public static readonly Player[] All =
    [
        new("chicken", "Chicken", "The champion", 1, "Bk-bk-bk. (It has a small brass medal. Nobody knows what for.)", new()),
        new("charlie", "Charlie", "Charlie the Tramp", 2, "Spare a pawn, guv? No? Then I'll just take it.", new()),
        new("romeo", "Romeo", "Romeo", 3, "My queen shall ride out first! Is she not fair?", new()),
        new("gunthor", "Gunthor", "Gunthor the Brave", 4, "Gunthor not know word for backwards! Your king, he runs now!", new()),
        new("banker", "Banker", "The banker", 5, "Good day. I should tell you that I never make a loss.", new()),
        new("lawrence", "Lawrence", "Father Lawrence", 6, "Bless you, my child. A little sip for the nerves, and we begin.", new()),
        new("reldo", "Reldo", "Reldo", 7, "There are four hundred books on this opening. I am on the last.", new()),
        new("duck", "Duck", "The duck", 8, "Quack.", new()),
    ];
    /// <summary>A strong, plain manner for hints.</summary>
    public static readonly Manner Helper = new();
    public static Player? Of(string id) => Array.Find(All, p => p.Id == id);
}
