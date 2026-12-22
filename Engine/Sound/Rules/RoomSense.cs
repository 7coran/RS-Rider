using System;

namespace Sapien.Sound
{
    /// <summary>What a place answers with.</summary>
    public struct RoomEcho
    {
        /// <summary>Seconds until the echo has died away.</summary>
        public float Decay;
        /// <summary>0 to 1: how much of it there is.</summary>
        public float Wet;
        /// <summary>Seconds until the first wall answers.</summary>
        public float First;
        /// <summary>0 to 1: how closed the place is. Above a half it counts as indoors.</summary>
        public float Closed;

        public static RoomEcho Outdoors => new RoomEcho { Decay = 0.6f, Wet = 0.05f, First = 0.03f, Closed = 0f };

        public static RoomEcho Lerp(in RoomEcho a, in RoomEcho b, float t) => new RoomEcho
        {
            Decay = a.Decay + (b.Decay - a.Decay) * t, Wet = a.Wet + (b.Wet - a.Wet) * t,
            First = a.First + (b.First - a.First) * t, Closed = a.Closed + (b.Closed - a.Closed) * t,
        };
    }

    /// <summary>
    /// Feels out the place around the listener with a few rays, a couple each frame, so that a cellar, a hall and a
    /// street answer differently without anybody marking rooms by hand.
    /// </summary>
    public sealed class RoomSense
    {
        public const int Rays = 18;
        public const float Reach = 40f;

        /// <summary>The most a place with sky over it counts as closed.</summary>
        const float UnderSky = 0.45f;

        readonly float[] _far = new float[Rays];
        int _next, _seen;

        public RoomSense() { for (int i = 0; i < Rays; i++) _far[i] = Reach; }

        /// <summary>Direction of a ray: twelve around, a little up and down in turn, five to the sky, one down.</summary>
        public static (float x, float y, float z) Direction(int i)
        {
            if (i == Rays - 1) return (0f, -1f, 0f);
            if (i == 12) return (0f, 1f, 0f);
            float turn, up;
            if (i < 12) { turn = i * (float)Math.PI / 6f; up = (i & 1) == 0 ? 0.02f : 0.25f; }
            else { turn = (i - 13) * (float)Math.PI / 2f + 0.4f; up = 0.82f; }
            float flat = (float)Math.Sqrt(1f - up * up);
            return ((float)Math.Cos(turn) * flat, up, (float)Math.Sin(turn) * flat);
        }

        public int Next => _next;
        /// <summary>Every ray has been cast at least once.</summary>
        public bool Known => _seen >= Rays;

        /// <summary>The answer to ray <see cref="Next"/>: metres to the first wall, or less than zero for open air.</summary>
        public void Tell(float distance)
        {
            _far[_next] = distance < 0f || distance > Reach ? Reach + 1f : Math.Max(0.3f, distance);
            _next = (_next + 1) % Rays;
            if (_seen < Rays) _seen++;
        }

        /// <summary>What ray i last met (metres); more than <see cref="Reach"/> is open air.</summary>
        public float Far(int i) => _far[i];

        public void Forget() { _next = _seen = 0; }

        public RoomEcho Read()
        {
            if (!Known) return RoomEcho.Outdoors;
            int walls = 0, roof = 0;
            float sum = 0f, nearest = Reach;
            for (int i = 0; i < Rays - 1; i++)
            {
                if (_far[i] > Reach) continue;
                if (i < 12) walls++; else roof++;
                sum += (float)Math.Log(_far[i]);
                nearest = Math.Min(nearest, _far[i]);
            }
            int hit = walls + roof;
            if (hit == 0) return RoomEcho.Outdoors;
            // Steep rays hit the houses of a narrow street too: only what is overhead makes a room.
            float closed = 0.4f * walls / 12f + 0.6f * roof / 5f * (_far[12] > Reach ? 0.3f : 1f);
            // Sky above, or beside whatever is above: a street, however narrow, and an arch across it are no room.
            if (_far[12] > Reach || roof < 4) closed = Math.Min(closed, UnderSky);
            float size = (float)Math.Exp(sum / hit); // the middling wall, not the one long corridor
            // Sabine's rule for stone, bent to what plays well: a cell 0.5 s, a chamber 1.3 s, a nave 3 s.
            float decay = Math.Min(3.4f, 0.35f + 0.19f * size);
            float inside = Math.Max(0f, (closed - 0.35f) / 0.65f);
            return new RoomEcho
            {
                Decay = 0.6f + (decay - 0.6f) * inside,
                Wet = 0.05f + 0.33f * inside,
                First = Math.Min(0.08f, 2f * nearest / Hearing.SpeedOfSound),
                Closed = closed,
            };
        }
    }

    /// <summary>
    /// The last thing before the loudspeakers: twenty shots at once get no louder than the ceiling and never crackle.
    /// Runs on the sound thread; allocates nothing.
    /// </summary>
    public sealed class Limiter
    {
        readonly float _ceiling, _back;
        float _gain = 1f;

        public Limiter(float ceiling, float releaseSeconds, int rate)
        {
            _ceiling = ceiling;
            _back = (float)Math.Exp(-1.0 / (releaseSeconds * rate));
        }

        public float Reduction => 1f - _gain;

        public void Process(float[] data, int channels)
        {
            float gain = _gain;
            for (int i = 0; i + channels <= data.Length; i += channels)
            {
                float peak = 0f;
                for (int c = 0; c < channels; c++) { float a = Math.Abs(data[i + c]); if (a > peak) peak = a; }
                float want = peak > _ceiling ? _ceiling / peak : 1f;
                gain = want < gain ? want : 1f - (1f - gain) * _back;
                if (gain > want) gain = want;
                for (int c = 0; c < channels; c++) data[i + c] *= gain;
            }
            _gain = gain;
        }
    }
}
