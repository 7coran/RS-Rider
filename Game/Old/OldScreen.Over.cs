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
    void Box(int x, int y, int w, int h) { Boxed(x, y, w, h); C.Fill(x, y, w, h, Brown, 175); C.Edge(x, y, w, h, 0x2A231B, 220); C.Edge(x + 1, y + 1, w - 2, h - 2, 0x5F5342, 160); }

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

    /// <summary>The names over heads as they were drawn last.</summary>
    readonly List<(Spot? At, int X, int Y, int W)> _tags = [];
    /// <summary>What a click on somebody or something does.</summary>
    Option Clicked(Spot s) => new(Verb(s), Named(s), () => { if (P.Here == s && s.Kind is "bank" or "exchange") P.Opens?.Invoke(s.Kind); else P.Do(s); }, s.Kind is "talk" or "contract" or "foe" ? Tint.Person : Tint.Object);
    void World()
    {
        if (P.Time - _gave > 2) { _gave = P.Time; _gives.Clear(); foreach (var q in G.Journal.Offers) _gives.Add(q.Giver); }
        // the ground: a click on it rides there
        float down = 0; Vector3 ground = default; { float px = D.X / (float)W * 2 - 1, py = 1 - D.Y / (float)Tall * 2; var ray = Vector3.Normalize(_eye.Ahead + _eye.Right * (px / _eye.Fx) + _eye.Up * (py / _eye.Fy)); down = ray.Y; if (ray.Y < -0.03f) ground = _eye.At + ray * MathF.Min(90, (P.Riding.At.Y - _eye.At.Y) / ray.Y); }
        List<Option> all = [];
        // whoever and whatever stands under the mouse
        bool busy = G.Fight != null; foreach (var (s, at) in _stand.Where(_ => !busy).OrderByDescending(q => Vector3.DistanceSquared(q.Value, _eye.At)))
        {
            if (Vector3.DistanceSquared(at, P.Riding.At) > 70 * 70 || !On(at, out int x, out int y, out float far)) continue; float tall = _land.Tall(s); int h = (int)Math.Clamp(tall * _eye.Fy * Tall / 2 / MathF.Max(far, 1), 14, 240), w = Math.Max(16, h / 2);
            if (D.X < x - w / 2 || D.X > x + w / 2 || D.Y < y - 6 || D.Y > y + h) continue; var spot = s;
            // what the mouse is on comes before what could be done here anyway, the nearest first
            all.Insert(0, Clicked(s)); all.Add(new("Lead me to", Named(s), () => P.Lead(spot), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object)); all.Add(AddTo(spot)); if (s.Kind == "foe") all.Add(new("Drops", Named(s), () => { (_foe, _scroll) = (spot.What, 0); Pane = Pane.Loot; }, Tint.Person)); all.Add(new("Examine", Named(s), () => P.Put(Look(spot)), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object));
        }
        // a name can be clicked like whoever it stands over
        if (!busy && _tags.FirstOrDefault(t => Math.Abs(D.X - t.X) <= t.W / 2 + 3 && D.Y >= t.Y - 13 && D.Y <= t.Y + 5) is { At: { } named }) { all.RemoveAll(o => o.What == Named(named) && o.Verb == Verb(named)); all.Insert(0, Clicked(named)); }
        // a click on the road rides there; what Enter would do has its own line at the bottom, and stands in the list
        if (down < -0.03f) all.Add(new(P.Afoot ? "Walk here" : "Ride here", "", () => { P.Lead(ground); }));
        if (P.Offer != null && P.Said == null) all.Add(P.Offer.StartsWith("Talk to ") ? new("Talk-to", Cap(P.Offer[8..]), P.Go, Tint.Person) : new(P.Offer, "", P.Go));
        if (all.Count > 0 && _spell == null) D.Place(0, 0, W, Tall, all.ToArray()); else D.Place(0, 0, W, Tall);
        if (D.Hand.Pressed && !D.MenuOpen) _click = (D.X, D.Y, _clock, all.Count > 1);
        if (busy) { Struck(); return; }

        // names of what is near; whoever has something to say has a yellow arrow
        int tags = 0; _tags.Clear(); List<(int X, int Y, int W)> taken = []; foreach (var (s, at) in _stand.OrderBy(q => Vector3.DistanceSquared(q.Value, P.Riding.At)))
        {
            float d = Vector3.Distance(at, P.Riding.At); if (d > 46 || tags >= 6) break; if (!On(at + Vector3.UnitY * 0.25f, out int x, out int y, out _) || Chooses(x, y)) continue; bool goal = s == P.Goal; if (!goal && d > 6 && _land.Free(P.Riding.At, at) < 0.85f) continue; string name = s.Kind == "foe" ? Foes.Of(s.What).Name : Called(s);
            int wide = Math.Max(20, D.Small.Wide(name)); if (Under(x, y, wide) || taken.Any(t => Math.Abs(t.X - x) < (t.W + wide) / 2 + 4 && Math.Abs(t.Y - y) < 24)) continue; tags++; taken.Add((x, y, wide)); _tags.Add((s, x, y, wide)); string sign = Sign(s) ?? ""; if (sign != "" && s.Kind != "foe") C.Show(Art[sign], x - 8, y - 28, 255); D.Middle(D.Small, name, x - 80, y - 11, 160, s.Kind is "talk" or "contract" or "foe" ? Tint.Yellow : Tint.Object);
            if (goal || _gives.Contains(s.What) && s.Kind == "talk") C.Show(Art["hint_arrow"], x - 7, y - (sign != "" ? 50 : 34) + (int)(MathF.Sin((float)_clock * 5) * 3));
        }
        RaceNames();
        if (P.Called is { } said && P.Time < P.CalledUntil)
        {
            // over the head of whoever stands nearest, or low in the picture when nobody does
            int x = W / 2, y = 150; if (_folk?.Near(P.Riding.At, 14) is { } who && On(who.At + Vector3.UnitY * (who.Tall + 0.4f), out int hx, out int hy, out _)) (x, y) = (Math.Clamp(hx, 170, W - 260), Math.Clamp(hy, 90, 340));
            var lines = D.Bold.Break(said.Says, 300); for (int i = 0; i < lines.Count; i++) D.Middle(D.Bold, lines[i], x - 160, y - (lines.Count - i) * 15, 320, Tint.Yellow);
        }
    }
    /// <summary>Whether a name there would lie under one of the interface's own parts.</summary>
    bool Under(int x, int y, int wide) => y < 40 || y > Tall - 40 || x - wide / 2 < 176 && y < 226 || x + wide / 2 > MX - (_xp ? 200 : 140) && y < 210 || Math.Abs(x - Mid) < PushW / 2 + wide / 2 && y < _low || !_away && x + wide / 2 > PX && y > PY - 4 || x - wide / 2 < ChatW && y > Tall - 168 || Pane != Pane.None && x > WX - 30 && x < WX + PaneW + 30;
    /// <summary>The middle of what is told over the ride: the picture's own, unless the canvas is so narrow that the minimap is in the way.</summary>
    int _low = 148;
    int Mid => ChessUp ? ChessMid : Math.Min(W / 2, W - 347 - PushW / 2);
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

    /// <summary>Whoever is on foot before the camera: the game counts quick feet by what is quick for them, the screen shows the steps they really take.</summary>
    Rider.Body.Jogger? Feet => P.Now.OnFoot ? P.Bike.Body as Rider.Body.Jogger : null;

    void Over()
    {
        var now = P.Now; int mid = Mid, y = 22; var r = P.Riding;
        if (_wants.Numbers)
        {
            // on foot nobody counts watts: the share of what this player can hold for an hour, steps, and the pace of the real run
            (string, string)[] rows = P.ByKeys && P.Afoot ? [("Pace", P.Speed < 0.3f ? "standing" : P.Runs ? "running" : "walking")] : now.OnFoot ? [("Effort", $"{now.Effort * 100:0}%"), ("Steps", $"{Feet?.Pace ?? now.Cadence * 2:0}")] : [("Watts", $"{now.Effort * now.Ftp:0}"), ("Rpm", $"{now.Cadence:0}")]; List<(string, string)> all = [.. rows, ("Km/h", $"{P.Speed * (now.OnFoot ? 1 : P.Swift) * 3.6f / (now.OnFoot ? RunModel.Reach : 1):0}")]; if (now.Heart > 0) all.Add(("Pulse", $"{now.Heart:0}"));
            Box(4, y, 132, all.Count * 15 + 26); for (int i = 0; i < all.Count; i++) { D.Text(D.Plain, all[i].Item1, 10, y + 5 + i * 15, Tint.White); D.Right(i == 0 ? D.Bold : D.Plain, all[i].Item2, 130, y + 5 + i * 15, i == 0 ? Tint.Yellow : Tint.White); }
            int by = y + all.Count * 15 + 8; float e = now.Effort; int zone = e < 0.55f ? 0x8A8A8A : e < 0.76f ? 0x3E7BD0 : e < 0.91f ? 0x35A045 : e < 1.06f ? 0xE0C020 : e < 1.21f ? 0xE07A20 : 0xD02A20; D.Bar(9, by, 122, 10, e / 1.6f, zone, 0x23201B); C.Fill(9 + (int)(122 / 1.6f), by, 1, 10, Tint.White, 160); y += all.Count * 15 + 30;
        }
        if (Pane == Pane.None && !P.Menu.Shown) { y = BesideBox(4, y, 168); if (P.Routes is { Race: not null, Now: RouteRide.Stage.On or RouteRide.Stage.Waits }) RaceBoard(y); else Goal(y); }
        int top = 6; var f = G.Fight;
        if (f != null) top = FoeBar(mid, f.Foe.Name, f.FoeHealth / f.Foe.Health, $"{MathF.Ceiling(f.FoeHealth * H[Skill.Hitpoints] / f.MaxHealth):0} / {MathF.Ceiling(f.Foe.Health * H[Skill.Hitpoints] / f.MaxHealth):0}", f.Foe.Boss ? f.Foe.Says : f.Foe.Superior ? "A superior foe. Better drops!" : "");
        else if (G.Doing == Doing.Hunted && G.Chase is { } c) top = FoeBar(mid, "Somebody wants your bags", c.Gap / Chase.Away, $"{(int)c.Gap} m behind you", "");
        else if (P.Routes.Now == RouteRide.Stage.On && G.Doing == Doing.Riding && !P.Menu.Shown) top = Strip(mid);
        else if (now.Easing is Easing.RiderStopped or Easing.LegsEmpty or Easing.LegsBogged or Easing.HeartHigh) { string easy = now.Easing switch { Easing.RiderStopped => "Pedals let go", Easing.HeartHigh => "Pulse high, easing", _ => "Lighter for a moment" }; int w = D.Plain.Wide(easy) + 20; Box(mid - w / 2, 6, w, 20); D.Middle(D.Plain, easy, mid - w / 2, 10, w, Tint.Yellow); top = 30; }

        if (f != null && D.Place(mid - 122, 6, 244, 44, new Option("Drops", f.Foe.Name, () => { (_foe, _scroll) = (f.Foe.Id, 0); Pane = Pane.Loot; }, Tint.Person))) D.Tip("What it leaves, and how often");
        // how hard, against how hard it needs to be. Always there while somebody rides, larger when something is asked
        bool begun = now.Effort > 0.02f || now.Cadence > 0 || P.Need.Must; if (begun && !P.Menu.Shown) top = PushBar(mid, top); top = CoachSays(mid, top); _low = top + 6;

        var ways = r.Ways(); if (f == null && G.Doing is Doing.Riding or Doing.Hunted && P.Choices.Length == 0 && !r.Stray && ways.Length > 1 && r.ToNext < MathF.Max(r.Within, 45) && Pane == Pane.None) { Ways(mid, top + 4, ways); top += 40; }
        if (P.Steers is { Length: > 0 } steers) { Told2(mid, top + 4, steers); top += 26; }

        // what is called out in a fight, and other big words
        int wy = Math.Max(112, top + 6);
        if (f != null && P.Time - P.HitAt < 0.9) D.Middle(D.Large, "Dodged!", mid - 150, wy, 300, Tint.Green); else if (f != null && P.Time - P.StruckAt < 0.9) D.Middle(D.Large, "Ouch!", mid - 150, wy, 300, 0xFF3020);
        else if (G.Doing == Doing.Down) { D.Middle(D.Large, "Oh dear, you are dead tired!", mid - 200, wy, 400, 0xFF3020); D.Middle(D.Bold, $"You were beaten. Go easy for {(int)G.Down + 1} seconds, then you get up", mid - 200, wy + 28, 400, Tint.Yellow); }
        else if (P.Time < P.BigUntil && P.Big != "") D.Middle(D.Large, P.Big, mid - 250, wy, 500, Tint.Orange); else if (P.Time < P.Routes.WordUntil && !P.Menu.Shown) D.Middle(D.Large, P.Routes.Word, mid - 250, wy, 500, Tint.Yellow);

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
        var p = P; string name = p.GoalName, text = p.GoalText, far = G.Doing != Doing.Riding || p.Goal == null || p.Riding.Goal == null ? "" : p.Riding.GoalBehind ? p.ByKeys ? "Behind you: press Down" : "Behind you: turn round" : $"{(int)p.Riding.GoalFar / 10 * 10} m";
        bool waits = p.Riding.Stray && !p.Routes.Kept && p.Routes.Now == RouteRide.Stage.Waits; if (waits) (name, text, far) = ("It waits for you", p.Routes.Track!.Route.Name, "Click to go there"); else if (p.Riding.Stray || p.Unguided) far = G.Doing == Doing.Riding ? p.FarOff : ""; else if (p.Routes.Now is RouteRide.Stage.ToStart or RouteRide.Stage.Waits && p.Routes.Detour == null) (name, text, far) = (p.Routes.Now == RouteRide.Stage.ToStart ? "Way to the start" : "It waits for you", p.Routes.Track!.Route.Name, G.Doing != Doing.Riding ? "" : p.Riding.GoalBehind ? p.ByKeys ? "Behind you: press Down" : "Behind you: turn round" : $"{(int)p.Routes.ToGo / 10 * 10} m");
        else if (p.Routes.Now == RouteRide.Stage.On) far = "";
        // whoever roams has no goal, and only a small word that says so
        if (p.Roaming && name == "" && G.Fight == null)
        {
            if (!Stops(y)) Row(y, "Free-roam", p.ByKeys ? "Next? N" : "Next? Back", Tint.White, "Open", "What next?", Next);
            // a clue goes on without a goal
            if (p.Scroll is { } clue) { var lines = D.Plain.Break(clue, 154); int cy = y + 23; Box(4, cy, 168, lines.Count * 13 + 26); D.Text(D.Bold, "Clue scroll", 11, cy + 5, Tint.Orange); cy += 20; foreach (string l in lines) { D.Text(D.Plain, l, 11, cy, 0xE8DCB8); cy += 13; } }
            return;
        }
        // how to leave the work, for whoever doesn't know the key
        bool Stops(int ry) { if (G.Doing is not (Doing.Working or Doing.Hunting)) return false; Row(ry, "Stop", p.Now.OnFoot && !p.ByKeys ? "Both hands up" : "Backspace", Tint.Orange, "Stop", G.Work?.Job.Name ?? "the hunt", () => p.Bike.Press(Bike.Press.Back)); return true; }
        void Row(int ry, string says, string key, int ink, string verb, string what, Action does) { const int rw = 168; bool on = D.Over(4, ry, rw, 20); D.Cover(4, ry, rw, 20); Box(4, ry, rw, 20); if (on) C.Edge(4, ry, rw, 20, Tint.Yellow); D.Text(D.Plain, says, 11, ry + 4, on ? Tint.White : ink); D.Right(D.Plain, key, rw - 3, ry + 4, 0xB8B0A0); D.Place(4, ry, rw, 20, new Option(verb, what, does)); }
        if (name == "" || G.Fight != null || p.Routes.Now == RouteRide.Stage.On && name == "Get stronger") return; const int w = 168; var head = D.Bold.Break(name, w - 14); var body = D.Plain.Break(text, w - 14); var riddle = p.Scroll is { } s ? D.Plain.Break(s, w - 14) : []; int h = head.Count * 14 + body.Count * 14 + (far != "" ? 16 : 0) + (riddle.Count > 0 ? riddle.Count * 13 + 20 : 0) + 11; string whole = p.Tour is { Goes: true, Title.Length: > 0 } t ? $"{t.Title}, {t.At + 1} of {t.Stops.Count}" : ""; if (whole != "") h += 15;
        Box(4, y, w, h);
        // a click on it rides there and does it; the clue under it has to be worked out by whoever rides
        int led = h - (riddle.Count > 0 ? riddle.Count * 13 + 20 : 0); if (led < h && D.Over(4, y + led, w, h - led)) D.Tip("Ride to the place it means, that's all it takes");
        if (p.Goal is { } goal && G.Doing == Doing.Riding && p.Routes.Now == RouteRide.Stage.None && D.Over(4, y, w, led)) { D.Cover(4, y, w, led); C.Edge(4, y, w, led, Tint.Yellow); D.Place(4, y, w, led, new Option("Go", Called(goal), () => p.Do(goal), Tint.Object)); D.Tip("Ride there and do it"); }
        if (waits && G.Doing == Doing.Riding && D.Over(4, y, w, led)) { D.Cover(4, y, w, led); C.Edge(4, y, w, led, Tint.Yellow); D.Place(4, y, w, led, new Option("Ride", text, p.Routes.GoOn, Tint.Object)); D.Tip("Back to the road and on along it. Turn off it, and you walk freely again"); }
        int ly = y + 5; if (whole != "") { D.Text(D.Plain, whole, 11, ly, 0xB8B0A0); ly += 15; } foreach (string l in head) { D.Text(D.Bold, l, 11, ly, Tint.Orange); ly += 14; } foreach (string l in body) { D.Text(D.Plain, l, 11, ly, Tint.White); ly += 14; } if (far != "") { D.Text(D.Plain, far, 11, ly + 1, p.Riding.GoalBehind && !p.Riding.Stray ? 0xFF6040 : Tint.Green); ly += 16; }
        if (riddle.Count > 0) { D.Text(D.Bold, "Clue scroll", 11, ly + 4, Tint.Orange); ly += 19; foreach (string l in riddle) { D.Text(D.Plain, l, 11, ly, 0xE8DCB8); ly += 13; } }
        // and always, under it, what else there is, and the way out of it
        int ny = y + h + 3; if (Stops(ny) || G.Doing != Doing.Riding) return; if (p.Routes.Now == RouteRide.Stage.None) { Row(ny, "What next?", p.ByKeys ? "N" : "Back button", Tint.Orange, "Open", "What next?", Next); ny += 23; } else if (!p.Tour.On) return;
        Row(ny, "Drop this goal", "Key O", Tint.Orange, "Drop", "the goal, and roam freely", () => p.Roam(true));
    }

    int FoeBar(int mid, string name, float part, string numbers, string under)
    {
        const int w = 244; int x = mid - w / 2; var lines = D.Small.Break(under, w - 10); Box(x, 6, w, 42 + (under == "" ? 0 : lines.Count * 12)); D.Middle(D.Bold, name, x, 11, w, Tint.Orange); D.Bar(x + 6, 26, w - 12, 17, part, 0x178A17, 0x8A1414); D.Middle(D.Plain, numbers, x, 29, w, Tint.White); if (under != "") for (int i = 0; i < lines.Count; i++) D.Middle(D.Small, lines[i], x, 46 + i * 12, w, Tint.Yellow); return 50 + lines.Count * 12;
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
        Box(x, 6, w, 88); D.Text(D.Plain, P.Company != null ? $"With {Race.Others} others" : r.Outing != null ? $"{t.LapAt(me) + 1} of {laps}: {r.Stretch}" : (laps > 1 ? $"Lap {t.LapAt(me) + 1} of {laps}, " : "") + (left > 1000 ? Km(left, foot) + " to go" : $"{(int)(left / 10) * 10} m to go"), x + 8, 11, Tint.White); D.Right(D.Bold, r.Outing != null ? $"{RouteWords.Minutes(r.Left)} left" : r.Clean ? RouteRide.Time(Math.Floor(r.Clock)) : "no time", x + w - 8, 11, Tint.Yellow);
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

    /// <summary>Whether a name in the world would lie on the choice of the next road, as it stood in the last picture.</summary>
    bool Chooses(int x, int y, int half = 40) => _clock - _choice.At < 0.2 && y > _choice.Y - 14 && y < _choice.Y + 46 && x + half > _choice.Left && x - half < _choice.Right;
    (int Left, int Right, int Y, double At) _choice = (0, 0, 0, -9);
    void Ways(int mid, int y, Turn[] ways)
    {
        int n = Math.Min(4, ways.Length); int[] wide = new int[n]; int all = 0; for (int i = 0; i < n; i++) { wide[i] = Math.Max(54, D.Plain.Wide(P.Riding.Sign(ways[i])) + 14); all += wide[i] + 4; }
        int x = mid - all / 2; _choice = (x, x + all, y, _clock); for (int i = 0; i < n; i++)
        {
            // green is the way to the goal, for whoever takes the turns
            var w = ways[i]; bool best = !P.Unguided && P.Riding.Own && P.Riding.Best is { } b && (b.Road, b.Forward) == (w.Road, w.Forward), next = (w.Road, w.Forward) == (P.Riding.Next.Road, P.Riding.Next.Forward); bool over = D.Over(x, y, wide[i], 32); Box(x, y, wide[i], 32); if (next) { if (P.Riding.Picked) C.Fill(x + 2, y + 2, wide[i] - 4, 28, 0x8A6A10, 150); C.Edge(x, y, wide[i], 32, Tint.Yellow); } else if (over) C.Edge(x, y, wide[i], 32, 0xC8B890);
            D.Cover(x, y, wide[i], 32); D.Place(x, y, wide[i], 32, new Option("Take", P.Riding.Sign(w), () => P.Riding.Pick(w))); D.Middle(D.Small, w.Angle < -130 ? "< Sharp left" : w.Angle < -28 ? "< Left" : w.Angle > 130 ? "Sharp right >" : w.Angle > 28 ? "Right >" : "Ahead", x, y + 4, wide[i], Tint.Orange); D.Middle(D.Plain, P.Riding.Sign(w), x, y + 16, wide[i], best ? Tint.Green : next ? Tint.Yellow : Tint.White); x += wide[i] + 4;
        }
    }
}
