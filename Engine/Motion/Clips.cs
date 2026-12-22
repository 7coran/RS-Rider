using System.Numerics;
using System.Text;

namespace Sapien.Motion;

/// <summary>
/// The clips everybody shares. A bone is kept as its turn away from the resting stance around the character's own axes, so it doesn't
/// matter which way a body's bones point; the hips also carry how far they are from their resting place, in metres. Read only after loading.
/// </summary>
public sealed class Clips
{
    public sealed class Clip
    {
        public required string Name;
        public int Frames, Number;
        public float Fps;
        /// <summary>Metres the ground goes by in one loop of a walking clip; 0 for everything else.</summary>
        public float Stride;
        public bool Loop;
        public required Vector3[] Hips;
        /// <summary>frame * <see cref="Bone.Count"/> + bone</summary>
        public required Quaternion[] Turns;
        public float Length => (Loop ? Frames : Frames - 1) / Fps;

        /// <summary>Share of a loop with no foot on the ground, and each such flight: start and length, in loops.</summary>
        public float Airborne { get; private set; }
        Vector2[] _flights = [];

        /// <summary>How far through a flight the loop is at <paramref name="phase"/> (0 to 1), or -1 with a foot on the ground.</summary>
        public float InFlight(float phase, out float share)
        {
            foreach (var f in _flights)
            {
                float t = Maths.Wrap(phase - f.X);
                if (t >= f.Y) continue;
                share = f.Y;
                return t / f.Y;
            }
            share = 0f;
            return -1f;
        }

        internal void Measure()
        {
            const float near = 0.02f;
            var low = new float[Frames];
            var at = new Vector3[Bone.Count];
            for (int k = 0; k < Frames; k++)
            {
                at[0] = Bone.Human[0] + Hips[k];
                low[k] = float.MaxValue;
                for (int i = 1; i < Bone.Count; i++)
                {
                    int p = Bone.Parent[i];
                    at[i] = at[p] + Maths.Turn(Turns[k * Bone.Count + p], Bone.Human[i] - Bone.Human[p]);
                    if (i is Bone.FootL or Bone.ToeL or Bone.FootR or Bone.ToeR) low[k] = MathF.Min(low[k], at[i].Y - Bone.Human[i].Y);
                }
            }
            float floor = low.Min();
            var flights = new List<Vector2>();
            for (int k = 0; k < Frames; k++)
            {
                if (low[k] - floor <= near || low[(k + Frames - 1) % Frames] - floor > near) continue;
                int long_ = 1;
                while (long_ < Frames && low[(k + long_) % Frames] - floor > near) long_++;
                flights.Add(new((float)k / Frames, (float)long_ / Frames));
                Airborne += (float)long_ / Frames;
            }
            _flights = [.. flights];
        }
    }

    readonly Dictionary<string, Clip> _byName = [];
    public readonly List<Clip> All = [];

    public Clip this[string name] => _byName.TryGetValue(name, out var c) ? c : throw new KeyNotFoundException("No clip named " + name);

    public void Add(Clip clip)
    {
        clip.Number = All.Count;
        if (clip.Stride > 0f) clip.Measure();
        All.Add(clip);
        _byName.Add(clip.Name, clip);
    }

    /// <summary>Reads the file of Blender/felknight/bake.py, whose people look along -z.</summary>
    public static Clips Read(byte[] file)
    {
        using var r = new BinaryReader(new MemoryStream(file));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "SCLP") throw new InvalidDataException("Not a clip file");
        string Name() => Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
        var order = new int[r.ReadInt32()];
        for (int i = 0; i < order.Length; i++) order[i] = Array.IndexOf(Bone.Names, Name());
        if (order.Length != Bone.Count || order.Contains(-1)) throw new InvalidDataException("These clips are for other bones");
        var set = new Clips();
        for (int c = r.ReadInt32(); c > 0; c--)
        {
            string name = Name();
            int frames = r.ReadInt32();
            var clip = new Clip { Name = name, Frames = frames, Fps = r.ReadInt32(), Stride = r.ReadSingle(), Loop = r.ReadByte() != 0, Hips = new Vector3[frames], Turns = new Quaternion[frames * Bone.Count] };
            for (int k = 0; k < frames; k++) clip.Hips[k] = new(-r.ReadSingle(), r.ReadSingle(), -r.ReadSingle());
            for (int k = 0; k < frames; k++)
                foreach (int b in order) clip.Turns[k * Bone.Count + b] = new(-r.ReadSingle(), r.ReadSingle(), -r.ReadSingle(), r.ReadSingle());
            // neighbours on the same side of zero, so that mixing them needs no check
            for (int i = Bone.Count; i < clip.Turns.Length; i++) if (Quaternion.Dot(clip.Turns[i], clip.Turns[i - Bone.Count]) < 0f) clip.Turns[i] = -clip.Turns[i];
            set.Add(clip);
        }
        return set;
    }

    /// <summary>
    /// Mixes a clip at <paramref name="frame"/> (with a fraction) into a pose: <paramref name="body"/> is the upper body's share of the
    /// new clip, <paramref name="legs"/> that of the hips and legs.
    /// </summary>
    public static void Mix(Clip c, float frame, float body, float legs, Span<Quaternion> turns, ref Vector3 hips)
    {
        if (body <= 0f && legs <= 0f) return;
        frame = c.Loop ? Maths.Wrap(frame / c.Frames) * c.Frames : Math.Clamp(frame, 0f, c.Frames - 1);
        int a = Math.Min((int)frame, c.Frames - 1), b = c.Loop ? (a + 1) % c.Frames : Math.Min(a + 1, c.Frames - 1);
        float f = frame - a;
        var from = c.Turns.AsSpan(a * Bone.Count, Bone.Count);
        var to = c.Turns.AsSpan(b * Bone.Count, Bone.Count);
        for (int i = 0; i < Bone.Count; i++)
        {
            float w = Bone.IsLeg(i) ? legs : body;
            if (w <= 0f) continue;
            var q = Maths.Mix(from[i], to[i], f);
            turns[i] = w >= 1f ? q : Maths.Mix(turns[i], q, w);
        }
        hips = Maths.Lerp(hips, Vector3.Lerp(c.Hips[a], c.Hips[b], f), legs);
    }
}
