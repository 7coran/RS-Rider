using System.Diagnostics;
using System.Numerics;
using Sapien.Loot;

namespace Sapien.Game;

/// <summary>
/// `-raid -runs 30 [-seed 7]`: one scripted run through the extraction dungeon after the other, without pictures, and what went wrong in them.
/// Dying is no fault. Standing on the spot, finding no way, falling out of the world and never coming out are.
/// </summary>
static class RaidRuns
{
    const float Dt = 1 / 60f;
    const double Longest = 420, StandsAtMost = 9;

    /// <summary>Plays run after run, for measuring in real time.</summary>
    public sealed class Diver(DungeonView under, bool meek)
    {
        RaidScript? _me; int _before; double _t;

        public Wish Next(double dt, GameView view)
        {
            if (_me == null || under.Goods.Runs > _before && under.Goods.RideTick == 0) (_me, _before, _t) = (new(under) { Meek = meek }, under.Goods.Runs, 0);
            return _me.At(_t += dt, view);
        }

        /// <summary>To the gate and down, without pictures and as fast as it goes. Returns the first look round.</summary>
        public Sapien.Engine.Eye GoDown(GameView view, Action<double>? meanwhile)
        {
            var quads = new List<Sapien.Engine.Quad>();
            Sapien.Engine.Eye eye = default;
            for (double t = 0; t < 120 && !(under.Below && under.Goods.RideTick == 0 && t > 1); t += Dt) { meanwhile?.Invoke(Dt); view.Controls.Take(Next(Dt, view)); quads.Clear(); eye = view.Frame(Dt, quads); }
            return eye;
        }
    }

    public static int Play(GameView view, int runs, bool meek)
    {
        if (view.Deep is not { } under) { Console.WriteLine("There is no dungeon among the data"); return 1; }
        var quads = new List<Sapien.Engine.Quad>();
        int faults = 0, outs = 0, died = 0, corrections = 0;
        double worst = 0, total = 0; long frames = 0;
        var took = new List<double>();
        var unwalked = new SortedSet<string>();
        for (int run = 1; run <= runs; run++)
        {
            int before = under.Goods.Runs, creatures = 0, shots = view.Hits, kills = view.Kills, put = view.Me.Corrections;
            var me = new RaidScript(under) { Meek = meek };
            string way = "", did = "", fault = "";
            int seed = 0; double t = 0, inside = 0;
            var trail = new List<string>();
            var slow = new List<string>();
            for (; t < Longest; t += Dt)
            {
                view.Controls.Take(me.At(t, view));
                quads.Clear();
                double cleaned = GC.GetTotalPauseDuration().TotalMilliseconds;
                long start = Stopwatch.GetTimestamp();
                view.Frame(Dt, quads);
                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (t > 1) { if (ms > 25) slow.Add($"{ms:0} ms at {t:0.0} s, cleaning {GC.GetTotalPauseDuration().TotalMilliseconds - cleaned:0}"); worst = Math.Max(worst, ms); total += ms; frames++; }
                if (under.Goods.Inside && way == "")
                {
                    seed = under.Run.Seed; inside = t;
                    way = under.Layout.RoomName(under.Layout.RoomAt(view.Me.Feet)) ?? "-";
                }
                if (me.Doing != did) { did = me.Doing; trail.Add($"{t:0} {did}"); }
                if (way != "") creatures = Math.Max(creatures, view.Others.Count(o => o.Foe.Id != 0));
                var at = view.Me.Feet - DungeonPlace.Origin;
                if (under.Goods.Inside && at.Y < -90f) { fault += " fell out of the world"; break; }
                if (under.Goods.Runs > before && under.Goods.RideTick == 0) break;
            }
            bool came = under.Goods.Runs > before;
            int broke = 0;
            for (int w = 0; w < Loot.BrokenBits.Words; w++) broke += System.Numerics.BitOperations.PopCount(under.Run.Broken[w]);
            if (!came && fault == "") fault += $" still inside after {Longest:0} s, {did}";
            if (me.Stood > StandsAtMost) fault += $" stood {me.Stood:0} s at {me.StoodAt - DungeonPlace.Origin:0.0} on the way to {me.StoodFor:0.0}, arrangement {under.Place.Arrangement(seed)[Math.Max(0, under.Layout.RoomAt(me.StoodAt))]}, in {under.Layout.RoomName(under.Layout.RoomAt(me.StoodAt)) ?? "-"}";
            unwalked.UnionWith(me.NoWalk);
            if (me.NoWay != "") fault += " no way " + me.NoWay;
            if (came && under.Goods.GotOut) outs++; else if (came) died++;
            corrections += view.Me.Corrections - put;
            took.Add(t - inside);
            Console.WriteLine($"{run,3}  {seed,11}  in by {way,-20} {(came ? under.Goods.GotOut ? "out" : "died" : "-"),-4} {t - inside,4:0} s, {me.Searched} searched, {view.Hits - shots,3} hits, {view.Kills - kills,2} kills, {under.Goods.RunTotal,4} points, {creatures} creatures, {broke} broken ({me.Smashed} on purpose){(fault != "" ? "  FAULT:" + fault : "")}");
            if (fault != "") { faults++; Console.WriteLine("     " + string.Join(", ", trail.TakeLast(12))); }
            if (run % 5 == 0) Console.WriteLine($"     memory: {GC.GetTotalMemory(true) / 1e6:0} MB in use by the game's objects, {Environment.WorkingSet / 1e6:0} MB in all");
            if (slow.Count > 0) Console.WriteLine("     long frames: " + string.Join("; ", slow));
            if (!came) break;       // whoever is still in there can't start again
            // the next run is laid out a few seconds after the last player has left
            for (double rest = 0; rest < 6; rest += Dt) { view.Controls.Take(default); quads.Clear(); view.Frame(Dt, quads); }
        }
        Console.WriteLine($"{outs + died} runs over: {outs} got out, {died} died, {faults} with a fault; {took.Average():0} s inside; {corrections} corrections; {total / Math.Max(1, frames):0.000} ms a frame, worst {worst:0.0}");
        if (unwalked.Count > 0) Console.WriteLine("Containers nobody walks to, right for ledges only: " + string.Join("; ", unwalked));
        return faults == 0 ? 0 : 1;
    }
}
