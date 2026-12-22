using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Skills;
using Sapien.Zone;

namespace Sapien.Sound;

/// <summary>
/// What weapons, skills and blows sound like. The game says what happened, once, where it draws the same thing, so that
/// what is seen is heard and nothing is heard that could not be seen; which files that means is decided here.
/// </summary>
public sealed class FightSounds
{
    /// <summary>Seconds from the start of a whoosh file to its loudest moment (Blender/sound/sfx.py).</summary>
    const float SwingLead = 0.08f, BigSwingLead = 0.12f;
    /// <summary>A round that passes nearer than this is heard going by (metres).</summary>
    const float NearMiss = 3.5f;

    readonly SoundEngine _sound;
    readonly BodySounds? _bodies;
    Voice _answer, _street;
    float _now, _swung = -10f, _blow = -10f, _hit = -10f, _dry = -10f;

    /// <param name="bodies">Who strains when a great blade is swung; null for a silent throat.</param>
    public FightSounds(SoundEngine sound, BodySounds? bodies = null) { _sound = sound; _bodies = bodies; }

    /// <summary>Once a frame.</summary>
    public void Frame(float dt) => _now += dt;

    // ------------------------------------------------------------------ guns

    /// <summary>A gun's trigger. Call it for every round that leaves a barrel, on every computer that sees it.</summary>
    /// <param name="end">Where the round stopped.</param>
    /// <param name="met">What it stopped in; null when that was a body (<see cref="Blow"/>) or nothing at all.</param>
    /// <param name="roundsLeft">Own guns only: the last sixth of a magazine sounds hollow.</param>
    public void Gun(bool own, WeaponKind gun, Vector3 muzzle, Vector3 end, Matter? met, int roundsLeft = int.MaxValue / 6, int magazine = 1, GunVoice? voice = null)
    {
        voice ??= gun switch { WeaponKind.Pistol => GunVoice.Pistol, WeaponKind.Bellringer => GunVoice.Prize, _ => GunVoice.Rifle };
        if (met is { } matter) Meets(matter, end);
        if (!own)
        {
            _sound.Shot(voice, muzzle);
            PassBy(muzzle, end);
            return;
        }
        _sound.Own(voice.Shot);
        _sound.Own("Shell", 1f, 1f, 0.42f); // about when the case has fallen from the hip
        // What the place answers starts afresh with each round, so that a burst stays crisp.
        _sound.Stop(_answer);
        _sound.Stop(_street);
        if (_sound.Room.Closed > 0.5f) _answer = _sound.Own(voice.TailIn);
        else
        {
            var (open, street) = Hearing.Crossfade(_sound.Between);
            if (open > 0.05f) _answer = _sound.Own(voice.Tail, open);
            if (street > 0.05f) _street = _sound.Own(voice.TailStreet, street);
            _sound.Answer(voice, muzzle);
        }
        _sound.Duck(0.35f);
        if (roundsLeft * 6 <= magazine) _sound.Own("LowClick", 0.65f);
    }

    /// <summary>The trigger was pulled on an empty magazine.</summary>
    public void Dry()
    {
        if (_now - _dry < 0.15f) return;
        _dry = _now;
        _sound.Own("Dry");
    }

    /// <summary>The player's own hands: the names the first person poses give out (MagOut, BoltHome, BowDraw, ...).</summary>
    public void Hands(string name) => _sound.Own(name, name switch { "BowDraw" => 0.5f, "ArrowNock" => 0.35f, "BowShot" => 0.95f, _ => 0.8f });

    /// <summary>The crack of a round that nearly was for you, from the point where it was nearest.</summary>
    void PassBy(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float length = way.Length();
        if (length < 6f) return;
        way /= length;
        float along = Vector3.Dot(_sound.Ear - from, way);
        if (along < 5f || along > length + 1f) return;
        Vector3 near = from + way * along;
        if ((near - _sound.Ear).LengthSquared() < NearMiss * NearMiss) _sound.At("Flyby", near);
    }

    /// <summary>A round stops in something that is no body; now and then it goes on, singing.</summary>
    public void Meets(Matter matter, Vector3 at)
    {
        _sound.At(BulletIn(matter), at);
        if (matter is not (Matter.Stone or Matter.Metal) || (_met = _met * 5 + 3 & 15) >= 3) return;
        _sound.At("Ricochet", at, 1f, 1f, 0.02f);
    }
    int _met;

    /// <summary>The prize's slug bites and stays: each rings a step higher.</summary>
    /// <param name="slugs">How many are in there now, from 1.</param>
    public void Stuck(int slugs, Vector3 at) => _sound.At("PrizeStick", at, take: Math.Clamp(slugs, 1, 8) - 1);

    /// <summary>The bolt slams home and all of them go off.</summary>
    public void Tolled(int slugs, Vector3 at)
    {
        _sound.Duck(0.5f);
        _sound.At("PrizeToll", at, 0.8f + 0.025f * Math.Min(slugs, 8), take: slugs < 3 ? 0 : slugs < 6 ? 1 : 2);
        _sound.Answer(GunVoice.Prize, at);
    }

    public static string BulletIn(Matter matter) => matter switch
    {
        Matter.Wood => "BulletWood",
        Matter.Metal => "BulletMetal",
        Matter.Cloth => "BulletCloth",
        Matter.Earth or Matter.Water => "BulletDirt",
        _ => "BulletStone",
    };

    // ------------------------------------------------------------------ skills

    /// <summary>
    /// The player at this computer starts a skill or an attack (AbilityEventType.Started). The whoosh begins before the
    /// blow: a blade needs that long to arrive.
    /// </summary>
    /// <param name="windup">Seconds until the skill does what it does.</param>
    public void Started(ushort skill, WeaponKind held, Hand hand, float windup, bool channeled, int body = 0)
    {
        WeaponFamily family = WeaponCatalog.Family(held);
        if (skill == SkillIds.Attack && family == WeaponFamily.Melee)
        {
            bool big = IsBig(held);
            _swung = _now;
            _sound.Own(SwingOf(held, hand), 1f, PitchOf(held), MathF.Max(0f, windup - (big ? BigSwingLead : SwingLead)));
            if (big) _bodies?.Strain(body);
        }
        else if (skill == SkillIds.FragGrenade) { _sound.Own("Cloth"); _sound.Own("GrenadePin", after: 0.09f); } // the hand comes up, then the pin
        else if (channeled && family == WeaponFamily.Gun) _sound.Own("BoltBack", 0.8f, 0.9f); // something else goes into the chamber
        else if (channeled || family == WeaponFamily.Focus && windup >= 0.2f) _sound.Own("SpellCast");
    }

    static bool IsBig(WeaponKind w) => w is WeaponKind.Greatsword or WeaponKind.Hammer;
    static string SwingOf(WeaponKind w, Hand hand) => IsBig(w) ? "SwingBig" : w == WeaponKind.Dagger || hand == Hand.Off ? "Stab" : "Swing";
    static float PitchOf(WeaponKind w) => w == WeaponKind.Hammer ? 0.88f : 1f;

    /// <summary>The one-shot pictures of a skill, by the names the rules give them (ISkillWorld.Cue).</summary>
    /// <param name="main">What the caster holds in the main hand, <paramref name="off"/> in the other.</param>
    /// <param name="body">Whose body it is, as in <see cref="BodySeen.Id"/>.</param>
    public void Cue(string cue, Vector3 at, bool own, WeaponKind main, WeaponKind off = WeaponKind.Unarmed, int body = 0)
    {
        switch (cue)
        {
            case "slash":
            case "stab":
                if (own && _now - _swung < 0.7f) return; // began to sound with the arm
                WeaponKind w = cue == "stab" ? off : main;
                _sound.By(own, cue == "stab" ? "Stab" : SwingOf(w, Hand.Main), at, 1f, PitchOf(w));
                if (!own && cue == "slash" && IsBig(w)) _bodies?.Strain(body);
                break;
            case "dash": _sound.By(own, "Dash", at); break;
            case "impulse":
            case "vault": _sound.By(own, "AirJump", at, 1.2f); break;
            case "slam": _sound.By(own, "LandHard", at); _sound.At("BreakStone", at, 0.7f); break;
            case "blink-out": _sound.By(own, "Blink", at); break;
            case "blink-in": _sound.By(own, "Blink", at, 0.6f); break;
            case "grapple":
            case "perch": _sound.At("Rope", at); _sound.At("ArrowHit", at); break;
            case "release": _sound.By(own, "Rope", at, 0.6f); break;
            case "glimmer": _sound.By(own, "Heal", at); break;
            case "decoy": _sound.By(own, "Smoke", at, 0.7f); break;
            case "deflect": _sound.By(own, "BladeDraw", at); break;
            case "rain": _sound.At("SpellCast", at); break;
            case "point":
            case "command": _sound.By(own, "SpellCast", at, 0.5f, 1.2f); break;
            case "miss": _sound.By(own, "Stab", at, 0.6f); break;
            case "slide": _sound.By(own, "SlideLong", at); break;
            case "roll": _sound.By(own, "Roll", at, 0.7f); break;
            case "blastjump": Thing("Blast", at); break;
            case "cover": Thing("PlateDown", at); break;
            case "concussion": _sound.Duck(0.6f); _sound.At("Concussion", at); _sound.Answer(GunVoice.Rifle, at); break;
        }
    }

    /// <summary>A shot leaves the hand. A gun's trigger is not among these (<see cref="Gun"/>).</summary>
    /// <param name="firstPerson">The own bow is in view: its string is heard through <see cref="Hands"/>.</param>
    public void Launched(WeaponKind weapon, ShotStyle shot, Vector3 at, bool own, bool firstPerson = false)
    {
        if (shot is ShotStyle.Orb or ShotStyle.Trap or ShotStyle.Flask or ShotStyle.Keg or ShotStyle.Frag) { _sound.By(own, "Stab", at, 0.8f, 0.85f); return; }
        if (shot == ShotStyle.Rope) _sound.By(own, "Rope", at);
        bool heavy = shot == ShotStyle.Heavy;
        switch (WeaponCatalog.Family(weapon))
        {
            case WeaponFamily.Bow: if (!own || !firstPerson) _sound.By(own, "BowShot", at, 1f, heavy ? 0.86f : 1f); break;
            case WeaponFamily.Gun: _sound.By(own, weapon == WeaponKind.Pistol ? "PistolShot" : "RifleShot", at, 0.8f, heavy ? 0.88f : 1f); break;
            case WeaponFamily.Focus: _sound.By(own, "SpellShot", at, 1f, heavy ? 0.85f : 1f); break;
            default: _sound.By(own, "Swing", at); break;
        }
    }

    /// <summary>A shot ends.</summary>
    public void Stopped(WeaponKind weapon, ShotStyle shot, ShotEnd how, Vector3 at)
    {
        if (how is ShotEnd.None or ShotEnd.Expired || shot is ShotStyle.Keg or ShotStyle.Frag) return; // powder has its own (Thing)
        if (how == ShotEnd.Deflected) { _sound.At("HitMetal", at, 0.7f, 1.2f); return; }
        switch (shot)
        {
            case ShotStyle.Smoke: _sound.At("Smoke", at); return;
            case ShotStyle.Flask: _sound.At("BreakClay", at); _sound.At("SpellHit", at, 0.7f); return;
            case ShotStyle.Lob: _sound.At("SpellBig", at); _sound.Duck(0.3f); return;
            case ShotStyle.Trap: _sound.At("HitMetal", at, 0.4f, 1.3f); return;
        }
        bool body = how == ShotEnd.Target;
        switch (WeaponCatalog.Family(weapon))
        {
            case WeaponFamily.Bow: _sound.At("ArrowHit", at); if (body) _sound.At("HitFlesh", at, 0.5f, 1.15f); break;
            case WeaponFamily.Gun: _sound.At(body ? "BulletFlesh" : "BulletStone", at); break;
            case WeaponFamily.Focus: _sound.At("SpellHit", at); break;
            default: _sound.At(body ? "HitBlade" : "HitMetal", at, 0.8f); break;
        }
    }

    /// <summary>A bolt jumps to a target, or a beam stays on it (then once every frame).</summary>
    public void Bolt(Vector3 to, bool beam)
    {
        if (beam) _sound.Hold("SpellBeam", to);
        else _sound.At("SpellHit", to, 0.9f, 1.1f);
    }

    /// <summary>The gunner's things: GrenadeBounce, KegLand, PlateDown, PlateHit, Blast, Pierce.</summary>
    public void Thing(string name, Vector3 at)
    {
        if (name == "Blast") { _sound.Duck(0.6f); _sound.Answer(GunVoice.Prize, at, 1.3f, 0.8f); }
        _sound.At(name, at, name switch { "GrenadeBounce" => 0.6f, "KegLand" => 0.7f, "PlateHit" or "PlateDown" => 0.8f, _ => 1f });
    }

    /// <summary>The round that goes through everything.</summary>
    public void Pierced(bool own, Vector3 at)
    {
        _sound.Duck(0.45f);
        _sound.By(own, "Pierce", at);
        _sound.Answer(GunVoice.Prize, at);
    }

    // ------------------------------------------------------------------ blows

    /// <summary>A blow or a round lands in a body, wherever it was dealt. Damage over time is not a blow.</summary>
    /// <param name="weapon">What dealt it; null for a creature's teeth.</param>
    /// <param name="onMe">The player at this computer was struck.</param>
    public void Blow(WeaponKind? weapon, MobKind struck, Vector3 at, bool onMe, bool weakSpot = false)
    {
        if (onMe) _sound.Own("Struck");
        if (weapon is not { } w) { _sound.By(onMe, "HitFlesh", at); return; }
        WeaponFamily family = WeaponCatalog.Family(w);
        if (family is WeaponFamily.Bow or WeaponFamily.Focus) return; // the shot itself is heard where it stops
        _blow = _now;
        _sound.By(onMe, family != WeaponFamily.Gun ? BodyOf(struck, w) : struck is MobKind.SmugglerBruiser or MobKind.BellWarden && !weakSpot ? "BulletPlate" : "BulletFlesh", at, onMe ? 0.6f : 1f);
    }

    /// <summary>The mark in the crosshair of the player who hit something: at once when a round is seen to hit.</summary>
    public void Marked(bool weakSpot)
    {
        _hit = _now;
        _sound.Own(weakSpot ? "HitWeak" : "Hit");
    }

    /// <summary>The server has counted the player's hit. What was heard when it was seen is not heard twice.</summary>
    /// <param name="struck">What it was and where, if known here; used when no blow was heard for it.</param>
    public void Confirmed(bool weakSpot, bool kill, WeaponKind held, MobKind struck, Vector3 at)
    {
        if (_now - _blow > 0.25f && WeaponCatalog.Family(held) == WeaponFamily.Melee) Blow(held, struck, at, false);
        if (kill) { _sound.Own("Kill"); return; }
        if (_now - _hit < 0.5f) return;
        _hit = _now;
        _sound.Own(weakSpot ? "HitWeak" : "Hit", 0.8f);
    }

    /// <summary>What it is made of decides, then what hit it.</summary>
    public static string BodyOf(MobKind struck, WeaponKind weapon) => struck switch
    {
        MobKind.Bonewalker => "HitBone",
        MobKind.BurrowBeetle => "HitStone",
        MobKind.BellWarden => "HitMetal",
        _ => weapon is WeaponKind.Hammer or WeaponKind.Unarmed ? "HitFlesh" : "HitBlade",
    };
}
