using System.Numerics;
using System.Text.Json;
using Sapien.Motion;
using static System.MathF;

namespace Sapien.Foes;

/// <summary>What there is to know of the giant at one moment. Ticks as the server counts them.</summary>
public struct GiantMoment
{
    /// <summary>The moment shown, with a fraction.</summary>
    public double Now;
    /// <summary>It kneels and its heart is open; it is dead.</summary>
    public bool Open, Dead;
    /// <summary>How often its shell was opened before: 0 to 2.</summary>
    public int Round;
    /// <summary>The next tick a blow lands and where; 0 = none. The tick a wave leaves its feet; 0 = none.</summary>
    public int Slam, Wave;
    public Vector3 SlamAt, Place;
    public float Yaw;
}

/// <summary>
/// The giant of the open events as it is drawn (Blender/foes/giant.py): stones that turn on their joints. Both blows land on the tick the server
/// says; the body turns by lifting its feet; every round its stones stand further apart. Takes no memory while running.
/// </summary>
public sealed class GiantFigure
{
    const float Rad = PI / 180f, Hz = 60f;
    /// <summary>How long a blow and a wave are seen coming (Server/Net/Giant.cs), in seconds, and how long arm and foot take to come down.</summary>
    const float SlamWarning = 1.2f, WaveWarning = 1.1f, Drop = 0.32f;

    public static readonly string[] Names;
    static readonly int[] s_parent;
    /// <summary>Every bone at rest: x right, y up from the ground, z ahead.</summary>
    public static readonly Vector3[] Rest;
    static readonly Vector3[] s_way;
    static readonly int s_doorL, s_doorR, s_heart, s_front, s_hem, s_back, s_belt;
    public static int Bones => Rest.Length;

    static GiantFigure()
    {
        using var s = typeof(GiantFigure).Assembly.GetManifestResourceStream("giant.json")!;
        using var d = JsonDocument.Parse(s);
        var all = d.RootElement.EnumerateArray().ToArray();
        Names = [.. all.Select(b => b.GetProperty("name").GetString()!)];
        for (int i = 0; i < FoeRig.Bones; i++) if (Names[i] != FoeRig.Names[i]) throw new InvalidDataException("giant.json: its first bones are not everybody's");
        s_parent = [.. all.Select(b => b.GetProperty("parent").GetString() is { } p ? Array.IndexOf(Names, p) : -1)];
        static Vector3 V(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
        Rest = [.. all.Select(b => V(b.GetProperty("at")))];
        s_way = [.. all.Select(b => b.TryGetProperty("way", out var w) ? V(w) : default)];
        int Of(string name) => Array.IndexOf(Names, name);
        (s_doorL, s_doorR, s_heart, s_front, s_hem, s_back, s_belt) = (Of("Door.L"), Of("Door.R"), Of("Heart"), Of("SkirtF"), Of("Hem"), Of("SkirtB"), Of("Belt"));
    }

    /// <summary>Bone places in the body's own axes.</summary>
    public readonly Vector3[] At = new Vector3[Rest.Length];
    public readonly Quaternion[] Turn = new Quaternion[Rest.Length];
    public Vector3 Place { get; private set; }
    public float Yaw { get; private set; }

    // where a foot stands in the world, the way it points and how far its step is (1 = down)
    readonly float[] _foot = new float[2], _from = new float[2], _step = [1f, 1f];
    readonly float[] _tuck = new float[2];
    bool _begun;
    float _clock, _kneel, _doors, _dead, _crack, _side = 1f;
    int _slam, _wave, _feet;

    /// <summary>One pose of the whole: hips (height, ahead), the trunk's bend, the head's nod and both hands (right one, the left is its mirror).</summary>
    struct Hold
    {
        public float High, Ahead, Bend, Nod;
        public Vector3 Hand;
        public static Hold Mix(in Hold a, in Hold b, float k) => new() { High = a.High + (b.High - a.High) * k, Ahead = a.Ahead + (b.Ahead - a.Ahead) * k, Bend = a.Bend + (b.Bend - a.Bend) * k, Nod = a.Nod + (b.Nod - a.Nod) * k, Hand = Vector3.Lerp(a.Hand, b.Hand, k) };
    }
    static readonly Hold Stands = new() { High = 4.02f, Ahead = -0.05f, Bend = 1f, Nod = 8f, Hand = new(2.72f, 3.62f, 0.55f) };
    static readonly Hold Raised = new() { High = 4.05f, Ahead = -0.15f, Bend = -13f, Nod = -12f, Hand = new(0.95f, 9.75f, -0.3f) };
    static readonly Hold Struck = new() { High = 2.75f, Ahead = -0.7f, Bend = 72f, Nod = -20f, Hand = new(0.85f, 0.35f, 2.9f) };
    static readonly Hold Kneels = new() { High = 1.52f, Ahead = -0.1f, Bend = 20f, Nod = 24f, Hand = new(2.75f, 0.85f, 1.5f) };
    static readonly Hold Lies = new() { High = 1.45f, Ahead = -0.6f, Bend = 86f, Nod = -8f, Hand = new(2.9f, 0.55f, 3.9f) };

    /// <summary>The next one shown is another giant.</summary>
    public void Begin() => (_begun, _slam, _wave, _step[0], _step[1]) = (false, 0, 0, 1f, 1f);

    public void Update(in GiantMoment m, float dt)
    {
        dt = Math.Clamp(dt, 0.0001f, 0.1f);
        _clock += dt;
        if (!_begun) { (_begun, Yaw, _foot[0], _foot[1]) = (true, m.Yaw, m.Yaw, m.Yaw); _kneel = m.Open || m.Dead ? 1f : 0f; _doors = _kneel; _crack = m.Round; _dead = m.Dead ? 9f : 0f; }
        Place = m.Place;
        // a blow goes on for a moment after the server has forgotten it
        if (m.Slam != 0 && m.Slam != _slam && (_slam == 0 || m.Now > _slam + 20)) { _slam = m.Slam; _side = Maths.Turn(-m.Yaw, m.SlamAt - m.Place).X < 0f ? -1f : 1f; }
        if (m.Wave != 0) _wave = m.Wave;
        float slam = _slam == 0 ? 9f : (float)(m.Now - _slam) / Hz, wave = _wave == 0 ? 9f : (float)(m.Now - _wave) / Hz;
        if (slam > 2f || slam < -2f) { _slam = 0; slam = 9f; }
        if (wave > 2f || wave < -2f) { _wave = 0; wave = 9f; }

        bool down = m.Open || m.Dead;
        _kneel = Toward(_kneel, down ? 1f : 0f, dt / (down ? 0.95f : 1.5f));
        _doors = Toward(_doors, down && _kneel > 0.8f ? 1f : 0f, dt / (down ? 0.7f : 0.45f));
        _crack = Toward(_crack, m.Round, dt * 1.5f);
        _dead = m.Dead ? _dead + dt : 0f;
        // it drops onto its knees and lands hard, and gets up slowly
        float kneel = down ? _kneel * _kneel : Smooth(_kneel), jolt = down && _kneel >= 1f && _doors < 1f ? Sin(_doors * PI) * 0.12f : 0f;

        Heading(m.Yaw, dt, kneel);

        // ---- the pose
        float breath = Sin(_clock * 1.1f), sway = Sin(_clock * 0.53f);
        var hold = Stands;
        hold.High += 0.03f * breath; hold.Bend += 0.8f * breath; hold.Hand += new Vector3(0.05f * sway, 0.06f * breath, 0.10f * sway);
        float up = Up(slam, SlamWarning), hit = slam < -Drop ? 0f : slam < 0f ? Square((slam + Drop) / Drop) : slam < 0.42f ? 1f : 1f - Smooth((slam - 0.42f) / 1.1f);
        float both = 1f - kneel;      // on its knees it strikes with one hand, and stays down
        float stamp = Up(wave, WaveWarning), stamped = wave < 0f || wave > 0.9f ? 0f : 1f - Smooth(wave / 0.9f);
        if (both > 0f)
        {
            var strike = Hold.Mix(in Raised, in Struck, hit);
            strike.Hand.Z += 2.0f * Sin(PI * hit);       // round the front, not through the chest
            hold = Hold.Mix(in hold, in strike, Math.Max(up, hit));
            hold.High -= 0.28f * stamped; hold.Bend += -7f * stamp + 9f * stamped; hold.Hand += new Vector3(0.55f, 0.9f, -0.1f) * stamp;
        }
        var kneeling = Kneels;
        kneeling.Bend += 1.6f * breath + 5f * jolt * 8f; kneeling.High -= jolt; kneeling.Nod += 3f * sway;
        hold = Hold.Mix(in hold, in kneeling, kneel);
        float fall = _dead <= 0f ? 0f : Math.Clamp((_dead - 0.35f) / 1.25f, 0f, 1f);
        fall *= fall;
        hold = Hold.Mix(in hold, in Lies, fall);

        // ---- the trunk
        float twist = (1f - kneel) * sway * 2.5f + kneel * up * _side * -9f + kneel * hit * _side * 12f;
        At[(int)Bone.Hips] = new(0f, hold.High, hold.Ahead);
        Turn[(int)Bone.Hips] = Pose(0f, hold.Bend * 0.55f, 0f);
        Put(Bone.Spine, Pose(twist * 0.5f, hold.Bend * 0.8f, 0f));
        Put(Bone.Chest, Pose(twist, hold.Bend, 0f));
        Put(Bone.Neck, Pose(twist, hold.Bend + hold.Nod * 0.4f, 0f));
        float look = (1f - kneel) * (1f - Math.Max(up, hit)) * Sin(_clock * 0.37f) * 16f;
        Put(Bone.Head, Pose(twist + look, hold.Bend + hold.Nod, kneel * 4f * sway));

        // ---- arms
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -1f : 1f;
            int s = side == 0 ? (int)Bone.ShoulderL : (int)Bone.ShoulderR, a = s + 1;
            var hand = hold.Hand;
            if (kneel > 0f && x == _side)      // one fist up and down beside it, where the blow comes from
            {
                Vector3 high = new(2.6f, 6.6f, 0.7f), low = new(2.7f, 0.8f, 2.6f);
                hand = Vector3.Lerp(hand, Vector3.Lerp(high, low, hit), Math.Max(up, hit) * kneel * (1f - fall));
            }
            hand.X *= x;
            Vector3 from = At[(int)Bone.Chest] + Vector3.Transform(Rest[a] - Rest[(int)Bone.Chest], Turn[(int)Bone.Chest]);
            float lift = Math.Clamp(Vector3.Dot(Maths.Unit(hand - from, -Vector3.UnitY), Vector3.Transform(Vector3.UnitY, Turn[(int)Bone.Chest])) + 0.15f, 0f, 1f);
            Put(s, Turn[(int)Bone.Chest] * Pose(0f, 0f, -x * 34f * lift));
            At[a] = At[s] + Vector3.Transform(Rest[a] - Rest[s], Turn[s]);
            Limbs.Reach(At, Turn, Rest, a, hand, default, new Vector3(x * (0.55f + 0.5f * hit), 0.1f + 0.5f * hit, -1f + 0.4f * lift), -Vector3.UnitZ);
        }

        // ---- legs
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -1f : 1f, turned = Wrap(_foot[side] - Yaw), t = _step[side];
            int l = side == 0 ? (int)Bone.UpperLegL : (int)Bone.UpperLegR;
            Vector3 ankle = Maths.Turn(turned, new Vector3(0.98f * x, 0.5f, 0.02f));
            float lifts = 0.5f * Sin(PI * t) * (t < 1f ? 1f : 0f), stamps = x > 0f ? stamp : 0f;
            ankle.Y += lifts + 1.45f * stamps; ankle.Z += 0.9f * stamps + 0.35f * hit * both * (x > 0f ? 1f : -1f);
            var foot = Pose(turned, 14f * stamps + 10f * lifts, 0f);
            ankle = Vector3.Lerp(ankle, new Vector3(1.05f * x, 0.42f, -0.5f), kneel);
            float over = Smooth(Math.Clamp(kneel * 1.6f, 0f, 1f));      // onto its instep, past its toes
            ankle.Y += 0.42f * Sin(PI * over);
            foot = Quaternion.Slerp(foot, Pose(-6f * x, 168f, 0f), over);
            Put(l, Turn[(int)Bone.Hips]);
            Limbs.Reach(At, Turn, Rest, l, ankle, foot, new Vector3(x * (0.12f + 0.25f * kneel) + Sin(turned * Rad), 0f, 1f), Vector3.UnitZ);
            Put(l + 3, Turn[l + 2]);
        }

        // ---- what hangs on it
        float knees = Math.Max(Swing(Bone.UpperLegL), Swing(Bone.UpperLegR));
        // the cloth in front folds at its hinge and lies on the ground where it is too long
        Vector3 top = At[(int)Bone.Hips] + Vector3.Transform(Rest[s_front] - Rest[(int)Bone.Hips], Turn[(int)Bone.Hips]);
        float upper = Math.Max(Math.Min(knees * 0.8f, 62f) * (1f - kneel) - 3f * sway * (1f - kneel), Down(top.Y - 0.2f, Rest[s_front].Y - Rest[s_hem].Y));
        Put(s_front, Pose(0f, -upper, 0f));
        Put(s_hem, Pose(0f, -Math.Max(upper * (1f - kneel), Down(At[s_hem].Y - 0.12f, 1.6f)), 0f));
        Put(s_back, Pose(0f, 4f * (1f - kneel) + 66f * kneel + 8f * fall, 0f));
        Put(s_belt, Turn[(int)Bone.Hips] * Pose(-Yaw * (1f - fall), 0f, 0f));
        float open = 118f * Bounce(_doors);
        Put(s_doorL, Turn[(int)Bone.Chest] * Pose(-open, 0f, 0f));
        Put(s_doorR, Turn[(int)Bone.Chest] * Pose(open, 0f, 0f));
        Put(s_heart, Turn[(int)Bone.Chest]);
        // open, it hangs out of the doorway, just where it can be hit (Server/Net/Giant.cs)
        float beat = Pow(Max(0f, Sin(_clock * 5.2f)), 6f) + 0.6f * Pow(Max(0f, Sin(_clock * 5.2f - 1.1f)), 6f);
        At[s_heart] = Vector3.Lerp(At[s_heart], new Vector3(0f, 2.6f, 1.2f + 0.05f * beat), Smooth(_doors) * (1f - fall));

        // ---- stones that came loose
        float loose = 0.03f + 0.075f * _crack + 0.05f * kneel, shaken = Math.Max(jolt, hit * (slam is >= 0f and < 0.4f ? 1f - slam / 0.4f : 0f) * 0.05f);
        for (int i = s_belt + 1; i < Rest.Length; i++)
        {
            int p = s_parent[i];
            var own = Turn[p] * Pose(0f, 2.2f * _crack * Wobble(i, 1.7f), 2.2f * _crack * Wobble(i, 2.3f));
            At[i] = At[p] + Vector3.Transform(Rest[i] - Rest[p], Turn[p]) + Vector3.Transform(s_way[i], Turn[p]) * (loose - 0.03f + shaken + 0.012f * _crack * Wobble(i, 1.1f) + 0.25f * fall);
            Turn[i] = own;
        }
    }

    /// <summary>It turns as a whole while its feet follow one after the other. On its knees it does not turn.</summary>
    void Heading(float to, float dt, float kneel)
    {
        float left = Wrap(to - Yaw);
        Yaw += Math.Clamp(left * (1f - Exp(-4.5f * dt)), -170f * dt, 170f * dt);
        for (int i = 0; i < 2; i++)
        {
            if (kneel > 0.5f) { (_foot[i], _step[i]) = (Yaw, 1f); continue; }
            float off = Wrap(to - _foot[i]);
            if (_step[i] >= 1f && Abs(off) > 6f && _step[1 - i] >= 0.6f && (_feet != i || Abs(Wrap(to - _foot[1 - i])) <= 6f)) { (_step[i], _from[i], _tuck[i]) = (0f, _foot[i], Math.Clamp(off, -75f, 75f)); _feet = i; }
            if (_step[i] >= 1f) continue;
            _step[i] = Math.Min(1f, _step[i] + dt / 0.32f);
            _foot[i] = _from[i] + _tuck[i] * Smooth(_step[i]);
        }
    }

    /// <summary>From the made mesh at rest to the body's own axes, in the order of its bones, as <see cref="FoeFigure.Write(Span{Rows})"/>.</summary>
    public void Write(Span<Rows> into) { for (int i = 0; i < Rest.Length; i++) into[i] = Row(Turn[i], Rest[i], At[i]); }

    /// <summary>What brings a stiff piece whose joint is at <paramref name="rest"/> to a place and a turn.</summary>
    public static Rows Row(Quaternion turn, Vector3 rest, Vector3 at)
    {
        Vector3 x = Vector3.Transform(Vector3.UnitX, turn), y = Vector3.Transform(Vector3.UnitY, turn), z = Vector3.Transform(Vector3.UnitZ, turn), p = at - x * rest.X - y * rest.Y - z * rest.Z;
        return new() { X = new(x.X, y.X, z.X, p.X), Y = new(x.Y, y.Y, z.Y, p.Y), Z = new(x.Z, y.Z, z.Z, p.Z) };
    }

    /// <summary>The belt's eye that looks this way (degrees in the world), in the world.</summary>
    public Vector3 Eye(int i) => Place + Maths.Turn(Yaw, At[s_belt] + Vector3.Transform(Maths.Turn(i * 120f, new Vector3(0f, 0f, 1.62f)), Turn[s_belt]));
    /// <summary>Its heart in the world.</summary>
    public Vector3 Heart => Place + Maths.Turn(Yaw, At[s_heart]);

    // ------------------------------------------------------------------ tools

    void Put(Bone b, Quaternion turn) => Put((int)b, turn);
    void Put(int i, Quaternion turn) { int p = s_parent[i]; At[i] = At[p] + Vector3.Transform(Rest[i] - Rest[p], Turn[p]); Turn[i] = turn; }
    /// <summary>How far something so long has to swing to end so high under its joint, degrees.</summary>
    static float Down(float high, float length) => Acos(Math.Clamp(high / length, 0f, 1f)) / Rad;
    /// <summary>How far ahead a bone that hangs down is swung, degrees.</summary>
    float Swing(Bone b) { var d = Vector3.Transform(-Vector3.UnitY, Turn[(int)b]); return Atan2(d.Z, -d.Y) / Rad; }
    /// <summary>The gathering before a blow: up early, held until just before it lands.</summary>
    static float Up(float t, float warning) => t < -warning ? 0f : t < -Drop ? Smooth((t + warning) / (warning * 0.62f)) : t < 0f ? 1f - Square((t + Drop) / Drop) : 0f;
    static float Bounce(float t) => t <= 0f ? 0f : t >= 1f ? 1f : 1f - Exp(-5f * t) * Cos(t * 9f) * (1f - t);
    float Wobble(int i, float rate) => Sin(_clock * rate + i * 1.9f);
    static float Square(float t) => t * t;
    static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
    static float Toward(float v, float to, float step) => Abs(to - v) <= step ? to : v + Sign(to - v) * step;
    static float Wrap(float a) => a - 360f * Round(a / 360f);
    /// <summary>Turned to the right, bent forward, tipped to the right side (degrees).</summary>
    static Quaternion Pose(float yaw, float forward, float side) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, forward * Rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * Rad);
}
