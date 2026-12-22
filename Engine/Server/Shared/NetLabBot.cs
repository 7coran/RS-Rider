using System;
using Sapien.Loot;
using Sapien.Net;
using System.Numerics;
using Sapien;

namespace NetLab
{
    /// <summary>What a scripted player can see: only what its own client was sent and draws.</summary>
    public interface INetLabView
    {
        /// <summary>Closest living creature or player of another group within range, as drawn right now (-1 = none).</summary>
        int Nearest(Vector3 from, float range, out Vector3 chest);
        /// <summary>That character as drawn right now.</summary>
        bool TryGet(int id, out Vector3 chest);
        /// <summary>A pile of this player's own loot in reach.</summary>
        bool LootInReach(Vector3 from, out byte sequence);
    }

    /// <summary>Something that plays a player.</summary>
    public interface INetLabBot
    {
        void Think(int tick, Vector3 feet, bool dead, INetLabView view, ref PlayerInput input);
        int Target { get; }
        void Follow(Vector3 home);
    }

    /// <summary>
    /// A scripted player: roams its place with sprints, jumps, dashes and strafes, picks a target it can see,
    /// turns onto it like a hand on a mouse, shoots, uses skills and loots what it killed. Seeded, so every run
    /// gets the same crowd. It only fills a <see cref="PlayerInput"/>, exactly like a real client.
    /// </summary>
    public sealed class NetLabBot : INetLabBot
    {
        public const int FireEveryTicks = 8;
        /// <summary>How long they wait between shots; the test's own runs leave it alone.</summary>
        public static int Pace = FireEveryTicks;
        public const float Sight = 45f;

        Vector3 _home;
        readonly float _roam;
        uint _rng;
        Vector3 _goal;
        int _goalUntil, _target = -1, _targetUntil, _nextFire, _strafeUntil;
        float _strafe, _yaw, _pitch;

        public NetLabBot(int id, Vector3 home, float roam)
        {
            _home = home;
            _roam = roam;
            _rng = (uint)(id + 1) * 2654435761u | 1u;
            _yaw = NetLabMap.Range(ref _rng, 0f, 360f);
        }

        /// <summary>Send it somewhere else.</summary>
        public void Follow(Vector3 home) => _home = home;
        /// <summary>Who it is turning on, like a player's locked target.</summary>
        public int Target => _target;

        float Range(float a, float b) => NetLabMap.Range(ref _rng, a, b);
        bool OneIn(int n) => NetLabMap.Next(ref _rng) % (uint)n == 0;

        static float Turn(float from, float to, float max)
        {
            float d = to - from;
            d -= 360f * MathF.Floor((d + 180f) / 360f);
            return from + Math.Clamp(d, -max, max);
        }

        /// <summary>Fill one tick of input. <paramref name="feet"/> is where this client predicts itself.</summary>
        public void Think(int tick, Vector3 feet, bool dead, INetLabView view, ref PlayerInput input)
        {
            input = default;
            Vector3 eye = feet + new Vector3(0f, 1.6f, 0f);
            input.Held = Buttons.AutoHop;

            if (tick >= _goalUntil || Vector3.Distance(new Vector3(_goal.X, feet.Y, _goal.Z), feet) < 2f)
            {
                float a = Range(0f, 6.2831853f), r = _roam * MathF.Sqrt(Range(0f, 1f));
                _goal = _home + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
                _goalUntil = tick + (int)Range(120f, 420f);
            }
            if (tick >= _targetUntil || _target < 0)
            {
                _target = view.Nearest(eye, Sight, out _);
                _targetUntil = tick + (int)Range(60f, 240f);
            }

            float wantYaw = Maths.ToDegrees * (MathF.Atan2(_goal.X - feet.X, _goal.Z - feet.Z)), wantPitch = 5f;
            bool fighting = false;
            if (_target >= 0)
            {
                if (view.TryGet(_target, out Vector3 chest) && Vector3.Distance(chest, eye) < Sight * 1.3f)
                {
                    Vector3 d = chest - eye;
                    wantYaw = Maths.ToDegrees * (MathF.Atan2(d.X, d.Z));
                    wantPitch = -Maths.ToDegrees * (MathF.Atan2(d.Y, (new Vector2(d.X, d.Z)).Length()));
                    fighting = true;
                }
                else _target = -1;
            }
            // A quick hand: closes half the gap each tick, at most 12 degrees, and never quite steady.
            _yaw = Turn(_yaw, _yaw + Math.Clamp(Turn(0f, wantYaw - _yaw, 180f) * 0.5f, -12f, 12f), 12f) + Range(-0.35f, 0.35f);
            _pitch = Math.Clamp(_pitch + Math.Clamp((wantPitch - _pitch) * 0.5f, -8f, 8f) + Range(-0.2f, 0.2f), -35f, 70f);

            if (tick >= _strafeUntil) { _strafe = Range(-1f, 1f); _strafeUntil = tick + (int)Range(20f, 70f); }
            input.SetMove(fighting ? new Vector2(_strafe, Vector3.Distance(_goal, feet) > 12f ? 0.8f : 0.2f) : new Vector2(_strafe * 0.3f, 1f));
            input.SetYaw(_yaw);
            input.SetPitch(_pitch);
            input.SetAimOrigin(eye);
            if (!OneIn(3)) input.Held |= Buttons.Sprint;
            if (OneIn(40)) input.Jump.Set();
            if (OneIn(140)) input.Dash.Set();

            if (!dead && fighting && tick >= _nextFire)
            {
                float off = Math.Abs(Turn(0f, wantYaw - _yaw, 180f)) + Math.Abs(wantPitch - _pitch);
                if (off < 3f) { input.Fire.Set(); input.Held |= Buttons.Fire; _nextFire = tick + Pace; }
            }
            if (!dead && fighting && OneIn(50)) input.Hotbar = 1u << (int)(NetLabMap.Next(ref _rng) % 8u);
            if (!dead && view.LootInReach(feet, out byte sequence))
            {
                input.EditIndex = LootEdit.Index(LootOp.TakeAll);
                input.EditValue = LootEdit.Value(0, 0, sequence);
            }
        }
    }
}
