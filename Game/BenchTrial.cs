using Rider.Bike;
using FootFeel = Rider.Body.Gait.Feel;

namespace Rider.Game;

/// <summary>`Rider bench`: the made-up people of the page where settings are tried do what the page says of them, a changed line shows, and the player's own bike link is left alone. No window, a few seconds.</summary>
static class BenchTrial
{
    public static int Run()
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        var own = new BikeLink(new() { Kilograms = 75, Ftp = 200 }, new()); const float dt = 1 / 30f; double clock = 0;
        Dictionary<string, Sum> Feet(FootFeel feel, float strength = 1)
        {
            var b = new Bench(own.Settings, own.Rider); var all = new Dictionary<string, Sum>(); string was = ""; double since = 0;
            // the second round, when everything has settled; each deed is judged once its first two seconds are over, jogging once it is taken for it
            for (int i = 0; i < 2 * Bench.Round / dt; i++)
            {
                b.Step(dt, Bench.With.Feet, own, true, null, feel, strength); own.Pump(clock += dt); if (b.Does != was) (was, since) = (b.Does, 0); since += dt; if (i < Bench.Round / dt || since < (b.Does == "jogs" ? 7 : 2)) continue;
                if (!all.TryGetValue(b.Does, out var s)) all[b.Does] = s = new(); s.Add(b.Now, b.Pace, b.Across);
            }
            return all;
        }
        var now = Feet(new()); foreach (var (does, s) in now) Console.WriteLine($"       {does,-20} {s}");
        Good("walks as a walker", now["walks"] is { Walks: > 0.9f, Moves: > 0.95f }); Good("jogs as a jogger", now["jogs"] is { Walks: < 0.4f, Moves: > 0.95f });
        Good("quick feet only then", now["takes quick steps"].Quick > 0.7f && now["jogs"].Quick < 0.1f && now["walks"].Quick < 0.1f); Good("high knees only then", now["lifts the knees"].High > 0.7f && now["jogs"].High < 0.1f);
        Good("to the right", now["steps to the right"] is { Steer: > 0.3f, Across: > 0.1f }); Good("to the left", now["leans to the left"] is { Steer: < -0.3f, Across: < -0.1f }); Good("a lifted arm to the right", now["lifts the right arm"].Steer > 0.3f); Good("straight on while jogging", MathF.Abs(now["jogs"].Steer) < 0.05f); Good("standing and swaying is no step", now["stands and sways"].Moves < 0.02f);
        Good("worth more is more effort", Feet(new() { Worth = 1.3f })["jogs"].Effort > now["jogs"].Effort * 1.15f); Good("quick feet far away are not reached so easily", Feet(new() { Quick = 2 })["takes quick steps"].Quick < now["takes quick steps"].Quick);
        var steps = Feet(new() { Steers = 1 }); Good("by steps alone leaning turns nobody", steps["leans to the left"].Steer > -0.15f && steps["steps to the right"].Steer > 0.3f); Good("by the keys alone nothing does", MathF.Abs(Feet(new() { Steers = 3 })["steps to the right"].Steer) < 0.01f);
        Good("half the strength goes half as far", Feet(new(), 0.5f)["steps to the right"].Across < now["steps to the right"].Across);

        (float Felt, float Hardest) Bike() { var b = new Bench(own.Settings, own.Rider); float felt = 0, hard = 0; for (int i = 0; i < Bench.Round / dt; i++) { b.Step(dt, Bench.With.Bike, own, true, null, new(), 1); felt = MathF.Max(felt, b.Now.FeltSlope); hard = MathF.Max(hard, b.Now.Push); } return (felt, hard); }
        var bike = Bike(); own.Settings.HillFeel = 1; var full = Bike(); Good($"a hill felt whole is steeper in the legs ({bike.Felt * 100:0.0} and {full.Felt * 100:0.0}%)", full.Felt > bike.Felt * 1.5f); Good($"the round has a sprint ({bike.Hardest * 100:0}%)", bike.Hardest > 1.5f);
        own.Pump(clock += 1); Good("the player's own bike never moved", own.Now is { Watts: 0, Effort: 0 } && own.Pretend == null && own.Body == null && own.Rider.Ftp == 200); return good ? 0 : 1;
    }

    sealed class Sum
    {
        int _n; float _walks, _moves, _quick, _high, _steer, _effort, _pace;
        public float Walks => _walks / _n; public float Moves => _moves / _n; public float Quick => _quick / _n; public float High => _high / _n; public float Steer => _steer / _n; public float Effort => _effort / _n; public float Across { get; private set; }
        public void Add(in BikeNow n, float pace, float across) { _n++; _walks += n.Walks ? 1 : 0; _moves += pace > 0 ? 1 : 0; _quick += n.Cadence >= Rules.Ride.QuickStrides ? 1 : 0; _high += n.Knees >= Rules.Ride.HighKnees ? 1 : 0; _steer += n.Steer; _effort += n.Effort; _pace += pace; Across = across; }
        public override string ToString() => $"walks {Walks:0.00}, moves {Moves:0.00}, {_pace / _n:0} steps, effort {Effort:0.00}, quick {Quick:0.00}, high {High:0.00}, steer {Steer:0.00}, across {Across:0.00}";
    }
}
