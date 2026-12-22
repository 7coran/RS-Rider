using System.Numerics;
using Sapien.Dungeon;
using Sapien.Zone;

namespace Sapien.Sound;

/// <summary>What a creature does that can be heard besides talking.</summary>
public enum FoeDoes : byte { Swing, Shot, Whistle, Idle, Rise, Fall, Slam, Toll, Wind, Drag, Count }

/// <summary>
/// The voices of those who live in an extraction dungeon (sound/creatures). The game says who does what; people let each
/// other finish, a line follows whoever says it, and it breaks off when they fall.
/// </summary>
public sealed class FoeSounds
{
    const int Most = 14, Barks = (int)Bark.Pinned + 1, First = (int)MobKind.SmugglerHand, Kinds = (int)MobKind.BellWarden + 1;
    static readonly string[] Speakers = { "Low", "Dry", "Old", "Big" };
    const int Big = 3;

    static readonly string[] Lines = MakeLines();
    struct Said { public Voice Voice; public int Who; public Vector3 At; }

    readonly SoundEngine _sound;
    readonly string?[] _does = new string?[Kinds * (int)FoeDoes.Count];
    readonly Said[] _said = new Said[Most];

    public FoeSounds(SoundEngine sound)
    {
        _sound = sound;
        for (int k = First; k < Kinds; k++)
            for (int d = 0; d < (int)FoeDoes.Count; d++)
            {
                string own = Name(((MobKind)k).ToString(), (FoeDoes)d), crew = Name("Smuggler", (FoeDoes)d), any = Name("Any", (FoeDoes)d);
                _does[k * (int)FoeDoes.Count + d] = sound.Has(own) ? own : k <= (int)MobKind.SmugglerBruiser && sound.Has(crew) ? crew : sound.Has(any) ? any : null;
            }
    }

    static string Name(string who, FoeDoes what) => who + "_" + what + "_";

    static string[] MakeLines()
    {
        var all = new string[Speakers.Length * Barks];
        for (int s = 0; s < Speakers.Length; s++) for (int b = 0; b < Barks; b++) all[s * Barks + b] = Speakers[s] + "_" + (Bark)b + "_";
        return all;
    }

    /// <summary>What the dungeon needs, while its level loads.</summary>
    public Task Load() => _sound.Load(SoundSheet.Creatures);

    /// <summary>Whose voice it is: the same for everybody who hears it.</summary>
    public static int SpeakerOf(MobKind kind, int id) => kind == MobKind.SmugglerBruiser ? Big : (int)((uint)id % Big);

    /// <summary>A creature says or does something: call it once, when <see cref="Foe"/>'s bark changes.</summary>
    /// <param name="tick">When it was said: it chooses the line, so that everybody hears the same words.</param>
    public void Says(int id, MobKind kind, Bark bark, int tick, Vector3 mouth)
    {
        switch (bark)
        {
            case Bark.None: return;
            case Bark.Whistle: Does(id, kind, FoeDoes.Whistle, mouth); return;
            case Bark.Rise: Does(id, kind, FoeDoes.Rise, mouth); return;
            case Bark.Toll: Does(id, kind, FoeDoes.Toll, mouth); return;
        }
        if ((uint)bark >= Barks) return;
        bool loud = IsShout(bark);
        int free = 0;
        for (int i = 0; i < Most; i++)
        {
            ref Said s = ref _said[i];
            if (!_sound.Playing(s.Voice)) { s.Who = 0; free = i; continue; }
            if (s.Who == id) { _sound.Stop(s.Voice); s.Who = 0; free = i; }
            // Unless there is something to shout about.
            else if (!loud && (s.At - mouth).LengthSquared() < 144f) return;
        }
        Voice voice = _sound.At(Lines[SpeakerOf(kind, id) * Barks + (int)bark], mouth, take: tick * 7919 >> 3 & 0xFFFF);
        if (_sound.Playing(voice)) _said[free] = new Said { Voice = voice, Who = id, At = mouth };
    }

    public static bool IsShout(Bark bark) => bark is Bark.Contact or Bark.Flanking or Bark.Help or Bark.ManDown or Bark.Hurt or Bark.Flask or Bark.Pinned;

    /// <summary>Everything else. The Mourner and the Warden are heard as a blow begins, others when it is about to land.</summary>
    public void Does(int id, MobKind kind, FoeDoes what, Vector3 at)
    {
        if ((int)kind is < First or >= Kinds) return;
        if (what == FoeDoes.Fall) Hush(id);
        if (_does[(int)kind * (int)FoeDoes.Count + (int)what] is { } name) _sound.At(name, at);
    }

    /// <summary>A great blow is being wound up: the growl climbs until it falls, however long that takes.</summary>
    /// <param name="attack">Which of its attacks (<see cref="Foe.Attack"/>).</param>
    /// <param name="seconds">From now until the blow.</param>
    /// <returns>To be stopped when somebody breaks it off.</returns>
    public Voice Winds(MobKind kind, int attack, Vector3 at, float seconds)
    {
        if ((int)kind is < First or >= Kinds || _does[(int)kind * (int)FoeDoes.Count + (int)FoeDoes.Wind] is not { } name || seconds < 0.25f) return default;
        // before the growl of the long blow there is the maul to be heard
        float pitch = Math.Clamp(Climb / seconds, IsLong(kind, attack) ? 0.8f : 0.62f, 1.35f);
        return _sound.At(name, at, 1f, pitch, MathF.Max(0f, seconds - Climb / pitch));
    }
    /// <summary>The bruiser's long blow: he drags the maul back over the ground, and it comes down on it (<see cref="FoeDoes.Drag"/>, <see cref="FoeDoes.Slam"/>).</summary>
    public static bool IsLong(MobKind kind, int attack) => kind == MobKind.SmugglerBruiser && attack == 3;

    /// <summary>What begins together with <see cref="Winds"/>, if this blow has something: to be stopped with it.</summary>
    public Voice Drags(MobKind kind, int attack, Vector3 at) =>
        IsLong(kind, attack) && _does[(int)kind * (int)FoeDoes.Count + (int)FoeDoes.Drag] is { } name ? _sound.At(name, at) : default;

    /// <summary>Seconds from the start of the file to its height (Blender/sound/fight.py).</summary>
    const float Climb = 0.80f;

    /// <summary>Where a speaker's mouth is now: every frame, for those who are drawn.</summary>
    public void Move(int id, Vector3 mouth)
    {
        for (int i = 0; i < Most; i++)
        {
            ref Said s = ref _said[i];
            if (s.Who != id || (s.At - mouth).LengthSquared() < 0.04f) continue;
            s.At = mouth;
            _sound.Move(s.Voice, mouth);
        }
    }

    void Hush(int id)
    {
        for (int i = 0; i < Most; i++)
            if (_said[i].Who == id) { _sound.Stop(_said[i].Voice); _said[i].Who = 0; }
    }
}
