using System;
using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>
    /// What walking, breathing, turning, jumping and landing do to anything held in front of the eyes, guns and bow
    /// alike: a small movement to put on top of the pose. Weight is a few springs: the thing stays behind when the view
    /// or the body starts, runs on when they stop, and settles.
    /// </summary>
    struct Carry
    {
        Spring6 _sway, _air, _tread, _push;
        float _stride, _walk, _breath, _fall, _strafe, _speed, _yaw, _pitch;
        bool _flying;
        int _foot;

        /// <summary>A foot came down this frame: -1 left, 1 right, 0 none.</summary>
        public int Step01;

        /// <param name="hip">1 held loosely, 0 at the sights (nearly still).</param>
        /// <param name="weight">1 for a rifle, less for lighter things: how slow and how far it swings.</param>
        public Rigid Step(in ViewFrame f, float dt, float hip, float sprint, float weight = 1f)
        {
            // ---- steps: every footfall is a knock that comes up through the body, and between them the arms swing
            float speed = MathF.Min(f.Speed, 1.6f);
            _walk = ViewModelPose.Toward(_walk, f.Grounded ? speed : 0f, dt * 4.5f);
            if (_walk > 0.05f && f.Grounded) _stride += dt * (4.4f + 4.6f * speed);
            float loose = 0.10f + 0.90f * hip, bob = _walk * loose;
            int foot = (int)MathF.Floor(_stride / MathF.PI);
            Step01 = 0;
            if (foot != _foot && _walk > 0.1f)
            {
                Step01 = (foot & 1) == 0 ? 1 : -1;
                float hard = bob * (0.75f + 0.9f * sprint);
                _tread.Hit(new Vector3(0.0012f * Step01, -0.0062f, -0.0016f) * hard, new Vector3(0.75f, 0.30f * Step01, -0.55f * Step01) * hard, 15f);
            }
            _foot = foot;
            _tread.Step(dt, 15f, 0.62f);
            float side = MathF.Sin(_stride), twice = MathF.Sin(_stride * 2f + 0.7f);
            Rigid at = new Rigid(side * 0.0046f * bob * (1f + 3.2f * sprint), (twice * 0.0022f - 0.0024f) * bob * (1f + 2.2f * sprint), MathF.Cos(_stride) * 0.0024f * bob * (1f + 3f * sprint),
                twice * 0.32f * bob * (1f + 3f * sprint), side * 0.62f * bob * (1f + 5.5f * sprint), side * 0.85f * bob * (1f + 3f * sprint));
            at *= new Rigid(_tread.Move, Rigid.Turn(_tread.Turn.X, _tread.Turn.Y, _tread.Turn.Z));

            // Breathing while still: in faster than out, and the arms never quite steady
            _breath += dt;
            float calm = (1f - 0.75f * Ease.Clamp01(_walk * 2f)) * (0.10f + 0.90f * hip), wave = _breath * 1.45f;
            float breath = MathF.Sin(wave + 0.35f * MathF.Sin(wave));
            at *= new Rigid(MathF.Sin(_breath * 0.61f) * 0.0009f * calm, breath * 0.0021f * calm, breath * -0.0007f * calm, breath * -0.34f * calm + MathF.Sin(_breath * 2.3f) * 0.05f * calm,
                (MathF.Sin(_breath * 0.83f + 1f) * 0.24f + MathF.Sin(_breath * 1.9f) * 0.06f) * calm, MathF.Sin(_breath * 0.71f) * 0.30f * calm);

            // ---- turning: the muzzle stays behind, the whole thing drifts out, runs on past the stop and comes back
            float per = 1f / MathF.Max(dt, 1e-3f), smooth = 1f - MathF.Exp(-dt * 40f);
            _yaw += (ViewModelPose.Limit(f.LookYaw * per, 460f) - _yaw) * smooth;
            _pitch += (ViewModelPose.Limit(f.LookPitch * per, 460f) - _pitch) * smooth;
            float trail = (0.10f + 0.90f * hip) * weight;
            // Far turns are held back more and more, so that a quick flick never throws the gun out of the picture.
            float yaw = 210f * MathF.Tanh(_yaw / 210f), pitch = 190f * MathF.Tanh(_pitch / 190f);
            _sway.Step(dt, 11.5f / (0.6f + 0.4f * weight), 0.50f,
                new Vector3(-yaw * 0.000115f, pitch * 0.000075f, -MathF.Abs(yaw) * 0.000030f) * trail,
                new Vector3(-pitch * 0.0270f, -yaw * 0.0310f, yaw * 0.0230f) * trail);
            // ---- starting, stopping and changing sides: it lags behind the body, then swings through
            float ds = (f.Strafe - _strafe) * per, dv = (speed - _speed) * per;
            _strafe = f.Strafe;
            _speed = speed;
            _push.Step(dt, 9.5f, 0.55f,
                (new Vector3(-0.0065f * f.Strafe, 0f, -0.0050f * _walk) + new Vector3(-0.0023f * ViewModelPose.Limit(ds, 9f), -0.0008f * MathF.Abs(ViewModelPose.Limit(dv, 9f)), -0.0021f * ViewModelPose.Limit(dv, 9f))) * loose * weight,
                (new Vector3(0f, 0f, -3.4f * f.Strafe) + new Vector3(0.34f * ViewModelPose.Limit(dv, 9f), -0.60f * ViewModelPose.Limit(ds, 9f), -0.72f * ViewModelPose.Limit(ds, 9f))) * (0.18f + 0.82f * hip) * weight);

            // ---- in the air
            if (!f.Grounded) _fall = f.VerticalSpeed;
            if (f.Grounded && _flying)
            {
                float hard = Ease.Clamp01(-_fall / 11f);
                _air.Hit(new Vector3(0f, -0.036f, -0.006f) * (0.25f + hard) * (0.35f + 0.65f * hip), new Vector3(4.4f, 0f, 1.8f) * (0.25f + hard) * (0.3f + 0.7f * hip), 11f);
            }
            if (!f.Grounded && !_flying && f.VerticalSpeed > 1f) _air.Hit(new Vector3(0f, -0.012f, 0f) * (0.4f + 0.6f * hip), new Vector3(1.8f, 0f, 0f) * hip, 11f);
            _flying = !f.Grounded;
            float fly = f.Grounded ? 0f : ViewModelPose.Limit(f.VerticalSpeed, 9f) / 9f;
            _air.Step(dt, 11f, 0.60f, new Vector3(0f, -0.0125f * fly, 0f) * (0.3f + 0.7f * hip), new Vector3(2.8f * fly, 0f, 0f) * hip);

            Vector3 turn = _sway.Turn + _air.Turn + _push.Turn;
            return at * new Rigid(_sway.Move + _air.Move + _push.Move, Rigid.Turn(turn.X, turn.Y, turn.Z));
        }
    }
}
