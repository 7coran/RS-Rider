using System.Text.Json;
using Rider.Rules;

namespace Rider.Game;

/// <summary>When a stop of a trip is enough.</summary>
public enum Enough : byte { Once, Pieces, Minutes, Full, /** <summary>Until the skill of the work has this level.</summary> */ Level }
/// <summary>One stop of a trip.</summary>
/// <param name="At">Where: the id of a spot, "node:NAME" for a place of the map, "route:ID" to ride one, "quest:ID" to follow one to its end, "goals" for whatever comes next, "contract" for whoever the contract is about.</param>
public sealed record Stop(string At, Enough Until = Enough.Once, int Many = 1)
{
    public string Route => Of("route:"); public string Quest => Of("quest:"); public string Node => Of("node:"); public bool Goals => At == "goals";
    /// <summary>Whether the goal at the top leads, and not one place.</summary>
    public bool Led => Goals || Quest != "";
    string Of(string kind) => At.StartsWith(kind) ? At[kind.Length..] : "";
}

/// <summary>What a trip needs of the game, and where the game asks it.</summary>
public sealed partial class Play
{
    public readonly Trip Tour;

    /// <summary>
    /// The autopather: several stops in a row, ridden to by itself. At each it begins the work, goes on until that is enough, takes full bags to the bank and comes back,
    /// and rides to the next. Whoever takes another way, or does something else, keeps the hand on it: the trip waits, and goes on when asked or after a quiet while.
    /// </summary>
    public sealed class Trip
    {
        enum Doing1 : byte { Rides, Busy, Banks }
        sealed record File1(List<Stop> Stops, int At, int Did, float Time, bool On, bool Round, bool Quick = false, File1? Aside = null, string Title = "", Began? From = null, List<string>? Past = null);
        /// <summary>How the rider stood when a preset adventure began.</summary>
        public sealed record Began(double Seconds, double Metres, long Coins, double[] Points, int Quests);

        readonly Play _p; readonly string? _file; Doing1 _now; string _why = ""; int _tries, _lost; bool _under; float _calm; double _next; Result? _last; Spot? _to;
        public readonly List<Stop> Stops = [];
        /// <summary>The stop that is ridden to or worked at, what was done there, and for how many seconds.</summary>
        public int At { get; private set; } public int Did { get; private set; } public float Time { get; private set; }
        public bool On { get; private set; } /// <summary>Something else was done by hand, and the trip waits for it to be over.</summary>
        public bool Held { get; private set; }
        /// <summary>From the last stop back to the first.</summary>
        public bool Round;
        /// <summary>The stop that is over when the contract is.</summary>
        public const string Contract = "contract"; Spot? _prey;
        /// <summary>One quick thing and not a trip that somebody put together: that one lies aside meanwhile, and comes back.</summary>
        public bool Quick { get; private set; } File1? _aside;
        /// <summary>The name of a preset adventure, "" for everything else, and what was done of it already.</summary>
        public string Title { get; private set; } = ""; Began? _from; readonly List<string> _past = [];
        /// <summary>Seconds of quiet riding after which a trip that waits goes on by itself.</summary>
        public const float Calm = 45;
        /// <summary>Whether the legs have somewhere to go.</summary>
        public bool Goes => On && !Held;
        /// <summary>The quest that is followed, before all others.</summary>
        public string Quest => Goes ? Stops[At].Quest : "";

        public Trip(Play p, string? file)
        {
            (_p, _file) = (p, file); if (file == null || !File.Exists(file)) return;
            try { var f = JsonSerializer.Deserialize<File1>(File.ReadAllText(file))!; Take(f); if (Quick && !On) Return(); }
            catch (Exception e) when (e is JsonException or NullReferenceException) { File.Move(file, file + ".damaged", true); }
        }
        public void Write() { if (_file == null) return; Save.Put(_file, JsonSerializer.Serialize(Now)); }
        File1 Now => new([.. Stops], At, Did, Time, On, Round, Quick, _aside, Title, _from, [.. _past]);
        void Take(File1 f) { (Quick, _aside, Title, _from) = (f.Quick, f.Aside, f.Title ?? "", f.From); _past.Clear(); _past.AddRange(f.Past ?? []); Stops.Clear(); Stops.AddRange(f.Stops.Where(Known)); Round = f.Round; (On, Held, At, Did, Time) = f.On && Stops.Count == f.Stops.Count && f.At < Stops.Count ? (true, true, f.At, f.Did, f.Time) : (false, false, 0, 0, 0); }
        /// <summary>The quick thing is over: whatever was set aside for it lies there again, and waits if it was being ridden.</summary>
        void Return() { if (!Quick) return; (Quick, Title, _from) = (false, "", null); _past.Clear(); Stops.Clear(); (On, Held, At, Did, Time, _calm) = (false, false, 0, 0, 0, 0); if (_aside is { } was) { _aside = null; Take(was); } if (Held) _p.Put($"{(Title == "" ? "Your own trip" : Title)} is next. OK goes on with it, or some quiet riding."); Write(); }
        /// <summary>Off at once to one thing, whatever else was going on.</summary>
        public void Errand(IEnumerable<Stop> stops, string title = "")
        {
            // one quick thing takes the place of another, and so does one preset adventure; but a quick thing in the middle of an adventure only comes before it
            var aside = Quick && (Title == "" || title != "") ? _aside : Stops.Count > 0 ? Now : null; if (title != "") while (aside is { Title.Length: > 0 }) aside = aside.Aside; if (Goes) Leave(); (On, Held, Quick, _aside, Round) = (false, false, true, aside, false); Free(); Stops.Clear(); Stops.AddRange(stops); (Title, _from) = (title, title == "" ? null : new(_p.Hero.Seconds, _p.Hero.Metres, _p.Hero.Has("coins"), [.. _p.Hero.Points], _p.Hero.Quests.Count(q => q.Value < 0))); _past.Clear(); Go();
        }

        bool Known(Stop s) => s.At == Contract || (s.Led ? s.Goals || _p.Game.Journal.All.ContainsKey(s.Quest) : s.Route != "" ? _p.Routes.All.Any(r => r.Id == s.Route) : Where(s) != null);
        /// <summary>The place of a stop, or null when it has none of its own.</summary>
        public Spot? Where(Stop s) => s.At == Contract ? Prey() : s.Node is { Length: > 0 } n ? _p.Place(Array.IndexOf(_p.Roads.Nodes, n)) is { } at ? at with { Id = s.At, Say = _p.Roads.Signs[Array.IndexOf(_p.Roads.Nodes, n)] } : null : _p.Roads.Spots.FirstOrDefault(o => o.Id == s.At);

        /// <summary>Where the contract's next one stands: the nearest when it was taken, and always the same one after that.</summary>
        Spot? Prey() { if (_p.Hero.Contract is not { } c) return _prey = null; return _prey?.What == c ? _prey : _prey = _p.Nearest("foe", c); }

        // ---- putting one together

        /// <summary>How long a stop may last: what a click on it goes through.</summary>
        public Stop[] Lengths(Stop s)
        {
            if (s.At == Contract) return [s]; Stop[] Of(params (Enough, int)[] all) => [.. all.Select(a => s with { Until = a.Item1, Many = a.Item2 })];
            if (s.Goals) return Of((Enough.Minutes, 10), (Enough.Minutes, 20), (Enough.Minutes, 30), (Enough.Minutes, 60)); if (s.Route != "") return Of((Enough.Once, 1), (Enough.Pieces, 2), (Enough.Pieces, 3));
            return Where(s)?.Kind switch
            {
                "job" => Of((Enough.Full, 1), (Enough.Pieces, 10), (Enough.Pieces, 25), (Enough.Pieces, 50), (Enough.Pieces, 100), (Enough.Minutes, 5), (Enough.Minutes, 10), (Enough.Minutes, 20), (Enough.Minutes, 30)),
                "foe" => Of((Enough.Pieces, 5), (Enough.Pieces, 10), (Enough.Pieces, 20), (Enough.Pieces, 50), (Enough.Minutes, 10), (Enough.Minutes, 20), (Enough.Full, 1), (Enough.Once, 1)),
                _ => Of((Enough.Once, 1)),
            };
        }
        public void Longer(int i, int by) { var all = Lengths(Stops[i]); int at = Array.IndexOf(all, Stops[i]); Stops[i] = all[(at + by + all.Length) % all.Length]; Write(); }
        /// <summary>One more stop at the end.</summary>
        public void Add(string at) { var s = new Stop(at); if (!Known(s)) return; if (Stops.Count >= 20) { _p.Put("Twenty stops are plenty for one trip."); return; } Stops.Add(Lengths(s)[0]); _p.Put($"Trip, stop {Stops.Count}: {Names(Stops[^1])}, {Long(Stops[^1])}."); Write(); }
        public void Take(int i) { if (On && i == At) { if (Stops.Count == 1) { bool quick = Quick; Stop(); if (!quick) Stops.Clear(); Write(); return; } Leave(); Stops.RemoveAt(i); if (At >= Stops.Count) At = 0; Fresh(); } else { Stops.RemoveAt(i); if (i < At) At--; } Write(); }
        public void Up(int i) { if (i == 0) return; (Stops[i - 1], Stops[i]) = (Stops[i], Stops[i - 1]); if (On) At = At == i ? i - 1 : At == i - 1 ? i : At; Write(); }
        public void Clear() { _aside = null; Stop(); Stops.Clear(); (_aside, Quick, On, Held, Title, _from) = (null, false, false, false, "", null); _past.Clear(); Write(); }

        /// <summary>Trips that are ready to go, made for this rider now.</summary>
        public IEnumerable<(string Name, string About, Stop[] Stops, bool Round)> Ready()
        {
            var here = _p.Riding.At; Spot? Near(string kind, string what) => _p.Roads.Spots.Where(s => s.Kind == kind && s.What == what).MinBy(s => System.Numerics.Vector3.DistanceSquared(s.At, here));
            Stop? S(string kind, string what, Enough until, int many = 1) => Near(kind, what) is { } s ? new(s.Id, until, many) : null; Stop[]? All(params Stop?[] all) => all.Contains(null) ? null : [.. all.Select(a => a!)];
            yield return ("Wherever the story goes", "Quests, one after the other", [new("goals", Enough.Minutes, 30)], false);
            if (_p.Routes.Today is { } today) yield return ("Today's route, then quests", today.Name, [new("route:" + today.Id), new("goals", Enough.Minutes, 20)], false);
            if (All(S("job", "mine", Enough.Full), S("job", "smelt", Enough.Full), S("bank", "", Enough.Once)) is { } bars) yield return ("Rocks to bars", "Dig, smelt it all, bank it, again", bars, true);
            if (All(S("job", "fish", Enough.Full), S("job", "cook", Enough.Full), S("bank", "", Enough.Once)) is { } fish) yield return ("Catch and cook", "A bag of fish, cooked, banked", fish, true);
            if (All(S("job", "chop", Enough.Pieces, 25), S("job", "fire", Enough.Full), S("bank", "", Enough.Once)) is { } wood) yield return ("Trees and fires", "Chop, burn, be warm, again", wood, true);
            if (_p.Hero.Contract is { } c && Near("foe", c) is { } prey && Near("bank", "") is { } bank) yield return ("Finish your contract", $"{Foes.Of(c).Name}, {_p.Hero.ContractLeft} to go", [new(prey.Id, Enough.Pieces, Math.Max(1, _p.Hero.ContractLeft)), new(bank.Id)], false);
            if (All(S("job", "mine", Enough.Minutes, 10), S("job", "chop", Enough.Minutes, 10), S("job", "fish", Enough.Minutes, 10), S("job", "steal", Enough.Minutes, 5), S("bank", "", Enough.Once)) is { } mixed) yield return ("A bit of everything", "Ten minutes of each, and the bank", mixed, false);
            if (_p.Routes.All.Where(r => r.Riders > 0 && _p.Routes.Open(r)).MinBy(r => _p.Routes.Lay(r).Length) is { } race) yield return ("Race day", "Race, breathe, race again", [new("route:" + race.Id), new("goals", Enough.Minutes, 10), new("route:" + race.Id)], false);
        }
        public void Make(IEnumerable<Stop> stops, bool round) { Clear(); Stops.AddRange(stops); Round = round; Go(); }

        // ---- in words

        public string Names(Stop s) => s.At == Contract ? _p.Hero.Contract is { } c ? "Your contract: " + Low(Foes.Of(c)) : "Your contract" : s.Goals ? "Quests, as they come" : s.Quest != "" ? _p.Game.Journal.All[s.Quest].Name : s.Route != "" ? _p.Routes.All.First(r => r.Id == s.Route).Name
            : Where(s) is not { } at ? "Gone" : at.Kind switch { "talk" or "contract" => at.What, "foe" => Foes.Of(at.What).Name, "bank" => "The bank", "exchange" => "The Exchange", "home" => "Your home", "sawmill" => "The sawmill", _ => at.Say };
        public string Long(Stop s) => s.Quest != "" || s.At == Contract ? "to its end" : s.Until switch
        {
            Enough.Full => Where(s) is { Kind: "job" } at && Jobs.List.Any(j => j.Id.StartsWith(at.What) && j.In.Length > 0) ? "all there is" : "until the bag is full", Enough.Minutes => $"{s.Many} minutes", Enough.Level => $"until level {s.Many}", Enough.Pieces => s.Route != "" ? $"{s.Many} times" : Where(s)?.Kind == "foe" ? $"{s.Many} of them" : $"{s.Many} pieces",
            _ => s.Route != "" ? "ride it" : Where(s)?.Kind switch { "talk" => "talk", "foe" => "one fight", "place" => "pass by", "bank" => "put it all away", _ => "once" },
        };
        /// <summary>Kilometres of road from stop to stop, routes with them.</summary>
        public float Metres()
        {
            float far = 0; int from = _p.Riding.Node; foreach (var s in Stops) { if (s.Route != "") { far += _p.Routes.Lay(_p.Routes.All.First(r => r.Id == s.Route)).Length * s.Many; continue; } if (Where(s) is not { } at) continue; far += _p.Far(at)[from] / Pace; from = _p.Roads.Nearest(at.At); } return far;
        }
        /// <summary>The two lines over the goal while a trip is on.</summary>
        public (string Name, string Text) Sign()
        {
            var s = Stops[At]; string far = s.Until switch { Enough.Minutes => $"{Time / 60:0} of {s.Many} minutes", Enough.Pieces => $"{Did} of {s.Many}", Enough.Level => $"until {Learns(s)} {s.Many}, now {_p.Hero[Learns(s)]}", _ => s.At == Contract ? $"{_p.Hero.ContractLeft} to go" : Long(s) };
            if (Quick && !Held) return (s.Led && _now != Doing1.Banks && _p.GoalName is not ("" or "Way to") ? _p.GoalName : Names(s), _now == Doing1.Banks ? "To the bank first, then back" : s.Led ? _p.GoalText : Stops.Count > 1 ? $"{Cap(far)}. {At + 1} of {Stops.Count}" : Cap(far));
            return Held ? (Quick ? "This waits" : "Your trip waits", $"{Names(s)}. OK or a click here goes on") : ($"Trip, stop {At + 1} of {Stops.Count}", _now == Doing1.Banks ? $"To the bank, then back to: {Names(s)}" : s.Led ? $"{Names(s)} ({far}): {_p.GoalText}" : $"{Names(s)}, {far}");
        }

        static string Cap(string s) => s == "" ? s : char.ToUpperInvariant(s[0]) + s[1..];
        Skill Learns(Stop s) => Where(s) is { Kind: "job" } at ? Jobs.List.First(j => Place(j) == at.What || j.Id.StartsWith(at.What)).Skill : Skill.Agility;

        // ---- riding it

        public void Go(int from = 0) { if (Stops.Count == 0) return; _p.Adventure(); _p.Seen(); if (_p.Routes.Now != RouteRide.Stage.None) _p.Routes.Leave(); (On, Held, At, Did, Time) = (true, false, from, 0, 0); Fresh(); if (!Quick && !_p.Guided && !_p.Travels) _p.Put($"A trip travels by itself: experience, coins and rare finds are {Less} less until it is over. Its routes pay in full."); if (_p.Game.Doing is Doing.Working or Doing.Hunting) Leave(); Write(); }
        public void Stop() { if (!On) return; if (Goes) Leave(); On = Held = false; Free(); if (Quick) Return(); Write(); }
        /// <summary>Somebody took it into their own hands.</summary>
        public void Hold(bool quietly = false) { if (!Goes) return; Held = true; _calm = 0; _now = Doing1.Rides; Free(); if (quietly) { if (!Quick) _p.Put($"Your trip waits at: {Names(Stops[At])}. Enter goes on with it."); return; } _p.Put($"{(Quick ? "This waits" : "Your trip waits at")}: {Names(Stops[At])}. OK goes on with it, or some quiet riding."); }
        public void GoOn() { if (!On) return; _p.Adventure(); if (Goes) return; _p.Seen(); if (Rode()) return; Leave(); if (_p.Wish != null) _p.Wish = null; if (_p.Routes.Now != RouteRide.Stage.None) _p.Routes.Leave(); Held = false; Fresh(); }
        /// <summary>The route of this stop went on while the trip waited, or came to its end: it counts, and isn't ridden again.</summary>
        bool Rode()
        {
            var r = _p.Routes; string route = Stops[At].Route; if (!_under || route == "") return false;
            if (r.Now != RouteRide.Stage.None) { if (r.Track!.Route.Id != route) return false; (Held, _now) = (false, Doing1.Busy); return true; }
            if (r.Last == _last || r.Last?.Track.Route.Id != route) return false; Held = false; Ridden1(); return true;
        }
        void Ridden1() { (_last, _under) = (_p.Routes.Last, false); Did++; if (Did >= Stops[At].Many) Next(); else { _now = Doing1.Rides; _next = _p.Time + 5; } }
        void Fresh() { (_now, _why, _tries, _lost, _to, _under) = (Doing1.Rides, "", 0, 0, null, false); _p._left = null; _p.Riding.Strayed = false; Free(); }
        void Free() { if (_to != null && _p.Wish == _to) _p.Wish = null; _to = null; _p.Fresh(); }
        void Leave() { if (_p.Game.Doing is Doing.Working or Doing.Hunting) { _p._left = _p.Here; _p.Game.Leave(); } }
        void Next(string why = "")
        {
            if (why != "") _p.Put(why); else if (Title != "" && Where(Stops[At])?.Kind != "bank") _past.Add(Names(Stops[At])); Leave(); if (++At >= Stops.Count) { At = 0; if (!Round) { On = false; Free(); if (Title != "") { _p.Over(Title, _from, [.. _past]); Return(); _p.Keep(); return; } if (Quick) { _p.Shout("Done. What next?", 4); _p.Put("Done. N, or Back on the bike, shows what else there is."); Return(); _p.Keep(); return; } _p.Shout("The trip is done", 4); _p.Tell("Your trip is done", 2); _p.Keep(); return; } }
            (Did, Time) = (0, 0); Fresh(); _next = _p.Time + 1; _p.Tell($"Next stop: {Names(Stops[At])}, {Long(Stops[At])}", 1); Write();
        }
        bool Done(Stop s) => s.At == Contract ? _p.Hero.Contract == null : s.Until switch { Enough.Level => _p.Hero[Learns(s)] >= s.Many, Enough.Pieces => Did >= s.Many, Enough.Minutes => Time >= s.Many * 60, Enough.Once => Did >= 1, _ => false };

        public void Hear(Event e)
        {
            if (!Goes || _now != Doing1.Busy) return; bool foe = Where(Stops[At])?.Kind == "foe";
            if (e.What == What.Made && !foe) Did += Math.Max(1, e.Count); else if (e.What == What.Won && foe) { Did++; _lost = 0; _why = "won"; } else if (e.What == What.Full) _why = "full"; else if (e.What == What.Ran_Out) _why = "out"; else if (e.What == What.Lost) { _lost++; _why = "lost"; }
        }

        public void Step(float dt)
        {
            if (!On) return; var p = _p; var g = p.Game; var s = Stops[At]; bool quiet = p.Said == null && p.Choices.Length == 0 && p._lines.Count == 0;
            if (Held) { if (Rode()) return; _calm = !p.Rambles && g.Doing == Doing.Riding && quiet && p.Wish == null && !p.Sheet && !p.Menu.Shown && p.Routes.Now == RouteRide.Stage.None && MathF.Abs(p.Now.Steer) < 0.5f ? _calm + (p.Offer != null && p.Speed < 0.5f ? dt / 4 : dt) : 0; if (_calm > Calm) { p.Put(Quick ? "On you go." : "Your trip goes on."); GoOn(); } return; }
            if (p.Riding.Strayed) { p.Riding.Strayed = false; Hold(); return; }
            if (s.Route != "") { Rides(s); return; }
            if (p.Routes.Now != RouteRide.Stage.None) { Hold(); return; }
            if (s.Led) { Leads(s, dt, quiet); return; }
            if (Where(s) is not { } spot) { Next(); return; }
            // ---- at it
            if (g.Doing is Doing.Working or Doing.Hunting or Doing.Fighting)
            {
                if (_now == Doing1.Busy) { Time += dt; if (spot.Kind != "patch" && Done(s) && g.Doing != Doing.Fighting) Next(); } else if (g.Doing != Doing.Fighting) Hold();
                return;
            }
            if (g.Doing != Doing.Riding || p.Time < _next) return;
            if (_now == Doing1.Busy)
            {
                if (!quiet) return; string why = _why; _why = "";
                if (Done(s)) { Next(); return; }
                if (spot.Kind is not ("job" or "foe")) { Next(); return; }
                if (why == "full") { if (s.Until == Enough.Full) Did = Math.Max(1, Did); _now = Doing1.Banks; _to = null; return; }
                if (why == "out") { Next("Nothing left to work with here."); return; }
                if (_lost >= 2) { Next($"{Names(s)} won twice. The trip goes on without them."); return; }
                if (why is "won" or "lost") { if (p._full) { _now = Doing1.Banks; _to = null; } else if (why == "won" && p._again is { } f && f.Id == spot.What && p.Game.Begin(f)) { p.FoeAt = 14; p._againUntil = 0; } else { _now = Doing1.Rides; p._left = null; } return; }
                // nobody ran out of anything: a hand ended it
                Hold(); return;
            }
            // ---- on the way
            if (_now == Doing1.Banks)
            {
                _to ??= p.Roads.Spots.Where(b => b.Kind == "bank").MinBy(b => p.Far(b)[p.Riding.Node]); if (_to == null) { Next(); return; }
                if (p.Wish != _to) { p.Wish = _to; p._banked = null; p.Fresh(); }
                if (p.Here != _to) return; p.Wish = null; _to = null; p._full = false; p._left = null; if (s.Until == Enough.Full) Next(); else { _now = Doing1.Rides; p.Fresh(); } return;
            }
            if (_to == null) { _to = spot; p.Wish = spot; if (spot.Kind == "bank") p._banked = null; p.Fresh(); }
            if (spot.Kind == "place") { if (System.Numerics.Vector3.Distance(spot.At, p.Riding.At) < 9) { Did++; Next(); } return; }
            if (p.Here != spot || p.Goal != spot) return;
            if (spot.Kind == "bank") { Did++; Next(); return; }
            p._left = null; if (p.Offered(spot) == null || ++_tries > 4) { Next(_tries > 4 || spot.Kind == "patch" ? "" : p.Refuses(spot)); return; }
            p._again = null; p._detour = false; p.Offer = p.Offered(spot); p.Use(); _to = null; p.Wish = null; _why = ""; _next = p.Time + 0.5;
            // a piece of gear that is made at once isn't the work yet
            if (spot.Kind == "job" && g.Doing == Doing.Riding) { p.Fresh(); return; }
            if (spot.Kind is not ("job" or "foe")) Did++; else _tries = 0; _now = Doing1.Busy;
        }

        void Rides(Stop s)
        {
            var r = _p.Routes; if (_now == Doing1.Rides)
            {
                if (_p.Game.Doing != Doing.Riding || _p.Time < _next) return; var route = r.All.First(a => a.Id == s.Route); _last = r.Last;
                if (!r.Begin(route)) { Next($"{route.Name}: {r.Shut(route)}."); return; } (_now, _under) = (Doing1.Busy, true); return;
            }
            if (r.Now != RouteRide.Stage.None && r.Track!.Route.Id == s.Route) return;
            if (r.Last != _last && r.Last?.Track.Route.Id == s.Route) Ridden1(); else Hold();
        }

        /// <summary>Follows the goal at the top as somebody who only presses OK would.</summary>
        void Leads(Stop s, float dt, bool quiet)
        {
            var p = _p; var g = p.Game; Time += dt; var j = g.Journal;
            if (s.Goals ? Done(s) && g.Doing != Doing.Fighting && quiet : j.Finished(s.Quest) && quiet) { Did++; Next(); return; }
            if (g.Doing is Doing.Working or Doing.Hunting)
            {
                // the work is over when the goal lies somewhere else, looked at for two seconds so that a new one can settle
                string what = g.Work?.Job.Id ?? "hunt"; bool still = p.Goal is { Kind: "job" or "patch" } on && what.StartsWith(on.What); if (still || _next == 0) _next = p.Time + 2; if (!still && p.Time > _next) { Leave(); _next = p.Time + 1; } _why = ""; return;
            }
            if (g.Doing != Doing.Riding || p.Time < _next || !quiet) return;
            // what is left of it is played at the board, and no trip waits for that
            if (s.Quest != "" && j.Board.Any(r => r.Quest.Id == s.Quest)) { Next($"{j.All[s.Quest].Name} goes on at the chessboard, whenever you like."); return; }
            if (s.Quest is { Length: > 0 } id && !p.Hero.Quests.ContainsKey(id))
            {
                var q = j.All[id]; if (!j.Open(q)) { Next($"{q.Name} isn't open to you yet."); return; }
                if (_to == null) { _to = p.Roads.Spots.FirstOrDefault(o => o.Kind == "talk" && o.What == q.Giver); p.Wish = _to; p.Fresh(); if (_to == null) { Next(); return; } }
                if (p.Here != _to || p.Goal != _to) return; if (++_tries > 6) { Next($"{q.Giver} has something else on their mind."); return; } p._left = null; p.Use(); _to = null; _next = p.Time + 2; return;
            }
            if (p.Wish != null && p.Wish != _to) { Hold(); return; }
            if (p.Offer == null) return; bool more = p.Goal is { Kind: "foe" } prey && p._again is { } f && f.Id == prey.What && p.Time < p._againUntil;
            if (!more && (p.Here == null || p.Here != p.Goal || p.Here.Kind is "bank")) return;
            p.Use(); _next = p.Time + 2;
        }
    }
}
