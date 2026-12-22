using Rider.Bike.Signals;
using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// `Rider feel`: a made-up trainer that brakes like a real one, with gears, and somebody on it who only turns the pedals as quickly as they are told and shifts when they
/// are told, and never thinks about power. If the pedals are right for a skill, its power comes by itself. No picture.
/// </summary>
public static class Feel
{
    sealed class Turning : IPedals
    {
        public float Want = 82; float _now, _at;
        public void Step(float dt, float ftp, out float watts, out float cadence, out float heart) { _at += dt; _now += (Want + 1.5f * MathF.Sin(_at * 0.7f) + MathF.Sin(_at * 1.9f) - _now) * MathF.Min(1, dt * 1.4f); (watts, cadence, heart) = (_now < 5 ? 0 : ftp * 0.7f, _now < 5 ? 0 : _now, 0); }
    }
    /// <summary>The gears of a road bike, wheel turns for a crank turn.</summary>
    static readonly float[] s_gears = [1.2f, 1.36f, 1.55f, 1.79f, 2.0f, 2.27f, 2.6f, 2.94f, 3.33f, 3.85f, 4.55f];

    public static int Run(string[] args)
    {
        int bad = 0; const float dt = 1 / 50f; string? only = Start.Option(args, "-job"); var ids = new[] { "mine2", "chop2", "smelt", "cook2", "craft2", "runes2", "bury", "steal2", "fish2", "fire2", "fletch2", "brew2", "hunt2", "build2" };
        (Play, SimTrainer, SimRadio, Turning) Someone(bool holds)
        {
            var legs = new Turning(); var t = new SimTrainer(SimKind.Kickr, "sim:1", legs) { Rolls = 75, Ratio = 2.27f }; var radio = new SimRadio(t); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio);
            play.Bike.Settings.Holds = holds; play.Bike.Pair(new("sim:1", "KICKR", [], -50)); for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(45); play.Hero.Seals = 8; play.Hero.Counts.Clear(); return (play, t, radio, legs);
        }
        void Ride(Play play, SimTrainer t, SimRadio radio, Turning legs, ref double time, ref float shift, ref int shifts)
        {
            time += dt; radio.Step(time); play.Bike.Pump(time); play.Step(dt); while (play.Choices.Length > 0) { play.Bike.Press(Press.Ok); play.Step(dt); }
            var n = play.Need; legs.Want = n.Must && n.High <= 0.45f ? 0 : n.Must && n.Cadence > 0 ? n.Cadence : 84;
            // told to shift for a second and a half, somebody does
            shift = play.Now.Shift != 0 && n.Must ? shift + dt : 0; if (shift < 1.5f) return; shift = 0;
            int g = Array.FindIndex(s_gears, r => r >= t.Ratio - 0.01f) + play.Now.Shift; if (g >= 0 && g < s_gears.Length) { t.Ratio = s_gears[g]; shifts++; }
        }
        foreach (bool holds in new[] { false, true })
        {
            Console.WriteLine(holds ? "The trainer holds the power:" : "The hill makes the power:");
            foreach (var j in Jobs.List.Where(j => only != null ? j.Id == only : ids.Any(i => j.Id == i || i is "smelt" or "bury" && j.Id.StartsWith(i))).DistinctBy(j => j.Skill))
            {
                var (play, t, radio, legs) = Someone(holds); foreach (var (i, _) in j.In) Hero.Add(play.Hero.Bank, i, 5000); double time = 100; float shift = 0; int shifts = 0, all = 0, fits = 0; while (time < 106) Ride(play, t, radio, legs, ref time, ref shift, ref shifts);
                if (!play.Game.Begin(j)) { Console.WriteLine($"WRONG  {j.Id} doesn't begin"); bad++; continue; }
                for (double end = time + 300; time < end;) { Ride(play, t, radio, legs, ref time, ref shift, ref shifts); if (play.Game.Doing == Doing.Riding) { play.Game.PutAway(); play.Game.Begin(j); } if (play.Game.Work is { } w) { all++; if (w.In) fits++; } else if (play.Game.Hunt is { } h) { all++; if (h.In) fits++; } if (only != null && (int)(time / dt) % 100 == 0) { var b = play.Now; Console.WriteLine($"  {time - 106,5:0.0} s  {b.Watts,4:0} W wants {play.Need.Low * 200:0}-{play.Need.High * 200:0}  {b.Cadence,3:0} of {play.Need.Cadence:0} rpm  fixed {b.FixedWatts:0} trainer {t.Now}  {b.Easing} shift {b.Shift}"); } }
                float part = fits / (float)Math.Max(1, all); bool good = part > (holds ? 0.55f : 0.6f); if (!good) bad++;
                Console.WriteLine($"{(good ? "ok    " : "WRONG ")} {j.Skill,-13} {part,4:P0} of the time right without thinking, {shifts} shifts in five minutes");
            }
        }
        foreach (string id in new[] { "guard", "gate1", "gate2", "gate3" })
        {
            var (play, t, radio, legs) = Someone(false); double time = 100; float shift = 0; int shifts = 0; while (time < 106) Ride(play, t, radio, legs, ref time, ref shift, ref shifts);
            if (!play.Game.Begin(Foes.Of(id))) { bad++; continue; } var f = play.Game.Fight!; while (!f.Over && time < 1200) { Ride(play, t, radio, legs, ref time, ref shift, ref shifts); if (play.Need.Steer != 0) play.Bike.Steer(play.Need.Steer); else play.Bike.Steer(0); }
            bool good = f.Met > f.Missed; if (!good) bad++; Console.WriteLine($"{(good ? "ok    " : "WRONG ")} {f.Foe.Name}: {(f.Won ? "won" : "lost")} after {f.Time:0} s, {f.Met} blows met and {f.Missed} not, {shifts} shifts");
        }
        return bad == 0 ? 0 : 1;
    }
}
