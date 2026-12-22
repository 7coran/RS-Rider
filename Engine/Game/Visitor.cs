using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;
using Sapien.Social;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// <c>Sapien visit -join ADDRESS [-seconds 20] [-keep DIR] [-still | -trader]</c> (or <c>-signin URL -as NAME</c>): a scripted player without a picture, over a real
/// line. Shoots at the practice targets, takes what they leave, and says every second who it is and what it owns. To test servers that are
/// killed, started again and crossed between. <c>-party NAME,NAME</c> asks them into a party until they are in it, whoever is asked says yes;
/// <c>-lays</c> lays out a race along <c>-walk</c>, for all who walk there.
/// </summary>
static class Visitor
{
    public static int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string data = Option("-data") ?? Path.Combine(AppContext.BaseDirectory, "data");
        double seconds = double.TryParse(Option("-seconds"), System.Globalization.CultureInfo.InvariantCulture, out double s) ? s : 20;
        bool still = args.Contains("-still");
        using var level = new Level(Path.Combine(data, "levels", (Option("-level") ?? "Vespergate") + ".level"));
        using var solids = new LevelSolids(level, chosen: level.Arranged(1));
        solids.LoadAll();
        var who = new Who(args, false);
        var (at, yaw) = GameRun.Arrival(level, solids, Option("-at"));
        PracticeGround.Choose(level, solids, args, false);
        var link = GameRun.Knock(who, Option("-join"), solids, PracticeGround.Scene(solids, at, yaw));
        // after eight seconds to and fro between two places, shooting on the way
        Vector2[]? walk = Option("-walk")?.Split(';').Select(p => p.Split(',')).Select(p => new Vector2(float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        int next = 0, legs = 0, crossed = 0, put = 0;
        var clock = Stopwatch.StartNew();
        var goods = default(Goods);
        // asks whoever stands beside it for a trade and gives three things and six cores
        var asked = new ItemRequests();
        var trade = default(TradeNews);
        var trader = args.Contains("-trader") ? new TradeScript((op, a, b) => asked.Ask(TradeEdit.Index(op), a, b), 3, 6, true) : null;
        PlayerInput Trader()
        {
            var input = Idle(link);
            int other = 0;
            foreach (int id in link.InSight) if (link.Get(id, out var o) && o.Side == Side.Players && Vector3.Distance(o.Feet, link.Mine.Position) < 4f) other = id;
            asked.Answered(trade.Ack);
            trader!.Step(in trade, in goods, other, link.Tick);
            asked.Send(trade.Ack, ref input.EditIndex, ref input.EditValue);
            return input;
        }
        string[] wanted = Option("-party")?.Split(',') ?? [];
        bool lays = args.Contains("-lays");
        var circle = new Circle { Told = (what, name) => Console.WriteLine($"told {string.Format(TalkRules.Words(what), name)}") };
        circle.Heard = (how, name, _, words) => Console.WriteLine($"heard {how} {name}: {words}");
        var doings = default(Doings);
        int lastRun = 0;
        double told = 0, since = -1;
        while (since < 0 || clock.Elapsed.TotalSeconds < since + seconds)
        {
            double now = clock.Elapsed.TotalSeconds;
            link.Poll(now);
            if (link.State == LinkState.SentOn)
            {
                Console.WriteLine($"sent on to {link.GoTo}");
                var last = link;
                link = GameRun.On(who, last, solids);
                last.Dispose();
                continue;
            }
            if (link.State is LinkState.Refused or LinkState.Lost) { Console.WriteLine($"{link.State} {link.Refusal}"); link.Dispose(); return 2; }
            if (link.State == LinkState.Playing && since < 0) (since, told) = (now, now);
            while (link.Due(now)) { var ev = default(PlayerEvents); link.Step(now, trader != null ? Trader() : walk != null && now > since + 8 ? Laying(Walk(link, walk, ref next, ref legs), link, walk, legs, in doings, ref lays) : still ? Idle(link) : Hands(link, in goods), null, ref ev); }
            if (link.State == LinkState.Playing) link.Show(now);
            while (link.Next(out _)) { }
            circle.Write = letter => link.Write(letter);
            while (link.Read(out var letter)) circle.Read(letter);
            if (circle.AskedBy != "") { Console.WriteLine($"asked by {circle.AskedBy} into {(circle.AskedGuild == "" ? "a party" : circle.AskedGuild)}"); circle.Answer(true); }
            link.Heard(ref doings);
            if (doings.Run.Last is RunEvent.Finished or RunEvent.Lost && doings.Run.LastTick != lastRun) { lastRun = doings.Run.LastTick; Console.WriteLine($"race {doings.Run.Last} {doings.Run.Time} at crossing {link.Crossed}"); }
            link.Owned(ref goods);
            link.Traded(ref trade);
            if (link.Crossed != crossed) { crossed = link.Crossed; Console.WriteLine($"over the border, {crossed} times; put right {link.Corrections - put} times since the last"); put = link.Corrections; }
            if (link.State == LinkState.Playing && now >= told)
            { 
                told = now + 1;
                Say(link, in goods);
                if (circle.Count > 0) Console.WriteLine($"party {string.Join(' ', circle.Party.Take(circle.Count).Select(f => f.Name.Replace(' ', '_') + ((f.Mood & Mood.Away) != 0 ? "(away)" : "")).Order())}");
                if (Array.Find(wanted, n => !circle.Party.Any(f => f.Name == n)) is { } missing) circle.Ask(missing);
            }
            Thread.Sleep(1);
        }
        Say(link, in goods);
        if (args.Contains("-plug")) Environment.Exit(0);     // as when the cable is pulled: no goodbye
        link.Dispose();
        return 0;
    }

    static void Say(Link link, in Goods g)
    {
        var p = link.Mine.Position;
        ulong things = 14695981039346656037;
        void Count(ulong bits) => things = (things ^ bits) * 1099511628211;
        for (int i = 0; i < GearSlots.Size; i++) Count(g.Gear.Get(i).Bits);
        int bag = 0;
        for (int i = 0; i < g.Bag.Length; i++) { Count(g.Bag.Get(i).Bits); if (!g.Bag.Get(i).IsEmpty) bag++; }
        Console.WriteLine(FormattableString.Invariant($"me {link.Me} at {p.X:0.0} {p.Y:0.0} {p.Z:0.0} health {link.Private.Health}/{link.Private.MaxHealth} xp {g.Xp} level {g.Level} bag {bag} things {things:x16}"));
        foreach (int id in link.InSight)
            if (link.Get(id, out var o) && o.Player && Figure.From(o.Kind, o.Shape) is var f) Console.WriteLine($"sees {f.BodyName} {f.Height},{f.Build},{f.Waist},{f.Shoulders},{f.Arms},{f.Legs},{f.Head} hair {f.Picks[0]} beard {f.Picks[1]} horns {f.Picks[2]}");
    }

    static PlayerInput Walk(Link link, Vector2[] way, ref int next, ref int legs)
    {
        var i = default(PlayerInput);
        var me = link.Mine.Position;
        var d = way[next] - new Vector2(me.X, me.Z);
        if (d.Length() < 2f) (next, legs) = ((next + 1) % way.Length, legs + 1);
        i.SetYaw(MathF.Atan2(d.X, d.Y) * Maths.ToDegrees);
        i.SetAimOrigin(me + Vector3.UnitY * PlayerSim.HeadHeight);
        i.SetMove(Vector2.UnitY);
        i.Held = Buttons.Sprint;
        if (link.Tick % 40 == 0) { i.Fire.Set(); i.Held |= Buttons.Fire; }
        return i;
    }

    /// <summary>A gate every so often on the third leg, which begins where they turned round, and the finish at its end.</summary>
    static PlayerInput Laying(PlayerInput i, Link link, Vector2[] walk, int legs, in Doings doings, ref bool lays)
    {
        if (!lays || legs != 3) return i;
        var me = new Vector2(link.Mine.Position.X, link.Mine.Position.Z);
        float along = Vector2.Distance(me, walk[0]), whole = Vector2.Distance(walk[0], walk[1]);
        bool done = doings.Course != 0 && !doings.Laying && doings.GateCount == 0 || doings.Near[0].Id != 0 && doings.Near[0].ByMe;
        if (done) { lays = false; Console.WriteLine("laid out a race"); return i; }
        // far enough from where they turn round that everybody runs through the first and the last
        if (along < 6f + doings.GateCount * 20f && along < whole - 6f) return i;
        (i.EditIndex, i.EditValue) = (along > whole - 6f && doings.GateCount > 1 ? RaceEdit.Finish : RaceEdit.Gate, LootEdit.Value(0, 0, LootEdit.Next(doings.Ack)));
        return i;
    }

    static PlayerInput Idle(Link link)
    {
        var i = default(PlayerInput);
        i.SetYaw(link.Mine.Motor.ViewYaw);
        return i;
    }

    static PlayerInput Hands(Link link, in Goods goods)
    {
        var input = default(PlayerInput);
        var me = link.Mine.Position;
        int tick = link.Tick;
        int pile = goods.Nearest(me, out float far);
        if (pile >= 0 && far < 40f && tick % 1200 > 500)
        {
            var d = goods.Piles[pile].At - me;
            input.SetYaw(MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
            if (far > 1.5f) input.SetMove(Vector2.UnitY);
            else if (tick % 30 == 0) input.Interact.Set();
            return input;
        }
        foreach (int id in link.InSight)
        {
            if (!link.Get(id, out var o) || o.Side != Side.Monsters || o.Is(Seen.Dead)) continue;
            var eye = me + Vector3.UnitY * PlayerSim.HeadHeight;
            var d = o.Feet + Vector3.UnitY * 1.2f - eye;
            input.SetYaw(MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
            input.SetPitch(-MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * Maths.ToDegrees);
            input.SetAimOrigin(eye);
            input.Held = Buttons.Shooter | Buttons.Aim | Buttons.Fire;
            if (tick % 60 == 0) input.Fire.Set();
            break;
        }
        return input;
    }
}
