using System.Numerics;

namespace Sapien.Sound;

/// <summary>The files of one gun (Blender/sound/shots.py and street.py).</summary>
public sealed class GunVoice(string name, string? walls = null)
{
    public readonly string Shot = name + "Shot", Far = name + "Far", Tail = name + "Tail", TailIn = name + "TailIn";
    /// <summary>What a row of houses gives back: one wall, and everything after the first answers.</summary>
    public readonly string TailStreet = (walls ?? name) + "TailStreet", Slap = (walls ?? name) + "Slap";

    public static readonly GunVoice Rifle = new("Rifle"), Pistol = new("Pistol", "Rifle"), Prize = new("Prize");
}

/// <summary>
/// A shot in the open is answered by every large wall around, each from its own side and as late as sound needs to go
/// there and back: a house front eight metres off is a slap, the church at the end of the street a second shot.
/// One long ray a frame keeps the walls known.
/// </summary>
sealed class WallAnswer(SoundEngine sound, SoundRay? ray)
{
    const int Ways = 20, Most = 4;
    const float Reach = 170f;
    /// <summary>Nearer than this a wall is one with the shot.</summary>
    const float Least = 2.5f;
    /// <summary>A wall this near stands in a street (metres), and this share of all ways makes one of it.</summary>
    const float House = 22f;

    readonly float[] _far = new float[Ways];
    readonly bool[] _used = new bool[Ways];
    int _next, _known;
    float _between;

    static Vector3 Way(int i) { float a = i * MathF.Tau / Ways; return new(MathF.Cos(a), 0.05f, MathF.Sin(a)); }

    /// <summary>0 in an open field, 1 between houses on both sides.</summary>
    public float Between => _between;

    public void Forget() => _known = _next = 0;

    public void Frame()
    {
        if (ray == null) return;
        _far[_next] = ray(sound.Ear, Way(_next), Reach, out var hit) ? hit.Far : 0f;
        _next = (_next + 1) % Ways;
        if (_known < Ways) { _known++; return; }
        // what counts is a wall and another one across from it
        int pairs = 0;
        for (int i = 0; i < Ways / 2; i++) if (_far[i] is > 0f and < House && _far[i + Ways / 2] is > 0f and < House) pairs++;
        float now = Math.Clamp((pairs - 1) / 4f, 0f, 1f);
        _between += (now - _between) * 0.06f;
    }

    /// <summary>The walls give back what was fired at <paramref name="from"/>.</summary>
    public void Shot(string slap, Vector3 from, float loud, float pitch = 1f)
    {
        if (_known < Ways) return;
        Array.Clear(_used);
        for (int n = 0; n < Most; n++)
        {
            int best = -1;
            for (int i = 0; i < Ways; i++) if (!_used[i] && _far[i] >= Least && (best < 0 || _far[i] < _far[best])) best = i;
            if (best < 0) return;
            // the same front to the left and right of its nearest point is one wall
            for (int k = -2; k <= 2; k++) _used[(best + k + Ways) % Ways] = true;
            var wall = sound.Ear + Way(best) * _far[best];
            float there = Vector3.Distance(from, wall), back = _far[best];
            // the engine lets a far sound come late by itself; here the whole way counts
            float after = (there + back) / Hearing.SpeedOfSound - Hearing.Delay(back);
            sound.At(slap, wall, loud * MathF.Pow(8f / MathF.Max(8f, there + back), 0.25f), pitch, MathF.Max(0f, after));
        }
    }
}
