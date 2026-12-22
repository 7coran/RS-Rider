namespace Sapien.Motion;

/// <summary>
/// How each race carries itself, a man (_m) and a woman (_f) of each. A few degrees read as "the same human run": what tells two races apart from
/// across a street is 10 to 15 degrees, together with the length and height of their steps.
/// </summary>
public static class Styles
{
    static readonly Dictionary<string, Style> Table = new()
    {
        // weightless: long level steps, arms almost still, the head floats
        ["starborn_m"] = new() { Roll = 1f, Counter = 1f, Sway = 0.005f, Bounce = 0.5f, Lift = 0.8f, Stance = 0.75f, Stride = 1.15f, Spring = 0.15f, ArmSwing = 0.4f, ArmsOut = 4f, Elbows = -8f, ChestUp = 5f, Lean = -4f, IdleRate = 0.7f, SteadyHead = 1f },
        ["starborn_f"] = new() { Roll = 2.5f, Counter = 1f, Sway = 0.02f, Bounce = 0.5f, Lift = 0.85f, Stance = 0.62f, Stride = 1.12f, Spring = 0.15f, Wind = 6f, ArmSwing = 0.5f, ArmsOut = 5f, Elbows = -4f, ChestUp = 4f, Lean = -3f, IdleRate = 0.75f, SteadyHead = 1f },
        // scuttling: bent knees, quick little steps, elbows up
        ["graveling_m"] = new() { Roll = 4f, Counter = 0.8f, Bounce = 0.8f, Crouch = 0.05f, Lean = 10f, Shoulders = 8f, Lift = 1.4f, Stride = 0.8f, Stance = 1.05f, ArmSwing = 0.7f, ArmsOut = 14f, Elbows = 25f, ChestUp = -2f, IdleRate = 1.6f, SteadyHead = 0.8f },
        ["graveling_f"] = new() { Roll = 3f, Counter = 0.9f, Bounce = 0.8f, Crouch = 0.04f, Lean = 12f, Shoulders = 5f, Lift = 1.35f, Stride = 0.76f, Stance = 0.95f, Wind = 5f, ArmSwing = 0.5f, ArmsOut = 10f, Elbows = 36f, IdleRate = 1.75f, SteadyHead = 0.9f },
        // loose bones: arms fling, the skull wobbles along
        ["boneborn_m"] = new() { Roll = 6f, Counter = 0.1f, Bounce = 1.5f, Lift = 1.2f, Stance = 0.9f, Shoulders = 5f, ArmSwing = 1.4f, ArmsOut = 4f, Elbows = -20f, ChestUp = -4f, IdleRate = 0.55f },
        ["boneborn_f"] = new() { Roll = 4f, Counter = 0.4f, Bounce = 1.3f, Lift = 1.1f, Stance = 0.75f, Wind = 8f, Shoulders = 3f, ArmSwing = 1.25f, ArmsOut = 5f, Elbows = -14f, ChestUp = -2f, IdleRate = 0.6f, SteadyHead = 0.2f },
        // a walking furnace: heavy, leaning into it, shoulders first
        ["hellforged_m"] = new() { Roll = 6f, Counter = 0.4f, Sway = 0.05f, Bounce = 1.35f, Lean = 9f, Shoulders = 12f, Stance = 1.12f, Stride = 1.05f, ArmSwing = 0.8f, ArmsOut = 14f, Elbows = 10f, ChestUp = 5f, IdleRate = 0.75f, SteadyHead = 0.8f },
        ["hellforged_f"] = new() { Roll = 4f, Counter = 0.6f, Sway = 0.03f, Bounce = 1.15f, Lean = 7f, Shoulders = 9f, Stance = 0.95f, Stride = 1.06f, Wind = 6f, ArmSwing = 0.85f, ArmsOut = 9f, Elbows = 8f, ChestUp = 5f, IdleRate = 0.8f, SteadyHead = 0.8f },
        // upright and proud, half carried by the wings
        ["angelkin_m"] = new() { Roll = 1f, Counter = 1f, Bounce = 0.9f, Lean = -6f, Shoulders = 2f, Stance = 0.82f, Stride = 1.1f, Spring = 0.3f, ArmSwing = 0.6f, ArmsOut = 7f, Elbows = -5f, ChestUp = 7f, IdleRate = 0.8f, SteadyHead = 1f },
        ["angelkin_f"] = new() { Roll = 2f, Counter = 1f, Sway = 0.015f, Bounce = 0.9f, Lean = -5f, Stance = 0.68f, Stride = 1.08f, Spring = 0.3f, Wind = 5f, ArmSwing = 0.6f, ArmsOut = 7f, ChestUp = 6f, IdleRate = 0.85f, SteadyHead = 1f },
        // low and winding, the tail against the shoulders, the jaws never waver
        ["crocguard_m"] = new() { Roll = 6f, Counter = 0.6f, Sway = 0.07f, Bounce = 0.6f, Crouch = 0.08f, Lean = 12f, Shoulders = 9f, Lift = 0.8f, Stance = 1.15f, Wind = 14f, ArmSwing = 0.5f, ArmsOut = 14f, Elbows = 15f, ChestUp = -4f, IdleRate = 0.6f, SteadyHead = 1f },
        ["crocguard_f"] = new() { Roll = 3f, Counter = 0.9f, Sway = 0.05f, Bounce = 0.5f, Crouch = 0.09f, Lean = 13f, Shoulders = 8f, Lift = 0.85f, Stance = 1f, Stride = 1.08f, Wind = 18f, ArmSwing = 0.5f, ArmsOut = 9f, Elbows = 28f, ChestUp = -5f, IdleRate = 0.7f, SteadyHead = 1f },
        // goofy: knees up to the belly, elbows tucked like wings, the head pecks at every step
        ["ravenfolk_m"] = new() { Roll = 4f, Counter = 1f, Sway = 0.03f, Bounce = 1.4f, Lean = 4f, Lift = 1.7f, Stance = 0.95f, Stride = 0.84f, Spring = 0.1f, ArmSwing = 0.35f, ArmsOut = 12f, Elbows = 42f, ChestUp = -3f, IdleRate = 1.4f, SteadyHead = 0.9f, Peck = 13f },
        ["ravenfolk_f"] = new() { Roll = 7f, Counter = 0.9f, Sway = 0.05f, Bounce = 1.3f, Lean = 2f, Lift = 1.5f, Stance = 0.8f, Stride = 0.86f, Wind = 6f, ArmSwing = 0.3f, ArmsOut = 16f, Elbows = 34f, ChestUp = 2f, IdleRate = 1.3f, SteadyHead = 0.9f, Peck = 11f },
        // loping: leaning far ahead, long springy leaps, arms reaching
        ["wolfkin_m"] = new() { Roll = 2f, Counter = 0.8f, Bounce = 1.35f, Crouch = 0.05f, Lean = 15f, Shoulders = 11f, Lift = 1.1f, Stance = 0.92f, Stride = 1.15f, Spring = 0.3f, ArmSwing = 1.2f, ArmsOut = 8f, Elbows = 8f, ChestUp = -5f, IdleRate = 1.1f, SteadyHead = 1f },
        ["wolfkin_f"] = new() { Roll = 2f, Counter = 0.9f, Bounce = 1.3f, Crouch = 0.04f, Lean = 12f, Shoulders = 7f, Lift = 1.15f, Stance = 0.78f, Stride = 1.14f, Spring = 0.35f, Wind = 8f, ArmSwing = 1f, ArmsOut = 5f, Elbows = 14f, ChestUp = -3f, IdleRate = 1.15f, SteadyHead = 1f },
        // a swagger: big shoulders rolling, arms swinging wide
        ["redorc_m"] = new() { Roll = 4f, Counter = 0.6f, Sway = 0.04f, Bounce = 1.1f, Lean = 6f, Shoulders = 15f, Stance = 1.05f, Stride = 1.05f, ArmSwing = 1.25f, ArmsOut = 12f, Elbows = 4f, ChestUp = 3f, IdleRate = 0.9f, SteadyHead = 0.7f },
        ["redorc_f"] = new() { Roll = 3f, Counter = 0.7f, Sway = 0.03f, Bounce = 1.05f, Lean = 5f, Shoulders = 10f, Stance = 0.88f, Stride = 1.05f, Wind = 9f, ArmSwing = 1.15f, ArmsOut = 8f, Elbows = 4f, ChestUp = 4f, IdleRate = 0.95f, SteadyHead = 0.7f },
        // trudging: iron from belly to boots, side to side over flat feet
        ["ironorc_m"] = new() { Roll = 9f, Counter = 0.4f, Sway = 0.08f, Bounce = 1.3f, Lean = 2f, Shoulders = 6f, Lift = 0.75f, Stance = 1.18f, Stride = 0.9f, ArmSwing = 0.65f, ArmsOut = 16f, Elbows = -12f, ChestUp = 2f, IdleRate = 0.65f, SteadyHead = 0.5f },
        ["ironorc_f"] = new() { Roll = 7f, Counter = 0.5f, Sway = 0.07f, Bounce = 1.2f, Lean = 2f, Shoulders = 5f, Lift = 0.8f, Stance = 1.05f, Stride = 0.92f, Wind = 6f, ArmSwing = 0.7f, ArmsOut = 12f, Elbows = -8f, ChestUp = 3f, IdleRate = 0.75f, SteadyHead = 0.55f },
        // the nearest to a human, but on the hunt: low, level, eyes fixed
        ["bloodmarked_m"] = new() { Roll = 1.5f, Counter = 0.9f, Bounce = 0.75f, Crouch = 0.04f, Lean = 6f, Shoulders = 5f, Stance = 0.82f, Stride = 1.06f, Wind = 5f, ArmSwing = 0.7f, ArmsOut = 3f, Elbows = 6f, IdleRate = 0.9f, SteadyHead = 0.95f },
        ["bloodmarked_f"] = new() { Roll = 2.5f, Counter = 0.9f, Sway = 0.02f, Bounce = 0.8f, Crouch = 0.03f, Lean = 5f, Shoulders = 3f, Stance = 0.68f, Stride = 1.04f, Wind = 8f, ArmSwing = 0.75f, ArmsOut = 5f, Elbows = 8f, ChestUp = 2f, IdleRate = 0.95f, SteadyHead = 0.95f },
        // a barrel on short legs, leaning back, rolling like a ship
        ["emberdwarf_m"] = new() { Roll = 10f, Counter = 0.5f, Sway = 0.07f, Bounce = 1.5f, Lean = -5f, Shoulders = 8f, Lift = 0.95f, Stance = 1.1f, Stride = 0.9f, ArmSwing = 0.9f, ArmsOut = 14f, Elbows = -10f, ChestUp = 5f, IdleRate = 0.95f, SteadyHead = 0.55f },
        ["emberdwarf_f"] = new() { Roll = 8f, Counter = 0.6f, Sway = 0.08f, Bounce = 1.35f, Lean = -3f, Shoulders = 5f, Stance = 0.95f, Stride = 0.92f, Wind = 7f, ArmSwing = 0.85f, ArmsOut = 13f, Elbows = 6f, ChestUp = 5f, SteadyHead = 0.6f },
        // a fencer: up on the toes, long light bounds, elbows in
        ["stormelf_m"] = new() { Roll = 1.5f, Counter = 1f, Bounce = 1.1f, Lean = 9f, Shoulders = 3f, Lift = 1.15f, Stance = 0.8f, Stride = 1.1f, Spring = 0.35f, ArmSwing = 0.8f, ArmsOut = 3f, Elbows = 20f, ChestUp = 4f, IdleRate = 1.2f, SteadyHead = 0.9f },
        ["stormelf_f"] = new() { Roll = 2f, Counter = 1f, Sway = 0.012f, Bounce = 1.1f, Lean = 8f, Shoulders = 2f, Lift = 1.2f, Stance = 0.68f, Stride = 1.08f, Spring = 0.38f, Wind = 7f, ArmSwing = 0.75f, ArmsOut = 4f, Elbows = 24f, ChestUp = 4f, IdleRate = 1.2f, SteadyHead = 0.9f },
    };

    public static IEnumerable<string> Names => Table.Keys;

    /// <summary>A race's own way of moving, or the human's for anybody not listed.</summary>
    public static Style For(string body) => Table.TryGetValue(body, out var s) ? s : new();
}
