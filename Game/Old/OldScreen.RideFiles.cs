using Rider.Bike.Training;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>Every ride's file goes to the player's Documents as soon as the ride is over.</summary>
    public bool SavesRides { get; set; }
}

/// <summary>The files of rides, for uploading them by hand to Strava, Garmin Connect, TrainingPeaks and the like.</summary>
sealed partial class OldScreen
{
    string? _savedLast, _savedAll, _savedTo; DateTime _savedOf;

    [Section("Game", 40, "Ride files")]
    void RideFileOptions(int x)
    {
        var t = P.Training; var last = t.Now is { } now && t.HasFile(now) ? now : Every.LastOrDefault(t.HasFile); if (last != null && last.Start != _savedOf) (_savedOf, _savedLast) = (last.Start, null);
        Go(x, "Your last ride", _savedLast ?? (last == null ? "Ride or jog for two minutes, and there is a file of it." : "Saves its file, for you to upload to Strava, Garmin Connect or TrainingPeaks."), last == null ? "none yet" : Day(Outings.Here(last.Start)), Tint.White, "Save", () => { (_savedLast, _savedTo) = Kept(t.SaveFiles(last!)); }, last != null);
        Go(x, "All your rides", _savedAll ?? "Saves the files of every ride and run so far.", "", Tint.White, "Save", () => { (_savedAll, _savedTo) = Kept(t.SaveAllFiles()); }, last != null);
        Tick(x, "Save every ride by itself", "Its file is there as soon as you finish riding.", _wants.SavesRides, () => _wants.SavesRides = !_wants.SavesRides);
        Go(x, "The folder", "RS Rider rides, in your Documents. Drag a file from there onto the site's upload page.", "", Tint.White, "Open", () => RideFiles.Show(_savedTo ?? RideFiles.Folder), _savedTo != null || Directory.Exists(RideFiles.Folder));
        (string, string?) Kept((string Said, string? Folder) s) => (s.Said, s.Folder ?? _savedTo);
    }
}
