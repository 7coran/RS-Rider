using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>"What next?": the good things to do right now, one press each. N on the keys, Back on the bike while nothing else is going on.</summary>
sealed partial class OldScreen
{
    Quick[] _deeds = [];
    /// <summary>Opens the window, or shuts it when it is there. In a fight nobody asks.</summary>
    public void Next()
    {
        if (Pane == Pane.Next) { Shut(); return; } if (G.Doing is not (Doing.Riding or Doing.Working)) return;
        // whoever only rides and asks this wants the other door
        P.Adventure(); P.Seen(); P.Menu.Close(); _deeds = P.QuickDeeds(); (Pane, _fromAll, P.Sheet, _walksFirst) = (Pane.Next, false, true, true); D.Forget(); _painted = -1;
    }
    void Next1(int x, int y)
    {
        const int line = 58; Sheet2(x, y, "What next?"); int lx = x + 14, w = AllW - 28, top = y + 50; string? more = null;
        for (int i = 0; i < _deeds.Length; i++)
        {
            var d = _deeds[i]; int ly = top + i * line; bool on = D.Place(lx, ly, w, line - 4, new Option("Start", d.Name, () => { Shut(); d.Go(); })); D.Raised(lx, ly, w, line - 4, on); if (on) more = d.More;
            C.Mid(Art[d.Icon], lx + 8, ly + 3, 48, 48); D.Text(D.Bold, d.Name, lx + 66, ly + 1, on ? Tint.White : Tint.Orange, true, 2); D.Text(D.Plain, d.Line, lx + 66, ly + 26, on ? Tint.Yellow : 0xD8D0B0, true, 2); if (Voice is { On: true }) D.Right(D.Bold, (i + 1).ToString(), lx + w - 14, ly + 5, Tint.Yellow, true, 3);
        }
        int fy = top + 6 * line + 2, fh = AllH - (fy - y) - 10; if (C.Half) { fy += fh - 84; fh = 84; }
        // the last of the list: nothing of it
        const int free = 200; D.Button(lx + w - free, fy, free, fh, P.Roaming ? "Goals again" : "Free-roam", false, P.Roaming ? "Be led" : "Ride", P.Roaming ? "to your next goal" : "where you like", () => { bool to = !P.Roaming; Shut(); P.Roam(to); }, D.Large); w -= free + 8; D.Sunk(lx, fy, w, fh); string says = more is { Length: > 0 } ? more : P.Tour.Goes ? $"You're on your way to: {P.Tour.Names(P.Tour.Stops[P.Tour.At])}. What you choose here comes first." : "Choose one, and you ride there and do it by yourself. Left and right choose, OK begins" + (Voice is { On: true } ? ", or say a number." : ".");
        var lines = D.Plain.Break(says, (w - 24) / 2); for (int i = 0; i < Math.Min(2, lines.Count); i++) D.Text(D.Plain, lines[i], lx + 12, fy + (lines.Count == 1 ? (fh - 28) / 2 : fh / 2 - 28 + i * 27), 0xD8D0B0, true, 2);
        Cross(x, y);
    }
}
