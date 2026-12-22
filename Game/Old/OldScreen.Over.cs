using System.Numerics;
using Rider.Bike;
using Rider.Body;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game.Old;

/// <summary>What lies over the world itself: names and menus on places and people, words over heads, hitsplats, health, and what the legs are asked for.</summary>
sealed partial class OldScreen
{
    readonly Dictionary<Spot, Vector3> _stand = []; readonly HashSet<string> _gives = []; double _gave = -10;
    const int Brown = 0x463D32;
    /// <summary>The brown see-through box that everything about the ride stands in.</summary>
    void Box(int x, int y, int w, int h) { C.Fill(x, y, w, h, Brown, 175); C.Edge(x, y, w, h, 0x2A231B, 220); C.Edge(x + 1, y + 1, w - 2, h - 2, 0x5F5342, 160); }

    /// <summary>A point of the world on the canvas.</summary>
    bool On(Vector3 at, out int x, out int y, out float far) { bool there = Hud.Find(_eye, at, out var p, out far); (x, y) = ((int)(p.X / Renderer.Width * W), (int)(p.Y / Renderer.Height * Tall)); return there && x > -40 && y > -40 && x < W + 40 && y < Tall + 40; }

    static string Verb(Spot s) => s.Kind switch
    {
        "talk" => "Talk-to", "contract" => "Assignment", "bank" => "Bank", "exchange" => "Trade", "foe" => "Attack", "home" => "Build", "sawmill" => "Buy-plank", "patch" => "Rake",
        _ => s.What switch { "mine" or "mine_essence" => "Mine", "chop" => "Chop down", "smelt" => "Smelt", "runes" => "Craft-rune", "steal" => "Steal-from", "fish" => "Net", "fire" => "Light", "fletch" => "Fletch", "brew" => "Brew", "herbpick" => "Pick", "hunt" => "Track", var w when w.StartsWith("cook") => "Cook", var w when w.StartsWith("bury") => "Pray-at", _ => "Use" },
    };
    string Named(Spot s) => s.Kind == "foe" ? Foes.Of(s.What).Name + Level(Foes.Of(s.What).Combat) : s.Kind == "job" ? s.What switch { "mine" => "Rocks", "chop" => "Tree", "smelt" => "Furnace", "runes" => "Altar", "fish" => "Fishing spot", "steal" => "Stall", "fire" => "Fire", var w when w.StartsWith("cook") => "Range", var w when w.StartsWith("bury") => "Altar", _ => Cap(s.Say) } : Called(s);
    /// <summary>Green for the weak and red for those who would eat you.</summary>
    string Level(int level) { int d = level - H.Combat; string c = d < -9 ? "00ff00" : d < -6 ? "40ff00" : d < -3 ? "80ff00" : d < 0 ? "c0ff00" : d == 0 ? "ffff00" : d < 4 ? "ffb000" : d < 7 ? "ff7000" : d < 10 ? "ff3000" : "ff0000"; return $" <{c}>(level-{level})</>"; }

    void World()
    {
        if (P.Time - _gave > 2) { _gave = P.Time; _gives.Clear(); foreach (var q in G.Journal.Offers) _gives.Add(q.Giver); }
        // the ground: a click on it rides there
        float down = 0; Vector3 ground = default; { float px = D.X / (float)W * 2 - 1, py = 1 - D.Y / (float)Tall * 2; var ray = Vector3.Normalize(_eye.Ahead + _eye.Right * (px / _eye.Fx) + _eye.Up * (py / _eye.Fy)); down = ray.Y; if (ray.Y < -0.03f) ground = _eye.At + ray * MathF.Min(90, (P.Riding.At.Y - _eye.At.Y) / ray.Y); }
        List<Option> all = []; if (P.Offer != null && P.Said == null) all.Add(P.Offer.StartsWith("Talk to ") ? new("Talk-to", Cap(P.Offer[8..]), P.Go, Tint.Person) : new(P.Offer, "", P.Go));
        // whoever and whatever stands under the mouse
        bool busy = G.Fight != null; foreach (var (s, at) in busy ? [] : _stand)
        {
            if (Vector3.DistanceSquared(at, P.Riding.At) > 70 * 70 || !On(at, out int x, out int y, out float far)) continue; float tall = _land.Tall(s); int h = (int)Math.Clamp(tall * _eye.Fy * Tall / 2 / MathF.Max(far, 1), 14, 240), w = Math.Max(16, h / 2);
            if (D.X < x - w / 2 || D.X > x + w / 2 || D.Y < y - 6 || D.Y > y + h) continue; var spot = s; bool here = P.Here == s && P.Offer != null;
            all.Insert(here ? 0 : all.Count, new(Verb(s), Named(s), () => { if (P.Here == spot && spot.Kind is "bank" or "exchange") P.Opens?.Invoke(spot.Kind); else P.Do(spot); }, s.Kind is "talk" or "contract" or "foe" ? Tint.Person : Tint.Object)); all.Add(new("Lead me to", Named(s), () => P.Lead(spot), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object)); all.Add(new("Examine", Named(s), () => P.Put(Look(spot)), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object));
        }
        if (down < -0.03f) all.Add(new("Ride here", "", () => { P.Lead(ground); }));
        if (all.Count > 0 && _spell == null) D.Place(0, 0, W, Tall, all.ToArray()); else D.Place(0, 0, W, Tall);
        if (D.Hand.Pressed && !D.MenuOpen) _click = (D.X, D.Y, _clock, all.Count > 1);
        if (busy) { Struck(); return; }

        // names of what is near; whoever has something to say has a yellow arrow
        int tags = 0; List<(int X, int Y, int W)> taken = []; foreach (var (s, at) in _stand.OrderBy(q => Vector3.DistanceSquared(q.Value, P.Riding.At)))
        {
            float d = Vector3.Distance(at, P.Riding.At); if (d > 46 || tags >= 6) break; if (!On(at + Vector3.UnitY * 0.25f, out int x, out int y, out _)) continue; bool goal = s == P.Goal; if (!goal && d > 6 && _land.Free(P.Riding.At, at) < 0.85f) continue; string name = s.Kind == "foe" ? Foes.Of(s.What).Name : Called(s);
            int wide = Math.Max(20, D.Small.Wide(name)); if (Under(x, y, wide) || taken.Any(t => Math.Abs(t.X - x) < (t.W + wide) / 2 + 4 && Math.Abs(t.Y - y) < 24)) continue; tags++; taken.Add((x, y, wide)); string sign = Sign(s) ?? ""; if (sign != "" && s.Kind != "foe") C.Show(Art[sign], x - 8, y - 28, 255); D.Middle(D.Small, name, x - 80, y - 11, 160, s.Kind is "talk" or "contract" or "foe" ? Tint.Yellow : Tint.Object);
            if (goal || _gives.Contains(s.What) && s.Kind == "talk") C.Show(Art["hint_arrow"], x - 7, y - (sign != "" ? 50 : 34) + (int)(MathF.Sin((float)_clock * 5) * 3));
        }
        if (P.Called is { } said && P.Time < P.CalledUntil)
        {
            // over the head of whoever stands nearest, or low in the picture when nobody does
            int x = W / 2, y = 150; if (_folk?.Near(P.Riding.At, 14) is { } who && On(who.At + Vector3.UnitY * (who.Tall + 0.4f), out int hx, out int hy, out _)) (x, y) = (Math.Clamp(hx, 170, W - 260), Math.Clamp(hy, 90, 340));
            var lines = D.Bold.Break(said.Says, 300); for (int i = 0; i < lines.Count; i++) D.Middle(D.Bold, lines[i], x - 160, y - (lines.Count - i) * 15, 320, Tint.Yellow);
        }
    }
    /// <summary>Whether a name there would lie under one of the interface's own parts.</summary>
    bool Under(int x, int y, int wide) => y < 40 || y > Tall - 40 || x - wide / 2 < 176 && y < 226 || x + wide / 2 > MX - (_xp ? 200 : 140) && y < 210 || Math.Abs(x - Mid) < 150 + wide / 2 && y < 148 || !_away && x + wide / 2 > PX && y > PY - 4 || x - wide / 2 < ChatW && y > Tall - 168 || Pane != Pane.None && x > WX - 30 && x < WX + PaneW + 30;
    /// <summary>The middle of what is told over the ride: the picture's own, unless the canvas is so narrow that the minimap is in the way.</summary>
    int Mid => W < 1100 ? W / 2 - 40 : W / 2;
    (int X, int Y, double At, bool Thing) _click = (0, 0, -10, false);
    string Look(Spot s) => s.Kind switch { "foe" => Foes.Of(s.What) is var f && f.Says != "" ? f.Says : $"Fighting level {Foes.Of(s.What).Level}. It hasn't noticed you. Yet.", "talk" => $"It's {s.What}. {(_gives.Contains(s.What) ? "They have something on their mind." : "They look busy looking busy.")}", "bank" => "Your money is safe here. So they say.", _ => s.Say + "." };

    // ---- a fight

    readonly List<(bool Foe, int Much, byte Kind, double At, int Slot)> _splats = []; float _dealt, _taken; Fight? _fight; double _hits; int _slot1; double _saw = -10;
    void Struck()
    {
        var f = G.Fight!; if (f != _fight) (_fight, _dealt, _taken, _hits) = (f, f.Dealt, f.Taken, _clock + 0.6);
        float unit = H[Skill.Hitpoints] / f.MaxHealth;
        if (_clock > _hits)
        {
            // every two old ticks what was dealt and taken comes up as one number
            _hits = _clock + 1.2; int slot = _slot1++ % 4; float dealt = f.Dealt - _dealt; int n = (int)MathF.Round(dealt * unit); _splats.Add((true, n, (byte)(n == 0 ? 1 : 0), _clock, slot)); _dealt = f.Dealt; float hurt = f.Taken - _taken; int m = (int)MathF.Round(hurt * unit); if (m > 0) { _splats.Add((false, m, 0, _clock, slot)); _taken = f.Taken; }
        }
        if (P.HitAt > _saw) { _saw = P.HitAt; _splats.Add((false, 0, 1, _clock, 3)); }
        _splats.RemoveAll(s => _clock - s.At > 1.3);
        void Body(bool foe, Vector3 head, float tall, float health)
        {
            if (!On(head, out int x, out int y, out float far)) return; y = Math.Max(y, 74); C.Fill(x - 20, y - 10, 40, 5, 0xC01010); C.Fill(x - 20, y - 10, (int)MathF.Round(40 * Math.Clamp(health, 0, 1)), 5, 0x10C010);
            int mid = y + (int)Math.Clamp(tall * 0.45f * _eye.Fy * Tall / 2 / MathF.Max(far, 1), 10, 140);
            foreach (var s in _splats) if (s.Foe == foe) { var (dx, dy) = (s.Slot % 4) switch { 0 => (0, 0), 1 => (0, -22), 2 => (-15, -11), _ => (15, -11) }; C.Show(Art[s.Kind == 1 ? "splat_miss" : "splat_hit"], x + dx - 12, mid + dy - 11); D.Middle(D.Small, s.Much.ToString(), x + dx - 12, mid + dy - 5, 25, Tint.White); }
        }
        if (Foe is { } them) Body(true, them.At + Vector3.UnitY * (them.Tall + 0.15f), them.Tall, f.FoeHealth / f.Foe.Health); Body(false, P.Riding.At + Vector3.UnitY * 2.05f, 1.9f, f.Health / f.MaxHealth);
        if (H.Praying.FirstOrDefault(p => p.StartsWith("protect_") && p != "protect_item") is { } over && On(P.Riding.At + Vector3.UnitY * 2.1f, out int px, out int py, out _)) C.Show(Art["overhead_" + (over.EndsWith("magic") ? "magic" : over.EndsWith("melee") ? "melee" : "missiles")], px - 12, py - 38);
    }

    // ---- what is told of the ride

    static string BlowWord(Blow b, bool foot) => Fight.Call(b, foot);
    void Over()
    {
        var now = P.Now; int mid = Mid, y = 22; var r = P.Riding;
        if (_wants.Numbers)
        {
            // on foot nobody counts watts: the share of what this player can hold for an hour, steps, and the pace of the real run
            (string, string)[] rows = now.OnFoot ? [("Effort", $"{now.Effort * 100:0}%"), ("Steps", $"{now.Cadence * 2:0}")] : [("Watts", $"{now.Watts:0}"), ("Rpm", $"{now.Cadence:0}")]; List<(string, string)> all = [.. rows, ("Km/h", $"{P.Speed * P.Quick * 3.6f / (now.OnFoot ? RunModel.Reach : 1):0}")]; if (now.Heart > 0) all.Add(("Pulse", $"{now.Heart:0}"));
            Box(4, y, 132, all.Count * 15 + 26); for (int i = 0; i < all.Count; i++) { D.Text(D.Plain, all[i].Item1, 10, y + 5 + i * 15, Tint.White); D.Right(i == 0 ? D.Bold : D.Plain, all[i].Item2, 130, y + 5 + i * 15, i == 0 ? Tint.Yellow : Tint.White); }
            int by = y + all.Count * 15 + 8; float e = now.Effort; int zone = e < 0.55f ? 0x8A8A8A : e < 0.76f ? 0x3E7BD0 : e < 0.91f ? 0x35A045 : e < 1.06f ? 0xE0C020 : e < 1.21f ? 0xE07A20 : 0xD02A20; D.Bar(9, by, 122, 10, e / 1.6f, zone, 0x23201B); C.Fill(9 + (int)(122 / 1.6f), by, 1, 10, Tint.White, 160); y += all.Count * 15 + 30;
        }
        if (Pane == Pane.None && !P.Menu.Shown) Goal(y);
        int top = 6; var f = G.Fight;
        if (f != null) top = FoeBar(mid, f.Foe.Name, f.FoeHealth / f.Foe.Health, $"{MathF.Ceiling(f.FoeHealth * H[Skill.Hitpoints] / f.MaxHealth):0} / {f.Foe.Health * H[Skill.Hitpoints] / f.MaxHealth:0}", f.CanFinish ? "Sprint to finish it!" : f.Foe.Boss ? f.Foe.Says : $"{f.Style}: {Play.StyleHow(f.Style)}");
        else if (G.Doing == Doing.Hunted && G.Chase is { } c) top = FoeBar(mid, "Somebody wants your bags", c.Gap / Chase.Away, $"{(int)c.Gap} m behind you", "Ride!");
        else if (G.Work != null || G.Hunt != null || P.Training.Run is { Done: false }) top = Gauge(mid);
        else if (P.Routes.Now == RouteRide.Stage.On && G.Doing == Doing.Riding && !P.Menu.Shown) top = Strip(mid);
        else if (now.Easing is Easing.RiderStopped or Easing.LegsEmpty or Easing.LegsBogged or Easing.HeartHigh) { string easy = now.Easing switch { Easing.RiderStopped => "Pedals let go", Easing.HeartHigh => "Pulse high, easing", _ => "Lighter for a moment" }; int w = D.Plain.Wide(easy) + 20; Box(mid - w / 2, 6, w, 20); D.Middle(D.Plain, easy, mid - w / 2, 10, w, Tint.Yellow); top = 30; }

        var ways = r.Ways(); if (f == null && G.Doing is Doing.Riding or Doing.Hunted && ways.Length > 1 && r.ToNext < 45 && Pane == Pane.None) Ways(mid, top + 4, ways);
        if (r.Leaving > 0.35f) D.Middle(D.Bold, "Keep holding to turn off. The route waits", mid - 200, 200, 400, Tint.Yellow);

        // what is called out in a fight, and other big words
        if (f != null && f.Until < Fight.Warned && P.Time - P.HitAt > 0.9 && P.Time - P.StruckAt > 0.9)
        {
            string word = BlowWord(f.Next, now.OnFoot); bool soon = f.Until < Fight.Window; int w = Math.Max(150, D.Large.Wide(word) + 30); Box(mid - w / 2, 104, w, 46); D.Middle(D.Large, word, mid - w / 2, 110, w, soon ? 0xFF3020 : Tint.Yellow); D.Bar(mid - w / 2 + 6, 138, w - 12, 7, MathF.Max(0, f.Until) / Fight.Warned, soon ? 0xFF3020 : Tint.Yellow, 0x23201B);
        }
        else if (f != null && P.Time - P.HitAt < 0.9) D.Middle(D.Large, "Dodged!", mid - 150, 112, 300, Tint.Green); else if (f != null && P.Time - P.StruckAt < 0.9) D.Middle(D.Large, "Ouch!", mid - 150, 112, 300, 0xFF3020);
        else if (G.Doing == Doing.Down) { D.Middle(D.Large, "Oh dear, you are dead tired!", mid - 200, 112, 400, 0xFF3020); D.Middle(D.Bold, $"Easy legs for {(int)G.Down + 1} seconds", mid - 200, 140, 400, Tint.Yellow); }
        else if (P.Time < P.BigUntil && P.Big != "") D.Middle(D.Large, P.Big, mid - 250, 112, 500, Tint.Orange); else if (P.Time < P.Routes.WordUntil && !P.Menu.Shown) D.Middle(D.Large, P.Routes.Word, mid - 250, 112, 500, Tint.Yellow);

        // the one thing Enter does now
        if (P.Offer is { } offer && P.Said == null && P.Choices.Length == 0 && !P.Menu.Shown && Pane == Pane.None && !P.Sheet)
        {
            string text = $"<ffffff>Enter:</> {offer}"; int w = D.Bold.Wide(text) + 24, x = mid - w / 2, oy = Tall - ChatH - 23 - 30; bool on = D.Over(x, oy, w, 24); D.Cover(x, oy, w, 24); Box(x, oy, w, 24); if (on) C.Edge(x, oy, w, 24, Tint.Yellow); D.Middle(D.Bold, text, x, oy + 6, w, Tint.Yellow); D.Place(x, oy, w, 24, new Option(offer, "", P.Go));
        }
        // the click itself: yellow on the ground, red on a thing
        float t = (float)(_clock - _click.At); if (t is >= 0 and < 0.35f) { int size = 7 - (int)(t * 12), ink = _click.Thing ? 0xFF2010 : Tint.Yellow; for (int i = -size; i <= size; i++) for (int k = 0; k < 2; k++) { C.Dot(_click.X + i + k, _click.Y + i, ink); C.Dot(_click.X + i + k, _click.Y - i, ink); } }
    }

    void Goal(int y)
    {
        var p = P; string name = p.GoalName, text = p.GoalText, far = G.Doing != Doing.Riding || p.Goal == null || p.Riding.Goal == null ? "" : p.Riding.GoalBehind ? "Behind you: Down turns round" : $"{(int)p.Riding.GoalFar / 10 * 10} m";
        if (p.Routes.Now is RouteRide.Stage.ToStart or RouteRide.Stage.Waits && p.Routes.Detour == null) (name, text, far) = (p.Routes.Now == RouteRide.Stage.ToStart ? "Way to the start" : "It waits for you", p.Routes.Track!.Route.Name, G.Doing != Doing.Riding ? "" : p.Riding.GoalBehind ? "Behind you: Down turns round" : $"{(int)p.Routes.ToGo / 10 * 10} m");
        else if (p.Routes.Now == RouteRide.Stage.On) far = "";
        if (name == "" || G.Fight != null || p.Routes.Now == RouteRide.Stage.On && name == "Get stronger") return; const int w = 168; var head = D.Bold.Break(name, w - 14); var body = D.Plain.Break(text, w - 14); var riddle = p.Scroll is { } s ? D.Plain.Break(s, w - 14) : []; int h = head.Count * 14 + body.Count * 14 + (far != "" ? 16 : 0) + (riddle.Count > 0 ? riddle.Count * 13 + 20 : 0) + 11;
        Box(4, y, w, h);
        // a click on it rides there and does it
        if (p.Goal is { } goal && G.Doing == Doing.Riding && p.Routes.Now == RouteRide.Stage.None && D.Over(4, y, w, h)) { D.Cover(4, y, w, h); C.Edge(4, y, w, h, Tint.Yellow); D.Place(4, y, w, h, new Option("Go", Called(goal), () => p.Do(goal), Tint.Object)); D.Tip("Ride there and do it"); }
        int ly = y + 5; foreach (string l in head) { D.Text(D.Bold, l, 11, ly, Tint.Orange); ly += 14; } foreach (string l in body) { D.Text(D.Plain, l, 11, ly, Tint.White); ly += 14; } if (far != "") { D.Text(D.Plain, far, 11, ly + 1, p.Riding.GoalBehind ? 0xFF6040 : Tint.Green); ly += 16; }
        if (riddle.Count > 0) { D.Text(D.Bold, "Clue scroll", 11, ly + 4, Tint.Orange); ly += 19; foreach (string l in riddle) { D.Text(D.Plain, l, 11, ly, 0xE8DCB8); ly += 13; } }
    }

    int FoeBar(int mid, string name, float part, string numbers, string under)
    {
        const int w = 244; int x = mid - w / 2; var lines = D.Small.Break(under, w - 10); Box(x, 6, w, 42 + (under == "" ? 0 : lines.Count * 12)); D.Middle(D.Bold, name, x, 11, w, Tint.Orange); D.Bar(x + 6, 26, w - 12, 17, part, 0x178A17, 0x8A1414); D.Middle(D.Plain, numbers, x, 29, w, Tint.White); if (under != "") for (int i = 0; i < lines.Count; i++) D.Middle(D.Small, lines[i], x, 46 + i * 12, w, Tint.Yellow); return 50 + lines.Count * 12;
    }

    /// <summary>What work, a hunt or a workout asks of the legs, and how well they do it.</summary>
    int Gauge(int mid)
    {
        const float Most = 1.6f; const int w = 300; int x = mid - w / 2, bx = x + 10, bw = w - 20; var now = P.Now; float low = 0, high = 0, part = 0; string call = "", left = "", right = ""; bool good = true;
        if (G.Work is { } k)
        {
            var s = k.Way.At(k.Time); (low, high, good, part) = (s.Low * k.Hard, s.High * k.Hard, k.In, k.Groove); double rest = k.Way.Seconds, t = k.Time % rest; foreach (var q in k.Way.Round) { if (t < q.Seconds) { rest = q.Seconds - t; break; } t -= q.Seconds; }
            call = $"{(now.OnFoot ? s.CallOnFoot : s.Call)}  {(int)Math.Ceiling(rest)}"; string ask = s.Ask(now.OnFoot); left = now.Effort < low ? "More" : now.Effort > high ? "Less" : ask != "" ? ask : "Just right"; right = $"{k.Job.Name} {(int)(k.Done * 100)}%";
        }
        else if (G.Hunt is { } hunt) { (low, high) = hunt.Band; (good, part, call) = (hunt.In, hunt.Held / hunt.Need, hunt.Call); left = hunt.Phase == Stalk.Rest ? "" : $"{hunt.Gap:0} m ahead"; right = $"{hunt.Prey.Name} {(int)(part * 100)}%"; }
        else if (P.Training.Run is { } run)
        {
            float want = run.Target, room = MathF.Max(0.07f, want * 0.08f); var b = run.Block; good = b.Free || MathF.Abs(now.Effort - want) <= room; int sec = (int)MathF.Ceiling(run.Left); (low, high) = b.Free ? (0.96f, Most) : (MathF.Max(0, want - room), want + room);
            call = run.Waiting ? "It goes on when you do" : (b.Free ? "As hard as you like" : now.OnFoot ? $"{want * 100:0}% effort" : $"{want * now.Ftp:0} watts") + $"  {sec / 60}:{sec % 60:00}"; left = b.Cadence > 0 && !now.OnFoot ? $"{b.Cadence:0} rpm" : good ? "Just right" : now.Effort < want ? "More" : "Less"; right = $"{run.Workout.Name} {run.Index + 1} of {run.Workout.Blocks.Count}"; part = run.At / MathF.Max(1, b.Seconds);
        }
        Box(x, 6, w, 72); D.Middle(D.Bold, call, x, 11, w, good ? Tint.Green : Tint.Yellow); C.Fill(bx, 28, bw, 16, 0); C.Fill(bx + 1, 29, bw - 2, 14, 0x23201B);
        int a = bx + (int)(bw * Math.Clamp(low / Most, 0, 1)), z = bx + (int)(bw * Math.Clamp(high / Most, 0, 1)); C.Fill(a, 29, z - a, 14, good ? 0x178A17 : 0x7A5A10); C.Fill(a, 29, 1, 14, Tint.White, 140); C.Fill(z - 1, 29, 1, 14, Tint.White, 140);
        int n = bx + (int)(bw * Math.Clamp(now.Effort / Most, 0, 1)); C.Fill(n - 2, 26, 5, 20, 0); C.Fill(n - 1, 27, 3, 18, Tint.White);
        D.Bar(bx, 48, bw, 8, part, 0xE0A020, 0x23201B); D.Text(D.Plain, left, bx, 60, Tint.White); D.Right(D.Plain, right, bx + bw, 60, Tint.Orange); return 80;
    }

    static readonly int[] s_steep = [0x3E7BD0, 0x5A8A3A, 0xC8B030, 0xD88A28, 0xD05020, 0xB01818];
    static int Steep(float s) => s < -0.015f ? 0 : s < 0.015f ? 1 : s < 0.035f ? 2 : s < 0.055f ? 3 : s < 0.075f ? 4 : 5;
    /// <summary>The hills of a route from one point of it to another, coloured by how steep they feel.</summary>
    void Hills(Track t, int x, int y, int w, int h, float from, float to, float me, float? mine, float? pacer)
    {
        C.Fill(x, y, w, h, 0); C.Fill(x + 1, y + 1, w - 2, h - 2, 0x23201B); int n = (w - 2) / 2; Span<float> up = stackalloc float[n], slope = stackalloc float[n]; float at = 0, lo = 0, hi = 0, step = (to - from) / n;
        for (int i = 0; i < n; i++) { slope[i] = (t.Slope(from + (i + 0.25f) * step) + t.Slope(from + (i + 0.75f) * step)) / 2; at += slope[i] * step; up[i] = at; lo = MathF.Min(lo, at); hi = MathF.Max(hi, at); }
        float scale = (h - 10) * 0.86f / MathF.Max(hi - lo, MathF.Max(25, (to - from) * 0.012f));
        for (int i = 0; i < n; i++) { int b = 4 + (int)((up[i] - lo) * scale), ink = s_steep[Steep(slope[i])]; C.Fill(x + 1 + i * 2, y + h - 1 - b, 2, b, ink); C.Fill(x + 1 + i * 2, y + h - 1 - b, 2, 1, Tint.White, 110); }
        foreach (var (p, a, _) in t.Asks) if (a >= from && a <= to) C.Fill(x + 1 + (int)((a - from) / (to - from) * (w - 3)), y + 1, 1, h - 2, p.What == Lies.Foe ? 0xFF2010 : Tint.Yellow, 170);
        void Dot(float? a, string dot) { if (a is { } m && m >= from && m <= to) { int dx = x + 1 + (int)((m - from) / (to - from) * (w - 3)); C.Fill(dx, y + 1, 1, h - 2, Tint.White, dot == "dot_player" ? 220 : 90); C.Show(Art[dot], dx - 2, y + 2); } }
        Dot(mine, "dot_friend"); Dot(pacer, "dot_npc"); Dot(me, "dot_player");
    }
    static string Km(float metres, bool foot) => foot ? $"{metres / RunModel.Reach / 1000:0.0} km on foot" : $"{metres / 1000:0.0} km";
    int Strip(int mid)
    {
        const int w = 330; int x = mid - w / 2; var r = P.Routes; var t = r.Track!; float me = r.Metres, from = t.Length <= 2600 ? 0 : Math.Clamp(MathF.Floor((me - 350) / 25) * 25, 0, t.Length - 2600), to = MathF.Min(t.Length, from + 2600); bool foot = P.Now.OnFoot; int laps = t.LapEnds.Length; float left = t.Length - me;
        Box(x, 6, w, 88); D.Text(D.Plain, (laps > 1 ? $"Lap {t.LapAt(me) + 1} of {laps}, " : "") + (left > 1000 ? Km(left, foot) + " to go" : $"{(int)(left / 10) * 10} m to go"), x + 8, 11, Tint.White); D.Right(D.Bold, r.Clean ? RouteRide.Time(Math.Floor(r.Clock)) : "no time", x + w - 8, 11, Tint.Yellow);
        Hills(t, x + 8, 27, w - 16, 34, from, to, me, r.Clean && r.Mine != null ? r.Mine.At((float)r.Clock) : null, r.Clean && r.Pacer != null ? r.Pacer.At((float)r.Clock) : null);
        float slope = r.Slope; string said = $"{(int)MathF.Round(slope * 100)}%  "; int ink = Tint.White;
        if (r.Asking >= 0) { var (part, _, end) = t.Asks[r.Asking]; bool good = RouteRide.Good(part.What, P.Now); D.Bar(x + 8, 64, w - 16, 7, r.AskGoes, good ? 0x178A17 : 0xE0A020, 0x23201B); said = $"{part.Name}: {RouteRide.How(part.What, foot)}  {(int)MathF.Max(0, end - me)} m"; ink = good ? Tint.Green : Tint.Yellow; }
        else
        {
            void Gap(string who, float? s, int gx, bool end) { if (s is not { } v) return; string g = $"{who} {(v >= 0 ? "+" : "-")}{(MathF.Abs(v) >= 60 ? RouteRide.Time(MathF.Abs(v)) : $"{MathF.Abs(v):0}")}"; if (end) D.Right(D.Small, g, gx, 63, v >= 0 ? Tint.Green : 0xFF6040); else D.Text(D.Small, g, gx, 63, v >= 0 ? Tint.Green : 0xFF6040); }
            Gap(r.PacerName, r.Lead(r.Pacer), x + 8, false); Gap("Your best", r.Lead(r.Mine), x + w - 8, true);
            if (t.On(Lies.Hill, me) is { } hill) said += $"{hill.Name}  {(int)((hill.To * t.Length - me) / 10) * 10} m left"; else if (t.On(Lies.Mud, me) is { } mud) said += $"{mud.Name}: heavy going, {(int)((mud.To * t.Length - me) / 10) * 10} m left";
            else
            {
                float next = float.MaxValue; string says = ""; void Soon(float at, string what) { if (at > me && at < next && at < me + 400) (next, says) = (at, what); }
                foreach (var q in t.Route.Parts) if (q.What is Lies.Hill or Lies.Mud) Soon(q.From * t.Length, q.Name); foreach (var (q, a, _) in t.Asks) Soon(a, q.What == Lies.Foe ? Foes.Of(q.Name).Name : q.Name); float wind = t.Wind(me, P.Riding.Ahead) * 3.6f;
                said += says != "" ? $"In {(int)((next - me) / 10) * 10} m: {says}" : MathF.Abs(wind) > 7 ? $"Wind {MathF.Abs(wind):0} km/h {(wind > 0 ? "in your face" : "at your back")}" : t.On(Lies.Cart, me) is { } cart ? $"{cart.Name}: {cart.Much[0]:0} kg behind you" : "";
            }
        }
        D.Middle(D.Plain, said, x, 77, w, slope > 0.045f && ink == Tint.White ? 0xFFB060 : ink); return 96;
    }

    void Ways(int mid, int y, Turn[] ways)
    {
        int n = Math.Min(4, ways.Length); int[] wide = new int[n]; int all = 0; for (int i = 0; i < n; i++) { wide[i] = Math.Max(54, D.Plain.Wide(P.Riding.Sign(ways[i])) + 14); all += wide[i] + 4; }
        int x = mid - all / 2; for (int i = 0; i < n; i++)
        {
            var w = ways[i]; bool next = (w.Road, w.Forward) == (P.Riding.Next.Road, P.Riding.Next.Forward); Box(x, y, wide[i], 32); if (next) C.Edge(x, y, wide[i], 32, Tint.Yellow); D.Middle(D.Small, i == 0 ? "< Left" : i == ways.Length - 1 ? "Right >" : "Ahead", x, y + 4, wide[i], Tint.Orange); D.Middle(D.Plain, P.Riding.Sign(w), x, y + 16, wide[i], next ? Tint.Yellow : Tint.White); x += wide[i] + 4;
        }
    }
}
