using System;
using System.Numerics;

namespace Sapien.Sound
{
    /// <summary>
    /// The room's answer. First the walls one by one, each from its own side and as late as it is far (from the rays
    /// <see cref="RoomSense"/> casts), then the tail of all of them together: eight delay lines that feed each other.
    /// </summary>
    sealed class Echo
    {
        const int Lines = 8, Walls = 13, History = 1 << 15;
        static readonly int[] Lengths = { 1499, 1889, 2203, 2609, 2953, 3407, 3823, 4327 };

        struct Tap { public int Late; public float Left, Right; }

        readonly int _rate;
        readonly float[][] _line = new float[Lines][];
        readonly int[] _at = new int[Lines];
        readonly float[] _dull = new float[Lines], _back = new float[Lines], _out = new float[Lines];
        readonly float[] _past = new float[History];
        readonly Tap[] _old = new Tap[Walls], _new = new Tap[Walls];
        int _write;
        float _fade = 1f, _wet = 0.05f, _wetNow = 0.05f, _damp = 0.4f, _lowCut, _lateDelay = 1000f;

        public Echo(int rate)
        {
            _rate = rate;
            for (int i = 0; i < Lines; i++) _line[i] = new float[(int)((long)Lengths[i] * rate / 48000)];
            Set(RoomEcho.Outdoors, null, Listener.Origin);
        }

        /// <summary>A new look at the place. Taps that move are faded over, never slid: sliding would bend their pitch.</summary>
        public void Set(in RoomEcho room, RoomSense? walls, in Listener ear)
        {
            for (int i = 0; i < Lines; i++)
                _back[i] = MathF.Pow(10f, -3f * _line[i].Length / (_rate * Math.Max(0.2f, room.Decay)));
            _wet = room.Wet;
            _damp = 0.25f + 0.35f * (1f - room.Closed); // under a roof the highs come back, outdoors hardly
            _lateDelay = Math.Clamp(room.First * 1.5f, 0.004f, 0.12f) * _rate;
            if (walls == null || _fade < 1f) return;
            Array.Copy(_new, _old, Walls);
            for (int i = 0; i < Walls; i++)
            {
                float far = walls.Far(i);
                if (far > RoomSense.Reach) { _new[i] = new Tap { Late = 1 }; continue; }
                (float x, float y, float z) = RoomSense.Direction(i);
                float side = Vector3.Dot(new Vector3(x, y, z), ear.Right);
                float loud = 0.5f / (1f + far * 0.35f), turn = (side * 0.9f + 1f) * MathF.PI * 0.25f;
                int late = Math.Clamp((int)(2f * far / Hearing.SpeedOfSound * _rate), 48, History - 4096);
                _new[i] = new Tap { Late = late, Left = loud * MathF.Cos(turn), Right = loud * MathF.Sin(turn) };
            }
            _fade = 0f;
        }

        /// <summary>Adds the answer to what is sent in; both are pairs of left and right.</summary>
        public void Process(ReadOnlySpan<float> send, Span<float> output)
        {
            float fadeStep = 1f / (0.15f * _rate), wetStep = 1f - MathF.Exp(-1f / (0.2f * _rate));
            int late = (int)_lateDelay;
            for (int i = 0; i + 1 < send.Length; i += 2)
            {
                float x = (send[i] + send[i + 1]) * 0.5f;
                // Stone gives no deep bass back that would only blur the next blow.
                _lowCut += (x - _lowCut) * 0.012f;
                x -= _lowCut;
                _write = _write + 1 & History - 1;
                _past[_write] = x + 1e-18f;
                _wetNow += (_wet - _wetNow) * wetStep;

                float left = 0f, right = 0f;
                if (_fade < 1f)
                {
                    _fade = Math.Min(1f, _fade + fadeStep);
                    for (int k = 0; k < Walls; k++)
                    {
                        float a = _past[_write - _old[k].Late & History - 1] * (1f - _fade), b = _past[_write - _new[k].Late & History - 1] * _fade;
                        left += a * _old[k].Left + b * _new[k].Left;
                        right += a * _old[k].Right + b * _new[k].Right;
                    }
                }
                else
                    for (int k = 0; k < Walls; k++)
                    {
                        float a = _past[_write - _new[k].Late & History - 1];
                        left += a * _new[k].Left;
                        right += a * _new[k].Right;
                    }

                float into = _past[_write - late & History - 1] * 0.35f, sum = 0f;
                for (int k = 0; k < Lines; k++)
                {
                    float y = _line[k][_at[k]];
                    _dull[k] += (y - _dull[k]) * (1f - _damp);
                    sum += _out[k] = _dull[k] * _back[k];
                }
                sum *= 2f / Lines; // Householder: loses nothing, mixes everything
                for (int k = 0; k < Lines; k++)
                {
                    _line[k][_at[k]] = _out[k] - sum + ((k & 1) == 0 ? into : -into);
                    if (++_at[k] >= _line[k].Length) _at[k] = 0;
                }
                left += _out[0] - _out[2] + _out[4] - _out[6];
                right += _out[1] - _out[3] + _out[5] - _out[7];
                output[i] += left * _wetNow * 2.2f;
                output[i + 1] += right * _wetNow * 2.2f;
            }
        }
    }
}
