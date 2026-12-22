using System.Numerics;
using Sapien.Combat;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Progression;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>Shooting runs on the server (<see cref="Gallery"/>). Everybody runs for themselves: a target one has hit still stands for the next. Tell it what the fight says.</summary>
public sealed class Galleries(Fight fight, List<Gallery> runs)
{
    const int Hz = 60;
    /// <summary>The middle of a target's body above its feet.</summary>
    const float High = 1f;
    static readonly BodyShape Round = new() { Head = High, HeadRadius = 0.01f, TorsoLow = High - 0.01f, TorsoHigh = High, TorsoRadius = Gallery.Size, LegsLow = High - 0.02f, LegsHigh = High - 0.01f, LegsRadius = Gallery.Size };

    sealed class Person(Body body, long who) { public readonly Body Body = body; public readonly long Who = who; public int On = -1, Began; public ushort Hit; public int Hits, Middles, Saints; public Vector3 Was = body.Feet; }
    sealed class Board : IMind { public void Slow(float f, float s) { } public void Pin(float s) { } public void Shove(Vector3 v) { } public void Break(int p) { } }

    readonly List<Person> _people = [];
    readonly Body?[][] _up = [.. runs.Select(r => new Body?[r.Targets.Count])];
    readonly Dictionary<int, (int run, int target)> _which = [];
    readonly Dictionary<(long who, int run), int> _best = [];
    readonly int[] _record = new int[runs.Count];

    public int Count => runs.Count;
    public Gallery this[int i] => runs[i];
    /// <summary>Told of every run brought to its end: who, which, seconds run, seconds counted, medal.</summary>
    public Action<Body, int, float, float, Medal>? Ended;

    public void Join(Body body, long who) { body.Doings ??= new(); _people.Add(new(body, who)); }
    public void Leave(Body body) => _people.RemoveAll(p => p.Body == body);

    bool Free(Body b) => (fight.Twists & Twist.Gallery) != 0 && b.Goods is { InRaid: false, Frozen: false } && !b.Dead && !Guild.Depths.Within(b.Feet);

    public void Hurt(Body by, Body who, in HitInfo info, int tick)
    {
        if (!_which.TryGetValue(who.Id, out var at)) return;
        who.Health = who.MaxHealth;
        if (by?.Seat == null || info.Periodic || info.Spilt) return;
        foreach (var p in _people)
        {
            if (p.Body != by || p.On != at.run || (p.Hit >> at.target & 1) != 0) continue;
            p.Hit |= (ushort)(1 << at.target);
            var what = GalleryHit.Target;
            if (Gallery.Saint(at.target)) { p.Saints++; what = GalleryHit.Saint; }
            else
            {
                p.Hits++;
                // how near its line goes past the middle; a blow or a blast has no line
                if (!info.Melee && info.Way.LengthSquared() > 0.5f && Vector3.Cross(runs[at.run].Targets[at.target] - info.At, info.Way).Length() <= Gallery.Middle) { p.Middles++; what = GalleryHit.Middle; }
            }
            ref var n = ref by.Doings.News.Gallery;
            (n.Last, n.LastTick) = (what, tick);
            Tell(p);
            by.Doings.Version++;
            return;
        }
    }

    public void Step(int tick)
    {
        foreach (var p in _people)
        {
            bool free = Free(p.Body);
            float step = Vector3.Distance(p.Body.Feet, p.Was);
            p.Was = p.Body.Feet;
            if (p.On >= 0)
            {
                // set down somewhere else by the game itself: a way that is none
                if (!free || step > 8f || tick - p.Began > runs[p.On].Seconds(Medal.Gold) * Gallery.Patience * Hz) p.On = -1;
                else if (Arrived(p.Body.Feet, runs[p.On].End)) End(p, tick);
            }
            if (free && p.Body.Seat.Input.Interact.IsSet)
                for (int i = 0; i < runs.Count; i++)
                    if (Vector3.DistanceSquared(runs[i].Start, p.Body.Feet) < Gallery.Reach * Gallery.Reach) { (p.On, p.Began, p.Hit, p.Hits, p.Middles, p.Saints) = (i, tick, 0, 0, 0, 0); break; }
            if ((tick + p.Body.Id) % 10 == 0) Tell(p);
        }
        if (tick % 15 == 0) Stand();
    }

    static bool Arrived(Vector3 feet, Vector3 end) { var d = feet - end; return MathF.Abs(d.Y) < Gallery.Arrive && d.X * d.X + d.Z * d.Z < Gallery.Arrive * Gallery.Arrive; }

    /// <summary>Targets stand only while somebody on their run is near.</summary>
    void Stand()
    {
        for (int r = 0; r < runs.Count; r++)
            for (int t = 0; t < _up[r].Length; t++)
            {
                var at = runs[r].Targets[t];
                bool wanted = false;
                foreach (var p in _people) wanted |= p.On == r && Vector3.DistanceSquared(p.Body.Feet, at) < (Gallery.Up + 10f) * (Gallery.Up + 10f);
                if (wanted && _up[r][t] == null)
                {
                    var b = _up[r][t] = fight.AddCreature(at - Vector3.UnitY * High, 0f, 100000, new Board(), Side.Props);
                    (b.Shape, b.Kind, b.Worth, b.Unpaid) = (Round, BodyKind.Rock, LootSource.Boss, true);
                    _which[b.Id] = (r, t);
                }
                else if (!wanted && _up[r][t] is { } old) { _which.Remove(old.Id); fight.Remove(old); _up[r][t] = null; }
            }
    }

    void End(Person p, int tick)
    {
        int run = p.On;
        var g = runs[run];
        p.On = -1;
        float ran = (tick - p.Began) / (float)Hz, counted = g.Counted(ran, p.Hits, p.Middles, p.Saints);
        var medal = g.Grade(counted);
        Ended?.Invoke(p.Body, run, ran, counted, medal);
        int tenths = (int)MathF.Round(counted * 10f), mine = _best.GetValueOrDefault((p.Who, run));
        ref var n = ref p.Body.Doings.News.Gallery;
        (n.EndedTick, n.Counted, n.Got, n.Better) = (tick, tenths, medal, mine == 0 || tenths < mine);
        if (n.Better) _best[(p.Who, run)] = tenths;
        if (_record[run] == 0 || tenths < _record[run]) _record[run] = tenths;
        var goods = p.Body.Goods;
        var had = Gallery.Has(goods.Galleries, run);
        if (medal > had)
        {
            goods.Galleries = goods.Galleries & ~(3u << run * 2) | (uint)medal << run * 2;
            goods.AddXp(XpCurve.KillXp(goods.Goods.Level) * (Gallery.Kills(medal) - Gallery.Kills(had)));
            if (medal == Medal.Gold) goods.GiveShards(Rarity.Rare, 1);
        }
        Tell(p);
        p.Body.Doings.Version++;
    }

    void Tell(Person p)
    {
        ref var told = ref p.Body.Doings.News.Gallery;
        var n = new GalleryNews { Last = told.Last, LastTick = told.LastTick, EndedTick = told.EndedTick, Counted = told.Counted, Got = told.Got, Better = told.Better };
        int run = p.On;
        if (run >= 0) (n.On, n.Hit, n.Hits, n.Middles, n.Saints, n.Began) = (true, p.Hit, (byte)p.Hits, (byte)p.Middles, (byte)p.Saints, p.Began);
        else if (Free(p.Body))
        {
            float near = Gallery.Told;
            for (int i = 0; i < runs.Count; i++) if (Vector3.Distance(runs[i].Start, p.Body.Feet) is var d && d < near) (run, near) = (i, d);
        }
        if (run >= 0) (n.Run, n.Mine, n.Best, n.MyBest) = ((byte)(run + 1), Gallery.Has(p.Body.Goods.Galleries, run), _record[run], _best.GetValueOrDefault((p.Who, run)));
        if (Plain<GalleryNews>.Same(in told, in n)) return;
        told = n;
        p.Body.Doings.Version++;
    }
}
