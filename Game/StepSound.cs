using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Footsteps, heard at the moment the foot that is seen comes down: soft in a walk, hard in a run, by what lies there, and no two quite alike. Without a body to be seen the player's own steps are counted instead.
/// </summary>
/// <param name="own">Plays a sound: its name, how loud, at which pitch.</param>
sealed class StepSound(Play play, Action<string, float, float> own)
{
    public static readonly string[] Names = ["StepCobble", "StepGrass", "StepGravel", "StepStone", "StepWater", "StepSnow"];
    readonly Random _dice = new(11); int _seen; float _half;

    /// <param name="much">How loud steps may be now.</param>
    public void Frame(Strides? feet, Surface under, float much)
    {
        float hard; float half = MathF.Floor(play.Turned / MathF.PI); bool counted = half != _half && play.Now.Cadence > 0; _half = half;
        if (feet != null) { if (feet.Landed == _seen) return; _seen = feet.Landed; hard = feet.Weight; } else if (counted) hard = 0.6f; else return;
        float loud = (0.2f + 0.45f * hard) * (0.88f + 0.24f * _dice.NextSingle()), pitch = 0.95f + 0.1f * _dice.NextSingle();
        // the takes are not equally loud, and planks are stone struck lower: there are no steps on wood among them
        var (name, take, tone) = under switch { Surface.Grass => ("StepGrass", 1.25f, 1f), Surface.Mud => ("StepGrass", 1.1f, 0.85f), Surface.Wood => ("StepStone", 0.8f, 0.72f), Surface.Paved => ("StepStone", 0.8f, 1), Surface.Cobbles => ("StepCobble", 0.8f, 1), _ => ("StepGravel", 1, 1) };
        loud *= much; float snow = RideNoise.Snow(play.Sky); if (snow < 0.95f) own(name, loud * take * (1 - 0.8f * snow), pitch * tone); if (snow > 0.05f) own("StepSnow", loud * snow * 1.1f, pitch);
        float wet = under == Surface.Mud ? 0.6f : 0.35f * play.Sky.Wet * (1 - snow); if (wet > 0.02f) own("StepWater", loud * wet, pitch);
    }
}
