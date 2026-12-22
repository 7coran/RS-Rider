using System.Numerics;
using Sapien.City;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Player;
using Sapien.Progression;
using Sapien.Skills;
using Sapien.Twists;
using Sapien.World;

namespace Sapien.Online;

/// <summary>A city's lamps to light and parcels to carry, on the server (<see cref="Lamps"/>, <see cref="Errand"/>). <see cref="Step"/> it once a tick after the players have moved.</summary>
public sealed class Errands
{
    /// <summary>A post is told of from here on.</summary>
    const float Told = 60f;
    const int Hz = 60;

    sealed class Post { public string Name = ""; public Vector3 At; public readonly Vector3[] Stands = new Vector3[Errand.Offers]; public int Point; }
    sealed class Parcel
    {
        public ParcelKind Kind; public Post To = null!; public float Metres, Whole = 100f; public int Began, Due, Ends;
        public readonly List<(Person who, float carried)> Hands = [];
    }
    sealed class Person(Body body) { public readonly Body Body = body; public Parcel? Has; public Vector3 Was = body.Feet; public int Hurts = body.Hurts; public float Fell; }

    readonly Fight _fight;
    readonly List<Vector3> _lamps;
    readonly List<Post> _posts = [];
    readonly Ways? _ways;
    readonly float[,] _far;
    readonly List<Person> _people = [];

    public int LampCount => _lamps.Count;
    public IReadOnlyList<Vector3> LampSpots => _lamps;
    public int Posts => _posts.Count;
    public Vector3 PostAt(int i) => _posts[i].At;
    /// <summary>Where all the parcels lie: nothing else that E takes may stand there.</summary>
    public IEnumerable<Vector3> Taken => _posts.SelectMany(p => p.Stands);
    /// <summary>Told of every parcel that arrived: who brought it, what it was, how far, seconds, medal.</summary>
    public Action<Body, ParcelKind, float, float, Medal>? Brought;

    /// <param name="places">Where posts may be, best first.</param><param name="ways">The streets; without them ways are guessed.</param>
    public Errands(Fight fight, List<Vector3> lamps, IEnumerable<(string name, Vector3 at)> places, Ways? ways, int most = 18, float apart = 170f)
    {
        (_fight, _ways) = (fight, ways);
        // where the city has changed since a lamp was put there it stands on nothing: it stays dark, and keeps its number
        _lamps = lamps;
        for (int i = 0; i < lamps.Count; i++) if (!Holds(fight.Solids, lamps[i])) lamps[i] = new(0f, -9999f, 0f);
        foreach (var (name, at) in places)
        {
            if (_posts.Count >= most) break;
            if (_posts.Exists(p => Vector3.Distance(p.At, at) < apart) || !fight.Solids.Ray(at + Vector3.UnitY * 2f, -Vector3.UnitY, 6f, out var floor)) continue;
            var post = new Post { Name = name, At = floor.Point, Point = ways?.Near(floor.Point, 15f) ?? 0 };
            if (post.Point < 0 || !Stands(post)) continue;
            _posts.Add(post);
        }
        _far = new float[_posts.Count, _posts.Count];
    }

    /// <summary>Something is under this lamp, if only the tip of a gable that a single line may miss.</summary>
    public static bool Holds(ISolids solids, Vector3 lamp)
    {
        for (int i = 0; i < 9; i++)
            if (solids.Ray(lamp + Vector3.UnitY + (i == 0 ? default : Maths.Turn(i * 45f, new Vector3(0f, 0f, 0.3f))), -Vector3.UnitY, 2.5f, out _)) return true;
        return false;
    }

    /// <summary>Three free spots beside each other, off the middle.</summary>
    bool Stands(Post post)
    {
        for (int turn = 0; turn < 12; turn++)
        {
            int n = 0;
            for (int k = 0; k < Errand.Offers; k++)
                if (EventGround.Ground(_fight.Solids, post.At, turn * 30f + (k - 1) * 36f, 5f, out post.Stands[k])) n++;
            if (n == Errand.Offers) return true;
        }
        return false;
    }

    public void Join(Body body) { body.Doings ??= new(); _people.Add(new(body)); }
    public void Leave(Body body) => _people.RemoveAll(p => p.Body == body);

    float Metres(int a, int b)
    {
        if (a > b) (a, b) = (b, a);
        if (_far[a, b] != 0f) return _far[a, b];
        // the search keeps notes of its own, and players are told on several threads
        lock (_far) return _far[a, b] != 0f ? _far[a, b] : _far[a, b] = Measured(a, b);
    }
    float Measured(int a, int b)
    {
        float far = Vector3.Distance(_posts[a].At, _posts[b].At) * 1.35f;
        if (_ways?.Find(_posts[a].Point, _posts[b].Point) is { } way)
        {
            far = 0f;
            for (int i = 1; i < way.Length; i++) far += Vector3.Distance(_ways.At[way[i - 1]], _ways.At[way[i]]);
        }
        return far;
    }

    /// <summary>Where this one goes now, or -1. The same for everybody who looks.</summary>
    int Goal(int post, int offer, int tick)
    {
        uint h = (uint)(tick / Errand.TurnTicks) * 2654435761u ^ (uint)(post * 31 + offer * 7 + 1) * 2246822519u;
        h ^= h >> 15; h *= 3266489917u; h ^= h >> 13;
        for (int i = 0; i < _posts.Count; i++)
        {
            int to = (int)((h + (uint)i) % (uint)_posts.Count);
            if (to == post || Vector3.Distance(_posts[post].At, _posts[to].At) > Errand.FarWay) continue;
            if (Metres(post, to) is >= Errand.NearWay and <= Errand.FarWay) return to;
        }
        return -1;
    }

    public void Step(int tick)
    {
        bool runs = (_fight.Twists & Twist.Courier) != 0, lamps = (_fight.Twists & Twist.Lamps) != 0;
        foreach (var p in _people)
        {
            bool here = p.Body.Goods is { InRaid: false, Frozen: false } && !Guild.Depths.Within(p.Body.Feet);
            if (!runs || !here || p.Body.Dead) p.Has = null;
            if (p.Has != null) Carry(p, tick);
            else if (runs && here && !p.Body.Dead && p.Body.Seat.Input.Interact.IsSet) Pick(p, tick);
            if (lamps && here && !p.Body.Dead && (tick + p.Body.Id) % 6 == 0) Light(p, tick);
            (p.Was, p.Hurts, p.Fell) = (p.Body.Feet, p.Body.Hurts, p.Body.Seat.State.Motor.Velocity.Y);
        }
        // saying it touches nobody else: on all threads
        (_now, _runs, _lit) = (tick, runs, lamps);
        _fight.Each(_people.Count, _telling ??= i =>
        {
            var p = _people[i];
            if ((_now + p.Body.Id) % 10 != 0) return;
            bool here = p.Body.Goods is { InRaid: false, Frozen: false } && !Guild.Depths.Within(p.Body.Feet);
            Tell(p, _now, _runs && here, _lit && here);
        });
    }
    int _now;
    bool _runs, _lit;
    Action<int>? _telling;

    void Light(Person p, int tick)
    {
        var goods = p.Body.Goods;
        for (int i = 0; i < _lamps.Count; i++)
        {
            if ((goods.Lamps >> i & 1) != 0 || Vector3.DistanceSquared(p.Body.Feet, _lamps[i]) > Lamps.Reach * Lamps.Reach) continue;
            goods.Lamps |= 1ul << i;
            int lit = BitOperations.PopCount(goods.Lamps);
            goods.AddXp(XpCurve.KillXp(goods.Goods.Level) * 6);
            goods.GiveShards(lit % Lamps.Set == 0 ? Rarity.Rare : lit % 2 == 0 ? Rarity.Uncommon : Rarity.Common, lit % Lamps.Set == 0 ? 2 : 1);
            ref var n = ref p.Body.Doings.News.Errands;
            (n.LastLamp, n.LampTick, n.Lit) = ((byte)(i + 1), tick, (byte)lit);
            p.Body.Doings.Version++;
            return;
        }
    }

    // ---------------------------------------------------------------- parcels

    void Pick(Person p, int tick)
    {
        for (int i = 0; i < _posts.Count; i++)
        {
            if (Vector3.DistanceSquared(_posts[i].At, p.Body.Feet) > 100f) continue;
            for (int k = 0; k < Errand.Offers; k++)
            {
                if (Vector3.DistanceSquared(_posts[i].Stands[k], p.Body.Feet) > Errand.Reach * Errand.Reach || Goal(i, k, tick) is var to && to < 0) continue;
                float metres = Metres(i, to);
                int seconds = Errand.Seconds(metres);
                var kind = (ParcelKind)(k + 1);
                p.Has = new() { Kind = kind, To = _posts[to], Metres = metres, Began = tick, Due = tick + seconds * Hz, Ends = tick + (int)(seconds * Errand.Patience(kind)) * Hz };
                p.Has.Hands.Add((p, 0f));
                return;
            }
        }
    }

    void Carry(Person p, int tick)
    {
        var has = p.Has!;
        ref readonly var motor = ref p.Body.Seat.State.Motor;
        float step = Vector3.Distance(p.Body.Feet, p.Was);
        // set down somewhere else by the game itself: a road that is none
        if (step > 8f || tick > has.Ends) { p.Has = null; return; }
        int mine = has.Hands.FindIndex(h => h.who == p);
        has.Hands[mine] = (p, has.Hands[mine].carried + step);
        if (has.Kind == ParcelKind.Glass)
        {
            if (p.Body.Hurts != p.Hurts) has.Whole -= Errand.Crack;
            if (motor.Grounded && p.Fell < -Errand.HardLanding) has.Whole -= Errand.Crack;
        }
        else if (has.Kind == ParcelKind.Pies && motor.Velocity.LengthSquared() < Errand.WarmSpeed * Errand.WarmSpeed && tick > has.Began + 2 * Hz) has.Whole -= Errand.Cools / Hz;
        if (has.Whole <= 0f) { p.Has = null; return; }
        if (Vector3.DistanceSquared(p.Body.Feet, has.To.At) < Errand.Arrive * Errand.Arrive) { Arrived(p, has, tick); return; }
        if (!p.Body.Seat.Input.Interact.IsSet || Taker(p) is not { } next) return;
        (p.Has, next.Has) = (null, has);
        if (has.Hands.Exists(h => h.who == next)) return;
        has.Hands.Add((next, 0f));
        if (has.Hands.Count > Errand.MostHands) return;
        int more = (int)(has.Metres / Errand.Pace * Errand.FreshHands * Hz);
        (has.Due, has.Ends) = (has.Due + more, has.Ends + more);
    }

    Person? Taker(Person p)
    {
        Person? best = null; float near = Errand.Hand;
        foreach (var o in _people)
            if (o != p && o.Has == null && !o.Body.Dead && o.Body.Goods is { InRaid: false } && o.Body.Side == p.Body.Side && Vector3.Distance(o.Body.Feet, p.Body.Feet) is var d && d < near) (best, near) = (o, d);
        return best;
    }

    void Arrived(Person last, Parcel has, int tick)
    {
        last.Has = null;
        float share = (tick - has.Began) / (float)Math.Max(1, has.Due - has.Began);
        var medal = Errand.Grade(has.Kind, share, has.Whole);
        Brought?.Invoke(last.Body, has.Kind, has.Metres, (tick - has.Began) / (float)Hz, medal);
        foreach (var (who, carried) in has.Hands)
        {
            if (carried < Errand.LeastCarried || !_people.Contains(who) || who.Body.Goods is not { InRaid: false } goods) continue;
            goods.AddXp((int)(XpCurve.KillXp(goods.Goods.Level) * Errand.Kills(medal, has.Metres)));
            if (medal == Medal.Gold) goods.GiveShards(Rarity.Common, 2);
            ref var n = ref who.Body.Doings.News.Errands;
            (n.Paid, n.PaidTick) = (medal, tick);
            who.Body.Doings.Version++;
        }
    }

    // ---------------------------------------------------------------- what players are told

    void Tell(Person p, int tick, bool runs, bool lamps)
    {
        ref var told = ref p.Body.Doings.News.Errands;
        var feet = p.Body.Feet;
        var n = new ErrandNews { LastLamp = told.LastLamp, LampTick = told.LampTick, Paid = told.Paid, PaidTick = told.PaidTick };
        if (lamps)
        {
            ulong lit = p.Body.Goods.Lamps;
            foreach (var at in _lamps) if (at.Y > -9000f) n.Lamps++;
            n.Lit = (byte)BitOperations.PopCount(lit);
            // the nearest ones, and from a lit lamp two more however far they are
            bool sees = false;
            for (int i = 0; i < _lamps.Count; i++) sees |= (lit >> i & 1) != 0 && Vector3.DistanceSquared(_lamps[i], feet) < 36f;
            Span<int> used = stackalloc int[LampSigns.Size];
            for (int k = 0; k < LampSigns.Size; k++)
            {
                int best = -1; float near = k < 4 ? Lamps.Shown : sees ? 5000f : 0f;
                for (int i = 0; i < _lamps.Count; i++)
                    if (!used[..k].Contains(i + 1) && (k < 4 || (lit >> i & 1) == 0) && Vector3.Distance(_lamps[i], feet) is var d && d < near) (best, near) = (i, d);
                used[k] = best + 1;
                if (best >= 0) n.Near[k] = new() { At = _lamps[best], Number = (byte)(best + 1), Lit = (lit >> best & 1) != 0 };
            }
        }
        if (runs && p.Has is { } has)
            (n.Carries, n.To, n.ToName, n.Due, n.Ends, n.Whole, n.Hands, n.CanHand) = (has.Kind, has.To.At, ShortText.Of(has.To.Name), has.Due, has.Ends, (byte)MathF.Ceiling(has.Whole), (byte)Math.Min(9, has.Hands.Count), Taker(p) != null);
        else if (runs)
            for (int i = 0; i < _posts.Count; i++)
            {
                if (Vector3.DistanceSquared(_posts[i].At, feet) > Told * Told) continue;
                for (int k = 0; k < Errand.Offers; k++)
                    if (Goal(i, k, tick) is var to && to >= 0) n.Offers[k] = new() { Kind = (ParcelKind)(k + 1), At = _posts[i].Stands[k], To = ShortText.Of(_posts[to].Name), Metres = (short)Metres(i, to), Seconds = (short)Errand.Seconds(Metres(i, to)) };
                break;
            }
        if (Plain<ErrandNews>.Same(in told, in n)) return;
        told = n;
        p.Body.Doings.Version++;
    }

    /// <summary>A level's places that may have a post, the busiest first.</summary>
    public static IEnumerable<(string name, Vector3 at)> Best(IEnumerable<Place> places) =>
        places.Where(p => p.Kind is "Square" or "Green" or "Gate" or "Landmark").OrderBy(p => p.Kind switch { "Square" => 0, "Gate" => 1, "Green" => 2, _ => 3 }).Select(p => (p.Name, p.At));
}
