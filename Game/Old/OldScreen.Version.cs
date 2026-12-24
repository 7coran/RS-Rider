namespace Rider.Game.Old;

sealed partial class OldScreen
{
    /// <summary>Which game this is. Whoever sends a report is asked for it, and whoever waits for something new looks here.</summary>
    [Section("Help", 40, "Version")]
    void VersionPage(int x)
    {
        int w = AllW - 208; D.Sunk(x, _ay, w, 200); int y = _ay + 10;
        void Say(string s, int ink) { foreach (string line in D.Plain.Break(s, (w - 24) / 2)) { D.Text(D.Plain, line, x + 12, y, ink, true, 2); y += 30; } y += 8; }
        Say("RS Rider " + Newer.Version, Tint.Yellow); Say(Newer.Says ?? "This copy doesn't look for newer ones by itself.", Tint.White); Say("New versions come by themselves while you ride. Your rider and your rides stay as they are.", 0xD8D0B0); _ay += 208;
    }
}
