using System.Numerics;
using Rider.Bike.Pack;
using Rider.Rules;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>How hard the group of the automatic ride goes.</summary>
    public Pace1 Group { get; set; } = Pace1.Steady;
}

/// <summary>The automatic ride on the screen: where the rider is among the others, seen from above, and how much wind they keep off; the road ahead, the names of those nearby and the options.</summary>
sealed partial class OldScreen
{
    const int GroupH = 149, MineG = 0x40E040, NearG = 0xFFE040, OtherG = 0xC8C0B0; int _till; float _sees, _seesPace; double _seesAt = -9;

    /// <summary>Three things, from large to small: the place, the picture of it, and the wind that is saved.</summary>
    void Group(Race with, int y)
    {
        int w = RideW, r = w - 3; var pack = with.Pack!; var me = with.You; float back = with.Dropped; Box(6, y, w, GroupH); C.Clip(7, y + 1, w - 2, GroupH - 2);
        string place = Race.Ordinal(with.PlaceNow); D.Text(D.Bold, place, 15, y + 5, Tint.Yellow, true, 2); D.Text(D.Plain, $"of {pack.All.Count}", 21 + D.Bold.Wide(place) * 2, y + 12, 0xE0D4B4); D.Right(D.Bold, with.Waits ? "They wait" : back > 0 ? "Behind" : me.Seat switch { Seat.Front => "Front", Seat.Tail => "Back", Seat.Alone => "Alone", _ => "Middle" }, r, y + 12, back > 0 ? Tint.Orange : Tint.White);
        // from above, the way ahead to the right. What is seen glides so that most of the group is in it, and the rider always
        const int rx = 14, rh = 48; int rw = w - 16; const float Long = 27; float k = rw / Long; int ry = y + 34, mid = ry + rh / 2; var (left, right) = pack.Lane.Room(me.Metres); float wide = MathF.Max(left + right, 1), v = MathF.Min(10, (rh - 10) / wide), off = (right - left) / 2;
        var near = pack.All.Where(m => m.Done == null && Math.Abs(m.Metres - me.Metres) < 30).Select(m => (float)(m.Metres - me.Metres)).ToArray(); float want = Math.Clamp((near.Min() + near.Max()) / 2, -Long * .36f, Long * .36f);
        if (_clock - _seesAt > 1) (_sees, _seesPace) = (want, 0); else Course.Settle(ref _sees, ref _seesPace, want, .8f, (float)(_clock - _seesAt)); _seesAt = _clock;
        C.Fill(rx, ry, rw, rh, 0x23201B); int half = Math.Min(rh / 2, (int)(wide / 2 * v) + 5); C.Fill(rx, mid - half, rw, 2 * half, 0x4A4640); C.Clip(rx, ry, rw, rh);
        foreach (var m in pack.All) if (m != me && m.Done == null) Dot(m, me.Behind == m && back == 0 ? NearG : OtherG); Dot(me, MineG);
        // a rider from above, with a point at the front
        void Dot(Member m, int ink) { int x = rx + rw / 2 + (int)((m.Metres - me.Metres - _sees) * k), z = mid + (int)((m.Across - off) * v); if (x < rx - 12 || x > rx + rw + 12) return; C.Fill(x - 6, z - 3, 9, 7, 0); C.Fill(x + 3, z - 2, 3, 5, 0); C.Fill(x - 5, z - 2, 8, 5, ink); C.Fill(x + 3, z - 1, 2, 3, ink); }
        C.Whole(); C.Clip(7, y + 1, w - 2, GroupH - 2);
        // the wind that is saved: more is better, in the number and in the bar
        int by = ry + rh + 5; float saved = 1 - me.Share; int good = saved > .25f ? Tint.Green : saved > .05f ? Tint.White : Tint.Orange; D.Text(D.Bold, "Less wind", 15, by + 7, 0xE0D4B4); D.Right(D.Bold, $"{saved * 100:0}%", r, by, good, true, 2); D.Bar(14, by + 27, w - 16, 9, saved, saved > .25f ? 0x2F9A2F : 0xC07A20, 0x23201B);
        string says = with.Waits ? "Pedal to go on" : back > 0 ? $"The group is {back:0} m ahead" : me.Behind is { } on ? "Behind " + on.Name : me.Seat == Seat.Front ? "You shelter the others" : "Nobody right ahead of you"; D.Text(D.Plain, says, 15, by + 40, me.Behind != null && back == 0 && !with.Waits ? NearG : 0xE0D4B4); C.Whole();
    }

    /// <summary>The road of the automatic ride: how steep it is, the next stretch of it, and what comes. It is hours long, so nothing is said about its end.</summary>
    int GroupRoad(int mid, Race with)
    {
        const int w = 330, step = 8, high = 38; var t = P.Routes.Track!; float me = P.Routes.Metres, up = 0, lo = 0, hi = 0, rise = 0, fall = 0; int x = mid - w / 2, bx = x + 8, by = 32, n = _land1.Length - 1; Box(x, 6, w, 88); C.Fill(bx, by, w - 16, high, 0); C.Fill(bx + 1, by + 1, w - 18, high - 2, 0x23201B);
        // sixteen metres run together, or a bumpy road is nothing but stripes
        for (int i = 0; i <= n; i++) _land1[i] = (t.Slope(MathF.Min(t.Length, me + i * step)) + t.Slope(MathF.Min(t.Length, me + (i + .5f) * step))) / 2; for (int k = 0; k < 2; k++) { float was = _land1[0]; for (int i = 1; i < n; i++) { float mine = _land1[i]; _land1[i] = (was + mine * 2 + _land1[i + 1]) / 4; was = mine; } }
        for (int i = 0; i < n; i++) { float d = _land1[i] * step; if (d > 0) rise += d; else fall -= d; up += d; lo = MathF.Min(lo, up); hi = MathF.Max(hi, up); }
        float scale = (high - 12) / MathF.Max(hi - lo, 14); up = 0; for (int i = 0; i < n; i++) { up += _land1[i] * step; int b = 5 + (int)((up - lo) * scale); C.Fill(bx + 1 + i * 2, by + high - 1 - b, 2, b, s_steep[Steep(_land1[i])]); C.Fill(bx + 1 + i * 2, by + high - 1 - b, 2, 1, Tint.White, 110); }
        float slope = P.Routes.Slope, wind = t.Wind(me, P.Riding.Ahead) * 3.6f; D.Text(D.Bold, $"{(int)MathF.Round(slope * 100)}%", x + 9, 12, slope > .045f ? 0xFFB060 : slope < -.015f ? 0x90C0FF : Tint.White); D.Middle(D.Bold, P.Routes.Outing != null ? P.Routes.Stretch : $"With {Race.Others} others", x, 12, w, Tint.White); D.Right(D.Small, P.Routes.Outing != null ? $"{RouteWords.Minutes(P.Routes.Left)} left" : $"next {n * step / 50 * 50} m", x + w - 9, 14, 0xC8C0B0);
        var on = t.On(Lies.Hill, me); var next = t.Route.Parts.Where(p => p.What == Lies.Hill && p.From * t.Length > me).OrderBy(p => p.From).FirstOrDefault(); float far = next.What == Lies.Hill && next.Name != null ? next.From * t.Length - me : float.MaxValue; static int Tens(float m) => (int)(m / 10) * 10;
        string says = on is { } hill ? $"{hill.Name}, {Tens(hill.To * t.Length - me)} m to the top" : far < n * step ? $"{next.Name} in {Tens(far)} m" : MathF.Abs(wind) > 12 ? $"Wind {(wind > 0 ? "in your face" : "at your back")}, {MathF.Abs(wind):0} km/h" : rise + fall < 6 ? "Flat for a while" : $"{rise:0} m up and {fall:0} m down"; D.Middle(D.Bold, says, x, 76, w, on != null ? Tint.Yellow : Tint.White); return 98;
    }

    /// <summary>Names of the nearest few, the one who keeps the wind off in the colour the panel has for them. Nobody's lies under a part of the screen or on another's.</summary>
    void GroupNames(Race with)
    {
        if (P.Routes.Track is not { } t || Pane != Pane.None) return; var me = with.You; List<(int X, int Y, int W)> taken = [];
        foreach (var o in with.Field.Where(o => o.Done == null && o.Metres > me.Metres - (MathF.Abs(o.Across - me.Across) > .7f ? 1.5 : -.5) && o.Metres < me.Metres + 16).OrderBy(o => me.Behind?.Number != o.Number).ThenBy(o => Math.Abs(o.Metres - me.Metres)))
        {
            // over the head, which is well ahead of the saddle
            var seen = with.Seen(o); if (!On(t.At(seen.Metres + .7f, seen.Across).At + Vector3.UnitY * 2.05f, out int x, out int y, out _)) continue; int w = D.Plain.Wide(o.Who.Name); y -= 12;
            if (y < _low + 2 && Math.Abs(x - Math.Max(Mid, W / 2)) < PushW / 2 + w / 2 + 20 || x - w / 2 < 200 && y < 480 || x + w / 2 > W - 176 && y < 330 || y > Tall - 40 || taken.Any(a => Math.Abs(a.X - x) < (a.W + w) / 2 + 6 && Math.Abs(a.Y - y) < 14)) continue;
            taken.Add((x, y, w)); D.Middle(D.Plain, o.Who.Name, x - 90, y, 180, me.Behind?.Number == o.Number ? NearG : Tint.White); if (taken.Count == 4) return;
        }
    }

    /// <summary>One button into the group; in it, one that changes its pace.</summary>
    void GroupButtons(Action<string, string, string, Action, string> button)
    {
        if (P.Now.OnFoot) return; int at = (int)P.Group, next = (at + 1) % Play.Groups.Length;
        if (P.Company == null) button("Automatic ride", "Ride", "with a group", () => P.Automatic(P.Group), $"With {Race.Others} others. You only pedal:\nthe way, the bends and the brakes are done for you");
        else button($"Group pace: {Play.Groups[at].Name}", "Change to", Play.Groups[next].Name, () => P.Automatic((Pace1)next), Play.Groups[at].Says.Replace(". ", ".\n") + $"\nPress for {Play.Groups[next].Name}");
    }

    [Section("Game", 47, "Automatic ride")]
    void GroupOptions(int x)
    {
        var level = _wants.Group; void To(int i) { if (i == (int)_wants.Group) return; _wants.Group = (Pace1)i; if (P.Company != null) P.Automatic((Pace1)i); else P.Group = (Pace1)i; }
        Pick(x, "How hard they ride", Play.Groups[(int)level].Says, [.. Play.Groups.Select(g => g.Name)], (int)level, 90, To, i => $"{Play.Groups[i].Name}: {Play.Groups[i].Says}"); _why ??= $"{Play.Groups[(int)level].Name}: {Play.Groups[(int)level].Says}";
        // what changed about the riding, the newest first, as much as there is room for
        int w = AllW - 208; foreach (var rules in Physics.History.Reverse())
        {
            var lines = D.Plain.Break(rules.Says, (w - 28) / 2); int h = 38 + lines.Count * 24; if (_ay + h > _till) return; D.Sunk(x, _ay, w, h); string since = DateTime.TryParse(rules.Since, System.Globalization.CultureInfo.InvariantCulture, out var day) ? day.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : rules.Since;
            D.Text(D.Plain, $"How riding works, version {rules.Version}", x + 12, _ay + 3, Tint.Orange, true, 2); D.Right(D.Plain, since, x + w - 12, _ay + 3, 0xB8B0A0, true, 2); for (int i = 0; i < lines.Count; i++) D.Text(D.Plain, lines[i], x + 12, _ay + 29 + i * 24, 0xE0D4B4, true, 2); _ay += h + 4;
        }
    }

    /// <summary>The parts of a page with more of them than fit beside its name: as wide as their words, in as many rows as they need.</summary>
    void Tabs(int x, string[] all, int at, Action<int> does)
    {
        int w = AllW - 208, pad = 18, from = 0; while (from < all.Length)
        {
            int to = from, sum = 0; while (to < all.Length && sum + Wide(to) <= w) sum += Wide(to++); if (all.Length - to == 1 && to - from > 2) sum -= Wide(--to); int bx = x, more = (w - sum) / (to - from);
            for (int i = from; i < to; i++) { int n = i, bw = i == to - 1 ? x + w - bx : Wide(i) + more; Knob(bx, _ay, bw - 3, AllLine - 5, i == at); D.Middle(D.Plain, all[i], bx, _ay + 2, bw - 3, i == at ? Tint.White : Tint.Orange, true, 2); D.Place(bx, _ay, bw - 3, AllLine - 5, new Option("Show", all[i], () => { does(n); Changed?.Invoke(); })); bx += bw; }
            _ay += AllLine - 2; from = to;
        }
        _ay += 4; int Wide(int i) => D.Plain.Wide(all[i]) * 2 + pad;
    }
}
