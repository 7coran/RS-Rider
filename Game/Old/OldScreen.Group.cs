using Rider.Bike.Pack;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>How hard the group of the automatic ride goes.</summary>
    public Pace1 Group { get; set; } = Pace1.Steady;
}

/// <summary>The automatic ride on the screen: where the rider is among the others, seen from above, and how much wind they keep off.</summary>
sealed partial class OldScreen
{
    void Group(Race with, int y)
    {
        const int w = 190, h = 128; var pack = with.Pack!; var me = with.You; Box(6, y, w, h); C.Clip(7, y + 1, w - 2, h - 2);
        // from above, the way ahead to the right: thirty metres of road
        int rx = 14, ry = y + 26, rw = w - 16, rh = 44, mx = rx + rw * 2 / 5; const float Long = 32; float k = rw / Long; var (left, right) = pack.Lane.Room(me.Metres); float wide = MathF.Max(left + right, 1), v = MathF.Min(9, (rh - 8) / wide); int mid = ry + rh / 2; float off = (right - left) / 2;
        D.Text(D.Bold, Play.Groups[(int)pack.Level].Name + " group", 14, y + 7, Tint.Yellow); D.Right(D.Bold, with.Waits ? "waiting" : $"{me.Speed * 3.6f:0} km/h", w - 2, y + 7, Tint.White);
        C.Fill(rx, ry, rw, rh, 0x23201B); int half = (int)(wide / 2 * v) + 3; C.Fill(rx, mid - half, rw, 2 * half, 0x4A4640);
        foreach (var m in pack.All) if (m != me && m.Done == null && Math.Abs(m.Metres - me.Metres) < Long) Dot(m, me.Behind == m ? Tint.Yellow : 0xC8C0B0); Dot(me, 0x40E040);
        void Dot(Member m, int ink) { int x = mx + (int)((m.Metres - me.Metres) * k), z = mid + (int)((m.Across - off) * v); if (x < rx + 2 || x > rx + rw - 8) return; C.Fill(x - 1, z - 2, 9, 5, 0); C.Fill(x, z - 1, 7, 3, ink); }
        // the wind that is left: a full bar is a rider alone
        int by = ry + rh + 6; float saved = 1 - me.Share; D.Text(D.Plain, "Wind on you", 14, by, 0xE0D4B4); D.Right(D.Bold, $"{me.Share * 100:0}%", w - 2, by, saved > .25f ? Tint.Green : saved > .05f ? Tint.White : Tint.Orange); D.Bar(14, by + 16, w - 16, 7, me.Share, saved > .25f ? 0x2F9A2F : 0xC07A20, 0x23201B);
        D.Text(D.Small, me.Behind is { } on ? "Behind " + on.Name : me.Seat == Seat.Front ? "You keep it off the others" : "Nobody ahead of you", 14, by + 28, 0xC8C0B0); C.Whole();
    }
    /// <summary>One button into the group; in it, one that changes its pace.</summary>
    void GroupButtons(Action<string, string, string, Action, string> button)
    {
        if (P.Now.OnFoot) return; int at = (int)P.Group, next = (at + 1) % Play.Groups.Length;
        if (P.Company == null) button("Automatic ride", "Ride", "with a group", () => P.Automatic(P.Group), "With 14 others. You only pedal:\nthe way, the bends and the brakes are done for you");
        else button($"Group: {Play.Groups[at].Name}", "Change to", Play.Groups[next].Name, () => P.Automatic((Pace1)next), Play.Groups[at].Says.Replace(". ", ".\n"));
    }

    [Section("Game", 45, "Automatic ride")]
    void GroupOptions(int x)
    {
        var level = _wants.Group; void To(int i) { if (i == (int)_wants.Group) return; _wants.Group = (Pace1)i; if (P.Company != null) P.Automatic((Pace1)i); else P.Group = (Pace1)i; }
        Pick(x, "How hard they ride", Play.Groups[(int)level].Says, [.. Play.Groups.Select(g => g.Name)], (int)level, 90, To);
        foreach (var rules in Physics.History.Reverse().Take(3)) Go(x, $"Riding rules {rules.Version}", rules.Says, $"since {rules.Since}", Tint.White, "", () => { }, false);
    }
}
