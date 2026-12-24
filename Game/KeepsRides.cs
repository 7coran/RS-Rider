namespace Rider.Game;

/// <summary>Puts the files of a ride that is over into the player's Documents, when they asked for it in the options.</summary>
sealed class KeepsRides : Extra
{
    public override void Rode() { if (S.Wants.SavesRides && S.Play.Training is { Last: { } o } t && t.HasFile(o)) t.SaveFiles(o); }
    /// <summary>Whoever shuts the window in the middle of a ride ended it too.</summary>
    public override void Close() => Rode();
}
