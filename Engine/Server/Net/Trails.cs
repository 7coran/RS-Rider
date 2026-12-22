using System.Numerics;
using Sapien.City;
using Sapien.Combat;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Progression;
using Sapien.Skills;
using Sapien.Twists;
using Sapien.World;

namespace Sapien.Online;

/// <summary>Riddles that lead through a city from note to note, on the server (<see cref="Trail"/>). <see cref="Step"/> it once a tick after the players have moved.</summary>
public sealed class Trails
{
    readonly Fight _fight;
    readonly List<Trail> _trails;
    /// <summary>Of each trail: where its first note lies and then the others; null when the level has not all of its places.</summary>
    readonly Vector3[]?[] _spots;
    readonly List<Vector3> _lamps;
    readonly List<Body> _people = [];
    readonly int _all;

    public int Count => _trails.Count;
    public Trail this[int i] => _trails[i];
    public Vector3[]? Spots(int i) => _spots[i];

    /// <param name="ways">The streets: a note always lies beside one, so it can be walked to.</param><param name="lamps">On the roofs; a lit one shows the nearest first note.</param>
    public Trails(Fight fight, List<Trail> trails, IReadOnlyList<Place> places, Ways? ways, List<Vector3> lamps)
    {
        (_fight, _trails, _lamps, _spots) = (fight, trails, lamps, new Vector3[]?[trails.Count]);
        for (int i = 0; i < trails.Count; i++)
        {
            var spots = new Vector3[trails[i].Stops.Count + 1];
            bool whole = true;
            for (int k = 0; k < spots.Length && whole; k++) whole = Spot(k == 0 ? trails[i].Start : trails[i].Stops[k - 1].Place, i * 7 + k, places, ways, out spots[k]);
            if (whole) { _spots[i] = spots; _all++; }
        }
    }

    /// <summary>Beside the street nearest to a place, a few metres off its middle: another side for another trail.</summary>
    bool Spot(string name, int turn, IReadOnlyList<Place> places, Ways? ways, out Vector3 at)
    {
        at = default;
        // a ward may have the name of its square, and the square is what is meant
        Place? place = null;
        foreach (var p in places) if (p.Name == name && (place == null || place.Kind == "Ward")) place = p;
        if (place == null) return false;
        at = place.At;
        if (ways != null)
        {
            int near = ways.Near(place.At, 60f);
            if (near < 0) return false;
            at = ways.At[near];
        }
        for (int i = 0; i < 24; i++) if (EventGround.Ground(_fight.Solids, at, turn * 97f + i * 30f, i < 12 ? 3f : 1.5f, out var spot)) { at = spot; return true; }
        return false;
    }

    public void Join(Body body) { body.Doings ??= new(); _people.Add(body); }
    public void Leave(Body body) => _people.Remove(body);

    bool On => (_fight.Twists & Twist.Trails) != 0;
    static bool Free(Body b) => b.Goods is { InRaid: false, Frozen: false, Unsettled: false } && !b.Dead && !Guild.Depths.Within(b.Feet);

    /// <summary>Where the next note of this one lies; null when on no trail.</summary>
    Vector3? Next(Belongings goods) => goods.Trail is > 0 and var t && t <= _trails.Count && _spots[t - 1] is { } spots && goods.TrailStep + 1 < spots.Length ? spots[goods.TrailStep + 1] : null;

    public void Step(int tick)
    {
        foreach (var b in _people)
        {
            if (On && Free(b) && b.Seat.Input.Interact.IsSet) Take(b, tick);
            if ((tick + b.Id) % 10 == 0) Tell(b, On && b.Goods is { InRaid: false } && !Guild.Depths.Within(b.Feet));
        }
    }

    void Take(Body b, int tick)
    {
        const float reach = Trail.Reach * Trail.Reach;
        var goods = b.Goods;
        if (Next(goods) is { } next && Vector3.DistanceSquared(next, b.Feet) < reach)
        {
            // whoever is on the same riddle and has come along has found it too
            int trail = goods.Trail, step = goods.TrailStep;
            foreach (var o in _people)
                if (o == b || Free(o) && o.Goods.Trail == trail && o.Goods.TrailStep == step && Vector3.DistanceSquared(o.Feet, b.Feet) < Trail.Friends * Trail.Friends) Found(o, tick);
            return;
        }
        for (int i = 0; i < _trails.Count; i++)
        {
            if (_spots[i] is not { } spots || goods.Trail == i + 1 || Has(goods, i) || Vector3.DistanceSquared(spots[0], b.Feet) >= reach) continue;
            foreach (var o in _people)
                if (o == b || Free(o) && o.Party == b.Party && o.Goods.Trail == 0 && !Has(o.Goods, i) && Vector3.DistanceSquared(o.Feet, b.Feet) < Trail.Friends * Trail.Friends) Begin(o, i, tick);
            return;
        }
    }

    static bool Has(Belongings goods, int trail) => (goods.TrailsDone >> trail & 1) != 0;

    void Begin(Body b, int trail, int tick)
    {
        (b.Goods.Trail, b.Goods.TrailStep) = ((byte)(trail + 1), 0);
        Say(b, TrailNote.First, tick);
    }

    void Found(Body b, int tick)
    {
        var goods = b.Goods;
        int trail = goods.Trail - 1, kill = XpCurve.KillXp(goods.Goods.Level);
        if (++goods.TrailStep < _trails[trail].Stops.Count) { goods.AddXp(kill * Trail.NoteKills); Say(b, TrailNote.Next, tick); return; }
        goods.TrailsDone |= 1u << trail;
        (goods.Trail, goods.TrailStep) = (0, 0);
        goods.AddXp(kill * Trail.EndKills);
        goods.GiveShards(Rarity.Rare, 3);
        goods.GiveShards(Rarity.Epic, 1);
        Say(b, TrailNote.Cache, tick);
    }

    void Say(Body b, TrailNote what, int tick)
    {
        ref var n = ref b.Doings.News.Trails;
        (n.Found, n.FoundTick) = (what, tick);
        b.Doings.Version++;
        // at once and together: what was found is said by the name of the trail
        Tell(b, true);
    }

    void Tell(Body b, bool on)
    {
        ref var told = ref b.Doings.News.Trails;
        var n = new TrailNews { Found = told.Found, FoundTick = told.FoundTick };
        if (on)
        {
            var goods = b.Goods;
            for (int i = 0; i < _trails.Count; i++) if (_spots[i] != null && Has(goods, i)) n.Done++;
            n.All = (byte)_all;
            float far = float.MaxValue;
            if (Next(goods) is { } next)
            {
                far = Vector3.Distance(next, b.Feet);
                (n.Trail, n.Step, n.Feel) = (goods.Trail, goods.TrailStep, Trail.Feel(far));
                if (far < Trail.Seen) (n.Note, n.At) = (goods.TrailStep + 1 == _trails[goods.Trail - 1].Stops.Count ? TrailNote.Cache : TrailNote.Next, next);
            }
            if (n.Note == TrailNote.None) First(b, ref n);
        }
        if (Plain<TrailNews>.Same(in told, in n)) return;
        told = n;
        b.Doings.Version++;
    }

    void First(Body b, ref TrailNews n)
    {
        bool lamp = false;
        for (int i = 0; i < _lamps.Count && !lamp; i++) lamp = (b.Goods.Lamps >> i & 1) != 0 && Vector3.DistanceSquared(_lamps[i], b.Feet) < 36f;
        float near = lamp ? 5000f : Trail.FirstSeen;
        for (int i = 0; i < _trails.Count; i++)
            if (_spots[i] is { } spots && b.Goods.Trail != i + 1 && !Has(b.Goods, i) && Vector3.Distance(spots[0], b.Feet) is var d && d < near)
                (near, n.Note, n.Begins, n.At) = (d, TrailNote.First, (byte)(i + 1), spots[0]);
    }
}
