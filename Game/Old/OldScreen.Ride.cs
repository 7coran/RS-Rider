using System.Numerics;
using Rider.Bike;
using Rider.Body;

namespace Rider.Game.Old;

/// <summary>What somebody sees who only rides: the numbers of the ride, the road ahead and a map. Nothing that wants something, and no chatbox.</summary>
sealed partial class OldScreen
{
    bool _rode, _wasAway, _asksRide; int RideW => Large2 || P.Company != null ? 190 : 150;
    /// <summary>Whether the rider only rides; then all of it is painted here.</summary>
    bool Rides1()
    {
        if (P.JustRiding != _rode) { if (_rode = P.JustRiding) { (_wasAway, _away) = (_away, true); Pane = Pane.None; D.Forget(); } else _away = _wasAway; _asksRide = false; }
        if (!_rode) return false;
        // a click on the ground leads there, and the ride goes on from there
        { float px = D.X / (float)W * 2 - 1, py = 1 - D.Y / (float)Tall * 2; var ray = Vector3.Normalize(_eye.Ahead + _eye.Right * (px / _eye.Fx) + _eye.Up * (py / _eye.Fy)); if (ray.Y < -0.03f) { var to = _eye.At + ray * MathF.Min(90, (P.Riding.At.Y - _eye.At.Y) / ray.Y); D.Place(0, 0, W, Tall, new Option(P.Afoot ? "Walk here" : "Ride here", "", () => P.Lead(to))); } else D.Place(0, 0, W, Tall); }
        RaceNames(); int y = Figures(); if (P.Routes is { Race: not null, Now: RouteRide.Stage.On or RouteRide.Stage.Waits }) { RaceBoard(y); y += P.Company != null ? GroupH + 4 : 134; } if (!P.Menu.Shown) y = BesideBox(6, y, RideW); Reached(y);
        int mid = Math.Max(Mid, Math.Min(W / 2, RideW + 14 + PushW / 2)), top = 6; var r = P.Riding; var now = P.Now;
        if (P.Routes.Now == RouteRide.Stage.On) { if (!P.Menu.Shown) top = P.Company is { } on ? GroupRoad(mid, on) : Strip(mid); } else if (!P.Menu.Shown) top = Land(mid);
        if (P.Need.Must && !P.Menu.Shown) top = PushBar(mid, top); top = CoachSays(mid, top); _low = top + 6;
        if (now.Easing is Easing.RiderStopped or Easing.LegsEmpty or Easing.LegsBogged or Easing.HeartHigh) { string easy = now.Easing switch { Easing.RiderStopped => "Pedals let go", Easing.HeartHigh => "Pulse high, easing", _ => "Lighter for a moment" }; int w = D.Plain.Wide(easy) + 20; Box(mid - w / 2, top, w, 20); D.Middle(D.Plain, easy, mid - w / 2, top + 4, w, Tint.Yellow); top += 24; }
        // the ways of a junction only for hands that want one: whoever holds still is never asked
        string steers = P.Steers; if (MathF.Abs(now.Steer) > 0.2f || steers != "") _leans = _clock; var ways = r.Ways(); if (P.Company == null && (_clock - _leans < 2.5 || r.Picked) && P.Choices.Length == 0 && ways.Length > 1 && r.ToNext < r.Within && Pane == Pane.None) { Ways(mid, top + 4, ways); top += 40; }
        Told2(mid, top + 4, steers);
        int wy = Math.Max(112, top + 40); if (P.Time < P.BigUntil && P.Big != "" && P.BigUntil > P.RidesSince) D.Middle(D.Large, P.Big, mid - 250, wy, 500, Tint.Orange); else if (P.Time < P.Routes.WordUntil && !P.Menu.Shown) D.Middle(D.Large, P.Routes.Word, mid - 250, wy, 500, Tint.Yellow);
        Round(); if (First is { Began: true, Open: false } begun) Movers(begun, W - 117, 178);
        int bx = W - 168, by = 210; void Button(string name, string verb, string what, Action does, string tip) { if (!_away && by > PY - 30) return; if (D.Button(bx, by, 162, 24, name, false, verb, what, does)) D.Tip(tip); by += 27; }
        GroupButtons(Button); Button("Adventure (G)", "Switch", "to the adventure", P.Change, "Quests, skills and everybody who wants something.\nThe ride goes on without a stop"); Button("Routes (R)", "Choose", "a route", P.Menu.Open, "Routes and races. They begin at once"); if (P.Training.Run is { } run) Button("End the workout", "End", run.Workout.Name, P.Training.Leave, "What you rode counts all the same"); else if (P.Routes.Now != RouteRide.Stage.None) Button(P.Company != null ? "Leave the group" : "Leave the route", "Leave", P.Routes.Track!.Route.Name, P.Routes.Leave, P.Company != null ? "You ride on alone, at your own pace" : "It waits for you. The ride goes on");
        // real news, one line for a few seconds: a race won, a trainer that has to be calibrated, a ride that couldn't be saved
        if (!TalksBeside(mid) && P.Chat.Count > 0 && P.Chat[^1] is { In: Channel.Game } l && l.At > P.RidesSince && P.Time - l.At < 6 + l.Text.Length * 0.04) { var lines = D.Bold.Break(l.Text, 460); int w = lines.Max(t => D.Bold.Wide(t)) + 28, h = lines.Count * 16 + 14, x = mid - w / 2, ny = Tall - h - 40; Box(x, ny, w, h); for (int i = 0; i < lines.Count; i++) D.Middle(D.Bold, lines[i], x, ny + 8 + i * 16, w, Tint.White); }
        SideGame(); return true;
    }
    int _reached; double _reachedAt = -100; bool _reaches;
    /// <summary>A level while just riding: one small line for five seconds, no sound and nothing to press. Several wait for each other.</summary>
    void Reached(int y)
    {
        var all = P.Outing.Levels; if (_reached > all.Length) (_reached, _reaches) = (all.Length, false);
        if (_reaches && _clock - _reachedAt > 5) { _reached++; _reaches = false; } if (_reached >= all.Length) return; if (!_reaches) (_reaches, _reachedAt) = (true, _clock);
        var (s, l) = all[_reached]; Box(6, y, RideW, 24); C.Mid(Art[Small1(s)], 13, y + 4, 16, 16); D.Text(D.Bold, $"{s} {l}", 36, y + 6, Tint.Yellow);
    }
    /// <summary>Who takes the turns, and how strongly left and right count.</summary>
    void SteerOptions(int x)
    {
        Tick(x, "Auto-travel", $"Every turn is taken for you. Experience, coins and rare finds are {Play.Less} less meanwhile, never your kilometres. Just riding, routes and races cost nothing.", P.Travels, () => P.Travel(!P.Travels));
        void Strong(string name, string why, float now, Action<float> set) => Set(x, name, why, $"{now * 100:0}%", d => set(Math.Clamp(MathF.Round(now * 10 + d) / 10, 0.5f, 2)));
        Strong("Steering on the bike", "More: a smaller lean is enough.", _wants.SteerBike, v => _wants.SteerBike = v);
        Strong("Steering on foot", "More: a smaller step or lean is enough.", _wants.SteerFoot, v => _wants.SteerFoot = v);
        Strong("Steering by keys", "More: A and D cross the road more quickly.", _wants.SteerKeys, v => _wants.SteerKeys = v);
    }
    /// <summary>A word about left and right, where the signs of the junction are.</summary>
    void Told2(int mid, int y, string text) { if (text == "" || Pane != Pane.None) return; int w = D.Bold.Wide(text) + 24; Box(mid - w / 2, y, w, 22); D.Middle(D.Bold, text, mid - w / 2, y + 5, w, Tint.Yellow); if (P.Rounding > 0) C.Fill(mid - w / 2 + 1, y + 19, (int)((w - 2) * P.Rounding), 2, Tint.Yellow); }
    double _leans = -10;
    /// <summary>Points of the way that will be taken.</summary>
    IEnumerable<Vector3> WayOn()
    {
        if (P.Routes is { Now: RouteRide.Stage.On, Track: { } t }) { for (float m = P.Routes.Metres; m < MathF.Min(t.Length, P.Routes.Metres + 260); m += 5) yield return t.At(m).At; }
        else if (P.Routes.Now == RouteRide.Stage.None && P.Wish == null) foreach (var at in P.Free.Line(200)) yield return at;
    }

    /// <summary>The numbers of the ride, large enough for somebody who sits on a bike a metre and a half away; as large as everything else for whoever sits at the desk.</summary>
    /// <returns>Where they end.</returns>
    int Figures()
    {
        var n = P.Now; var sum = P.Outing; bool foot = P.Afoot, keys = P.ByKeys; const int x = 6; int y = 6; float e = n.Effort; bool far = Large2; int big = far ? 3 : 2, line = far ? 26 : 16;
        var (zone, ink) = e < 0.02f ? ("", 0x8A8A8A) : e < 0.55f ? ("Easy", 0x9A9A9A) : e < 0.76f ? ("All day", 0x3E7BD0) : e < 0.91f ? ("Tempo", 0x35A045) : e < 1.06f ? ("Threshold", 0xE0C020) : e < 1.21f ? ("Very hard", 0xE07A20) : ("All out", 0xD02A20);
        int low = far ? 54 : 42; Box(x, y, RideW, low + 20); string large = foot ? $"{e * 100:0}" : $"{e * n.Ftp:0}"; D.Text(D.Bold, large, x + 9, y + 7, Tint.Yellow, true, big); int lx = x + 12 + D.Bold.Wide(large) * big; D.Text(D.Bold, foot ? "%" : "W", lx, y + (far ? 31 : 19), 0xE8DCB8);
        D.Right(D.Bold, foot ? "effort" : $"{e * n.Ftp / P.Bike.Rider.Mass:0.0} W/kg", x + RideW - 9, y + (far ? 10 : 7), Tint.White); D.Right(D.Bold, zone, x + RideW - 9, y + (far ? 27 : 23), ink);
        D.Bar(x + 8, y + low, RideW - 16, 11, e / 1.6f, ink, 0x23201B); C.Fill(x + 8 + (int)((RideW - 16) / 1.6f), y + low, 1, 11, Tint.White, 170); y += low + 24;
        List<(string Name, string Value, string Unit)> rows = keys ? [] : [foot ? ("Steps", $"{Feet?.Pace ?? n.Cadence * 2:0}", "a min") : ("Cadence", $"{n.Cadence:0}", "rpm")]; if (n.Heart > 0) rows.Add(("Heart", $"{n.Heart:0}", "bpm")); if (n.Gear > 0 && !foot) rows.Add(("Gear", $"{n.Gear}", $"of {Bike.Gears.Count}"));
        rows.Add(("Speed", $"{P.Speed * 3.6f / (n.OnFoot ? RunModel.Reach : 1):0.0}", "km/h")); rows.Add(("Distance", $"{sum.Metres / (n.OnFoot ? RunModel.Reach : 1) / 1000:0.00}", "km")); rows.Add(("Climb", $"{sum.Climb:0}", "m")); rows.Add(("Time", RouteRide.Time(Math.Floor(sum.Seconds)), ""));
        if (P.ByKeys) rows.Add(("Keyboard", $"{Play.Keyed * 100:0}", "% pay")); int h = rows.Count * line + 8; Box(x, y, RideW, h);
        for (int i = 0; i < rows.Count; i++) { int ry = y + 5 + i * line, drop = far ? 8 : 0; var (name, value, unit) = rows[i]; D.Text(D.Plain, name, x + 9, ry + drop, 0xE0D4B4); int ux = x + RideW - 9; if (unit != "") { D.Text(D.Small, unit, ux - 31, ry + drop + (far ? 3 : 1), 0xC8C0B0); ux -= 35; } D.Right(D.Bold, value, ux, ry, name == "Keyboard" ? Tint.Orange : Tint.White, true, far ? 2 : 1); }
        return y + h + 4;
    }

    readonly float[] _land1 = new float[157];
    /// <summary>The road ahead of a free ride: how steep it is and gets, as high as the strip of a route.</summary>
    int Land(int mid)
    {
        const int w = 330, step = 8; int x = mid - w / 2, bx = x + 8, by = 32, bh = 38; Box(x, 6, w, 88); P.Free.Ahead(_land1, step); for (int k = 0; k < 2; k++) { float was = _land1[0]; for (int i = 1; i < _land1.Length - 1; i++) { float mine = _land1[i]; _land1[i] = (was + mine * 2 + _land1[i + 1]) / 4; was = mine; } } float slope = P.Routes.Slope; int pct = (int)MathF.Round(slope * 100);
        // the strip shows what the legs will feel; the way behind it is known only while no hand takes another
        C.Fill(bx, by, w - 16, bh, 0); C.Fill(bx + 1, by + 1, w - 18, bh - 2, 0x23201B); float up = 0, lo = 0, hi = 0; foreach (float s in _land1) { up += s * step; lo = MathF.Min(lo, up); hi = MathF.Max(hi, up); }
        float scale = (bh - 12) / MathF.Max(hi - lo, 14); up = 0; for (int i = 0; i < _land1.Length - 1; i++) { up += _land1[i] * step; int b = 5 + (int)((up - lo) * scale), ink = s_steep[Steep(_land1[i])]; C.Fill(bx + 1 + i * 2, by + bh - 1 - b, 2, b, ink); C.Fill(bx + 1 + i * 2, by + bh - 1 - b, 2, 1, Tint.White, 110); }
        D.Text(D.Bold, $"{pct}%", x + 9, 12, slope > 0.045f ? 0xFFB060 : slope < -0.015f ? 0x90C0FF : Tint.White); D.Right(D.Small, $"next {(_land1.Length - 1) * step / 50 * 50} m", x + w - 9, 14, 0xC8C0B0);
        var climb = P.Free.Climb; float me = P.Free.Metres, off = climb.From - me; string says = P.Wish != null ? $"To {Called(P.Wish)}" : off > 0 ? off < 1200 ? $"{climb.Name} in {(int)(off / 10) * 10} m" : "Flat for a while" : $"{climb.Name}, {(int)((climb.To - me) / 10) * 10} m to the top";
        D.Middle(D.Bold, P.Free.Here is { Much: { Length: > 0 }, Climbs: false } ? "Down again" : says, x, 76, w, off <= 0 ? Tint.Yellow : Tint.White);
        if (P.Training.Run is { } run) D.Middle(D.Small, run.Workout.Name, x + 60, 14, w - 120, Tint.Orange); return 98;
    }

    /// <summary>Esc on a ride: what it came to, and where to go from here. Pressed once more it is the first page.</summary>
    bool AsksRide() { if (Sums()) return true; if (_asksRide) { _asksRide = false; return false; } P.Card = null; return _asksRide = true; }
    void RideCard()
    {
        if (!_asksRide && (P.Card == null || P.Time > P.CardUntil) || G.Fight != null || P.Said != null || Pane != Pane.None && !_asksRide) return;
        var s = _asksRide ? P.Outing : P.Card!; void Close() { _asksRide = false; P.Card = null; }
        bool foot = s.OnFoot; List<(string, string)> rows = [(foot ? "Average steps" : "Average", foot ? "" : $"{s.Watts:0} W"), ("Climbed", $"{s.Climb:0} m"), ("Energy", $"{s.Kilojoules:0} kJ")]; if (foot) rows.RemoveAll(r => r.Item1 is "Average steps" or "Energy");
        var learnt = s.Learnt.Take(8).ToArray(); int w = 380, h = 116 + rows.Count * 17 + (learnt.Length > 0 ? 26 + learnt.Length * 16 : 0) + (_asksRide ? 40 : 6), x = Mid - w / 2, y = 108;
        Paper(x, y, w, h, Close); D.Middle(D.Large, _asksRide ? "Your ride so far" : "Your ride", x, y + 14, w, Tint.Name, false); int ly = y + 44;
        D.Middle(D.Bold, $"{Play.Far(s.Metres, foot)} in {RouteRide.Time(Math.Floor(s.Seconds))}", x, ly, w, 0x000080, false, Large2 ? 2 : 1); ly += Large2 ? 36 : 24;
        foreach (var (a, b) in rows) { D.Text(D.Plain, a, x + 90, ly, 0, false); D.Right(D.Bold, b, x + w - 90, ly, 0x5A3A10, false); ly += 17; }
        if (learnt.Length > 0) { ly += 6; D.Middle(D.Bold, "Learnt by the way", x, ly, w, 0x000080, false); ly += 18; }
        foreach (var (k, n) in learnt)
        {
            int up = s.Levels.LastOrDefault(l => l.Skill == k).Level; C.Mid(Art[Small1(k)], x + 52, ly - 2, 16, 16); D.Text(D.Plain, $"{k}", x + 74, ly, 0, false); D.Right(D.Bold, $"+{n:N0} XP", x + 236, ly, 0x5A3A10, false); if (up > 0) D.Right(D.Bold, $"level {up}!", x + w - 52, ly, 0x7F0000, false); ly += 16;
        }
        if (!_asksRide) { D.Place(x, y + 30, w, h - 30, new Option("Close", "", Close)); return; }
        ly = y + h - 38; D.Button(x + 16, ly, 112, 26, "Ride on", false, "Close", "", Close); D.Button(x + 134, ly, 112, 26, "Adventure", false, "Switch", "to the adventure", () => { Close(); P.Change(); P.Card = null; }); D.Button(x + 252, ly, 112, 26, "First page", false, "Leave", "to the first page", () => { Close(); (Finished ?? Leaves)?.Invoke(); });
    }
}
