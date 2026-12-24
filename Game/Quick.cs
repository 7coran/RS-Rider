using Rider.Rules;

namespace Rider.Game;

/// <summary>Something good to do right now, for the first page and the windows that offer the same: one press, and the rider is on the way to it.</summary>
/// <param name="Line">What it is or gives, and roughly how long it takes; one plain line of at most 48 letters.</param>
/// <param name="Icon">A picture of Content/look/osrs.</param>
public sealed record Quick(string Name, string Line, string Icon, Action Go)
{
    /// <summary>A little more about it, for whoever has room: what it brings, in a sentence or two.</summary>
    public string More { get; init; } = "";
    /// <summary>Why it is the best thing now, in one short line.</summary>
    public string Why { get; init; } = "";
    /// <summary>How much it brings the rider on just now, against the others: the list is in this order.</summary>
    public int Worth { get; init; }
    /// <summary>Minutes it takes, roughly, or 0 when nobody knows.</summary>
    public float Minutes { get; init; }
    /// <summary>Puts another one of its kind in its place, or null when there is only this.</summary>
    public Action? Other { get; init; }
    /// <summary>The stops it rides to, or none when they are chosen as it begins.</summary>
    public Stop[] Stops { get; init; } = [];
}
