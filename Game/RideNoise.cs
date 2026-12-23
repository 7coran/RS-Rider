using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>What the rider's own bike and feet sound like. How loud all of it may be is decided in <see cref="Noise"/>.</summary>
sealed class RideNoise
{
    float _steps;

    /// <param name="loud">How loud this kind of sound may be now: the player's setting, and less while somebody speaks.</param>
    public void Frame(SoundEngine sound, Play play, float loud, float dt, bool wild)
    {
        void Bed(string name, float by) => sound.Bed(name, by * loud);
        var p = play;
        if (!p.Now.OnFoot)
        {
            float turn = Math.Clamp(p.Now.Cadence / 90, 0, 1.3f), roll = Math.Clamp(p.Speed / 10, 0, 1);
            if (turn > 0.15f) Bed("ChainRun", 0.10f + 0.16f * turn); else if (p.Speed > 1.5f) Bed("FreeWheel", 0.16f + 0.2f * roll);
            if (p.Speed > 0.5f && p.Game.Work == null) Bed("TyresRoll", 0.45f * roll);
            return;
        }
        // Turned goes round once for two steps
        float half = p.Turned / MathF.PI; if (MathF.Floor(half) != MathF.Floor(_steps) && p.Now.Cadence > 0) sound.Own(wild ? "StepGravel" : "StepCobble", 0.5f * loud); _steps = half;
    }
}
