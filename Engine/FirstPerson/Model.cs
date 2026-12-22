using System.Numerics;
using System.Text;

namespace Sapien.FirstPerson;

/// <summary>
/// A hand or a weapon as Blender/viewmodel/pack.py writes it: "SVM2" with up to four bones a vertex and pictures
/// (NAME_col, _nrm, _mask), or the plain "SVM1", one bone and a colour a vertex. Metres, x right, y up, z forward.
/// </summary>
public sealed class Model
{
    public string Name = "";
    public string[] Bones = [];
    /// <summary>Where each bone sits at rest. They all stand straight: a bone's place in the picture minus this is its movement.</summary>
    public Vector3[] Heads = [];
    public Vector3[] At = [], Normal = [];
    /// <summary>The tangent, and which way the second one runs (w). Only with pictures.</summary>
    public Vector4[] Tangent = [];
    /// <summary>From the bottom left of the pictures.</summary>
    public Vector2[] Uv = [];
    /// <summary>Four bones and four weights (of 255) a vertex, a byte each, the first in the lowest byte.</summary>
    public uint[] BoneOf = [], Weights = [];
    /// <summary>Without pictures: red, green, blue, open sky; and metal, smoothness, glow.</summary>
    public uint[] Colour = [], Surface = [];
    public int[] Triangles = [];
    public bool Pictures;

    public int Find(string bone) => Array.IndexOf(Bones, bone);

    /// <summary>What one bone alone moves, as a model of its own standing at that bone: the arrow of the bow, to let fly.</summary>
    public Model Only(string bone)
    {
        uint b = (uint)Find(bone);
        var place = new Dictionary<int, int>();
        var from = new List<int>(); var triangles = new List<int>();
        for (int i = 0; i < Triangles.Length; i += 3)
        {
            if ((BoneOf[Triangles[i]] & 255) != b || (BoneOf[Triangles[i + 1]] & 255) != b || (BoneOf[Triangles[i + 2]] & 255) != b) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = Triangles[i + k];
                if (!place.TryGetValue(v, out int to)) { place[v] = to = from.Count; from.Add(v); }
                triangles.Add(to);
            }
        }
        T[] Pick<T>(T[] all) => all.Length == 0 ? all : from.Select(v => all[v]).ToArray();
        return new()
        {
            Name = bone, Pictures = Pictures, Bones = [bone], Heads = [default], At = Pick(At).Select(p => p - Heads[b]).ToArray(), Normal = Pick(Normal), Tangent = Pick(Tangent), Uv = Pick(Uv),
            BoneOf = new uint[from.Count], Weights = Enumerable.Repeat(255u, from.Count).ToArray(), Colour = Pick(Colour), Surface = Pick(Surface), Triangles = triangles.ToArray(),
        };
    }

    public static Model Load(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file));
        string kind = Encoding.ASCII.GetString(r.ReadBytes(4));
        if (kind is not ("SVM1" or "SVM2")) throw new InvalidDataException(file + " is not a first person model");
        int bones = r.ReadInt32(), n = r.ReadInt32(), triangles = r.ReadInt32();
        var m = new Model { Name = Path.GetFileNameWithoutExtension(file), Pictures = kind == "SVM2", Bones = new string[bones], Heads = new Vector3[bones] };
        for (int i = 0; i < bones; i++)
        {
            m.Bones[i] = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
            r.ReadInt32();      // the parent: places arrive for every bone on its own
            m.Heads[i] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        }
        (m.At, m.Normal, m.Uv, m.BoneOf, m.Weights) = (new Vector3[n], new Vector3[n], new Vector2[n], new uint[n], new uint[n]);
        if (m.Pictures) m.Tangent = new Vector4[n]; else (m.Colour, m.Surface) = (new uint[n], new uint[n]);
        float N() => r.ReadInt16() / 32767f;
        for (int i = 0; i < n; i++)
        {
            m.At[i] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (m.Pictures)
            {
                m.Normal[i] = new(N(), N(), N());
                r.ReadInt16();
                m.Tangent[i] = new(N(), N(), N(), N());
                m.Uv[i] = new(r.ReadUInt16() / 65535f, r.ReadUInt16() / 65535f);
                m.BoneOf[i] = r.ReadUInt32();
                m.Weights[i] = r.ReadUInt32();
            }
            else
            {
                m.Normal[i] = Vector3.Normalize(new(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()));
                m.Colour[i] = r.ReadUInt32();
                m.Surface[i] = (uint)(r.ReadByte() | r.ReadByte() << 8 | r.ReadByte() << 16);
                m.BoneOf[i] = r.ReadByte();
                m.Weights[i] = 255;
                m.Uv[i] = new(r.ReadSingle(), r.ReadSingle());
            }
        }
        m.Triangles = new int[triangles * 3];
        for (int i = 0; i < m.Triangles.Length; i++) m.Triangles[i] = n < 65536 ? r.ReadUInt16() : r.ReadInt32();
        return m;
    }
}
