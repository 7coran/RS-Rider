using System;
using System.Numerics;

namespace Sapien.Sound
{
    /// <summary>
    /// The feet and the fright of a town's crowd, kept apart from <see cref="BodySounds"/>: these people decide no fight, so theirs are
    /// softer and carry less far than any player's, and there is never a voice taken from a player for them.
    /// </summary>
    public sealed class TownSteps
    {
        /// <summary>Metres: how near somebody has to be for their feet, and for their cry, to be heard.</summary>
        public const float Feet = 14f, Cries = 45f;
        const float Loud = 0.32f, Stride = 0.72f, RunStride = 1.15f, BetweenCries = 0.22f;

        struct Passer { public int Id, Steps; public float Since, Cry; public bool Afraid; }

        readonly SoundEngine _sound;
        readonly Passer[] _passers;
        float _quiet;

        /// <param name="places">How many of the crowd are drawn at most; <see cref="See"/> goes by their place.</param>
        public TownSteps(SoundEngine sound, int places) => (_sound, _passers) = (sound, new Passer[places]);

        /// <summary>Before the first of a frame.</summary>
        public void Frame(float dt) => _quiet = MathF.Max(0f, _quiet - dt);

        /// <param name="woman">Which cry it is.</param>
        /// <param name="steps">Footfalls counted by whoever moves the feet; 0 when nobody knows.</param>
        /// <summary>True when a step falls: only then does the floor have to be known, for <see cref="Step"/>.</summary>
        public bool See(int place, int person, Vector3 at, Vector3 velocity, bool woman, bool afraid, float dt, int steps = 0)
        {
            ref Passer p = ref _passers[place];
            if (p.Id != person + 1) p = new Passer { Id = person + 1, Since = person * 0.37f % Stride, Afraid = afraid }; // not everybody in step
            if (afraid && !p.Afraid) p.Cry = 0.05f + person * 0.618f % 1f * 1.8f; // a crowd cries out one after another
            if (p.Cry > 0f && (p.Cry -= dt) <= 0f && _quiet <= 0f)
            {
                _quiet = BetweenCries;
                _sound.At(woman ? "FrightWoman" : "FrightMan", at + new Vector3(0f, 1.6f, 0f), 1f, 0.94f + person % 13 * 0.01f);
            }
            p.Afraid = afraid;
            float speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
            int before = p.Steps;
            p.Steps = steps;
            if (speed < 0.3f || Vector3.DistanceSquared(at, _sound.Ear) > Feet * Feet) return false;
            if (steps != 0 && before != 0) { p.Since = 0f; return steps != before; }
            p.Since += speed * dt;
            if (p.Since < (speed > 2.5f ? RunStride : Stride)) return false;
            p.Since = 0f;
            return true;
        }

        public void Step(Ground ground, int person, Vector3 at, Vector3 velocity) =>
            _sound.At(BodySounds.StepOn(ground), at, Loud * (velocity.LengthSquared() > 6f ? 1.6f : 1f), 0.95f + person % 11 * 0.01f, matters: 0.3f);
    }
}
