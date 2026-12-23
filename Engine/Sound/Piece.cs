using System;
using System.IO;
using NLayer;
using NVorbis;

namespace Sapien.Sound
{
    /// <summary>A long piece read from disk bit by bit, always as 48 kHz in two channels, whatever the file has: Vorbis (.ogg), MP3 or plain waves.</summary>
    sealed class Piece : IDisposable
    {
        const int Part = 2048;
        readonly VorbisReader? _ogg; readonly MpegFile? _mp3; readonly Clip? _wave;
        readonly int _channels, _rate; readonly long _total;
        readonly float[] _raw;
        /// <summary>Four neighbours of the place read now, both channels; and how far it is between the middle two.</summary>
        readonly float[] _near = new float[8]; double _between = 1;
        int _have, _next, _wavAt; bool _over;

        public static bool Knows(string path) => Path.GetExtension(path).ToLowerInvariant() is ".ogg" or ".mp3" or ".wav";

        public Piece(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mp3": _mp3 = new MpegFile(path); (_channels, _rate, _total) = (_mp3.Channels, _mp3.SampleRate, _mp3.Length / sizeof(float) / _mp3.Channels); break;
                case ".wav": _wave = Clip.Load(path); (_channels, _rate, _total) = (_wave.Channels, _wave.Rate, _wave.Frames); break;
                default: _ogg = new VorbisReader(path); (_channels, _rate, _total) = (_ogg.Channels, _ogg.SampleRate, _ogg.TotalSamples); break;
            }
            if (_rate < 8000 || _total < _rate) throw new InvalidDataException("music is at least a second long");
            _raw = new float[Part * _channels];
        }

        /// <summary>In frames of 48 kHz.</summary>
        public long Length => _total * Mixer.Rate / _rate;

        public void Seek(long frame)
        {
            long at = Math.Clamp(frame * _rate / Mixer.Rate, 0, _total - 1);
            if (_ogg != null) _ogg.SeekTo(at); else if (_mp3 != null) _mp3.Position = at * sizeof(float) * _channels; else _wavAt = (int)at * _channels;
            (_have, _next, _between, _over) = (0, 0, 1, false);
        }

        /// <summary>Fills both channels; fewer frames than asked for only at the end, then none.</summary>
        public int Read(float[] into, int frames)
        {
            int n = 0;
            if (_rate == Mixer.Rate) { for (; n < frames && Raw(out into[n * 2], out into[n * 2 + 1]); n++) { } return n; }
            double step = (double)_rate / Mixer.Rate;
            for (; n < frames; n++)
            {
                while (_between >= 1)
                {
                    if (!Raw(out float l, out float r)) return n;
                    Array.Copy(_near, 2, _near, 0, 6);
                    (_near[6], _near[7]) = (l, r);
                    _between--;
                }
                float t = (float)_between;
                for (int c = 0; c < 2; c++)
                {
                    float a = _near[c], b = _near[2 + c], d = _near[4 + c], e = _near[6 + c];
                    into[n * 2 + c] = b + 0.5f * t * (d - a + t * (2 * a - 5 * b + 4 * d - e + t * (3 * (b - d) + e - a)));
                }
                _between += step;
            }
            return n;
        }

        bool Raw(out float left, out float right)
        {
            if (_next >= _have)
            {
                int got = _over ? 0 : More() / _channels;
                (_have, _next) = (got, 0);
                if (got <= 0) { _over = true; left = right = 0; return false; }
            }
            left = _raw[_next * _channels];
            right = _channels > 1 ? _raw[_next * _channels + 1] : left;
            _next++;
            return true;
        }

        int More()
        {
            if (_ogg != null) return _ogg.ReadSamples(_raw, 0, _raw.Length);
            if (_mp3 != null) return _mp3.ReadSamples(_raw, 0, _raw.Length);
            int n = Math.Min(_raw.Length, _wave!.Data.Length - _wavAt);
            for (int i = 0; i < n; i++) _raw[i] = _wave.Data[_wavAt++] / 32768f;
            return n;
        }

        public void Dispose() { _ogg?.Dispose(); _mp3?.Dispose(); }
    }
}
