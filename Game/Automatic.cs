using Rider.Bike;
using Rider.Bike.Pack;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>
/// The automatic ride: just riding, in company. Somebody only pedals. The way, the turns, the place in the group, the line through a bend and the brakes are the game's business; the group,
/// the wind and the road answer the legs and nothing else. It is a way to just ride, not a third door: everything that holds there holds here.
/// </summary>
public sealed partial class Play
{
    /// <summary>The company, while the automatic ride is on.</summary>
    public Race? Company => Routes is { Now: RouteRide.Stage.On, Race: { Pack: not null } race } ? race : null;
    /// <summary>How hard the group rides, as chosen last.</summary>
    public Pace1 Group = Pace1.Steady; public Action? Grouped;
    public static readonly (string Name, string Says)[] Groups = [("Easy", "Room to talk. It waits for you."), ("Steady", "A pace for an hour or two. It waits for you."), ("Hard", "Work, but not a race. It waits for you."), ("Race", "They attack, and nobody waits.")];
    const string Tour1 = "automatic";

    /// <summary>Off with a group, at once. While it is on, only the group's pace changes.</summary>
    /// <param name="outing">The outing to ride; left out it is the one that stands ready, which lasts two hours.</param>
    public bool Automatic(Pace1 level, Route? outing = null)
    {
        if (Group != level) { Group = level; Grouped?.Invoke(); }
        if (Now.OnFoot) { Put("The automatic ride is for the bike. On foot nobody keeps the wind off you.", Channel.Game, "", 0x0000B0); return false; }
        if (Company is { } with && (outing == null || outing.Is(Routes.Outing))) { with.Among(level); return true; }
        JustRide(); if (!Sets(level, outing ?? Routes.Ready)) return false; JustRide(); return true;
    }
    bool Sets(Pace1 level, Route? outing = null) => Routes.Begin(outing ?? Around1(), outing != null, t => new Race(t, Roads, Routes.Legs, level, Bike.Rider, (ulong)Routes.Day * 7919 + (ulong)(Hero.Metres / 100) + (ulong)level));
    /// <summary>The way is ridden to its end, which is hours away: another one begins there, with the same people.</summary>
    internal void Onward() { float speed = Speed; Routes.Leave(); if (Sets(Group)) Speed = _earned = speed; }

    /// <summary>A way of some sixty kilometres through all of the land, made of the routes there are: each stretch is a piece of one of them with its hills, and has weather of its own.</summary>
    Route Around1()
    {
        var dice = new Random(Routes.Day * 31 + (int)(Hero.Metres / 1000)); var all = Routes.All.Where(r => r.Riders == 0 && r.Of == null && r.Seals <= Math.Max(1, Hero.Seals)).Select(r => (Route: r, Track: Routes.Lay(r))).Where(a => a.Track.Length > 700 && Wide(a.Track)).OrderBy(_ => dice.Next()).ToArray();
        if (all.Length == 0) all = [.. Routes.All.Take(1).Select(r => (r, Routes.Lay(r)))];
        List<string[]> laps = []; List<Route> from = []; float km = 0; const float Piece = 7000;
        for (int i = 0; km < 60; i++)
        {
            var (r, t) = all[i % all.Length]; List<string> way = []; int lap = 0; float far = 0; while (far < Piece) { way.AddRange(r.Laps[lap % r.Laps.Length]); far += lap < t.LapEnds.Length ? t.LapEnds[lap] - (lap == 0 ? 0 : t.LapEnds[lap - 1]) : t.LapEnds[0]; lap++; }
            // no node twice in a row: a lap ends where the next begins
            laps.Add([.. way.Where((n, k) => k == 0 || way[k - 1] != n)]); from.Add(r); km += far / 1000;
        }
        var bare = new Route(Tour1, "Automatic ride", "The game does everything but pedal.", km, 1, 0, Hour.Day, [.. laps], [], default, [], null, false) { Hours = [Hour.Day, Hour.Day, Hour.Dusk, Hour.Night, Hour.Dawn, Hour.Day] };
        // the hills lie on each stretch as they lie on their own route, at their own length and never on two stretches
        var laid = new Track(Roads, bare, Track.ShareFor(Routes.Legs)); List<Part> hills = [];
        for (int i = 0; i < laid.LapEnds.Length; i++)
        {
            var r = from[i % from.Count]; float start = i == 0 ? 0 : laid.LapEnds[i - 1], end = laid.LapEnds[i], whole = Routes.Lay(r).Length;
            foreach (var p in r.Parts.Where(p => p.What == Lies.Hill)) for (float at = start; at < end; at += whole) { float a = at + p.From * whole, b = at + p.To * whole; if (b <= end) hills.Add(p with { From = a / laid.Length, To = b / laid.Length }); }
        }
        return bare with { Km = laid.Length / 1000, Parts = [.. hills] };

        // two abreast nearly everywhere, or a group has no room
        static bool Wide(Track t) { int narrow = 0, n = 0; for (float m = 0; m < t.Length; m += 20, n++) { var (l, r) = t.Room(m); if (l + r < 1.6f) narrow++; } return narrow < n * .12f; }
    }

    /// <summary>What the legs do among others.</summary>
    float Along(Race with, float dt)
    {
        if (Now.OnFoot) { Routes.Leave(); Put("On foot now: the group rides on without you.", Channel.Game, "", 0x0000B0); return 0; }
        // without a signal nobody knows what the legs do: the bike rolls out, and the others wait
        float speed = Speed / Raced, metres = with.Rides(ref speed, Now.Connected ? Now.Watts : 0, Now.Connected ? Now.Brake : .3f, dt * Raced); Speed = speed * Raced; // by keyboard all of them take their time, so it is as fast as a walk
        (_earned, _gains, _slows) = (Speed, 0, false); return metres;
    }
}

/// <summary>Keeps how hard the group rides.</summary>
sealed class GroupExtra : Extra
{
    protected override void Opened() { S.Play.Group = S.Wants.Group; S.Play.Grouped = () => { S.Wants.Group = S.Play.Group; S.Remember(); }; }
}
