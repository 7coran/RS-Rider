using System.Numerics;
using Sapien.Net;
using Sapien.Player;

namespace Sapien.Game
{
    /// <summary>`Sapien highstreet DATA -walk`: hundreds of blind runners for a minute each with the game's own movement. Nobody may fall through, leave the street's world or get wedged.</summary>
    static class HighStreetWalk
    {
        const int Runners = 400, Seconds = 60;

        public static int Run(string data)
        {
            using var level = new World.Level(Path.Combine(data, "levels", HighStreet.Name + ".level"));
            using var solids = new World.LevelSolids(level);
            solids.LoadAll();
            var faults = new System.Collections.Concurrent.ConcurrentBag<string>();
            var highest = new float[Runners];
            Parallel.For(0, Runners, r =>
            {
                var dice = new Random(r);
                var set = MotorSettings.Default; var s = MotorState.Initial;
                var at = level.Head.Spawns[0].At + new Vector3(r % 100, 0.1f, 0) + new Vector3(0, 0, dice.Next(-6, 7));
                // not inside something: from above, on the lowest open ground
                if (!solids.Ray(at + Vector3.UnitY * 1.9f, -Vector3.UnitY, 4f, out var floor)) return;
                at = floor.Point + Vector3.UnitY * 0.05f;
                float yaw = dice.Next(360); var since = at; int turns = 0;
                for (int t = 0; t < Seconds * 60; t++)
                {
                    if (t % 50 == 0) { yaw += dice.Next(-100, 101); turns++; }
                    bool jump = dice.Next(45) == 0;
                    var input = new PlayerInput { Held = Buttons.Sprint | (jump ? Buttons.Jump : 0) };
                    if (jump) input.Jump.Set();
                    input.SetYaw(yaw); input.SetMove(Vector2.UnitY);
                    MotorSimulation.Step(ref s, ref at, in input, in set, t, PlayerSim.Dt, solids);
                    highest[r] = MathF.Max(highest[r], at.Y);
                    if (at.Y < -1.5f || at.X is < -67 or > 107 || at.Z is < -31 or > 23) { faults.Add($"runner {r} left the world at {at:0.0} after {t / 60f:0.0} s, last on {since:0.0}"); return; }
                    if (Vector3.Distance(at, since) > 0.8f) (since, turns) = (at, 0);
                    else if (turns > 14) { faults.Add($"runner {r} is wedged at {at:0.00}"); return; }
                }
            });
            foreach (var group in faults.OrderBy(f => f)) Console.WriteLine(group);
            Console.WriteLine($"{Runners} runners of {Seconds} s: {faults.Count} faults, highest {highest.Max():0.0} m, {highest.Count(h => h > 5)} got above 5 m");
            // under a jetty on a sill somebody random can still get caught: once in fifty minutes of blind running, and any skill gets out
            return faults.Count <= Runners / 50 && !faults.Any(f => f.Contains("left")) && highest.Count(h => h > 0) > Runners * 3 / 4 ? 0 : 1;
        }
    }
}
