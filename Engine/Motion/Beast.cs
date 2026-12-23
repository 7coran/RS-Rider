using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Animals: any skeleton with clips of its own, played as they are. The card poses them the way it poses people far off (people.comp), so one costs the
/// processor next to nothing. Clips are known by name: stand and the gaits (walk, trot, run, gallop)
/// are chosen by the speed, everything else (eat, lie, fright) is asked for. Before lie comes lie_down and after it get_up, where there are such clips.
/// </summary>
public sealed class Beast
{
    /// <summary>One clip as it was made: each bone's place and turn from its parent, 30 frames a second. Metres: ground covered by one loop of steps.</summary>
    public readonly record struct Made(string Name, bool Loops, float Metres, (Vector3 At, Quaternion Turn)[] Locals);

    struct Clip { public string Name; public int First, Steps; public float Seconds, Metres; public bool Loops; }

    public const float Fps = 30f;
    public readonly string Name;
    public readonly string[] Bones;
    /// <summary>The frames as <see cref="FarMoves.Frames"/> has them: the first bone's way from rest, then a turn for each bone.</summary>
    public readonly Vector4[] Frames;
    public int Stride => Bones.Length + 1;
    /// <summary>Everything lies within Radius of the point Middle above the ground.</summary>
    public readonly float Middle, Radius;

    readonly int[] _parent;
    readonly Vector3[] _joints;
    readonly Clip[] _clips;
    readonly int _stand, _lie, _down, _up;
    /// <summary>From slow to fast.</summary>
    readonly int[] _gaits;

    /// <param name="parents">-1 only for the first; a parent stands before its children.</param>
    /// <param name="rest">Each bone's joint and turn in the model at rest.</param>
    public Beast(string name, string[] bones, int[] parents, (Vector3 At, Quaternion Turn)[] rest, IReadOnlyList<Made> clips, float height, float length)
    {
        (Name, Bones, _parent, _joints) = (name, bones, parents, [.. rest.Select(r => r.At)]);
        for (int b = 0; b < bones.Length; b++)
            if (b == 0 ? parents[b] >= 0 : parents[b] < 0 || parents[b] >= b) throw new InvalidDataException($"{name}: every bone but the first hangs from one before it; {bones[b]} doesn't");
        if (clips.Count == 0) throw new InvalidDataException($"{name} has no clips");
        (Middle, Radius) = (height / 2f, new Vector2(height, length).Length() * 0.65f);

        var frames = new List<Vector4>();
        _clips = new Clip[clips.Count];
        Span<Quaternion> turns = stackalloc Quaternion[bones.Length];
        for (int c = 0; c < clips.Count; c++)
        {
            var made = clips[c];
            int count = made.Locals.Length / bones.Length;
            // a loop's last frame is its first again
            int steps = Math.Max(count - 1, 1);
            _clips[c] = new() { Name = made.Name, First = frames.Count / Stride, Steps = steps, Seconds = steps / Fps, Metres = made.Metres, Loops = made.Loops };
            for (int f = 0; f <= steps; f++)
            {
                var locals = made.Locals.AsSpan(Math.Min(f, count - 1) * bones.Length, bones.Length);
                frames.Add(new(locals[0].At - rest[0].At, 0f));
                for (int b = 0; b < bones.Length; b++)
                {
                    turns[b] = b == 0 ? locals[b].Turn : turns[parents[b]] * locals[b].Turn;
                    var q = Quaternion.Normalize(turns[b] * Quaternion.Conjugate(rest[b].Turn));
                    frames.Add(new(q.X, q.Y, q.Z, q.W));
                }
            }
        }
        Frames = [.. frames];
        _stand = Math.Max(Find("stand"), 0);
        (_lie, _down, _up) = (Find("lie"), Find("lie_down"), Find("get_up"));
        _gaits = [.. new[] { "walk", "trot", "run", "gallop" }.Select(Find).Where(c => c >= 0).OrderBy(c => Pace(_clips[c]))];
    }

    /// <summary>The number to ask for a clip by, or -1.</summary>
    public int Find(string clip) => Array.FindIndex(_clips, c => c.Name.Equals(clip, StringComparison.OrdinalIgnoreCase));
    public float Seconds(int clip) => _clips[clip].Seconds;

    /// <summary>What one animal does this frame. Speed: over the ground, metres a second. Doing: a clip of <see cref="Find"/> while it stands, -1 for none.</summary>
    public struct State { public Vector3 At; public float Yaw, Speed; public int Doing; }

    /// <summary>What it remembers: the clip it is in, the one fading out, and how far through each is, 0 to 1.</summary>
    public struct Memory { public int Now, Before; public float Time, TimeBefore, Fade; public bool Started; }

    const float Blend = 0.25f;

    /// <param name="size">Next to the animal as it was made: a small one takes more steps.</param>
    /// <param name="odd">Any number of its own, 0 to 1, so that a flock doesn't move as one.</param>
    public FarMoves.Moment Step(ref Memory m, in State s, float size, float odd, float dt)
    {
        int clip = Pick(m, s, size);
        if (!m.Started) m = new() { Started = true, Now = clip, Before = clip, Fade = 1f, Time = _clips[clip].Loops ? odd : 0f };
        if (clip != m.Now)
        {
            bool steps = Steps(clip) && Steps(m.Now);
            (m.Before, m.TimeBefore, m.Now, m.Fade) = (m.Now, m.Time, clip, 0f);
            m.Time = steps ? m.Time : clip == _stand ? odd : 0f;
        }
        m.Fade = MathF.Min(1f, m.Fade + dt / Blend);
        Advance(ref m.Time, _clips[m.Now], s.Speed / size, dt * (_clips[m.Now].Loops ? 0.94f + 0.12f * odd : 1f), dt);
        if (m.Fade < 1f) Advance(ref m.TimeBefore, _clips[m.Before], s.Speed / size, dt, dt);
        var to = new FarMoves.Moment { Fade = Smooth(m.Fade) };
        (to.A, to.B, to.T) = At(_clips[m.Now], m.Time);
        (to.C, to.D, to.U) = At(_clips[m.Before], m.TimeBefore);
        return to;
    }

    bool Steps(int clip) => Array.IndexOf(_gaits, clip) >= 0;

    int Pick(in Memory m, in State s, float size)
    {
        if (s.Speed < 0.05f || _gaits.Length == 0)
        {
            int want = s.Doing >= 0 && s.Doing < _clips.Length ? s.Doing : _stand;
            if (!m.Started) return want;
            if (want == _lie && _down >= 0 && m.Now != _lie) return m.Now == _down && m.Time >= 1f ? _lie : _down;
            if (want != _lie && _up >= 0 && (m.Now == _lie || m.Now == _down || m.Now == _up && m.Time < 1f)) return _up;
            return want;
        }
        // from one to the next between the speeds both were made for, and a little further down before it falls back
        int gait = 0;
        for (int i = 1; i < _gaits.Length; i++)
        {
            float change = MathF.Sqrt(Pace(_clips[_gaits[i - 1]]) * Pace(_clips[_gaits[i]])) * size;
            if (s.Speed > change * (Array.IndexOf(_gaits, m.Now) >= i ? 0.9f : 1.1f)) gait = i;
        }
        return _gaits[gait];
    }

    static float Pace(in Clip c) => c.Metres > 0f ? c.Metres / c.Seconds : 1f;

    static void Advance(ref float time, in Clip c, float speed, float own, float dt)
    {
        // planted feet stay where they are at any speed
        time += c.Metres > 0f ? speed * dt / c.Metres : own / c.Seconds;
        time = c.Loops ? Wrap(time) : MathF.Min(time, 1f);
    }

    static (int, int, float) At(in Clip c, float time)
    {
        float f = Math.Clamp(time, 0f, 1f) * c.Steps;
        int whole = Math.Min((int)f, c.Steps - 1);
        return (c.First + whole, c.First + whole + 1, f - whole);
    }

    /// <summary>Its bones for the card, at this size.</summary>
    public void Card(Span<CardBone> to, float size)
    {
        for (int i = 0; i < Bones.Length; i++)
            to[i] = new()
            {
                Offset = (i == 0 ? _joints[0] : _joints[i] - _joints[_parent[i]]) * size, Parent = i == 0 ? BitConverter.SingleToUInt32Bits(size) : (uint)_parent[i],
                X = Vector3.UnitX * size, Y = Vector3.UnitY * size, Z = Vector3.UnitZ * size, Made = _joints[i],
            };
    }
}
