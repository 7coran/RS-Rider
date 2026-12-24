using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The end of a preset adventure: how long, how far, what was done and what it taught, and the two ways on.</summary>
sealed partial class OldScreen
{
    void EndCard()
    {
        if (P.JustRiding || P.Ended is not { } e || G.Doing != Doing.Riding || P.Said != null || P.Choices.Length > 0 || Pane != Pane.None || _asksRide) return;
        var learnt = e.Learnt.Take(6).ToArray(); var done = e.Done.Take(6).ToArray(); int w = 380, h = 146 + done.Length * 15 + (learnt.Length > 0 ? 26 + learnt.Length * 16 : 0) + (e.Coins > 0 ? 18 : 0), x = Mid - w / 2, y = 90, ly = y + 44;
        Paper(x, y, w, h, P.Seen); D.Middle(D.Large, $"{e.Name}: done", x, y + 14, w, Tint.Name, false);
        D.Middle(D.Bold, $"{Play.Far(e.Metres, P.Now.OnFoot)} in {RouteRide.Time(Math.Floor(e.Seconds))}", x, ly, w, 0x000080, false, Large2 ? 2 : 1); ly += Large2 ? 36 : 24;
        foreach (string d in done) { D.Middle(D.Plain, d, x, ly, w, 0, false); ly += 15; }
        if (e.Coins > 0) { D.Middle(D.Bold, $"{e.Coins:N0} coins richer", x, ly + 3, w, 0x5A3A10, false); ly += 18; }
        if (learnt.Length > 0) { ly += 6; D.Middle(D.Bold, "Learnt by the way", x, ly, w, 0x000080, false); ly += 18; }
        foreach (var (k, n, up) in learnt) { C.Mid(Art[Small1(k)], x + 52, ly - 2, 16, 16); D.Text(D.Plain, $"{k}", x + 74, ly, 0, false); D.Right(D.Bold, $"+{n:N0} XP", x + 236, ly, 0x5A3A10, false); if (up > 0) D.Right(D.Bold, $"level {up}!", x + w - 52, ly, 0x7F0000, false); ly += 16; }
        ly = y + h - 38; string ok = P.ByKeys ? "" : " (OK)"; D.Button(x + 16, ly, 170, 26, "What next?" + ok, false, "Open", "What next?", () => { P.Seen(); Next(); }); D.Button(x + 194, ly, 170, 26, "Free-roam", false, "Ride", "where you like", () => { P.Seen(); P.Roam(true); });
    }
}
