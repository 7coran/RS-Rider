using System.Numerics;
using System.Text.Json;
using Sapien.Zone;

namespace Sapien.Foes;

/// <summary>The bones all two-legged bodies share, in the order of the models.</summary>
public enum Bone { Hips, Spine, Chest, Neck, Head, ShoulderL, UpperArmL, LowerArmL, HandL, ShoulderR, UpperArmR, LowerArmR, HandR, UpperLegL, LowerLegL, FootL, ToeL, UpperLegR, LowerLegR, FootR, ToeR }

/// <summary>How a fist closes: its middle, and the ways the fingers, the palm and the thumb point (the thumb's is the way of a held stick).</summary>
public struct Fist { public Vector3 At, Fingers, Palm, Thumb; }

/// <summary>
/// One body at rest, in metres from the floor, looking along +z with +x on its right. Every bone's rest turn is none,
/// so a bone's place in a pose is a turn and a point, and the models' skeletons use the same (Blender/foes/export.py writes both).
/// </summary>
public sealed class FoeRig
{
    public const int Bones = 21;
    public static readonly string[] Names =
    {
        "Hips", "Spine", "Chest", "Neck", "Head", "Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L", "Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R",
        "UpperLeg.L", "LowerLeg.L", "Foot.L", "Toe.L", "UpperLeg.R", "LowerLeg.R", "Foot.R", "Toe.R",
    };

    public readonly MobKind Kind;
    public readonly string Name;
    public readonly float Tall;
    public readonly Vector3[] Rest = new Vector3[Bones];
    public readonly int[] Parent = new int[Bones];
    /// <summary>Left and right.</summary>
    public readonly Fist[] Fists = new Fist[2];
    public readonly string? Weapon;
    /// <summary>Where the weapon lies in the right hand at rest: its grip, the way its business end points, and its upper side.</summary>
    public readonly Vector3 WeaponAt, WeaponAlong, WeaponUp;
    /// <summary>Lengths of the upper and lower leg together, and of the arm.</summary>
    public readonly float Leg, Arm;

    FoeRig(MobKind kind, JsonElement j)
    {
        Kind = kind; Name = j.GetProperty("kind").GetString()!; Tall = j.GetProperty("stands").GetSingle();
        foreach (var b in j.GetProperty("bones").EnumerateArray())
        {
            int i = Array.IndexOf(Names, b.GetProperty("name").GetString());
            Rest[i] = V(b.GetProperty("at"));
            Parent[i] = b.GetProperty("parent").GetString() is { } p ? Array.IndexOf(Names, p) : -1;
        }
        for (int s = 0; s < 2; s++)
        {
            var f = j.GetProperty("fists").GetProperty(s == 0 ? "L" : "R");
            Fists[s] = new Fist { At = V(f.GetProperty("at")), Fingers = V(f.GetProperty("fingers")), Palm = V(f.GetProperty("palm")), Thumb = V(f.GetProperty("thumb")) };
        }
        WeaponAt = Fists[1].At; WeaponAlong = Fists[1].Thumb; WeaponUp = Fists[1].Fingers;
        if (j.GetProperty("weapon") is { ValueKind: JsonValueKind.Object } w)
        {
            Weapon = w.GetProperty("name").GetString();
            WeaponAt = V(w.GetProperty("at")); WeaponAlong = V(w.GetProperty("along")); WeaponUp = V(w.GetProperty("up"));
            if (Weapon == "chain") (WeaponAlong, WeaponUp) = (-WeaponUp, WeaponAlong); // it hangs: its business end is below
        }
        Leg = Between(Bone.UpperLegR, Bone.LowerLegR) + Between(Bone.LowerLegR, Bone.FootR);
        Arm = Between(Bone.UpperArmR, Bone.LowerArmR) + Between(Bone.LowerArmR, Bone.HandR);
    }

    float Between(Bone a, Bone b) => Vector3.Distance(Rest[(int)a], Rest[(int)b]);
    static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());

    static readonly (string, MobKind)[] s_kinds =
    {
        ("smuggler", MobKind.SmugglerHand), ("lookout", MobKind.SmugglerLookout), ("bruiser", MobKind.SmugglerBruiser), ("bonewalker", MobKind.Bonewalker),
        ("drowned", MobKind.Drowned), ("mourner", MobKind.Mourner), ("bell_warden", MobKind.BellWarden),
    };

    /// <summary>All seven, by kind.</summary>
    public static readonly IReadOnlyDictionary<MobKind, FoeRig> All = Load();

    static Dictionary<MobKind, FoeRig> Load()
    {
        using var s = typeof(FoeRig).Assembly.GetManifestResourceStream("rigs.json")!;
        using var d = JsonDocument.Parse(s);
        var all = new Dictionary<MobKind, FoeRig>();
        foreach (var j in d.RootElement.EnumerateArray())
        {
            string name = j.GetProperty("kind").GetString()!;
            foreach (var (n, k) in s_kinds) if (n == name) all[k] = new FoeRig(k, j);
        }
        return all;
    }
}
