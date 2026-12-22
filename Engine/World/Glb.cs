using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Sapien.World;

/// <summary>The COL_ shapes of a GLB written by Engine/tools/sapien_export.py, without baking it first.</summary>
public static class Glb
{
    public static IReadOnlyList<Shape> Shapes(string file)
    {
        byte[] all = File.ReadAllBytes(file);
        int head = BitConverter.ToInt32(all, 12);
        using var text = JsonDocument.Parse(all.AsMemory(20, head));
        var g = text.RootElement;
        ReadOnlySpan<byte> Numbers(int accessor, int size)
        {
            var a = g.GetProperty("accessors")[accessor]; var v = g.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
            return all.AsSpan(28 + head + v.GetProperty("byteOffset").GetInt32(), a.GetProperty("count").GetInt32() * size);
        }
        var made = new List<Shape>();
        foreach (var n in g.GetProperty("nodes").EnumerateArray())
        {
            if (!n.TryGetProperty("name", out var name) || !name.GetString()!.StartsWith("COL_")) continue;
            var part = name.GetString()![4..].Split('_');
            float[] at = Floats(n, "translation"), q = Floats(n, "rotation"), size = Floats(n, "scale");
            var m = Matrix4x4.CreateScale(size[0], size[1], size[2]) * Matrix4x4.CreateFromQuaternion(new(q[0], q[1], q[2], q[3])) * Matrix4x4.CreateTranslation(at[0], at[1], at[2]);
            foreach (var p in g.GetProperty("meshes")[n.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var points = MemoryMarshal.Cast<byte, Vector3>(Numbers(p.GetProperty("attributes").GetProperty("POSITION").GetInt32(), 12)).ToArray();
                for (int i = 0; i < points.Length; i++) { var w = Vector3.Transform(points[i], m); points[i] = new(w.X, w.Y, -w.Z); }
                int k = p.GetProperty("indices").GetInt32();
                bool wide = g.GetProperty("accessors")[k].GetProperty("componentType").GetInt32() == 5125;
                int[] corners = wide ? MemoryMarshal.Cast<byte, int>(Numbers(k, 4)).ToArray() : Array.ConvertAll(MemoryMarshal.Cast<byte, ushort>(Numbers(k, 2)).ToArray(), c => (int)c);
                // a glTF front runs counterclockwise; with z turned round that is the back here, unless the node mirrors it once more
                if (m.GetDeterminant() > 0) for (int i = 0; i < corners.Length; i += 3) (corners[i], corners[i + 1]) = (corners[i + 1], corners[i]);
                made.Add(new(FromModels.Made(part[part[0] == "mesh" ? 1 : 0]), points, corners));
            }
        }
        return made;
    }

    static float[] Floats(JsonElement n, string name) => n.GetProperty(name).EnumerateArray().Select(v => v.GetSingle()).ToArray();
}
