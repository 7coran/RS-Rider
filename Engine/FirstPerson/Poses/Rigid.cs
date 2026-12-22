using System;
using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>A place and a turn. Unity's axes: x right, y up, z forward; angles in degrees.</summary>
    public struct Rigid
    {
        public Vector3 P;
        public Quaternion Q;

        public Rigid(Vector3 p, Quaternion q) { P = p; Q = q; }
        public Rigid(float x, float y, float z, float pitch = 0f, float yaw = 0f, float roll = 0f) : this(new Vector3(x, y, z), Turn(pitch, yaw, roll)) { }

        public static Rigid Identity => new Rigid(Vector3.Zero, Quaternion.Identity);

        /// <summary>b, given in a's frame.</summary>
        public Rigid Inverse() { Quaternion q = Quaternion.Conjugate(Q); return new Rigid(Vector3.Transform(-P, q), q); }
        public static Rigid operator *(in Rigid a, in Rigid b) => new Rigid(a.P + Vector3.Transform(b.P, a.Q), Quaternion.Normalize(a.Q * b.Q));

        public Vector3 Point(Vector3 local) => P + Vector3.Transform(local, Q);
        public Vector3 Direction(Vector3 local) => Vector3.Transform(local, Q);

        public static Rigid Lerp(in Rigid a, in Rigid b, float t) => new Rigid(Vector3.Lerp(a.P, b.P, t), Quaternion.Slerp(a.Q, b.Q, t));

        /// <summary>Unity's Euler order: roll, then pitch, then yaw. Positive pitch points the nose down.</summary>
        public static Quaternion Turn(float pitch, float yaw, float roll) =>
            Axis(Vector3.UnitY, yaw) * Axis(Vector3.UnitX, pitch) * Axis(Vector3.UnitZ, roll);

        public static Quaternion Axis(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);

        /// <summary>z along <paramref name="forward"/>, y as near to <paramref name="up"/> as it can be.</summary>
        public static Quaternion Look(Vector3 forward, Vector3 up)
        {
            Vector3 z = Vector3.Normalize(forward), x = Vector3.Normalize(Vector3.Cross(up, z)), y = Vector3.Cross(z, x);
            // Rows of the matrix are the images of the axes (System.Numerics multiplies row vectors).
            return Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        }
    }

    public static class Ease
    {
        public static float Clamp01(float t) => t < 0f ? 0f : t > 1f ? 1f : t;
        public static float Smooth(float t) { t = Clamp01(t); return t * t * (3f - 2f * t); }
        /// <summary>Quick to leave, soft to arrive.</summary>
        public static float Out(float t) { t = 1f - Clamp01(t); return 1f - t * t * t; }
        /// <summary>Soft to leave, arrives at speed: for things that hit something.</summary>
        public static float In(float t) { t = Clamp01(t); return t * t; }
        public static float Between(float a, float b, float t) => Clamp01((t - a) / (b - a));
    }

    /// <summary>
    /// Keeps a thing from jumping when what moves it changes: at that moment the difference between where it was and where it should be
    /// now is kept, and fades away while the new movement already runs. So nothing waits for a blend.
    /// </summary>
    public struct Carried
    {
        const float Over = 0.13f;
        Rigid _last, _off;
        float _left;
        bool _has;

        public Rigid Step(in Rigid raw, bool changed, float dt)
        {
            if (!_has) { _has = true; _last = raw; _left = 0f; return raw; }
            _left = MathF.Max(0f, _left - dt / Over);
            if (changed) { _off = new Rigid(_last.P - raw.P, Quaternion.Normalize(_last.Q * Quaternion.Conjugate(raw.Q))); _left = 1f; }
            if (_left <= 0f) return _last = raw;
            float k = Ease.Smooth(_left);
            return _last = new Rigid(raw.P + _off.P * k, Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, _off.Q, k) * raw.Q));
        }
    }

    /// <summary>A damped spring for six channels at once (position, then pitch, yaw, roll). Exact at any frame rate.</summary>
    public struct Spring6
    {
        public Vector3 Move, Turn;
        Vector3 _moveSpeed, _turnSpeed;

        /// <summary>Push it so that it swings out to about <paramref name="move"/> and <paramref name="turn"/> and back.</summary>
        public void Hit(Vector3 move, Vector3 turn, float quick)
        {
            _moveSpeed += move * (quick * MathF.E);
            _turnSpeed += turn * (quick * MathF.E);
        }

        /// <summary><paramref name="damping"/> 1 comes back without passing the middle; 0.6 passes it once.</summary>
        public void Step(float dt, float quick, float damping = 1f) => Step(dt, quick, damping, Vector3.Zero, Vector3.Zero);

        public void Step(float dt, float quick, float damping, Vector3 moveTo, Vector3 turnTo)
        {
            One(ref Move, ref _moveSpeed, moveTo, dt, quick, damping);
            One(ref Turn, ref _turnSpeed, turnTo, dt, quick, damping);
        }

        static void One(ref Vector3 x, ref Vector3 v, Vector3 to, float dt, float w, float damping)
        {
            Vector3 d = x - to;
            if (damping > 0.999f)
            {
                float e = MathF.Exp(-w * dt);
                Vector3 c = v + w * d;
                x = to + (d + c * dt) * e;
                v = (v - w * dt * c) * e;
                return;
            }
            float decay = w * damping, wd = w * MathF.Sqrt(1f - damping * damping);
            float ex = MathF.Exp(-decay * dt), cos = MathF.Cos(wd * dt), sin = MathF.Sin(wd * dt);
            Vector3 b = (v + decay * d) / wd;
            x = to + (d * cos + b * sin) * ex;
            v = ((b * wd - d * decay) * cos - (d * wd + b * decay) * sin) * ex;
        }
    }

    /// <summary>
    /// What a shot does to the gun: there almost at once, back more slowly, never past the middle. Two speeds, so
    /// that how hard it hits and how fast it settles are chosen apart. Exact at any frame rate.
    /// </summary>
    public struct Recoil6
    {
        public Vector3 Move, Turn;
        Vector3 _moveSpeed, _turnSpeed;

        /// <summary>Out to <paramref name="move"/> and <paramref name="turn"/>; add shots up for a burst.</summary>
        public void Hit(Vector3 move, Vector3 turn, float up, float back)
        {
            float top = MathF.Log(up / back) / (up - back);
            float push = (up - back) / (MathF.Exp(-back * top) - MathF.Exp(-up * top));
            _moveSpeed += move * push;
            _turnSpeed += turn * push;
        }

        public void Step(float dt, float up, float back)
        {
            float u = MathF.Exp(-up * dt), b = MathF.Exp(-back * dt);
            One(ref Move, ref _moveSpeed, up, back, u, b);
            One(ref Turn, ref _turnSpeed, up, back, u, b);
        }

        static void One(ref Vector3 x, ref Vector3 v, float up, float back, float u, float b)
        {
            Vector3 quick = -(v + back * x) / (up - back) * u, slow = (v + up * x) / (up - back) * b;
            x = slow + quick;
            v = -back * slow - up * quick;
        }
    }
}
