using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Everything together, the riding and the adventure.</summary>
sealed partial class OldScreen
{
    void LifetimePage(int x, int y, int wide, int high)
    {
        var all = Every; var (bike, foot, keys) = Known("life", () => (Total.Of(all, Way.Bike), Total.Of(all, Way.Foot), Total.Of(all, Way.Keys)));
        int w = (StatW - 8) / 2, h = StatH - 40, ly = y; void Head(string name, string icon, int cx) { C.Mid(Art[icon], cx + 4, ly, 30, 30); D.Text(D.Bold, name, cx + 40, ly + 2, Tint.Yellow, true, 2); ly += 34; } void Fact(int cx, string name, string value) { D.Text(D.Plain, name, cx + 10, ly, Tint.Orange, true, 2); D.Right(D.Plain, value, cx + w - 10, ly, Tint.White, true, 2); ly += 30; }
        D.Sunk(x, y, w, h); D.Sunk(x + w + 8, y, w, h); ly = y + 6; Head("Riding", "icon_bike", x);
        if (bike.Count == 0) { Said("Not on a bike yet.", x + 10, ref ly, w - 20, Soft); ly += 8; }
        else { Fact(x, "Rides", $"{bike.Count:N0}"); Fact(x, "Time", Hours(bike.Seconds)); Fact(x, "Distance", Km(bike.Metres)); Fact(x, "Climbed", $"{bike.Climbed:N0} m"); if (bike.Kilojoules >= 1) Fact(x, "Calories", $"{bike.Kilojoules:N0}"); int row = Known("best row", MostWeeks); if (row > 1) Fact(x, "Weeks in a row", $"{row}"); }
        if (foot.Count > 0) { ly += 10; Head("On foot", "icon_foot", x); Fact(x, "Runs", $"{foot.Count:N0}"); Fact(x, "Time", Hours(foot.Seconds)); Fact(x, "Distance", Km(foot.Metres)); }
        int rx = x + w + 8; ly = y + 6; Head("Adventure", "orb_sword", rx); var (have, of) = Log.Done(H);
        Fact(rx, "Total level", $"{H.Total:N0}"); Fact(rx, "Quests", $"{H.Quests.Count(q => q.Value < 0)} of {G.Journal.All.Count}"); Fact(rx, "Fights won", $"{H.Killed.Values.Sum():N0}"); Fact(rx, "Seals", $"{H.Seals} of 8"); Fact(rx, "Route medals", $"{RoutePrizes.Medals(H)}"); Fact(rx, "Collection", $"{have} of {of}"); Fact(rx, "Coins", N(H.Has("coins")));
        ly += 10; C.Fill(rx + 8, ly - 5, w - 16, 1, 0x5A5245); Fact(rx, "Time played", Hours(H.Seconds)); Fact(rx, "Travelled", Km(H.Metres)); if (keys.Metres >= 50) Fact(rx, "By keyboard", Km(keys.Metres));
        double up = bike.Climbed + foot.Climbed, peak = up / 8849; string much = up < 10 ? "Every metre up counts towards Mount Everest." : peak < 1 ? $"{Math.Max(1, peak * 100):0}% of the way up Mount Everest." : $"That is up Mount Everest {peak:0.0} times."; Short(D.Plain, much, x + 4, y + h + 8, StatW - 8, Soft);
    }
    /// <summary>The most weeks one after another with a ride in each.</summary>
    int MostWeeks() { int most = 0, row = 0; DateTime last = default; foreach (var w in Every.Where(o => o.Bike != null).Select(o => Statistics.Monday(o.Day)).Distinct().Order()) { row = (w - last).Days == 7 ? row + 1 : 1; most = Math.Max(most, row); last = w; } return most; }
}
