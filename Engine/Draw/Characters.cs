using System.Numerics;

namespace Sapien.Engine;

/// <summary>
/// The armoured characters (char.bytes and poses.bytes, as NaveBuilder reads them): clips played and blended on the processor each
/// frame, as Unity's PosePlayer does, then sent to the card as rows of bones.
/// </summary>
sealed class Characters
{
    public struct Clip { public string Name; public int First, Frames; public float Fps; public bool Loop; }

    /// <summary>One character: where it stands, and one clip fading into another.</summary>
    public struct Body { public Pose At; public int Clip, From; public float Time, FromTime, Fade; public bool Hidden, OnlyShadow; }

    public readonly Clip[] Clips;
    public readonly Body[] Bodies;
    readonly Scene _scene;
    readonly Vector3[] _rest, _at;
    readonly Quaternion[] _turn;
    readonly bool _onCard;
    readonly int _bones, _firstBone, _firstObject, _firstGroup, _parts;
    readonly float _radius;
    readonly float[] _reach;

    public int this[string name] => Array.FindIndex(Clips, c => c.Name == name);

    /// <param name="folder">char_bone_new_one: one mesh a character; char_bone_new: ten pieces.</param>
    /// <param name="light">With the coarser bodies of tools/small_bodies.py, for people far away and for shadows.</param>
    /// <param name="tone">A material for all of one body in place of its own, or Scene.None for its own.</param>
    public Characters(Scene scene, string folder, int count, bool onCard = false, bool light = false, Func<int, uint>? tone = null)
    {
        (_scene, _onCard) = (scene, onCard);
        string set = Path.GetFileName(folder);
        using var r = new BinaryReader(File.OpenRead($"{folder}/char.bytes"));
        if (new string(r.ReadChars(4)) != "SCHR") throw new InvalidDataException("Not a character: " + folder);
        _rest = new Vector3[r.ReadInt32()];
        for (int i = 0; i < _rest.Length; i++) { Scene.Text(r); _rest[i] = Scene.V3(r); }
        _bones = _rest.Length;
        _reach = new float[_bones];       // how far from each bone its skin goes
        var parts = new List<(Shape shape, uint material)[]>();
        using var more = light ? new BinaryReader(File.OpenRead($"{folder}/more_levels.bytes")) : null;
        if (more != null && (new string(more.ReadChars(4)) != "SMOR" || more.ReadInt32() != 1)) throw new InvalidDataException("Not levels for one mesh: " + folder);
        for (int k = r.ReadInt32(); k > 0; k--)
        {
            string name = Scene.Text(r);
            var levels = new List<Shape>();
            void Skin(BinaryReader r, Raw m)
            {
                var skin = new (uint, uint)[m.At.Length];
                for (int i = 0; i < m.At.Length; i++)
                {
                    uint bones = r.ReadUInt32();
                    Vector4 w = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int b = 0; b < 4; b++) if (w[b] > 0) { uint bone = bones >> 8 * b & 255; _reach[bone] = MathF.Max(_reach[bone], (m.At[i] - _rest[bone]).Length()); }
                    skin[i] = (bones, Weights(w));
                }
                var made = scene.Hung(m, skin);
                levels.Add(made);
                var clusters = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(scene.ClusterList).Slice((int)made.Clusters, (int)made.ClusterCount);
                if (Environment.GetEnvironmentVariable("SIZES") != null) { int many = 0, one = 0; foreach (var k in clusters) { if (k.Pad == Scene.None) many++; else if (k.Pad >> 8 == 0xffffff) one++; } Console.WriteLine($"{m.Tris.Length / 3} triangles, {clusters.Length} clusters: {one} on one bone, {many} on more than four"); }
            }
            for (int l = r.ReadInt32(); l > 0; l--) Skin(r, Scene.ReadMesh(r));
            int own = levels.Count;
            if (more != null) for (int l = more.ReadInt32(); l > 0; l--) { more.ReadSingle(); Skin(more, Scene.ReadMesh(more, true)); }
            bool masks = File.Exists($"{scene.MapFolder}/{set}/{name}_m.bc7");
            uint mapped = scene.Material(Scene.Clothed, Vector4.One, scene.Map($"{set}/{name}_c", true), scene.Map($"{set}/{name}_n", false), 0.15f, masks ? scene.Map($"{set}/{name}_m", false) : Scene.None), painted = more == null ? 0 : scene.Material(Scene.Painted, Vector4.One, Scene.None, Scene.None, 0, Scene.None);
            parts.Add(levels.Select((shape, l) => (shape, l < own ? mapped : painted)).ToArray());
        }

        using var p = new BinaryReader(File.OpenRead($"{folder}/poses.bytes"));
        if (new string(p.ReadChars(4)) != "SPOS" || p.ReadInt32() != _bones) throw new InvalidDataException("Poses do not fit: " + folder);
        Clips = new Clip[p.ReadInt32()];
        int total = p.ReadInt32();
        _at = new Vector3[total * _bones];
        _turn = new Quaternion[total * _bones];
        for (int c = 0, first = 0; c < Clips.Length; c++)
        {
            var k = new Clip { Name = Scene.Text(p), Frames = p.ReadInt32(), Fps = p.ReadInt32(), Loop = p.ReadInt32() != 0, First = first };
            for (int i = first * _bones; i < (first + k.Frames) * _bones; i++)
            {
                _at[i] = Scene.V3(p);
                _turn[i] = new(p.ReadSingle(), p.ReadSingle(), p.ReadSingle(), p.ReadSingle());
                if (_reach[i % _bones] > 0) _radius = MathF.Max(_radius, (_at[i] - Vector3.UnitY).Length() + _reach[i % _bones]);
            }
            first += k.Frames;
            Clips[c] = k;
        }

        Bodies = new Body[count];
        _parts = parts.Sum(x => x.Length);
        _firstBone = scene.Bones.Length; _firstObject = scene.Objects.Count; _firstGroup = scene.Groups.Count;
        Array.Resize(ref scene.Bones, _firstBone + count * _bones);
        if (onCard)
        {
            var frames = new float[_at.Length * 7];
            for (int i = 0; i < _at.Length; i++) { _at[i].CopyTo(frames, i * 7); (frames[i * 7 + 3], frames[i * 7 + 4], frames[i * 7 + 5], frames[i * 7 + 6]) = (_turn[i].X, _turn[i].Y, _turn[i].Z, _turn[i].W); }
            scene.Poses = new(frames, _rest);
            scene.Moving = new Moving[count];
            (scene.FirstBody, scene.FirstBodyGroup, scene.BodyObjects, scene.FullBodies, scene.PlainObjects) = (_firstObject, _firstGroup, _parts, 0xffff, _parts);
        }
        for (int c = 0; c < count; c++)
        {
            Bodies[c].At = Pose.Still;
            scene.Groups.Add(more == null ? new() { Size = 2.6f, Cuts = new(0.35f, 0.12f, 0.01f, float.MaxValue) }
                // where each is off by about a pixel: the finest up to 5 m, the next up to 11, the painted ones from 22 (a little later, as they have no pictures), 38, 62 and 127 m on; in the sun's maps one that is as true as a texel
                : new() { Size = 2.6f, Cuts = new(0.735f, 0.37f, 0.195f, 0.115f), More = new(0.071f, 0.035f, 0.002f, float.MaxValue), InSun0 = 3, InSun1 = 5 });
            uint own = tone?.Invoke(c) ?? Scene.None;
            foreach (var levels in parts)
                for (int l = 0; l < levels.Length; l++) scene.Place(levels[l].shape, own == Scene.None ? levels[l].material : own, Pose.Still, (uint)scene.Groups.Count - 1, 1u << l, 0, (uint)(_firstBone + c * _bones));
        }
    }

    /// <summary>Four weights as bytes that add up to 255.</summary>
    public static uint Weights(Vector4 w)
    {
        float sum = w.X + w.Y + w.Z + w.W;
        int most = 0, left = 255;
        for (int b = 1; b < 4; b++) if (w[b] > w[most]) most = b;
        uint packed = 0;
        for (int b = 0; b < 4; b++)
        {
            if (b == most) continue;
            int part = (int)MathF.Round(w[b] / sum * 255);
            packed |= (uint)part << 8 * b;
            left -= part;
        }
        return packed | (uint)left << 8 * most;
    }

    /// <summary>The crowd as NaveTrial stands it: one near the camera, then rows of five, each at its own moment.</summary>
    public void Crowd(float time)
    {
        string[] order = ["run", "sword", "idle", "walk", "sprint", "jump"];
        for (int c = 0; c < Bodies.Length; c++)
        {
            int clip = this[order[c % 6]];
            float t = time + c * 0.37f, length = (Clips[clip].Frames - 1) / Clips[clip].Fps;
            if (!Clips[clip].Loop) t -= MathF.Floor(t / length) * length;
            Bodies[c] = new() { At = Pose.Yaw(c == 0 ? 0 : 40 * c, new((c % 5 - 2) * 1.9f + (c == 0 ? 3.8f : 0), 0, 12 + c / 5 * 5.5f)), Clip = clip, From = -1, Time = t };
        }
    }

    /// <summary>the street crowd's players; order: this set's number for each of <see cref="StreetCrowd.Clips"/>.</summary>
    public void Follow(StreetCrowd fight, int[] order)
    {
        for (int c = 0; c < Bodies.Length; c++)
        {
            ref var f = ref fight.Fighters[c];
            Bodies[c] = new() { At = Pose.Yaw(f.Yaw, new(f.X, f.Y, f.Z)), Clip = order[f.Clip], Time = f.Time, From = f.From < 0 ? -1 : order[f.From], FromTime = f.FromTime, Fade = f.Fade };
        }
    }

    /// <summary>Where a bone is in the world since the last <see cref="Update"/>, turned as the model stood at rest.</summary>
    public Pose Bone(int body, int bone)
    {
        var r = _onCard ? Row(in Bodies[body], bone) : _scene.Bones[_firstBone + body * _bones + bone];
        var at = new Vector4(_rest[bone], 1);
        return Bodies[body].At.Then(new(new(r.X.X, r.Y.X, r.Z.X), new(r.X.Y, r.Y.Y, r.Z.Y), new(r.X.Z, r.Y.Z, r.Z.Z), new(Vector4.Dot(r.X, at), Vector4.Dot(r.Y, at), Vector4.Dot(r.Z, at))));
    }

    (int a, int b, float t) Moment(in Clip k, float time)
    {
        float f = time * k.Fps, whole = k.Loop ? k.Frames : k.Frames - 1;
        f = k.Loop ? f - MathF.Floor(f / whole) * whole : Math.Clamp(f, 0, whole);
        int a = Math.Min((int)f, k.Frames - 1), b = k.Loop ? (a + 1) % k.Frames : Math.Min(a + 1, k.Frames - 1);
        return ((k.First + a) * _bones, (k.First + b) * _bones, f - a);
    }

    /// <summary>Writes every character's place, bounds and bones into the scene's lists.</summary>
    public void Update()
    {
        var bounds = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.BoundsList);
        var objects = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.Objects);
        var groups = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.Groups);
        for (int c = 0; c < Bodies.Length; c++)
        {
            ref var body = ref Bodies[c];
            var rows = Scene.Rows(body.At);
            var centre = body.At.Move(Vector3.UnitY);
            if (_onCard)
            {
                // bodies.comp and poses.comp do the rest
                ref var m = ref _scene.Moving[c];
                (m.X, m.Y, m.Z, m.Sphere, m.Flags) = (rows.X, rows.Y, rows.Z, new(centre, body.Hidden ? -1e9f : _radius), body.OnlyShadow ? Scene.OnlyShadow : 0);
                m.Bones = (uint)(_firstBone + c * _bones);     // hidden ones too: the card poses everybody, and without a place of their own they would write over body 0
                if (body.Hidden) continue;
                var n = Moment(Clips[body.Clip], body.Time);
                bool mix = body.From >= 0 && body.Fade < 1;
                var was = mix ? Moment(Clips[body.From], body.FromTime) : default;
                (m.A, m.B, m.T, m.C, m.D, m.U, m.Fade) = ((uint)n.a, (uint)n.b, n.t, (uint)was.a, (uint)was.b, was.t, mix ? body.Fade : 1);
                continue;
            }
            groups[_firstGroup + c].Centre = centre;
            for (int i = _firstObject + c * _parts; i < _firstObject + (c + 1) * _parts; i++)
            {
                ref var o = ref objects[i];
                (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z);
                o.Flags = o.Flags & Scene.Holes | (body.OnlyShadow ? Scene.OnlyShadow : 0);
                bounds[i].Sphere = new(centre, body.Hidden ? -1e9f : _radius);
            }
            if (body.Hidden) continue;
            for (int b = 0; b < _bones; b++) _scene.Bones[_firstBone + c * _bones + b] = Row(in body, b);
        }
    }

    /// <summary>One bone of a body at the moment of its clips.</summary>
    Row3 Row(in Body body, int b)
    {
        var now = Moment(Clips[body.Clip], body.Time);
        var at = Vector3.Lerp(_at[now.a + b], _at[now.b + b], now.t);
        var q = Quaternion.Slerp(_turn[now.a + b], _turn[now.b + b], now.t);
        if (body.From >= 0 && body.Fade < 1)
        {
            var old = Moment(Clips[body.From], body.FromTime);
            at = Vector3.Lerp(Vector3.Lerp(_at[old.a + b], _at[old.b + b], old.t), at, body.Fade);
            q = Quaternion.Slerp(Quaternion.Slerp(_turn[old.a + b], _turn[old.b + b], old.t), q, body.Fade);
        }
        return Scene.Rows(Pose.Turned(q, at) with { At = at - Pose.Turned(q, at).Turn(_rest[b]) });
    }
}

sealed partial class Scene
{
    /// <summary>Adds a mesh that hangs on bones (four a corner and their weights, as bytes). Everything with bones comes before anything without that moves.</summary>
    public Shape Hung(Raw m, ReadOnlySpan<(uint bones, uint weights)> skin)
    {
        int first = Skins.Count, corner = Vertices.Count;
        if (first != 2 * (corner - Skinned)) throw new InvalidOperationException("What hangs on bones comes before everything else that moves");
        foreach (var (bones, weights) in skin) { Skins.Add(bones); Skins.Add(weights); }
        var made = Add(m);
        foreach (ref var k in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ClusterList).Slice((int)made.Clusters, (int)made.ClusterCount))
        {
            var used = new SortedSet<uint>();
            for (uint v = 0; v < (k.Counts & 255); v++)
            {
                int at = first + 2 * ((int)ClusterVertices[(int)(k.Vertices + v)] - corner);
                for (int b = 0; b < 32; b += 8) if ((Skins[at + 1] >> b & 255) != 0) used.Add(Skins[at] >> b & 255);
            }
            k.Pad = None;         // "bones" in common.glsl
            if (used.Count <= 4) { int b = 0; foreach (uint j in used) { k.Pad = k.Pad & ~(255u << b) | j << b; b += 8; } }
        }
        return made;
    }
}
