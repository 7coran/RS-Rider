using System.Numerics;
using Sapien.Dungeon;
using Sapien.Mobs;
using Sapien.Sound;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>What creatures of <see cref="FoeStage"/> say and do as this player hears it, in the dungeon or on a street. Nothing is made up: a voice is always somebody.</summary>
sealed class CreatureSounds
{
    /// <summary>What a creature was last heard doing.</summary>
    struct Known { public byte Barks; public int Struck; public bool Dead, Carried; public float Idle; public int Seen, Stage, Wound, Fell; public Voice Wind, Drag; }

    const float Mouth = 1.6f, IdleLeast = 5f, IdleMost = 11f;

    readonly SoundEngine _sound;
    readonly ISolids _solids;
    readonly FoeSounds _foes;
    readonly Dictionary<int, Known> _known = [];
    readonly List<int> _gone = [];
    readonly Random _dice = new();
    int _frame;

    public readonly Task Loading;

    public CreatureSounds(SoundEngine sound, ISolids solids)
    {
        (_sound, _solids, _foes) = (sound, solids, new(sound));
        Loading = _foes.Load();
    }

    float Pause => IdleLeast + (IdleMost - IdleLeast) * _dice.NextSingle();

    /// <param name="shown">The tick others are drawn at: a blow is heard when it is seen.</param>
    public void Frame(IReadOnlyList<BodyNews> others, double shown, float dt)
    {
        _frame++;
        foreach (var o in others) if (o.Foe.Id != 0) Creature(in o, (int)shown, dt);
        _gone.Clear();
        foreach (var (id, k) in _known) if (k.Seen != _frame) _gone.Add(id);
        foreach (int id in _gone) _known.Remove(id);
    }

    void Creature(in BodyNews o, int shown, float dt)
    {
        ref readonly var f = ref o.Foe;
        var mouth = o.Feet + Vector3.UnitY * Mouth;
        bool dead = f.State == MobState.Dead;
        if (!_known.TryGetValue(f.Id, out var k))
        {
            _known[f.Id] = new() { Barks = f.Barks, Struck = f.Strike, Dead = dead, Carried = f.Carried, Stage = f.Stage, Idle = Pause, Seen = _frame };
            return;
        }
        k.Seen = _frame;
        if (dead)
        {
            if (!k.Dead) { _sound.Stop(k.Wind); _sound.Stop(k.Drag); _foes.Does(f.Id, f.Kind, FoeDoes.Fall, mouth); }
            k.Dead = true;
            _known[f.Id] = k;
            return;
        }
        k.Dead = false;
        _foes.Move(f.Id, mouth);
        if (f.Barks != k.Barks)
        {
            k.Barks = f.Barks;
            if (f.Bark == Bark.Reloading) _sound.At("MagOut", mouth - Vector3.UnitY * 0.4f, 1.2f);  // out of shots: the moment to go for them
            else _foes.Says(f.Id, f.Kind, f.Bark, f.Barks, mouth);
            k.Idle = Pause;
        }
        // a great blow is heard for as long as it is wound up, and stops short when it is broken off
        if (f.State == MobState.Windup && f.Shape != AttackShape.Bolt && f.Strike != k.Wound && shown >= f.Start)
        {
            k.Wound = f.Strike;
            k.Wind = _foes.Winds(f.Kind, f.Attack, mouth, (f.Strike - shown) / 60f);
            k.Drag = shown - f.Start < 15 ? _foes.Drags(f.Kind, f.Attack, o.Feet) : default;
        }
        else if (_sound.Playing(k.Wind)) { if (f.State == MobState.Windup) _sound.Move(k.Wind, mouth); else if (shown < k.Wound - 3) { _sound.Stop(k.Wind); _sound.Stop(k.Drag); } }
        // the long blow ends in the ground, a step ahead of him
        if (FoeSounds.IsLong(f.Kind, f.Attack) && k.Wound == f.Strike && k.Fell != f.Strike && shown >= f.Strike)
        {
            k.Fell = f.Strike;
            if (shown - f.Strike < 15 && f.State is MobState.Windup or MobState.Recover) _foes.Does(f.Id, f.Kind, FoeDoes.Slam, o.Feet + Maths.Look(o.Yaw, 0f) * 1.8f);
        }
        // The Mourner and the Warden are heard as a blow begins, others when it is about to land. A shot has its own word from the server.
        bool warns = f.Kind is MobKind.Mourner or MobKind.BellWarden;
        int from = warns ? f.Start : f.Strike - 7;
        if (f.Strike != k.Struck && shown >= from)
        {
            k.Struck = f.Strike;
            // one that was broken off is not heard; one that came in late is let go
            if (shown - from < 15 && f.State is MobState.Windup or MobState.Recover && f.Shape != AttackShape.Bolt) _foes.Does(f.Id, f.Kind, FoeDoes.Swing, mouth);
        }
        if (k.Carried && !f.Carried && f.Kind == MobKind.BellWarden) _foes.Does(f.Id, f.Kind, FoeDoes.Slam, o.Feet);
        // The end of a stage: something in it breaks.
        if (f.Stage > k.Stage) _foes.Does(f.Id, f.Kind, FoeDoes.Slam, mouth);
        k.Stage = f.Stage;
        k.Carried = f.Carried;
        if ((k.Idle -= dt) <= 0f)
        {
            k.Idle = Pause;
            // The Mourner falls silent once it has chosen somebody: that is the sign to turn round.
            if (f.Mood != FoeMood.Asleep && (f.Kind != MobKind.Mourner || f.Mood is FoeMood.Calm or FoeMood.Wary)) _foes.Does(f.Id, f.Kind, FoeDoes.Idle, mouth);
        }
        _known[f.Id] = k;
    }

    /// <summary>Their guns are older than the player's and lower: a lookout's long one, the others' pistols.</summary>
    void Fired(MobKind kind, Vector3 at)
    {
        if (kind == MobKind.SmugglerLookout) _sound.Shot(GunVoice.Rifle, at, 0.86f);
        else _sound.Shot(GunVoice.Pistol, at, 0.92f);
    }

    /// <summary>What the server says a creature did at one moment.</summary>
    public void Hear(in FoeEvent e, IReadOnlyList<BodyNews> others)
    {
        switch (e.Kind)
        {
            case FoeEventKind.Fired:
                foreach (var o in others) if (o.Foe.Id == e.Foe) { Fired(o.Foe.Kind, e.At); return; }
                Fired(MobKind.SmugglerLookout, e.At);   // from somebody too far off to be drawn
                break;
            case FoeEventKind.Struck:
                _sound.At(FightSounds.BulletIn(_solids.Ray(e.At - e.To * 0.4f, e.To, 0.8f, out var wall) ? Walls.MatterOf(wall.Surface) : Matter.Stone), e.At);
                break;
            case FoeEventKind.Passed: _sound.At("Flyby", e.At); break;
            case FoeEventKind.Threw: _sound.At("Swing", e.At); break;
            case FoeEventKind.Fire: _sound.At("BreakClay", e.At); _sound.At("SpellHit", e.At, 0.8f, 0.7f); break;
        }
    }
}
