using System.Numerics;
using System.Text.Json.Nodes;
using Sapien.Core;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;
using GltfMaterial = SharpGLTF.Schema2.Material;

namespace Sapien.Bake;

/// <summary>One drawn thing of a GLB: triangles of one material, and every place where they stand.</summary>
sealed class Piece
{
    public string Name = "";
    public Mesh Mesh = new();
    public int Material;
    public List<Matrix4x4> Places = [];
    public string[] Without = [];
    /// <summary>From names that end in _LOD0 to _LOD3; -1 without.</summary>
    public int Lod = -1;
    public float Below;
    public bool Skinned => Mesh.Skin != null;
}

/// <summary>
/// Reads a GLB into the engine's axes (FORMAT.md). glTF's (x, y, z) becomes (x, y, -z), and for what looks ahead (people, gear, clips) also half a turn: (-x, y, z).
/// Both are mirrorings, so every triangle is turned round once.
/// </summary>
sealed class Source
{
    public readonly List<Piece> Pieces = [];
    public readonly List<(SolidNote note, Mesh mesh)> Solids = [];
    public readonly List<SpotNote> Sockets = [], Doors = [];
    public readonly List<LampNote> Lamps = [];
    public readonly List<BoneNote> Bones = [];
    public readonly List<Matrix4x4> Rest = [], Back = [];
    public readonly List<(ClipNote note, Matrix4x4[] locals)> Clips = [];
    public readonly HashSet<string> Fits = [];
    public string? Body;
    public readonly SortedSet<string> Warnings = [];
    public readonly ModelRoot Root;
    public const int ClipRate = 30;

    readonly Matrix4x4 _flip;
    readonly Dictionary<string, int> _bones = [];
    readonly Dictionary<(int, int), Mesh> _read = [];

    /// <summary>A player's body, whose points gear may hide.</summary>
    readonly bool _person;

    public Source(string file, bool ahead, bool person = false)
    {
        _person = person;
        _flip = Matrix4x4.CreateScale(ahead ? new Vector3(-1, 1, 1) : new Vector3(1, 1, -1));
        Root = ModelRoot.Load(file, new ReadSettings { Validation = ValidationMode.TryFix });
        ReadBones();
        foreach (var node in (Root.DefaultScene ?? Root.LogicalScenes[0]).VisualChildren) Visit(node, null);
        ReadClips();
    }

    Matrix4x4 Ours(Matrix4x4 m) => _flip * m * _flip;
    Vector3 Ours(Vector3 v) => Vector3.Transform(v, _flip);

    void ReadBones()
    {
        // files without a mesh have no skin: then every node under the root is a bone
        var joints = Root.LogicalSkins.SelectMany(s => s.Joints.Select((j, i) => (j, s.InverseBindMatrices[i]))).DistinctBy(j => j.Item1.LogicalIndex).ToList();
        if (joints.Count == 0 && Root.LogicalAnimations.Count > 0)
            joints = [.. Root.LogicalNodes.Where(n => n.Mesh == null).Select(n => { Matrix4x4.Invert(n.WorldMatrix, out var back); return (n, back); })];
        if (joints.Count > 256) throw new InvalidDataException($"{joints.Count} bones; 256 at most");
        // parents first
        int Depth(Node n) => n.VisualParent == null ? 0 : 1 + Depth(n.VisualParent);
        foreach (var (node, back) in joints.OrderBy(j => Depth(j.Item1)))
        {
            string name = node.Name ?? $"bone{node.LogicalIndex}";
            if (!_bones.TryAdd(name, Bones.Count)) { Warnings.Add($"Two bones are called {name}"); continue; }
            var up = node.VisualParent;
            while (up != null && !_bones.ContainsKey(up.Name ?? "")) up = up.VisualParent;
            Bones.Add(new(name, up == null ? -1 : _bones[up.Name!]));
            Matrix4x4 b = Ours(back);
            Back.Add(b);
            Rest.Add(Matrix4x4.Invert(b, out var rest) ? rest : Matrix4x4.Identity);
        }
    }

    void Visit(Node node, string? bone)
    {
        string name = node.Name ?? "";
        if (_bones.ContainsKey(name)) bone = name;
        var world = Ours(node.WorldMatrix);
        if (name.StartsWith("COL_")) Solid(node, name, world);
        else if (name.StartsWith("SOCKET_")) Sockets.Add(Spot(name[7..], world, bone ?? Text(node.Extras, "bone")) with { Holds = Text(node.Extras, "holds") });
        else if (name.StartsWith("DOOR_")) Doors.Add(Spot(name[5..], world, bone));
        else if (name.StartsWith("LAMP_") || node.PunctualLight != null)
        {
            var l = node.PunctualLight;
            var c = l?.Color ?? new(1, 0.72f, 0.42f);
            // glTF counts candela; one candela at a metre is one lux, and the engine's 1 is a surface lit as bright as it is white: pi lux
            float power = l == null ? Number(node.Extras, "power", 6) : l.Intensity / MathF.PI;
            float range = l == null || float.IsInfinity(l.Range) || l.Range <= 0 ? Number(node.Extras, "range", MathF.Sqrt(MathF.Max(power, 0.01f)) * 4) : l.Range;
            Lamps.Add(new(name, Numbers(world.Translation), [c.X * power, c.Y * power, c.Z * power], range));
        }
        else if (node.Mesh != null) Drawn(node, name, world);
        foreach (var child in node.VisualChildren) Visit(child, bone);
    }

    static float[] Numbers(Vector3 v) => [v.X, v.Y, v.Z];
    static float Number(JsonNode? extras, string key, float other) => (extras as JsonObject)?[key] is JsonValue v && v.TryGetValue(out double d) ? (float)d : other;
    static string[] Texts(JsonNode? extras, string key) => (extras as JsonObject)?[key] switch { JsonArray a => [.. a.Select(x => x!.ToString())], JsonValue v => [v.ToString()], _ => [] };
    static string? Text(JsonNode? extras, string key) => Texts(extras, key).FirstOrDefault();

    SpotNote Spot(string name, Matrix4x4 world, string? bone)
    {
        Matrix4x4.Decompose(world, out _, out var turn, out var at);
        return new(name, Numbers(at), [turn.X, turn.Y, turn.Z, turn.W], bone);
    }

    void Solid(Node node, string name, Matrix4x4 world)
    {
        if (node.Mesh == null) { Warnings.Add($"{name} has no shape"); return; }
        bool plain = name.StartsWith("COL_mesh_");
        string material = name[(plain ? 9 : 4)..].Split('_', '.')[0].ToLowerInvariant();
        var all = node.Mesh.Primitives.Select((p, i) => Read(p, node.Mesh.LogicalIndex, i, null)).Where(m => m.Tris.Length > 0).ToList();
        if (all.Count == 0) return;
        foreach (var at in Standing(node, world)) Solids.Add((new(name, material, !plain), Mesh.Join([.. all.Select(m => m.Moved(at))])));
    }

    IEnumerable<Matrix4x4> Standing(Node node, Matrix4x4 world)
    {
        var many = node.GetGpuInstancing();
        if (many == null || many.Count == 0) return [world];
        return Enumerable.Range(0, many.Count).Select(i => Ours(many.GetLocalMatrix(i)) * world);
    }

    void Drawn(Node node, string name, Matrix4x4 world)
    {
        if (name.StartsWith("FUZZ_")) return;       // points for wool, read by the felt material when it wants them
        int lod = -1;
        var end = System.Text.RegularExpressions.Regex.Match(name, @"_LOD([0-3])$");
        if (end.Success) { lod = end.Groups[1].Value[0] - '0'; name = name[..^5]; }
        var without = Texts(node.Extras, "without");
        Body ??= Text(node.Extras, "body") ?? Text(node.Mesh.Extras, "body");
        for (int i = 0; i < node.Mesh.Primitives.Count; i++)
        {
            var p = node.Mesh.Primitives[i];
            if (p.DrawPrimitiveType is not (PrimitiveType.TRIANGLES or PrimitiveType.TRIANGLE_STRIP or PrimitiveType.TRIANGLE_FAN)) { Warnings.Add($"{name}: points and lines aren't drawn"); continue; }
            var mesh = Read(p, node.Mesh.LogicalIndex, i, node.Skin);
            if (mesh.Tris.Length == 0) { Warnings.Add($"{name} has no triangles"); continue; }
            Pieces.Add(new()
            {
                // a skinned mesh stands where its bones say, not where its node is
                Name = name, Mesh = mesh, Material = p.Material?.LogicalIndex ?? -1, Places = mesh.Skin != null ? [Matrix4x4.Identity] : [.. Standing(node, world)], Without = without, Lod = lod,
                Below = Number(node.Extras, "below", lod switch { 0 => 0.55f, 1 => 0.22f, 2 => 0.09f, _ => 0 }),
            });
        }
    }

    Mesh Read(MeshPrimitive p, int mesh, int index, Skin? skin)
    {
        if (_read.TryGetValue((mesh, index), out var known)) return known;
        T[]? Of<T>(string key, Func<Accessor, IEnumerable<T>> read) => p.VertexAccessors.TryGetValue(key, out var a) ? [.. read(a)] : null;
        var at = Of("POSITION", a => a.AsVector3Array().Select(Ours)) ?? [];
        var tris = new List<uint>();
        foreach (var (a, b, c) in p.GetTriangleIndices()) if (Math.Max(a, Math.Max(b, c)) < at.Length) tris.AddRange([(uint)a, (uint)c, (uint)b]);
        static uint Bytes(Vector4 v) { v = Vector4.Clamp(v, Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f); return (uint)v.X | (uint)v.Y << 8 | (uint)v.Z << 16 | (uint)v.W << 24; }
        var m = new Mesh
        {
            At = at, Tris = [.. tris], Uv = Of("TEXCOORD_0", a => a.AsVector2Array()) ?? new Vector2[at.Length], Uv2 = Of("TEXCOORD_1", a => a.AsVector2Array()),
            Colour = Of("COLOR_0", a => a.AsColorArray().Select(Bytes)), Free = Of("COLOR_1", a => a.AsColorArray().Select(Bytes)),
            Normal = Of("NORMAL", a => a.AsVector3Array().Select(n => Shapes.Unit(Ours(n)))) ?? [],
        };
        // which point of the modelled skin a corner is: the exporter says so once painting has cut the skin along seams, before that they are the same
        // on the body itself, the biggest mesh; a tail or claws beside it have no points to hide
        if (_person && skin != null) m.Points = Of("_POINT", a => a.AsScalarArray().Select(x => (uint)MathF.Round(x)))
            ?? (at.Length == p.LogicalParent.LogicalParent.LogicalMeshes.Max(o => o.Primitives.Max(q => q.GetVertexAccessor("POSITION")?.Count ?? 0)) ? [.. Enumerable.Range(0, at.Length).Select(i => (uint)i)] : null);
        if (m.Colour != null && m.Colour.All(c => c == uint.MaxValue)) m.Colour = null;
        if (at.Any(v => !float.IsFinite(v.X + v.Y + v.Z))) throw new InvalidDataException($"Mesh {mesh} has a corner that is not a number");
        if (m.Normal.Length != at.Length)
        {
            var sum = new Vector3[at.Length];
            for (int i = 0; i < tris.Count; i += 3)
            {
                var n = Vector3.Cross(at[tris[i + 1]] - at[tris[i]], at[tris[i + 2]] - at[tris[i]]);
                for (int k = 0; k < 3; k++) sum[tris[i + k]] += n;
            }
            m.Normal = [.. sum.Select(Shapes.Unit)];
        }
        // a mesh whose triangles look the other way than its own normals would show its inside
        float with = 0, area = 0;
        for (int i = 0; i < tris.Count; i += 3)
        {
            var n = Vector3.Cross(at[tris[i + 1]] - at[tris[i]], at[tris[i + 2]] - at[tris[i]]);
            with += n.Length() * MathF.Sign(Vector3.Dot(n, m.Normal[tris[i]] + m.Normal[tris[i + 1]] + m.Normal[tris[i + 2]])); area += n.Length();
        }
        if (area > 0 && with < -0.5f * area)
        {
            Warnings.Add($"{p.LogicalParent.Name ?? "mesh " + mesh}: triangles were inside out against their normals; turned");
            for (int i = 0; i < m.Tris.Length; i += 3) (m.Tris[i + 1], m.Tris[i + 2]) = (m.Tris[i + 2], m.Tris[i + 1]);
        }
        if (skin != null && Of("JOINTS_0", a => a.AsVector4Array()) is { } joints && Of("WEIGHTS_0", a => a.AsVector4Array()) is { } weights)
        {
            var to = skin.Joints.Select(j => (uint)_bones[j.Name ?? $"bone{j.LogicalIndex}"]).ToArray();
            m.Skin = new uint[at.Length * 2];
            for (int i = 0; i < at.Length; i++)
            {
                // four bytes that add up to 255
                var w = weights[i];
                float sum = w.X + w.Y + w.Z + w.W;
                if (sum <= 0) { m.Skin[i * 2] = to[Math.Clamp((int)joints[i].X, 0, to.Length - 1)]; m.Skin[i * 2 + 1] = 255; continue; }
                int left = 255, strongest = 0;
                Span<int> q = stackalloc int[4];
                for (int b = 0; b < 4; b++) { q[b] = (int)MathF.Round(w[b] / sum * 255); left -= q[b]; if (w[b] > w[strongest]) strongest = b; }
                q[strongest] += left;
                for (int b = 0; b < 4; b++) if (q[b] > 0) { m.Skin[i * 2] |= to[Math.Clamp((int)joints[i][b], 0, to.Length - 1)] << 8 * b; m.Skin[i * 2 + 1] |= (uint)q[b] << 8 * b; }
            }
            var names = (p.LogicalParent.Extras as JsonObject)?["targetNames"] as JsonArray;
            for (int k = 0; k < p.MorphTargetsCount; k++)
            {
                string name = names != null && k < names.Count ? names[k]!.ToString() : $"key{k}";
                var key = p.GetMorphTargetAccessors(k);
                var move = key.TryGetValue("POSITION", out var a) ? a.AsVector3Array().Select(Ours).ToArray() : new Vector3[at.Length];
                var turn = key.TryGetValue("NORMAL", out var n) ? n.AsVector3Array().Select(Ours).ToArray() : null;
                m.Fits[name] = ([.. at.Select((v, i) => v + move[i])], [.. m.Normal.Select((v, i) => turn == null ? v : Shapes.Unit(v + turn[i]))]);
                Fits.Add(name);
            }
        }
        else if (skin != null) Warnings.Add($"{p.LogicalParent.Name}: has a skeleton but no joints or weights");
        return _read[(mesh, index)] = Shapes.Clean(m);
    }

    void ReadClips()
    {
        if (Bones.Count == 0) return;
        var nodes = Bones.Select(b => Root.LogicalNodes.First(n => (n.Name ?? $"bone{n.LogicalIndex}") == b.Name)).ToArray();
        int first = 0;
        foreach (var a in Root.LogicalAnimations)
        {
            int frames = Math.Max((int)MathF.Round(a.Duration * ClipRate) + 1, 1);
            string name = a.Name ?? $"clip{a.LogicalIndex}";
            var places = new Matrix4x4[frames * nodes.Length];
            var world = new Matrix4x4[nodes.Length];
            Parallel.For(0, frames, f =>
            {
                float time = Math.Min(f / (float)ClipRate, a.Duration);
                for (int b = 0; b < nodes.Length; b++)
                {
                    // from the bone's own parent bone, even when plain nodes lie between
                    var m = nodes[b].GetLocalTransform(a, time).Matrix;
                    int parent = Bones[b].Parent;
                    for (var up = nodes[b].VisualParent; up != null && (parent < 0 || up != nodes[parent]); up = up.VisualParent) m *= up.GetLocalTransform(a, time).Matrix;
                    places[f * nodes.Length + b] = Ours(m);
                }
            });
            var extras = a.Extras as JsonObject;
            bool loop = extras?["loop"] is JsonValue l && l.TryGetValue(out bool on) ? on : new[] { "idle", "walk", "run", "sprint" }.Any(w => name.StartsWith(w, StringComparison.OrdinalIgnoreCase));
            var events = (extras?["events"] as JsonArray)?.OfType<JsonObject>().Select(e => new EventNote((float)(e["at"]?.GetValue<double>() ?? 0), e["name"]?.ToString() ?? "")).OrderBy(e => e.At).ToArray() ?? [];
            float metres = extras?["metres"] is JsonValue far && far.TryGetValue(out double covered) ? (float)covered : 0f;
            Clips.Add((new(name, first, frames, loop, events, metres), places));
            first += frames;
        }
    }

    // ---- materials

    static readonly HashSet<string> Kinds = ["stone", "metal", "wood", "cloth", "leather", "skin", "hair", "glass", "foliage", "felt", "ground", "water", "gem", "plain"];

    /// <summary>What the materials say; pictures go to <paramref name="pictures"/>.</summary>
    public MaterialNote[] Materials(Pictures pictures, string folder)
    {
        string? Picture(GltfMaterial m, string channel, Use use, byte cut = 0)
        {
            var image = m.FindChannel(channel)?.Texture?.PrimaryImage;
            return image == null || image.Content.IsEmpty ? null : pictures.Add(image.Content.Content, use, cut);
        }
        string? File(string? name, Use use)
        {
            if (name == null) return null;
            string path = Path.GetFullPath(Path.Combine(folder, name));
            if (!path.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar) || !System.IO.File.Exists(path)) { Warnings.Add($"Picture {name} isn't beside the model"); return null; }
            return pictures.Add(System.IO.File.ReadAllBytes(path), use);
        }
        MaterialNote Note(GltfMaterial m)
        {
            var extras = m.Extras as JsonObject;
            string kind = Text(extras, "kind") ?? "plain";
            if (!Kinds.Contains(kind)) { Warnings.Add($"Material {m.Name}: unknown kind {kind}, drawn as plain"); kind = "plain"; }
            Vector4 colour = Vector4.One; float rough = 1, metal = 0;
            if (m.FindChannel("BaseColor") is { } c) colour = c.Color;
            if (m.FindChannel("MetallicRoughness") is { } r)
                foreach (var x in r.Parameters) { if (x.Name == "MetallicFactor") metal = Convert.ToSingle(x.Value); if (x.Name == "RoughnessFactor") rough = Convert.ToSingle(x.Value); }
            Vector3 glow = Vector3.Zero;
            if (m.FindChannel("Emissive") is { } e)
            {
                float strength = 1;
                foreach (var x in e.Parameters) { if (x.Name == "RGB") glow = (Vector3)x.Value; if (x.Name == "EmissiveStrength") strength = Convert.ToSingle(x.Value); }
                glow *= strength;
            }
            return new()
            {
                Name = m.Name ?? "", Kind = kind, Colour = [colour.X, colour.Y, colour.Z, colour.W], Rough = rough, Metal = metal, Glow = Numbers(glow),
                ColourMap = Picture(m, "BaseColor", Use.Colour, m.Alpha == AlphaMode.MASK ? (byte)Math.Clamp(m.AlphaCutoff * 255, 1, 255) : (byte)0), PackedMap = Picture(m, "MetallicRoughness", Use.Numbers), FacingMap = Picture(m, "Normal", Use.Facing), GlowMap = Picture(m, "Emissive", Use.Colour),
                Dye = File(Text(extras, "dye"), Use.Numbers), Light = File(Text(extras, "light"), Use.Numbers), Masks = [.. Texts(extras, "masks").Select(f => File(f, Use.Numbers)).OfType<string>()],
                Surface = Text(extras, "surface"), Numbers = (extras?["numbers"] as JsonArray)?.Select(x => (float)x!.GetValue<double>()).Take(8).ToArray() ?? [],
                Look = Text(extras, "look"), Role = (int)Number(extras, "role", 0),
                BothSides = m.DoubleSided, CutOut = m.Alpha == AlphaMode.MASK ? m.AlphaCutoff : 0, SeeThrough = m.Alpha == AlphaMode.BLEND,
            };
        }
        var notes = Root.LogicalMaterials.Select(Note).ToList();
        if (Pieces.Any(p => p.Material < 0))
        {
            notes.Add(new() { Name = "none", Rough = 0.8f });
            foreach (var p in Pieces) if (p.Material < 0) p.Material = notes.Count - 1;
            Warnings.Add("Some parts have no material; drawn white");
        }
        return [.. notes.Select(n =>
        {
            float[] a = n.ColourMap == null ? [1, 1, 1] : pictures.Wait(n.ColourMap).Average;
            foreach (string? other in new[] { n.PackedMap, n.FacingMap, n.GlowMap, n.Dye, n.Light }.Concat(n.Masks)) if (other != null) pictures.Wait(other);
            return n with { Average = [a[0] * n.Colour[0], a[1] * n.Colour[1], a[2] * n.Colour[2]] };
        })];
    }
}
