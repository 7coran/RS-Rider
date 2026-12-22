using System.Numerics;
using Sapien.Abilities;

namespace Sapien.Game;

/// <summary>
/// How long the game takes to answer a key: presses each one many times, at every moment between two ticks, and counts the pictures until
/// something of the answer can be seen. 0 is the very picture the press was read for. `Sapien game OUT -answers [-lag TICKS]`.
/// </summary>
static class Answers
{
    const int Rate = 240, Tries = 40;

    sealed record Asked(string Press, string Seen, Wish Wish, Func<GameView, float> Shows, float By, int Hold = 6, int Longest = 120);

    public static int Play(GameView view, Action<double>? meanwhile)
    {
        const float Dt = 1f / Rate;
        void Frame(in Wish w) { meanwhile?.Invoke(Dt); view.Controls.Take(w); view.Into?.Quads.Clear(); view.Frame(Dt, view.Into!.Quads); }
        void Wait(double seconds) { for (int i = 0; i < seconds * Rate; i++) Frame(default); }
        static Wish Skill(int place) => new() { Keys = 1u << place };
        var fire = new Wish { Fire = true };
        Asked[] all =
        [
            new("turn the view", "the view turns", new() { Right = 1f }, v => v.Camera.Yaw, 0.01f, 1),
            new("fire", "the view kicks", fire, v => v.Camera.Pitch, 0.02f),
            new("fire", "flash, streak or dust", fire, v => v.Into!.Sparks.Count, 1f),
            new("fire", "a round less", fire, v => v.Me.State.Gun.Used0, 1f),
            new("aim", "the sights come up", new() { Aim = true }, v => v.Camera.AimBlend, 0.001f),
            new("jump", "the body rises", new() { Jump = true }, v => v.Me.Feet.Y, 0.002f),
            new("run", "the body moves", new() { Move = new(0f, 1f) }, v => v.Me.Feet.X + v.Me.Feet.Z, 0.0005f),
            new("dash", "the body moves", new() { Dash = true, Move = new(0f, 1f) }, v => v.Me.Feet.X + v.Me.Feet.Z, 0.02f),
            new("swap weapon", "the other weapon", new() { Swap = true }, v => v.Me.State.Skills.DrawnSet, 1f),
            .. Enumerable.Range(1, 11).Select(i => (i, id: view.Me.Kit.Loadout.GetSlot(i))).Where(s => s.id != 0 && SkillCatalog.TryGet(s.id, out var k) && k.Kind != AbilityKind.Passive)
                .Select(s => new Asked(Name(s.id), "it begins", Skill(s.i), v => Begun(v, s.id), 1f)),
        ];
        Console.WriteLine($"At {Rate} FPS, {Tries} presses each: pictures until the answer shows (0 = the picture the press was read for)");
        var luck = new Random(5);
        Wait(2);
        bool late = false;
        foreach (var a in all)
        {
            var took = new List<int>();
            for (int n = 0; n < Tries; n++)
            {
                Wait(1.2 + luck.Next(8) / (double)Rate);
                if (view.Me.Health <= 0) Wait(6);
                float before = a.Shows(view);
                int at = -1;
                for (int i = 0; i < a.Longest && at < 0; i++) { Frame(i < a.Hold ? a.Wish : default); if (MathF.Abs(a.Shows(view) - before) >= a.By) at = i; }
                if (at >= 0) took.Add(at);
            }
            took.Sort();
            if (took.Count == 0) { Console.WriteLine($"  {a.Press,-22} {a.Seen,-24} never"); continue; }
            late |= took[^1] > 1;
            Console.WriteLine($"  {a.Press,-22} {a.Seen,-24} mean {took.Average(),5:0.0}   worst {took[^1],3}{(took.Count < Tries ? $"   ({Tries - took.Count} not at all)" : "")}");
        }
        Console.WriteLine(late ? "Some answers come later than the next picture" : "Every answer is there by the next picture");
        return 0;
    }

    static string Name(ushort id) => SkillCatalog.TryGet(id, out var s) ? s.Name : id.ToString();
    static float Begun(GameView v, ushort id)
    {
        ref var k = ref v.Me.State.Skills;
        return k.Main.Busy && k.Main.Ability == id || k.Off.Busy && k.Off.Ability == id || v.Me.State.MoveSkill == id && v.Me.Tick - v.Me.State.MoveTick < 6 ? 1f : 0f;
    }
}
