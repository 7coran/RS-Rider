using System;
using Sapien.Player;

namespace Sapien.Sound
{
    /// <summary>What a foot adds to the sound of the floor.</summary>
    public enum RaceFoot : byte { Plain, Claw, Paw, Bone, Heavy }

    public enum Cry : byte { None, Effort, Pain, Dying }

    /// <summary>
    /// Voices, feet and wings of the races (files: Blender/sound/races.py, sound/races). Only colour:
    /// how far a step or a cry carries is the same for everybody, or some races would be better at hiding.
    /// </summary>
    public static class RaceSounds
    {
        static readonly string?[] Feet = { null, "FootClaw", "FootPaw", "FootBone", "FootHeavy" };
        static readonly string[][] Voices = Build();

        static string[][] Build()
        {
            var all = new string[(int)PlayRace.Count * 2][];
            for (int r = 1; r < (int)PlayRace.Count; r++)
                for (int s = 0; s < 2; s++)
                {
                    string who = (PlayRace)r + (s == 0 ? "Man" : "Woman");
                    all[r * 2 + s] = new[] { who + "Effort", who + "Pain", who + "Dying" };
                }
            return all;
        }

        /// <summary>By the name of the body's files: redorc_m, crocguard_f. Any other body sounds like nobody in particular.</summary>
        public static (PlayRace race, bool woman) Of(string body)
        {
            int cut = body.LastIndexOf('_');
            string name = cut < 0 ? body : body[..cut];
            var race = name == "crocguard" ? PlayRace.CrocodileGuard : Enum.TryParse(name, true, out PlayRace r) && r < PlayRace.Count ? r : PlayRace.None;
            return (race, body.EndsWith("_f", StringComparison.Ordinal));
        }

        /// <summary>The three names of a voice, in the order of <see cref="Cry"/> from Effort on. For loading them together.</summary>
        public static string[] Voice(PlayRace race, bool woman) =>
            race > PlayRace.None && race < PlayRace.Count ? Voices[(int)race * 2 + (woman ? 1 : 0)] : Array.Empty<string>();

        public static string? Name(PlayRace race, bool woman, Cry cry)
        {
            string[] v = Voice(race, woman);
            return cry == Cry.None || v.Length == 0 ? null : v[(int)cry - 1];
        }

        public static RaceFoot FootOf(PlayRace race) => race switch
        {
            PlayRace.Graveling or PlayRace.Ravenfolk => RaceFoot.Claw,
            PlayRace.CrocodileGuard => RaceFoot.Claw,
            PlayRace.Wolfkin => RaceFoot.Paw,
            PlayRace.Boneborn => RaceFoot.Bone,
            PlayRace.Hellforged or PlayRace.RedOrc or PlayRace.IronOrc or PlayRace.EmberDwarf => RaceFoot.Heavy,
            _ => RaceFoot.Plain,
        };

        /// <summary>What to play over a step on this floor, or null. Claws and bone only tell on something hard.</summary>
        public static string? FootOn(PlayRace race, string floor)
        {
            RaceFoot foot = FootOf(race);
            if (floor == "StepWater") return null;
            bool hard = floor is "StepStone" or "StepWood" or "StepMetal";
            return hard || foot == RaceFoot.Heavy ? Feet[(int)foot] : null;
        }

        /// <summary>A big body's step is lower. Pitch only, never loudness.</summary>
        public static float StepPitch(PlayRace race) => race switch
        {
            PlayRace.CrocodileGuard => 0.84f,
            PlayRace.Hellforged => 0.88f,
            PlayRace.RedOrc or PlayRace.IronOrc => 0.90f,
            PlayRace.EmberDwarf => 0.94f,
            PlayRace.Starborn or PlayRace.StormElf => 1.04f,
            PlayRace.Ravenfolk => 1.10f,
            PlayRace.Graveling => 1.14f,
            _ => 1f,
        };

        public static bool HasWings(PlayRace race) => race == PlayRace.Angelkin;
        public static bool HasFeathers(PlayRace race) => race == PlayRace.Ravenfolk;
    }

    /// <summary>What can be seen of a body from outside, which is all a voice needs.</summary>
    public struct BodyNow
    {
        public int Health, Max;
        public bool Grounded;
        /// <summary>Metres a second, up is positive.</summary>
        public float Rise;
        /// <summary>Jumps since the ground (2: the first one in the air).</summary>
        public int Jumps;
    }

    /// <summary>
    /// When somebody cries out. Not at every scratch and never without a pause: a voice that answers every bullet of a
    /// rifle is what players switch off first. Dying is always heard.
    /// </summary>
    public struct VoiceMind
    {
        /// <summary>Share of the health that hurts enough to be heard, gathered over a few seconds.</summary>
        public const float Hurts = 0.08f;
        public const float PainPause = 0.9f, EffortPause = 1.6f, HardFall = 11f;

        int _health, _jumps, _pick;
        bool _known, _dead, _grounded;
        float _hurt, _pain, _effort, _fall, _air;

        /// <summary>One look at the body. `loud` is 0.55 to 1, by how much it hurt. `flap` and `fold` are for those with feathers.</summary>
        public Cry Step(in BodyNow now, float dt, out float loud, out bool flap, out bool fold)
        {
            loud = 1f;
            flap = fold = false;
            bool dead = now.Health <= 0;
            if (!_known) // whoever is met lying on the ground has died already
            {
                _known = true;
                _health = now.Health; _dead = dead; _grounded = now.Grounded; _jumps = now.Jumps;
                return Cry.None;
            }
            _pain -= dt;
            _effort -= dt;
            int lost = _health - now.Health;
            _health = now.Health;
            bool jumped = _grounded && !now.Grounded && now.Rise > 2f, beat = !now.Grounded && now.Jumps > _jumps && now.Jumps > 1;
            bool landed = !_grounded && now.Grounded;
            float fell = _fall, aloft = _air;
            _grounded = now.Grounded;
            _jumps = now.Jumps;
            _fall = now.Grounded ? 0f : Math.Max(_fall, -now.Rise);
            _air = now.Grounded ? 0f : _air + dt;
            if (dead)
            {
                bool first = !_dead;
                _dead = true;
                _hurt = 0f;
                return first ? Cry.Dying : Cry.None;
            }
            if (_dead) { _dead = false; return Cry.None; } // back on their feet
            flap = beat;
            fold = landed && aloft > 0.7f;
            _hurt = Math.Max(0f, _hurt - 0.05f * dt);
            if (lost > 0 && now.Max > 0) _hurt += lost / (float)now.Max;
            if (_hurt >= Hurts && lost > 0 && _pain <= 0f)
            {
                loud = Math.Min(1f, 0.55f + _hurt * 1.5f);
                _hurt = 0f;
                _pain = PainPause;
                _effort = EffortPause;
                return Cry.Pain;
            }
            if (landed && fell > HardFall) return Strain(1);
            return jumped ? Strain(4) : Cry.None;
        }

        /// <summary>Something heavy was done: heard about one time in so many.</summary>
        public Cry Strain(int oneIn)
        {
            if (_dead || _effort > 0f || _pain > 0f) return Cry.None;
            _pick = _pick * 1103515245 + 12345 & int.MaxValue;
            if ((_pick >> 12) % oneIn != 0) return Cry.None;
            _effort = EffortPause;
            return Cry.Effort;
        }
    }
}
