using System;
using System.IO;
using NVorbis;

namespace Sapien.Sound
{
    /// <summary>A sound held in memory: 16 bit, one or two channels side by side.</summary>
    public sealed class Clip
    {
        public readonly string Name;
        public readonly short[] Data;
        public readonly int Channels, Rate, Frames;

        public Clip(string name, short[] data, int channels, int rate)
        {
            if (channels is < 1 or > 2) throw new InvalidDataException($"{name}: {channels} channels");
            Name = name; Data = data; Channels = channels; Rate = rate; Frames = data.Length / channels;
        }

        public float Seconds => (float)Frames / Rate;

        public static Clip Load(string path) =>
            path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? Vorbis(path) : Wave(path);

        static Clip Vorbis(string path)
        {
            using var file = new VorbisReader(path);
            var data = new short[checked((int)file.TotalSamples) * file.Channels];
            var part = new float[8192 * file.Channels];
            int at = 0;
            for (int n; at < data.Length && (n = file.ReadSamples(part, 0, part.Length)) > 0;)
                for (int i = 0; i < n && at < data.Length; i++) data[at++] = Short(part[i]);
            return new Clip(Path.GetFileNameWithoutExtension(path), data, file.Channels, file.SampleRate);
        }

        static Clip Wave(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            long end = r.BaseStream.Length;
            if (end < 12 || r.ReadUInt32() != 0x46464952) throw new InvalidDataException(path + ": no wave file");
            r.ReadUInt32();
            if (r.ReadUInt32() != 0x45564157) throw new InvalidDataException(path + ": no wave file");
            int kind = 0, channels = 0, rate = 0, bits = 0;
            while (r.BaseStream.Position + 8 <= end)
            {
                uint id = r.ReadUInt32();
                long size = r.ReadUInt32(), next = Math.Min(end, r.BaseStream.Position + size + (size & 1));
                if (id == 0x20746D66) // "fmt "
                {
                    kind = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadInt16(); bits = r.ReadUInt16();
                    if (kind == 0xFFFE && size >= 26) { r.ReadInt32(); r.ReadInt32(); kind = r.ReadUInt16(); }
                }
                else if (id == 0x61746164) // "data"
                {
                    int width = bits / 8;
                    if (channels == 0 || width == 0) throw new InvalidDataException(path + ": data before its format");
                    byte[] raw = r.ReadBytes((int)Math.Min(size, end - r.BaseStream.Position));
                    var data = new short[raw.Length / width / channels * channels];
                    for (int i = 0, o = 0; i < data.Length; i++, o += width)
                        data[i] = (kind, bits) switch
                        {
                            (1, 16) => BitConverter.ToInt16(raw, o),
                            (1, 24) => (short)(raw[o + 1] | raw[o + 2] << 8),
                            (1, 32) => (short)(BitConverter.ToInt32(raw, o) >> 16),
                            (3, 32) => Short(BitConverter.ToSingle(raw, o)),
                            _ => throw new InvalidDataException($"{path}: format {kind} with {bits} bits"),
                        };
                    return new Clip(Path.GetFileNameWithoutExtension(path), data, channels, rate);
                }
                r.BaseStream.Position = next;
            }
            throw new InvalidDataException(path + ": no data");
        }

        static short Short(float x) => (short)Math.Clamp((int)MathF.Round(x * 32767f), -32768, 32767);
    }
}
