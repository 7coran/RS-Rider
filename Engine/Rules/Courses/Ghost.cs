using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;

namespace Sapien.Courses
{
    /// <summary>
    /// A finished run to race against: where somebody was fifteen times a second, in steps of two centimetres, about 90 bytes a second.
    /// Recorded by the server from its own positions, so nobody can send one in.
    /// </summary>
    public sealed class Ghost
    {
        public const int Every = 4, MostSeconds = 600;
        internal const float Unit = 0.02f;
        const byte Version = 1;

        readonly Vector3 _first;
        readonly short[] _steps;
        public int Count => _steps.Length / 3 + 1;
        public float Seconds => (Count - 1) * Every / 60f;
        readonly Vector3[] _places;

        Ghost(Vector3 first, short[] steps)
        {
            (_first, _steps) = (first, steps);
            _places = new Vector3[Count];
            // Steps are added up as whole numbers: no drift, however long the run.
            long x = 0, y = 0, z = 0;
            _places[0] = first;
            for (int i = 1; i < Count; i++)
            {
                x += steps[i * 3 - 3]; y += steps[i * 3 - 2]; z += steps[i * 3 - 1];
                _places[i] = first + new Vector3(x * Unit, y * Unit, z * Unit);
            }
        }

        /// <summary>Where it was this long after its start; it waits at the end.</summary>
        public Vector3 At(float seconds)
        {
            float t = Math.Clamp(seconds * 60f / Every, 0f, Count - 1);
            int i = Math.Min((int)t, Count - 1), n = Math.Min(i + 1, Count - 1);
            return Vector3.Lerp(_places[i], _places[n], t - i);
        }

        /// <summary>The next seconds of it from one of its places on, for sending. False when there is nothing after that.</summary>
        public bool Cut(int from, ref GhostPiece piece)
        {
            if (from < 0 || from >= Count - 1) return false;
            int n = Math.Min(GhostPiece.Steps, Count - 1 - from);
            (piece.From, piece.Count, piece.First) = (from, n, _places[from]);
            for (int i = 0; i < GhostPiece.Steps * 3; i++) piece.Way[i] = i < n * 3 ? _steps[from * 3 + i] : (short)0;
            return true;
        }

        public sealed class Recorder
        {
            readonly List<short> _steps = new();
            Vector3 _first;
            long _x, _y, _z;
            int _startTick;
            bool _on;

            public void Start(Vector3 at, int tick) { _steps.Clear(); (_first, _x, _y, _z, _startTick, _on) = (at, 0, 0, 0, tick, true); }
            public void Stop() => _on = false;

            /// <summary>Call every tick of the run.</summary>
            public void Step(Vector3 at, int tick)
            {
                if (!_on || tick <= _startTick || (tick - _startTick) % Every != 0) return;
                if (_steps.Count / 3 >= MostSeconds * 60 / Every) { _on = false; return; }
                Add(at);
            }

            void Add(Vector3 at)
            {
                var d = at - _first;
                long x = (long)MathF.Round(d.X / Unit), y = (long)MathF.Round(d.Y / Unit), z = (long)MathF.Round(d.Z / Unit);
                // what does not fit into one step is caught up in the next ones
                short sx = Small(x - _x), sy = Small(y - _y), sz = Small(z - _z);
                _x += sx; _y += sy; _z += sz;
                _steps.Add(sx); _steps.Add(sy); _steps.Add(sz);
            }

            static short Small(long v) => (short)Math.Clamp(v, short.MinValue, short.MaxValue);

            internal void Write(System.IO.BinaryWriter w)
            {
                w.Write(_on);
                if (!_on) return;
                w.Write(_first.X); w.Write(_first.Y); w.Write(_first.Z); w.Write(_x); w.Write(_y); w.Write(_z); w.Write(_startTick);
                w.Write(_steps.Count);
                foreach (short s in _steps) w.Write(s);
            }
            internal void Read(System.IO.BinaryReader r)
            {
                _steps.Clear();
                if (!(_on = r.ReadBoolean())) return;
                _first = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                (_x, _y, _z, _startTick) = (r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt32());
                for (int n = Math.Min(r.ReadInt32(), MostSeconds * 60 / Every * 3); n > 0; n--) _steps.Add(r.ReadInt16());
            }

            /// <summary>The ghost, or null when the run was too long to keep.</summary>
            public Ghost Finish(Vector3 at) { if (!_on) return null; Add(at); _on = false; return new Ghost(_first, _steps.ToArray()); }
        }

        public byte[] Save()
        {
            var b = new byte[17 + _steps.Length * 2];
            b[0] = Version;
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(1), _first.X);
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(5), _first.Y);
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(9), _first.Z);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(13), _steps.Length);
            for (int i = 0; i < _steps.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(17 + i * 2), _steps[i]);
            return b;
        }

        /// <summary>Null for anything that is not a whole ghost.</summary>
        public static Ghost Load(ReadOnlySpan<byte> b)
        {
            if (b.Length < 17 || b[0] != Version) return null;
            var first = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(b[1..]), BinaryPrimitives.ReadSingleLittleEndian(b[5..]), BinaryPrimitives.ReadSingleLittleEndian(b[9..]));
            int n = BinaryPrimitives.ReadInt32LittleEndian(b[13..]);
            if (n < 0 || n % 3 != 0 || n > (MostSeconds * 60 / Every + 1) * 3 || b.Length != 17 + n * 2 || !float.IsFinite(first.X + first.Y + first.Z)) return null;
            var steps = new short[n];
            for (int i = 0; i < n; i++) steps[i] = BinaryPrimitives.ReadInt16LittleEndian(b[(17 + i * 2)..]);
            return new Ghost(first, steps);
        }
    }
}
