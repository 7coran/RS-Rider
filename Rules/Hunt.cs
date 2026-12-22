namespace Rider.Rules;

/// <summary>Where a hunt stands: get up to it, stay in its shadow, sprint, breathe.</summary>
public enum Stalk : byte { Close, Shadow, Sprint, Rest }

/// <summary>
/// Something runs, and rides like a breakaway. Get into its wind shadow, stay there until it tires, then sprint. Everything is decided by effort against its
/// own, on wheels as on foot, and one that gets away costs nothing but the breath.
/// </summary>
/// <param name="own">The rider's level in Hunter.</param>
/// <param name="need">Seconds in its shadow until it tires.</param>
public sealed class Hunt(Job prey, float hard, int own, float need)
{
    public const float Near = 3, Far = 10, Start = 24, Lost = 45, Patience = 75, Window = 14, Burst = 3, Breath = 18;
    readonly double _pays = Levels.Pays(prey.Level, own) * prey.Teaches;
    readonly int _tier = prey.Id[^1] - '0';
    public readonly Job Prey = prey; public readonly float Need = need;
    /// <summary>Metres to its tail.</summary>
    public float Gap = Start;
    /// <summary>Seconds held in its shadow, of <see cref="Need"/>.</summary>
    public float Held;
    /// <summary>How much further from the band still counts.</summary>
    public float Wider;
    public double Time, Points; public float Groove; public int Caught, Away;
    public Stalk Phase { get; private set; }
    public bool In { get; private set; }
    /// <summary>Nothing, or whether the last step caught it (true) or lost it (false).</summary>
    public bool? News { get; private set; }
    float _for, _burst;

    /// <summary>What it runs at, as an effort. It rises and falls: that is what has to be followed.</summary>
    public float Strength => (0.72f + 0.006f * _tier + 0.05f * MathF.Sin((float)Time / 6)) * hard;
    /// <summary>The effort to ride at now, for the bar on the screen.</summary>
    public (float Low, float High) Band => Phase switch
    {
        Stalk.Close => (0.88f * hard, 1.06f * hard), Stalk.Sprint => (1.10f * hard, 1.5f * hard), Stalk.Rest => (0.35f, 0.65f),
        _ => Gap > Far ? (Strength + 0.08f, Strength + 0.22f) : Gap < Near ? (Strength - 0.25f, Strength - 0.08f) : (Strength - 0.07f, Strength + 0.07f),
    };
    /// <summary>Three words at most, the same on wheels and on foot.</summary>
    public string Call => Phase switch { Stalk.Close => "Close in", Stalk.Sprint => "Now! Sprint", Stalk.Rest => "Let it breathe", _ => Gap > Far ? "Don't lose it" : Gap < Near ? "Not so close" : "Stay behind it" };

    void Next(bool caught) { News = caught; if (caught) Caught++; else Away++; Phase = Stalk.Rest; _for = 0; }

    public void Step(in Pedal p, float worth)
    {
        const float dt = Ride.Dt;
        News = null;
        if (p.Effort < 0.05f && Phase != Stalk.Rest) { In = false; return; }        // standing still, it stands and looks
        float rough = (p.OnFoot ? Ride.Rough : 0) + Wider;
        var (low, high) = Band; bool fits = p.Effort >= low - rough && p.Effort <= high + rough;
        Time += dt; _for += dt;
        float faster = (worth - Ride.Worth(Strength)) * 9 * dt;
        switch (Phase)
        {
            case Stalk.Close:
                Gap = MathF.Min(Lost, Gap - faster); In = fits || faster > 0;
                if (Gap <= Far - 2) { Phase = Stalk.Shadow; _for = 0; } else if (_for > Patience) Next(false);
                break;
            case Stalk.Shadow:
                // out of the wind the same legs do more to hold a place than to lose it
                Gap += -faster * 0.6f + (Gap < Far * 1.4f ? (6 - Gap) * 0.05f * dt : 0);
                In = Gap is >= Near and <= Far;
                if (In) Held += dt;
                if (Gap < 1) { Gap = 12; Held = MathF.Max(0, Held - 4); }           // it felt that
                if (Held >= Need) { Phase = Stalk.Sprint; _for = _burst = 0; }
                else if (Gap >= Lost || _for > Need + Patience) Next(false);
                break;
            case Stalk.Sprint:
                In = p.Effort >= low - rough;
                if (In) _burst += dt;
                Gap = MathF.Max(0, 6 * (1 - _burst / Burst));
                if (_burst >= Burst) Next(true);
                else if (_for > Window) { Phase = Stalk.Shadow; Held = Need * 0.6f; Gap = 8; _for = 0; }
                break;
            case Stalk.Rest:
                In = p.Effort <= high + rough;
                if (_for >= Breath) { Phase = Stalk.Close; Gap = Start; Held = _for = 0; }
                break;
        }
        Groove = Math.Clamp(Groove + (In ? dt / 25 : -dt / 12), 0, 1);
        Points += _pays / 60 * Work.Rate(worth, Groove) * dt;
    }
}
