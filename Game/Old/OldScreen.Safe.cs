using Rider.Rules;

namespace Rider.Game.Old;

/// <summary>The page with the rider's backups, and with the way to another computer and back.</summary>
sealed partial class OldScreen
{
    string? _safeSays;
    /// <summary>What happened to the rider before the game began. It stands on the first page until something is pressed there.</summary>
    public void Say(string word) { _safeSays = word; P.Put(word); }
}
