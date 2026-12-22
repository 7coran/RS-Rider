using System.Numerics;
using NetLab;

namespace Sapien.Engine;

/// <summary>What one bumps into in the nave, as boxes: floor, walls, piers with their feet, the walls and vaults above. Server and client build the same.</summary>
static class NaveMap
{
    public const float Bay = 7.36f, Length = 12 * Bay, Width = 16.25f, Height = 27.44f, Pier = 7.425f;
    public const int Players = 40, Places = 4;

    public static NetLabScene Rules => new() { Name = "nave", Players = Players, Creatures = 0, Places = Places, Roam = 7 };

    /// <summary>Makes NetLab play here instead of in its test zone.</summary>
    public static void Use()
    {
        NetLabBot.Pace = 30;       // forty of them against one person would be over in seconds
        NetLabMap.OtherMap = Build;
        NetLabMap.OtherPlace = (i, places) => new Vector3(0, 0, Length * (i + 0.5f) / places);
    }

    static NetLabBox[] Build()
    {
        var b = new List<NetLabBox>();
        void Box(float x, float y, float z, float hx, float hy, float hz, float yaw = 0) => b.Add(new() { Centre = new(x, y, z), Half = new(hx, hy, hz), Yaw = yaw });
        const float Z = Length / 2, Y = Height / 2;
        Box(0, -1, Z, Width + 1, 1, Z + 1);
        Box(-Width - 0.5f, Y, Z, 0.5f, Y, Z + 1); Box(Width + 0.5f, Y, Z, 0.5f, Y, Z + 1);
        Box(0, Y, -0.5f, Width + 1, Y, 0.5f); Box(0, Y, Length + 0.5f, Width + 1, Y, 0.5f);
        foreach (float x in new[] { -Pier, Pier })
        {
            for (int i = 0; i <= 12; i++)
                foreach (float yaw in new[] { 0f, 45f })       // two boxes make eight sides
                {
                    Box(x, 0.4f, i * Bay, 1.38f, 0.4f, 1.38f, yaw);
                    Box(x, 5, i * Bay, 1.05f, 5, 1.05f, yaw);
                }
            Box(x, 20, Z, 0.5f, 7.5f, Z);
        }
        Box(0, Height + 0.5f, Z, Width, 0.5f, Z);
        return b.ToArray();
    }
}
