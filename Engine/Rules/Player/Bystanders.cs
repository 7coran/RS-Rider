using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Combat;
using Sapien.Net;

namespace Sapien.Player
{
    /// <summary>Somebody a player cannot walk through: where they stood on the moment this player saw, how near to them one gets, and how tall they are.</summary>
    public struct Bystander
    {
        public Vector3 Feet;
        public float Keep, Tall;
        public int Id;
    }

    /// <summary>
    /// Everybody near one player who is in their way on one tick: creatures, and in an extraction dungeon players of another party. Nobody else ever is,
    /// or somebody could stand in a shop's door. The server takes their places from the moment the player saw (as for shots), the player's own game from what it shows:
    /// both the same, so that both work out the same tick.
    /// </summary>
    public struct Bystanders
    {
        public const int Most = 6;
        /// <summary>From middle to middle nobody nearer than this counts at all.</summary>
        public const float Around = 2.5f;
        /// <summary>Everybody's place is told in so many steps a metre.</summary>
        public const float Steps = 250f;
        /// <summary>Between a player's middle and the skin of the other, and how much of a body's half width counts: arms and weapons stick out.</summary>
        const float Room = 0.6f, Arms = 1.2f;
        /// <summary>Pushed out of a body so quickly: metres a second for every metre inside, and at most. More than a step of running adds in a tick.</summary>
        const float Push = 20f, PushMost = 4f;

        [InlineArray(Most)] struct Six { Bystander _first; }
        Six _all;
        public int Count { get; private set; }

        [UnscopedRef] public readonly ref readonly Bystander this[int i] => ref _all[i];
        public void Clear() => Count = 0;

        /// <summary>How near one gets to a body with this half width, from middle to middle.</summary>
        public static float KeepOf(float wide) => Room + Arms * wide;

        /// <summary>Half width and height of what somebody summoned or plays; 0 = one goes through it, or it has walls of its own.</summary>
        public static (float wide, float tall) Build(BodyKind kind) => kind switch
        {
            BodyKind.Person or BodyKind.Risen => (0.3f, 1.8f),
            BodyKind.Hound => (0.3f, 1f),
            BodyKind.Colossus => (0.8f, 3f),
            _ => default,
        };

        /// <summary>The moment an input was given at, as a server far away reads it: the tick shown last, and how far it had come from the one before, in 255ths.</summary>
        public static (int tick, int part) Moment(in PlayerInput input) => ((int)input.InterpolationTick, input.InterpolationFractionPacked >> 8);

        /// <summary>In any order: the nearest are kept, by number. They stand <paramref name="part"/> 255ths of the way between two ticks.</summary>
        public void Add(int id, Vector3 from, Vector3 to, int part, float wide, float tall, Vector3 me)
        {
            // in whole steps, as places are told: a last digit that differs would be a correction from the server
            float Between(float a, float b) => (((int)MathF.Round(a * Steps) * (255L - part) + (int)MathF.Round(b * Steps) * (long)part) / 255L) / Steps;
            var feet = new Vector3(Between(from.X, to.X), Between(from.Y, to.Y), Between(from.Z, to.Z));
            var off = feet - me;
            if (wide <= 0f || MathF.Abs(off.Y) > 4f || off.X * off.X + off.Z * off.Z > Around * Around) return;
            int at = Count;
            if (at == Most)
            {
                float farthest = Far(feet, me);
                for (int i = 0; i < Most; i++) if (Far(_all[i].Feet, me) is var f && f > farthest) (farthest, at) = (f, i);
                if (at == Most) return;
                for (int i = at; i < Most - 1; i++) _all[i] = _all[i + 1];
                at = Most - 1;
            }
            else Count++;
            for (; at > 0 && _all[at - 1].Id > id; at--) _all[at] = _all[at - 1];
            _all[at] = new() { Id = id, Feet = feet, Keep = KeepOf(wide), Tall = tall };
        }

        static float Far(Vector3 a, Vector3 b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

        /// <summary>
        /// Before a player moves: what would carry them into a body this tick is taken from their speed, and whoever is inside one is pushed out. Speed along
        /// the body stays, so they slide round it. Only speed changes: walls hold a player as always.
        /// </summary>
        public readonly void Hold(ref MotorState m, Vector3 at, int tick, float dt)
        {
            if (Count == 0 || m.Mode is not (MotorMode.Normal or MotorMode.Ride) || m.IsDashing(tick)) return;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var b = ref _all[i];
                if (at.Y > b.Feet.Y + b.Tall - 0.2f || at.Y + 1.7f < b.Feet.Y) continue;
                float x = at.X - b.Feet.X, z = at.Z - b.Feet.Z, d = MathF.Sqrt(x * x + z * z), inside = b.Keep - d;
                if (d < 0.01f) (x, z, d) = (1f, 0f, 1f);
                (x, z) = (x / d, z / d);
                float least = inside > 0f ? MathF.Min(inside * Push, PushMost) : inside / dt, has = m.Velocity.X * x + m.Velocity.Z * z;
                if (has >= least) continue;
                m.Velocity.X += x * (least - has);
                m.Velocity.Z += z * (least - has);
            }
        }
    }
}
