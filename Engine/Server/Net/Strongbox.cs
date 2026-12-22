using System.Numerics;
using Sapien.City;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>
/// Strongboxes that stand about the city until somebody takes one: then it is an event like the others, begun by a player. It is brought like
/// a hot box (HotBox.cs), but what makes its carrier let go is a blow. Which of the three one stands at says on what terms.
/// </summary>
public sealed partial class EventGround
{
    public const float OfferReach = 2f;
    /// <summary>The next one stands there after so long, and the same person takes no other before that either.</summary>
    public const int OfferRests = 15 * 60 * Hz;
    /// <summary>How much more the harder terms pay.</summary>
    public const float HarderPays = 1.6f;
    /// <summary>Two blows close together are one, or raiders would juggle it.</summary>
    const int FirmTicks = 90;
    /// <summary>A fragile one breaks when it hits the ground so many times.</summary>
    public const int FragileFalls = 3;
    const float OfferTold = 60f;

    sealed class Post { public EventPlan Plan = null!; public readonly Vector3[] Stands = new Vector3[3]; public int Rests; }
    readonly List<Post> _posts = [];
    readonly Dictionary<long, int> _took = [];

    /// <summary>Where they stand; each plan begins at the first point of its way.</summary>
    /// <param name="taken">What else E takes or begins: they keep away from it, or one press would do two things.</param>
    public void Stand(IReadOnlyList<EventPlan> plans, IReadOnlyList<Vector3>? taken = null)
    {
        foreach (var plan in plans)
        {
            var post = new Post { Plan = plan };
            for (int turn = 0; turn < 60; turn++)
            {
                int n = 0;
                for (int k = 0; k < 3; k++) if (Ground(_fight.Solids, plan.Middle, 180f + turn * 30f + (k - 1) * 30f, 8f + turn / 12 * 3f, out post.Stands[k]) && Alone(post.Stands[k], taken)) n++;
                if (n < 3) continue;
                _posts.Add(post);
                break;
            }
        }
    }
    /// <summary>Metres between a box and anything else that E takes: more than both reaches together.</summary>
    const float Clear = 4.5f;
    static bool Alone(Vector3 at, IReadOnlyList<Vector3>? taken) { if (taken != null) foreach (var t in taken) if (Vector3.DistanceSquared(at, t) < Clear * Clear) return false; return true; }
    public int Strongposts => _posts.Count;
    public Vector3 StrongpostAt(int i, BoxTerms terms) => _posts[i].Stands[(int)terms];

    void Boxes(int tick)
    {
        if ((_fight.Twists & Twist.Strongbox) == 0) return;
        foreach (var p in _people)
        {
            if (!p.Body.Seat.Input.Interact.IsSet || !MayTake(p, tick)) continue;
            foreach (var post in _posts)
            {
                if (tick < post.Rests) continue;
                int terms = -1;
                for (int k = 0; k < Terms; k++) if (Vector3.DistanceSquared(post.Stands[k], p.Body.Feet) < OfferReach * OfferReach) terms = k;
                if (terms < 0) continue;
                var plan = post.Plan;
                (post.Rests, _took[p.Who]) = (tick + OfferRests, tick + OfferRests);
                Begin(new() { Name = plan.Name, Middle = post.Stands[terms], Radius = plan.Radius, Rule = plan.Rule, Route = plan.Route, Stages = plan.Stages, Own = true, Strongbox = true, Terms = (BoxTerms)terms }, tick);
                Take(_live[^1], p, tick);
                return;
            }
        }
    }

    int Terms => (_fight.Twists & Twist.Terms) != 0 ? 3 : 1;

    /// <summary>One at a time, and nobody who is busy with another event.</summary>
    bool MayTake(Person p, int tick)
    {
        if (p.Body.Dead || p.Body.Goods is not { InRaid: false, Frozen: false } || Guild.Depths.Within(p.Body.Feet) || p.Carries != null || tick < _took.GetValueOrDefault(p.Who)) return false;
        foreach (var l in _live) if (l.Shared.Holder == p || l.Event.Inside(p.Body.Feet)) return false;
        return true;
    }

    void Offers(Combat.Body b, ref EventNews n, int tick)
    {
        if ((_fight.Twists & Twist.Strongbox) == 0 || !_by.TryGetValue(b, out var p) || !MayTake(p, tick)) return;
        foreach (var post in _posts)
        {
            if (tick < post.Rests || Vector3.DistanceSquared(post.Plan.Middle, b.Feet) > OfferTold * OfferTold) continue;
            n.Offered = (byte)Terms;
            for (int k = 0; k < Terms; k++) n.Offers[k] = post.Stands[k];
            (n.OfferMetres, n.OfferTo) = ((short)post.Plan.Stages[0].Amount, ShortText.Of(post.Plan.Words()));
            return;
        }
    }

    /// <summary>Metres between the lowest and the highest point of a run: with more, whoever falls behind never catches up.</summary>
    const float MostClimb = 30f;

    /// <summary>Eight or so across the city, far enough apart, each to a place a good run away.</summary>
    public static IEnumerable<EventPlan> Strongboxes(Ways ways, IReadOnlyList<(string name, Vector3 at)> places, int most = 10, float apart = 200f)
    {
        var had = new List<Vector3>();
        foreach (var h in Hauls(ways, places, 280f, 480f))
        {
            if (had.Count >= most || had.Exists(o => Vector3.Distance(o, h.Middle) < apart) || h.Route.Max(r => r.Y) - h.Route.Min(r => r.Y) > MostClimb) continue;
            had.Add(h.Middle);
            float far = h.Stages[0].Amount;
            yield return new()
            {
                Name = h.Name.Replace("The hot box", "Strongbox"), Middle = h.Middle, Radius = 60f, Rule = Twist.Strongbox, Route = h.Route,
                Stages = [new() { Goal = GoalKind.Haul, Amount = far, Fixed = true, Seconds = 90 + (int)(far * 0.6f), EndsIfLost = true, Words = h.Stages[0].Words }, new() { Goal = GoalKind.Hold, Amount = 30f, Seconds = 90, EndsIfLost = true, Words = "Hold out until the door opens" }],
            };
        }
    }
}

static class StrongboxWords
{
    /// <summary>Where it is to be brought: "Bring it to X" without its first words.</summary>
    public static string Words(this EventPlan plan) => plan.Stages[0].Words.Replace("Bring it to ", "");
}
