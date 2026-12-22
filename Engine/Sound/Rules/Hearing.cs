using System;

namespace Sapien.Sound
{
    /// <summary>What distance and stone do to a sound. Engine-free; checked by Tests/AudioCore.</summary>
    public static class Hearing
    {
        /// <summary>Metres a second. A shot at 100 m arrives a third of a second after its flash.</summary>
        public const float SpeedOfSound = 343f;
        /// <summary>Longer waits would tear the sound from what was seen.</summary>
        public const float LongestDelay = 0.45f;
        public const float Clear = 20000f;

        /// <summary>
        /// Falls off as in the open near the source, and reaches nothing at <paramref name="heard"/>: a sound that
        /// may be heard at all is never cut off at an edge.
        /// </summary>
        public static float Gain(float distance, float near, float heard)
        {
            if (distance <= near) return 1f;
            if (distance >= heard) return 0f;
            float open = near / distance;
            float left = 1f - (distance - near) / (heard - near);
            // The pure law is too quiet to play by at mid range: meet it halfway with a straight line.
            return (0.45f * open + 0.55f * left * left) * Math.Min(1f, left * 6f);
        }

        /// <summary>Air takes the top off with distance; stone takes nearly everything but the thump.</summary>
        /// <param name="blocked">0 in plain sight, 1 with solid stone between.</param>
        public static float Cutoff(float distance, float blocked)
        {
            float air = Clear * (float)Math.Exp(-Math.Max(0f, distance - 8f) / 48f);
            air = Math.Max(1500f, air);
            if (blocked <= 0f) return air;
            float walled = 900f;
            return (float)Math.Exp(Math.Log(air) + (Math.Log(Math.Min(air, walled)) - Math.Log(air)) * Math.Min(1f, blocked));
        }

        public static float WallGain(float blocked) => 1f - 0.45f * Math.Min(1f, Math.Max(0f, blocked));

        public static float Delay(float distance) => distance < 12f ? 0f : Math.Min(LongestDelay, distance / SpeedOfSound);

        /// <summary>How much of a shot is its far recording: none within 25 m, all of it from 80 m on.</summary>
        public static float FarShare(float distance)
        {
            float t = Math.Min(1f, Math.Max(0f, (distance - 25f) / 55f));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Two sounds that share their loudness keep it: the pair for a share of 0 to 1.</summary>
        public static (float near, float far) Crossfade(float share) =>
            ((float)Math.Cos(share * Math.PI * 0.5), (float)Math.Sin(share * Math.PI * 0.5));
    }

    /// <summary>Which take comes next: never the last two, and every one is heard before long.</summary>
    public struct TakePicker
    {
        int _last, _before;
        uint _dice;

        public TakePicker(uint seed)
        {
            _last = _before = -1;
            _dice = seed | 1u;
        }

        public int Next(int count)
        {
            if (count <= 1) return 0;
            if (_dice == 0) { _dice = 0x9E3779B9; _last = _before = -1; }
            int pick;
            do
            {
                _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
                pick = (int)((_dice >> 8) % (uint)count);
            } while (pick == _last || count > 3 && pick == _before);
            _before = _last;
            _last = pick;
            return pick;
        }
    }

    /// <summary>Who gets a loudspeaker when all of them are busy.</summary>
    public sealed class VoiceTable
    {
        public struct Voice
        {
            public string Name;
            public float Worth, Until;
        }

        readonly Voice[] _voices;

        public VoiceTable(int voices) => _voices = new Voice[voices];

        public int Count => _voices.Length;
        public ref Voice this[int i] => ref _voices[i];

        /// <summary>The loudspeaker to use, or -1 when everything that plays matters more. What was on it is cut.</summary>
        /// <param name="matters">Below 1 for whoever decides no fight: theirs never takes the place of a player's.</param>
        /// <param name="gain">How loud it arrives: a cannon a mile off is worth less than a step behind the door.</param>
        public int Take(string name, in SoundSpec spec, float gain, float now, float length, float matters = 1f)
        {
            float worth = spec.Weight * (0.35f + 0.65f * gain) * matters;
            int same = 0, weakestSame = -1, free = -1, weakest = -1;
            for (int i = 0; i < _voices.Length; i++)
            {
                ref Voice v = ref _voices[i];
                if (v.Until <= now) { if (free < 0) free = i; continue; }
                if ((object)v.Name == name || v.Name == name)
                {
                    same++;
                    if (weakestSame < 0 || Left(in v, now) < Left(in _voices[weakestSame], now)) weakestSame = i;
                }
                if (weakest < 0 || Left(in v, now) < Left(in _voices[weakest], now)) weakest = i;
            }
            // so many of one name are enough: the next takes the place of the faintest, unless it matters clearly less itself
            if (same >= spec.Most && worth < Left(in _voices[weakestSame], now) * 0.6f) return -1;
            int pick = same >= spec.Most ? weakestSame : free;
            if (pick < 0)
            {
                if (weakest < 0 || Left(in _voices[weakest], now) > worth) return -1;
                pick = weakest;
            }
            _voices[pick] = new Voice { Name = name, Worth = worth, Until = now + length };
            return pick;
        }

        /// <summary>A sound that has nearly died away is worth little, whatever it was.</summary>
        static float Left(in Voice v, float now) => v.Worth * Math.Min(1f, 0.15f + (v.Until - now) * 2f);
    }

    /// <summary>Rooms and voices step back while a gun or a blast speaks, and come back slowly.</summary>
    public struct Ducker
    {
        float _down;

        /// <param name="by">0 to 1: how far everything soft steps back.</param>
        public void Push(float by) { if (by > _down) _down = Math.Min(0.75f, by); }

        public void Step(float dt) => _down = Math.Max(0f, _down - dt * 0.9f);

        public float Gain => 1f - _down;
    }
}
