using System.Numerics;

namespace Sapien.Motion;

/// <summary>The 21 bones everybody has, in the order poses are stored: parents before children. A body's own extra bones follow them.</summary>
public static class Bone
{
    public const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4,
        ShoulderL = 5, UpperArmL = 6, LowerArmL = 7, HandL = 8, ShoulderR = 9, UpperArmR = 10, LowerArmR = 11, HandR = 12,
        UpperLegL = 13, LowerLegL = 14, FootL = 15, ToeL = 16, UpperLegR = 17, LowerLegR = 18, FootR = 19, ToeR = 20, Count = 21;

    /// <summary>The first bone of a side's arm (shoulder) and leg (thigh); the rest of the limb follows. Side 0 is left.</summary>
    public static int Arm(int side) => ShoulderL + 4 * side;
    public static int Leg(int side) => UpperLegL + 4 * side;
    public static bool IsLeg(int bone) => bone == Hips || bone >= UpperLegL;

    public static readonly string[] Names =
    [
        "Hips", "Spine", "Chest", "Neck", "Head", "Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L", "Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R",
        "UpperLeg.L", "LowerLeg.L", "Foot.L", "Toe.L", "UpperLeg.R", "LowerLeg.R", "Foot.R", "Toe.R",
    ];

    public static readonly int[] Parent = [-1, 0, 1, 2, 3, 2, 5, 6, 7, 2, 9, 10, 11, 0, 13, 14, 15, 0, 17, 18, 19];

    /// <summary>Bit i is set for the bone itself and everything that hangs from it.</summary>
    internal static readonly uint[] Below = MakeBelow();
    static uint[] MakeBelow()
    {
        var below = new uint[Count];
        for (int i = Count - 1; i >= 0; i--) { below[i] |= 1u << i; if (Parent[i] >= 0) below[Parent[i]] |= below[i]; }
        return below;
    }

    /// <summary>The resting joints of the body the clips were made on (Blender/felknight).</summary>
    public static readonly Vector3[] Human =
    [
        new(0.0079f, 0.8930f, 0.0320f), new(0.0014f, 1.0119f, 0.0317f), new(0.0087f, 1.2556f, 0.0131f), new(0.0102f, 1.4406f, 0.0185f), new(0.0063f, 1.5318f, 0.0457f),
        new(-0.1179f, 1.3961f, -0.0252f), new(-0.2512f, 1.3704f, -0.0562f), new(-0.4237f, 1.1208f, -0.0357f), new(-0.7135f, 0.7568f, 0.1722f),
        new(0.1399f, 1.3928f, -0.0286f), new(0.2887f, 1.3772f, -0.0490f), new(0.4439f, 1.1344f, -0.0527f), new(0.7227f, 0.7631f, 0.1739f),
        new(-0.1240f, 0.8314f, 0.0257f), new(-0.1989f, 0.4798f, 0.0251f), new(-0.2377f, 0.1433f, -0.0390f), new(-0.2878f, 0f, 0.1299f),
        new(0.1365f, 0.8432f, 0.0285f), new(0.2172f, 0.4847f, 0.0237f), new(0.2583f, 0.1416f, -0.0420f), new(0.3024f, 0f, 0.1305f),
    ];
}
