using Rider.Game.Old;

namespace Rider.Game;

/// <summary>`Rider sight`: what the interface's colours look like to eyes that mix some up (Machado and others 2009, full strength), as numbers. Fails when two that mean different things come too close, or when letters of high contrast don't stand out.</summary>
static class SightTrial
{
    static readonly (string Name, Sight Set, float[] By)[] s_eyes =
    [
        ("red missing", Sight.RedGreen, [.152286f, 1.052583f, -.204868f, .114503f, .786281f, .099216f, -.003882f, -.048116f, 1.051998f]),
        ("green missing", Sight.RedGreen, [.367322f, .860646f, -.227968f, .280085f, .672501f, .047413f, -.011820f, .042940f, .968881f]),
        ("blue missing", Sight.BlueYellow, [1.255528f, -.076749f, -.178779f, -.078411f, .930809f, .147602f, .004733f, .691367f, .303900f]),
    ];
    static (float L, float A, float B) Seen(int c, float[] m)
    {
        float Line(int v) { float x = v / 255f; return x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f); } float r = Line(c >> 16 & 255), g = Line(c >> 8 & 255), b = Line(c & 255);
        float R(int i) => Math.Clamp(m[i] * r + m[i + 1] * g + m[i + 2] * b, 0, 1); (r, g, b) = (R(0), R(3), R(6)); float F(float t) => t > 0.008856f ? MathF.Cbrt(t) : 7.787f * t + 16 / 116f;
        float x = F((0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.9505f), y = F(0.2126f * r + 0.7152f * g + 0.0722f * b), z = F((0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.089f); return (116 * y - 16, 500 * (x - y), 200 * (y - z));
    }
    static float Apart(int a, int b, float[] m) { var (p, q) = (Seen(a, m), Seen(b, m)); return MathF.Sqrt((p.L - q.L) * (p.L - q.L) + (p.A - q.A) * (p.A - q.A) + (p.B - q.B) * (p.B - q.B)); }

    /// <summary>What has to be told apart, as it is painted for everybody, and how far (10 is a clear difference side by side, 25 one at a glance).</summary>
    static readonly (string What, float Least, (string Name, int Colour)[] All)[] s_sets =
    [
        ("push bar", 25, [("too little", 0x3E8BE0), ("right", 0x22A52A), ("too much", 0xE04020), ("nothing asked", 0x7C8088)]),
        ("its letters", 25, [("too little", 0x80C0FF), ("right", 0x60FF60), ("too much", 0xFF7050)]),
        ("good and bad", 25, [("good", Tint.Green), ("bad", Tint.Red), ("a label", Tint.Orange)]),
        ("good and worse", 25, [("ahead", Tint.Green), ("behind", 0xFF6040)]),
        ("health", 25, [("left", 0x178A17), ("gone", 0x8A1414)]), ("health over heads", 25, [("left", 0x10C010), ("gone", 0xC01010)]),
        ("a quest", 25, [("not begun", Tint.Red), ("begun", Tint.Yellow), ("done", Tint.Done)]),
        ("names", 13, [("people", Tint.Yellow), ("things", Tint.Object), ("said", 0x9090FF), ("white", Tint.White)]),
    ];
    static readonly int[][] s_ramps = [[0x3E7BD0, 0x35A045, 0xE0C020, 0xE07A20, 0xD02A20, 0xA848C8], [0x3E7BD0, 0x5A8A3A, 0xC8B030, 0xD88A28, 0xD05020, 0xB01818]];

    [Verb("sight")]
    public static int Run(string[] args)
    {
        int bad = 0; void Good(bool so, string what) { if (!so) bad++; if (!so || args.Contains("-tell")) Console.WriteLine((so ? "ok     " : "WRONG  ") + what); }
        foreach (var (name, set, m) in s_eyes)
        {
            float Least((string, int Colour)[] all, Sight s, out string which) { float least = 999; which = ""; for (int i = 0; i < all.Length; i++) for (int k = 0; k < i; k++) if (Apart(Eyes.See(all[i].Colour, s), Eyes.See(all[k].Colour, s), m) is var d && d < least) (least, which) = (d, $"{all[k].Item1} and {all[i].Item1}"); return least; }
            foreach (var (what, least, all) in s_sets) { float before = Least(all, Sight.Usual, out _), now = Least(all, set, out string which); Console.WriteLine($"{name,-14} {what,-18} {before,4:0} before, {now,4:0} now ({which})"); Good(now >= least, $"{name}, {what}: {which} are {now:0} apart, {least} needed"); }
            foreach (var ramp in s_ramps) for (int i = 1; i < ramp.Length; i++) { int a = Eyes.See(ramp[i - 1], set), b = Eyes.See(ramp[i], set); Good(Seen(b, m).L > Seen(a, m).L + 2 && Apart(a, b, m) >= 11, $"{name}: {b:X6} is lighter than {a:X6} and {Apart(a, b, m):0} apart"); }
        }
        // whoever changes nothing gets nothing changed, and stone and leather are the same for all
        for (int c = 0; c < 0x1000000; c += 4099) if (Eyes.See(c, Sight.Usual) != c) { Good(false, $"{c:X6} changes for everybody"); break; }
        foreach (int c in new[] { 0x494034, 0x3E3529, 0xCBB994, 0x7D705C, 0x6E6250, 0x2E281F, 0x463D32, Tint.Orange, Tint.White, Tint.Black, Tint.Grey }) foreach (var s in Enum.GetValues<Sight>()) Good(Eyes.See(c, s) == c, $"{c:X6} stays with {s}");
        // letters of high contrast
        int[] inks = [Tint.Orange, Tint.Yellow, Tint.White, Tint.Green, Tint.Red, Tint.Grey, Tint.Object, Tint.Done, 0x9090FF, 0xFF6040, 0x8A7A60, 0x9A8A70, 0xEF1020], paper = [Tint.Black, Tint.Name, 0x000080, 0x0000FF, 0x7F0000, 0x5A3A10, 0xA00000, 0x9A8C70];
        foreach (var s in Enum.GetValues<Sight>())
        {
            Eyes.Set(s, true); foreach (int c in inks) Good(Eyes.Between(Eyes.Letter(c, true), Eyes.Ground) >= 7, $"{c:X6} as {Eyes.Letter(c, true):X6} on stone, {s}: {Eyes.Between(Eyes.Letter(c, true), Eyes.Ground):0.0}");
            foreach (int c in paper) Good(Eyes.Between(Eyes.Letter(c, false), Eyes.Paper) >= 7, $"{c:X6} as {Eyes.Letter(c, false):X6} on paper, {s}: {Eyes.Between(Eyes.Letter(c, false), Eyes.Paper):0.0}");
        }
        Eyes.Set(Sight.Usual, false); foreach (int c in inks) Good(Eyes.Letter(c, true) == c && Eyes.See(c) == c, $"{c:X6} is itself again");
        Console.WriteLine(bad == 0 ? "All good" : $"{bad} wrong"); return bad == 0 ? 0 : 1;
    }
}
