using Sapien.Sound;

namespace Sapien.Game;

/// <summary>Writes what a scripted run sounds like, and which sounds it was made of. Nothing is played.</summary>
sealed class SoundFilm
{
    readonly SoundEngine _sound;
    readonly List<float> _heard = [];
    readonly SortedDictionary<string, int> _names = [];
    readonly float[] _piece;

    /// <param name="dt">Seconds between two pictures; <see cref="Take"/> once for each.</param>
    public SoundFilm(SoundEngine sound, float dt)
    {
        (_sound, _piece) = (sound, new float[(int)MathF.Round(Mixer.Rate * dt) * 2]);
        sound.Started = name => _names[name] = _names.GetValueOrDefault(name) + 1;
    }

    public void Take() { _sound.Mixer.Render(_piece); _heard.AddRange(_piece); }

    public void Save(string path)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = _heard.Count * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(Mixer.Rate); w.Write(Mixer.Rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
        foreach (float f in _heard) w.Write((short)(Math.Clamp(f, -1f, 1f) * 32767f));
        Console.WriteLine("Heard: " + string.Join(", ", _names.Select(n => $"{n.Key} {n.Value}")));
    }
}
