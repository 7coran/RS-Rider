namespace Sapien.Motion;

/// <summary>
/// Which swing a blade's action plays, and where in it he is. Light attacks chain: the first cuts down from the right, then a backhand and a bigger
/// cut take turns for as long as he keeps attacking. The skill's own phases drive the clip, so the blade meets the target on the first striking
/// tick at any attack speed; the captured follow-through runs on after the action has ended, until something else needs the body. The chain is
/// looks only and counted here: the game never hears of it.
/// </summary>
struct Strokes()
{
    /// <summary>One swing: its clip and the seconds in it where the wind-up starts, the blade lands, the cut and the action end.</summary>
    public readonly record struct Stroke(string Clip, float Ready, float Hit, float Through, float End)
    {
        public float At(Phase phase, float t) => phase switch
        {
            Phase.Windup => Ready + (Hit - Ready) * t,
            Phase.Active => Hit + (Through - Hit) * t,
            _ => Through + (End - Through) * t,
        };
    }

    /// <summary>The same marks as in Blender/felknight/moves/swings.py.</summary>
    public static readonly Stroke[] All =
        [new("slash_1", 0.34f, 0.62f, 0.74f, 1.06f), new("slash_2", 0.20f, 0.63f, 0.76f, 1.04f), new("slash_3", 0.21f, 0.69f, 0.82f, 1.15f), new("heavy", 0.50f, 0.86f, 0.97f, 1.30f)];
    public const int Second = 1, Third = 2, Heavy = 3;
    /// <summary>A pause longer than this starts the chain over.</summary>
    const float ChainSeconds = 0.6f;

    /// <summary>The swing being played, or -1; seconds into its clip; seconds since the action itself ended.</summary>
    public int Current = -1;
    public float Time, Since;
    /// <summary>A new swing began this frame, and it follows another one.</summary>
    public bool Began, Chained;
    int _last = -1;
    float _progress, _pause = 10f;
    bool _acting;

    /// <summary>Drops the follow-through.</summary>
    public void Stop() => Current = -1;

    public void Step(bool acting, bool heavy, Phase phase, float t, float dt)
    {
        Began = false;
        if (!acting)
        {
            _acting = false;
            _pause += dt;
            if (Current < 0) return;
            Since += dt;
            Time += dt;
            return;
        }
        // back at the wind-up means a new swing; interpolated time may step back a little without one
        float progress = (int)phase + t;
        if (!_acting || progress < _progress - 0.5f || heavy != (_last == Heavy))
        {
            Chained = !heavy && _last >= 0 && _last != Heavy && _pause < ChainSeconds;
            Current = _last = heavy ? Heavy : !Chained ? 0 : _last == Second ? Third : Second;
            Began = true;
        }
        (_acting, _progress, _pause, Since) = (true, progress, 0f, 0f);
        if (Current >= 0) Time = All[Current].At(phase, t);
    }
}
