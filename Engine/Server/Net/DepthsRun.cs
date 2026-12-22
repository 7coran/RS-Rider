using System.Numerics;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Player;

namespace Sapien.Online;

/// <summary>
/// An expedition under way, on the server: takes its people down, runs what each chamber asks as a part of <see cref="EventGround"/>, counts falls,
/// and brings everybody home. The rules of doors and crews are <see cref="Expedition"/>'s. One at a time: there is one such place.
/// </summary>
public sealed class DepthsRun(Fight fight, EventGround events)
{
    /// <summary>Seconds a lost chamber stays quiet, people stay after the end, and after a defeat.</summary>
    const int Again = 6, Stays = 60, StaysBeaten = 12, Hz = 60;

    sealed class Member { public required Body Body; public required ulong Who; public Vector3 Home, From; public float HomeYaw, FromYaw; public bool Down; }
    sealed class Chambers { public OpenEvent? Now; public int Next; }

    readonly List<Member> _people = [];
    readonly Chambers[] _crews = [new(), new(), new()];
    long _house;
    Expedition? _trip;
    int _ends, _over;

    public bool Busy => _trip != null;
    public Expedition? Trip => _trip;
    /// <summary>It is over, well or badly, with those who are there at that moment. Called once, before they go home.</summary>
    public Action<long, Expedition, IReadOnlyList<Body>>? Ended;
    /// <summary>A chamber was finished or lost: crew, depth, what it asked, and whether it was done.</summary>
    public Action<int, int, Chamber, bool>? Chamber;

    /// <summary>What everybody is told, for the doors of the server's own ground too.</summary>
    public DepthsNews News;

    /// <summary>Everybody who signed up and can come is taken down. Those who can't stay behind; their crews must do without them.</summary>
    public HouseResult Start(long house, Expedition trip, IEnumerable<(Body body, ulong who)> people, int tick, long now, bool few = false)
    {
        if (Busy) return HouseResult.NotNow;
        var come = people.Where(p => !p.body.Dead && p.body.Goods is not ({ InRaid: true } or { Frozen: true } or { Raid.Riding: true }) && trip.CrewOf(p.who) >= 0).ToList();
        foreach (ulong who in trip.People.ToArray()) if (!come.Exists(p => p.who == who)) trip.Leave(who);
        if (trip.Start(now, few) is not HouseResult.Ok and var no) return no;
        (_house, _trip, _over, _ends) = (house, trip, 0, tick + Expedition.Minutes * 60 * Hz);
        foreach (var c in _crews) (c.Now, c.Next) = (null, tick + 3 * Hz);
        var n = new int[Expedition.Crews];
        foreach (var (body, who) in come)
        {
            int crew = trip.CrewOf(who);
            var m = new Member { Body = body, Who = who, Home = body.Seat.Kit.Home, HomeYaw = body.Seat.Kit.HomeYaw, From = body.Feet, FromYaw = body.Seat.State.Motor.ViewYaw };
            _people.Add(m);
            Put(m, crew, 0, n[crew]++);
        }
        Tell(tick);
        return HouseResult.Ok;
    }

    static void Put(Member m, int crew, int depth, int place)
    {
        var at = Depths.Before(crew, depth, place);
        (m.Body.Seat.Kit.Home, m.Body.Seat.Kit.HomeYaw) = (at, 0f);
        m.Body.Seat.State = PlayerState.At(at, 0f, in m.Body.Seat.Kit);
    }

    /// <summary>Where somebody on an expedition is written down: where they were called away from.</summary>
    public (Vector3 at, float yaw)? PlaceOf(Body b) => _people.Find(m => m.Body == b) is { } m ? (m.From, m.FromYaw) : null;

    /// <summary>Goes home, or is gone from the world.</summary>
    public void Leave(Body b)
    {
        if (_people.Find(m => m.Body == b) is not { } m) return;
        _people.Remove(m);
        _trip?.Leave(m.Who);
        Home(m);
        if (_people.Count == 0) _trip = null;
    }

    static void Home(Member m)
    {
        ref var kit = ref m.Body.Seat.Kit;
        (kit.Home, kit.HomeYaw) = (m.Home, m.HomeYaw);
        if (Depths.Within(m.Body.Feet)) m.Body.Seat.State = PlayerState.At(m.From, m.FromYaw, in kit);
        m.Body.Doings.News.Depths = default;
        m.Body.Doings.Version++;
    }

    public void Step(int tick, long now)
    {
        if (_trip is not { } trip) { News = default; return; }
        trip.Step(now);
        for (int i = 0; i < _people.Count; i++)
        {
            var m = _people[i];
            int crew = Depths.CrewAt(m.Body.Feet);
            if (!m.Body.Dead) { trip.Walk(m.Who, crew); m.Down = false; }
            else if (!m.Down)
            {
                m.Down = true;
                trip.Fell(now);
                // they stand up in the passage before the chamber
                m.Body.Seat.Kit.Home = Depths.Before(crew, Math.Min(trip.Done[crew], Expedition.Depth - 1), i);
            }
        }
        if (_over == 0) for (int c = 0; c < Expedition.Crews && trip.State == Expedition.Stand.Under; c++) Crew(trip, c, tick, now);
        if (trip.State > Expedition.Stand.Under)
        {
            if (_over == 0)
            {
                _over = tick + (trip.State == Expedition.Stand.Back ? Stays : StaysBeaten) * Hz;
                foreach (var c in _crews) { c.Now?.Stop(); c.Now = null; }
                Ended?.Invoke(_house, trip, [.. _people.Select(p => p.Body)]);
            }
            else if (tick >= _over) { while (_people.Count > 0) Leave(_people[^1].Body); _trip = null; return; }
        }
        if (tick % 10 == 0 || _over == tick) Tell(tick);
    }

    void Crew(Expedition trip, int crew, int tick, long now)
    {
        var c = _crews[crew];
        int depth = trip.Done[crew];
        if (c.Now is { } e)
        {
            if (e.State == EventState.Running) return;
            bool done = e.State == EventState.Won;
            (c.Now, c.Next) = (null, tick + Again * Hz);
            Chamber?.Invoke(crew, depth, trip.At(crew, depth), done);
            if (done) { trip.Finished(crew, now); Tell(tick); }
            return;
        }
        if (tick < c.Next || !trip.DoorOpen(crew) || !_people.Exists(m => !m.Body.Dead && Depths.CrewAt(m.Body.Feet) == crew && Depths.DepthAt(m.Body.Feet) == depth)) return;
        c.Now = events.Begin(Plan(trip.At(crew, depth), Depths.Middle(crew, depth)), tick);
    }

    /// <summary>What a chamber asks, in the measure of one person; <see cref="OpenEvent.Size"/> makes it fit the crew.</summary>
    public static EventPlan Plan(Chamber asks, Vector3 middle)
    {
        var plan = asks == Guild.Chamber.Giant ? EventGround.Colossal("the deep", middle) : new EventPlan
        {
            Middle = middle,
            Stages = asks switch
            {
                Guild.Chamber.Fight => [EventGround.Kill(4400f, "Clear the chamber")],
                Guild.Chamber.Carry => [EventGround.Carry(14f)],
                Guild.Chamber.Hold => [EventGround.Hold(80f)],
                Guild.Chamber.Climb => [EventGround.Carry(11f, "Carry the crates up to the ledge")],
                _ => [EventGround.Strong(4200f)],
            },
        };
        plan.Name = asks switch { Guild.Chamber.Fight => "The guard room", Guild.Chamber.Carry => "The store", Guild.Chamber.Hold => "The seal", Guild.Chamber.Climb => "The ledge", Guild.Chamber.Dark => "What sleeps here", _ => "The giant below" };
        if (asks == Guild.Chamber.Climb) plan.Middle = middle + Vector3.UnitY * Depths.Ledge;
        foreach (var s in plan.Stages) if (asks != Guild.Chamber.Giant) s.Seconds = 420;
        (plan.Part, plan.Radius) = (true, 38f);
        return plan;
    }

    void Tell(int tick)
    {
        var trip = _trip!;
        var n = new DepthsNews { State = trip.State, People = (byte)trip.Count, FallsLeft = (short)trip.FallsLeft, Ends = _over != 0 ? _over : _ends };
        for (int c = 0; c < Expedition.Crews; c++)
        {
            (n.Done[c], n.Crew[c]) = ((byte)trip.Done[c], (byte)trip.Size(c));
            for (int d = 0; d < Expedition.Depth; d++) n.Asks[c * Expedition.Depth + d] = (byte)trip.At(c, d);
        }
        News = n;
        foreach (var m in _people)
        {
            n.Mine = (byte)Math.Max(0, trip.CrewOf(m.Who));
            ref var told = ref m.Body.Doings.News.Depths;
            if (Plain<DepthsNews>.Same(in told, in n)) continue;
            told = n;
            m.Body.Doings.Version++;
        }
    }
}
