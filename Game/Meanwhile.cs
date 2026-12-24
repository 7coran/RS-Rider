using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// The adventure goes on by itself while somebody rides an outing or with the group: quests are taken and followed, foes fought, things gathered, made, bought, worn and banked, and the story is
/// told on the way. It follows the same goal that stands on the sign for everybody else; the road only decides when: at once in passing, or after the time the way there would have taken.
/// What it does goes on as <see cref="Adventure.Aside"/>, at the pace of the legs. A button takes any of it into the rider's own hands, and pays a little more.
/// </summary>
public sealed partial class Play
{
    /// <summary>Whether the rider wants it so (the options).</summary>
    public bool Progress = true;
    /// <summary>The adventure is going on by itself now.</summary>
    public bool Goes => Progress && !Tour.On && !Rambles && (Routes.Outing != null || Company != null);
    Sidelines? _meanwhile; public Sidelines Meanwhile => _meanwhile ??= new(this);
    /// <summary>What goes on beside the ride, in words for the screen: what, how much of it, and how far (0 to 1).</summary>
    public (string Name, string Text, float Part, bool Fight)? Beside => !Goes ? null : Meanwhile.Tells();

    /// <summary>What the rider said at a step of a quest, and what else they could have said.</summary>
    public static Choice? Said1(Hero h, Step s) => s.Choices.Length < 2 ? null : s.Choices.FirstOrDefault(c => c.Mark != "" && h.Marks.Contains(c.Mark)) ?? s.Choices.FirstOrDefault(c => c.Mark == "");

    public sealed class Sidelines(Play p)
    {
        /// <summary>Metres that count as passing somebody, and the seconds the ways would take: to a talk, to work, to something shut away behind a hill.</summary>
        const float Near = 45; const double Talks = 60, Works = 40, Places = 150;
        /// <summary>After so long at the same foes something else is done for a while, and for how long.</summary>
        const double Grinds = 360, Changes = 300;

        double _t, _at, _next, _since, _until, _off, _grind, _full; double _metres; bool _on; string _for = ""; Spot? _other;
        readonly Dictionary<string, double> _shun = []; readonly Dictionary<string, (float Best, double Until)> _hard = []; bool _fights; readonly List<Skill> _had = [];

        // ---- what moved forward since it began
        double[] _points = []; int[] _levels = []; HashSet<string> _done = [], _worn = []; int _steps; long _coins; Route? _of; public int Won { get; private set; } public int Made { get; private set; }

        static Skill[] Trades => [Skill.Mining, Skill.Woodcutting, Skill.Fishing, Skill.Cooking, Skill.Smithing, Skill.Crafting, Skill.Firemaking, Skill.Fletching, Skill.Herblore, Skill.Runecraft, Skill.Prayer, Skill.Thieving, Skill.Hunter];
        static long Coins(Hero h) => (long)h.Bag.GetValueOrDefault("coins") + h.Bank.GetValueOrDefault("coins");
        IEnumerable<string> Dress(Hero h) { for (int i = 0; i < h.Worn.GetLength(0); i++) for (int k = 0; k < h.Worn.GetLength(1); k++) if (h.Worn[i, k] is { } g) yield return g.Name; }
        IEnumerable<string> Quests => p.Hero.Quests.Where(q => q.Value < 0).Select(q => q.Key);
        /// <summary>Counts from here.</summary>
        public void Anew()
        {
            var h = p.Hero; (_points, _levels, _done, _worn, _coins) = ([.. h.Points], [.. Enum.GetValues<Skill>().Select(s => h[s])], [.. Quests], [.. Dress(h)], Coins(h)); (_steps, Won, Made) = (0, 0, 0); _of = p.Routes.Outing;
        }
        /// <summary>What moved forward, a line each, the best first.</summary>
        public string[] Moved()
        {
            if (_points.Length == 0) return []; var h = p.Hero; List<string> all = [];
            static string List(IReadOnlyList<string> l, int most) => string.Join(", ", l.Take(most)) + (l.Count > most ? $" and {l.Count - most} more" : "");
            var done = Quests.Where(q => !_done.Contains(q)).Select(q => p.Game.Journal.All.TryGetValue(q, out var it) ? it.Name : "").Where(n => n != "").ToArray();
            if (done.Length > 0) all.Add($"{done.Length} {(done.Length == 1 ? "quest" : "quests")} done: {List(done, 2)}"); else if (_steps > 0) all.Add($"Quests moved on by {_steps} {(_steps == 1 ? "step" : "steps")}");
            var up = Enum.GetValues<Skill>().Where(s => h[s] > _levels[(int)s]).OrderByDescending(s => h[s] - _levels[(int)s]).ToArray(); int sum = up.Sum(s => h[s] - _levels[(int)s]);
            if (sum > 0) all.Add($"{sum} {(sum == 1 ? "level" : "levels")}: {List([.. up.Select(s => $"{s} {h[s]}")], 3)}");
            if (Won + Made > 0) all.Add(Won == 0 ? $"{Made:N0} pieces of work done" : Made == 0 ? $"{Won} foes beaten" : $"{Won} foes beaten, {Made:N0} pieces of work done");
            var worn = Dress(h).Where(g => !_worn.Contains(g)).Distinct().ToArray(); if (worn.Length > 0) all.Add("Now worn: " + List(worn, 2)); long coins = Coins(h) - _coins; if (coins > 0) all.Add($"{coins:N0} coins richer");
            return [.. all];
        }

        // ---- a step

        public void Step(float dt)
        {
            var g = p.Game; bool goes = p.Goes; g.Along = goes; g.Quiet = p.JustRiding && !goes;
            if (!goes) { if (_on) { _on = false; _other = null; if (g.Aside && g.Sideline != null) g.Calm(); } return; }
            if (!_on || _of != null && p.Routes.Outing is { } o && !o.Is(_of)) { if (_points.Length == 0 || _of == null || p.Routes.Outing is not { } same || !same.Is(_of)) Anew(); _on = true; _next = _t + 5; p._goalAt = -10; }
            _of ??= p.Routes.Outing; if (g.Doing != Doing.Riding || p.Now.Effort <= 0.05f) return;
            _t += dt * Math.Min(1.3, Ride.Worth(p.Now.Effort) / Ride.Worth(0.72f)); if (_t - _at < 0.5) return; double took = _t - _at; _at = _t;
            string now = $"{p.GoalName} {p.Goal?.Kind} {p.Goal?.What}"; if (now != _for) (_for, _since, _metres) = (now, _t, p._metres);
            bool quiet = p.Said == null && p.Choices.Length == 0 && p._lines.Count == 0 && p._after.Length == 0;
            Far(); if (g.Sideline == null) Passes();
            // the bags: in passing a bank, or after as long as the way to one takes
            if (g.Hero.Load > g.Hero.Room * 0.7f || p._full) { if (_full == 0) _full = _t; if (Bank() is { } bank && (Close(bank) || _t - _full > Works)) { _full = 0; p.Banks(bank); if (g.Sideline == null) _next = _t + 3; } }
            else if (Bank() is { } by && Close(by) && g.Hero.Bag.Count > 3 && !Shuns(by)) { Shun(by, 600); p.Banks(by); }
            // hours of the same ore are for people who chose it: what only makes the rider stronger takes turns with something else
            if (_other == null && p.GoalName is "Get stronger" or "Better gear" or "Learn" && (_grind += took) > Grinds && g.Sideline?.Doing is null or Doing.Working or Doing.Hunting && !(g.Sideline is { Job: { } j } && j.Skill is Skill.Farming or Skill.Construction))
            { _grind = 0; if (g.Sideline != null) g.Leave(); Other(); }
            if (g.Sideline is { } s)
            {
                if (s.Doing is not (Doing.Working or Doing.Hunting) || Still(s.Job!)) _off = _t; else if (_t - _off > 3) { g.Leave(); _next = _t + 3; }
                return;
            }
            if (_t < _next || p._full) return;
            if (_other != null && _t >= _until) _other = null;
            Does(quiet);
        }
        bool Still(Job j) => j.Skill is Skill.Farming or Skill.Construction || (_other != null ? _t < _until && j.Id.StartsWith(_other.What) : p.Goal is { Kind: "job" } on && j.Id.StartsWith(on.What));
        bool Close(Spot s) => Vector3.Distance(s.At, p.Riding.At) < Near;
        Spot? Bank() => p.Roads.Spots.Where(s => s.Kind == "bank").MinBy(s => Vector3.Distance(s.At, p.Riding.At));
        Spot? Find(string kind, string what) => p.Roads.Spots.Where(s => s.Kind == kind && s.What == what).MinBy(s => Vector3.Distance(s.At, p.Riding.At));
        static string Key(Spot s) => s.Kind + s.What;
        bool Shuns(Spot s) => _shun.TryGetValue(Key(s), out double until) && _t < until; void Shun(Spot s, double seconds) => _shun[Key(s)] = _t + seconds;
        void Aside(Action does) { p.Game.ByItself = true; try { does(); } finally { p.Game.ByItself = false; } }
        void News() { foreach (var e in p.Game.News.ToArray()) p.Hear(e); p.Game.News.Clear(); }

        /// <summary>Steps that ask for a road: a named route counts once as much was ridden as it is long, a place once it was passed or the way there would be over.</summary>
        void Far()
        {
            if (p.Goal is { Kind: "route" } to && p.Routes.All.FirstOrDefault(r => r.Id == to.What) is { } route) { if (p._metres - _metres >= Math.Min(8000, p.Routes.Lay(route).Length)) { p.Tell($"{route.Name}: ridden on the way", 1); p.Rode(route.Id); p.Fresh(); } return; }
            if (p.Goal is not { Kind: "place" } || p.Game.Journal.Leading.FirstOrDefault(r => r.Quest.Name == p.GoalName) is not { Quest: not null } at) return;
            if (at.Step.Aim == Aim.Ride && _t - _since > Places) { _since = _t; p.Game.News.Clear(); p.Game.Tell(Aim.Ride, at.Step.What); News(); }
            if (at.Step.Aim == Aim.Chase && _t - _since > Works && (p.Game.Sideline?.Doing ?? Doing.Riding) is Doing.Riding or Doing.Working or Doing.Hunting) { _since = _t; if (p.Game.Sideline != null) p.Game.Leave(); p.Game.Flee(); }
        }

        /// <summary>What lies beside the road anyway: beds, contracts, the house, the shop.</summary>
        void Passes()
        {
            foreach (var s in p.Roads.Spots)
            {
                if (s.Kind is not ("patch" or "contract" or "home" or "exchange" or "sawmill") || !Close(s) || Shuns(s)) continue; Shun(s, 90); if (Worth(s) == null) continue;
                p.Game.News.Clear(); if (s.Kind == "contract") { p.Game.NewContract(); News(); } else Aside(() => p.UseMore(s)); if (p.Game.Sideline != null) return;
            }
        }
        /// <summary>What a place has to offer to somebody who doesn't stop, or null.</summary>
        string? Worth(Spot s) => p.Offered(s) is { } o && (s.Kind != "home" || o.StartsWith("Build")) && (s.Kind != "sawmill" || o.StartsWith("Saw ")) ? o : null;

        /// <summary>The trade that lags behind the most of those that can go on now, but for the last few.</summary>
        void Other()
        {
            // every other time a fight, for whoever has been standing at workbenches
            if (p.GoalName != "Get stronger" && (_fights = !_fights) && Foes.List.Where(f => !f.Boss && f.Level <= MathF.Max(1, p.Hero.Best) && p.Game.MayFight(f) && Find("foe", f.Id) is { } at && !Shuns(at) && !Later(at)).MaxBy(f => f.Level) is { } prey)
            { (_other, _until, _off) = (Find("foe", prey.Id), _t + Changes, _t); _next = _t + 15; return; }
            p._want = null; foreach (var s in Trades.Where(s => !_had.Contains(s) && p.Hero[s] < Levels.Most).OrderBy(s => p.Hero.Points[(int)s]))
                if (p.Trains(s, Find) is { } at && !Shuns(at) && p.Pickable(at.What)?.Skill == s) { _had.Add(s); if (_had.Count > 4) _had.RemoveAt(0); (_other, _until, _off) = (at, _t + Changes, _t); _next = _t + 15; return; }
            if (_had.Count > 0) _had.RemoveAt(0); _next = _t + 10;
        }

        void Does(bool quiet)
        {
            var g = p.Game; if ((_other ?? p.Goal) is not { } goal || goal.Kind is "route" or "place" or "bank" || Shuns(goal)) { if (_other != null) _other = null; else Other(); return; }
            bool there = _other != null || Close(goal); double waited = _t - _since;
            switch (goal.Kind)
            {
                case "talk":
                    if (!quiet || !there && waited < Talks) return;
                    if (!g.Journal.Leading.Any(r => r.Step.Aim == Aim.Talk && r.Step.What == goal.What || r.Step.Aim == Aim.Bring && r.Quest.Giver == goal.What && p.Hero.Has(r.Step.What) >= r.Step.Count) && g.Journal.Next(goal.What) == null) { Shun(goal, 300); return; }
                    p.Meet(goal); p.Fresh(); _next = _t + 4; return;
                case "foe":
                    if (!there && waited < Works) return; var foe = Foes.Of(goal.What);
                    if (p.GoalName == "Get stronger" && p.Hero.Contract is { } id && Foes.Of(id) is { Boss: false } hired && hired.Level <= p.Hero.Best + 1 && hired.Level > p.Hero.Best * 0.6f && g.MayFight(hired) && Find("foe", id) != null) foe = hired;
                    bool on = false; if (g.MayFight(foe)) Aside(() => on = g.Begin(foe)); if (!on) Shun(goal, 180); return;
                case "job":
                    if (!there && waited < Works) return;
                    if (goal.What == "smelt" && _other == null && p.Best() is { } gear) { p.Hero.Make(gear); p.Tell("New: " + gear.Name, 2); p.Fresh(); _next = _t + 2; return; }
                    bool began = false; if (p.Pickable(goal.What) is { } job) Aside(() => began = g.Begin(job)); _off = _t; if (!began) { Shun(goal, 120); _other = null; } return;
                default:
                    if (!there && waited < Works) return; if (Worth(goal) == null) { Shun(goal, 120); return; }
                    g.News.Clear(); if (goal.Kind == "contract") { g.NewContract(); News(); } else Aside(() => p.UseMore(goal)); p.Fresh(); _next = _t + 2; return;
            }
        }

        /// <summary>What happens beside the road is told in few words, and never as if the rider had stood there. True when that was all.</summary>
        public bool Hears(Event e)
        {
            bool calm = p.JustRiding;
            if (e.What is What.QuestStep or What.QuestDone) _steps++;
            if (!p.Game.Aside) return false;
            switch (e.What)
            {
                case What.Blow or What.Hunted or What.Caught or What.Escaped or What.Away or What.Bagged: return true;
                case What.Won:
                    Won++; var foe = Foes.Of(e.Who); p._beaten = 0; _next = _t + 6; if (foe.Boss) p.Tell($"{foe.Name} is down", 2); else if (!calm) p.Put($"{foe.Name} is down."); return true;
                case What.Lost:
                    p._beaten++; _next = _t + 30; if (!calm) p.Put($"{Foes.Of(e.Who).Name} won that one. You ride on."); if (p._beaten % 2 == 0) { _hard[Foes.Of(e.Who).Id] = (p.Hero.Best, _t + 1500); p.Fresh(); if (_other?.Kind == "foe") _other = null; } return true;
                case What.Full: p._full = true; return true;
                case What.Ran_Out: _next = _t + 2; if (_other != null) _other = null; return true;
                case What.Made: Made++; return calm;
                case What.Drop when !e.Worth: return calm;
            }
            return false;
        }

        /// <summary>Somebody who has won twice waits until the rider fights better or half an hour has gone by; there are other quests.</summary>
        public bool Later(Spot s) => s.Kind == "foe" && _hard.TryGetValue(s.What, out var h) && p.Hero.Best < h.Best + 2 && _t < h.Until;

        public (string, string, float, bool)? Tells()
        {
            if (p.Game.Sideline is not { } s) return null;
            return s.Doing switch
            {
                Doing.Fighting => (s.Foe!.Name, "", s.Theirs, true), Doing.Hunted => ("Somebody follows you", "Not for long", s.Done, false), Doing.Down => ("Beaten", "Up again in a moment", 0, false),
                Doing.Hunting => (s.Job!.Name, s.Made > 0 ? $"{s.Made} caught" : "On its trail", s.Done, false), _ => (s.Job!.Name, s.Made > 0 ? $"{s.Made} done" : "", s.Done, false),
            };
        }
    }
}

/// <summary>Brings what the rider chose in the options.</summary>
sealed class MeanwhileExtra : Extra { protected override void Opened() => S.Play.Progress = S.Wants.GoesOn; }
