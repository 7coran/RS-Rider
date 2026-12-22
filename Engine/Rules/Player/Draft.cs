using System;
using System.Collections.Generic;
using Sapien.Abilities;

namespace Sapien.Player
{
    /// <summary>
    /// A character while it is being made: what the screen shows and what its buttons do. Whatever is chosen, the figure stays one that the server
    /// takes. Another race keeps the proportions and drops only the hair and horns it can't have.
    /// </summary>
    public sealed class Draft
    {
        public const int Sliders = 7;
        /// <summary>The first six belong to the body, the last to the head.</summary>
        public static readonly string[] SliderNames = { "Height", "Build", "Waist", "Shoulders", "Arms", "Legs", "Head size" };
        static readonly string[] s_kinds = { "Hair", "Beard", "Horns", "Other" };
        /// <summary>Red, green, blue of the tones, a place-holder until the art style is chosen. The first is as made.</summary>
        public static readonly (float r, float g, float b)[] SkinTones = { (0.62f, 0.55f, 0.5f), (0.9f, 0.76f, 0.66f), (0.76f, 0.57f, 0.44f), (0.5f, 0.34f, 0.25f), (0.27f, 0.18f, 0.14f), (0.55f, 0.6f, 0.62f), (0.6f, 0.3f, 0.26f), (0.4f, 0.48f, 0.38f) };
        public static readonly (float r, float g, float b)[] HairTones = { (0.35f, 0.3f, 0.27f), (0.08f, 0.07f, 0.07f), (0.3f, 0.18f, 0.1f), (0.55f, 0.36f, 0.17f), (0.82f, 0.68f, 0.42f), (0.6f, 0.2f, 0.1f), (0.6f, 0.6f, 0.6f), (0.92f, 0.92f, 0.9f) };

        public Figure Figure = new Figure { Race = PlayRace.Starborn };
        public SkillClass Class = SkillClass.Archer;
        public string Name = "";
        /// <summary>Goes up when <see cref="Choices"/> are others than before.</summary>
        public int Version { get; private set; }

        /// <summary>What can be picked of one kind: numbers of <see cref="Pieces"/> and the words for them.</summary>
        public readonly struct Choice
        {
            public readonly PieceKind Kind;
            public readonly byte[] Numbers;
            public readonly string[] Names;
            public Choice(PieceKind kind, byte[] numbers, string[] names) => (Kind, Numbers, Names) = (kind, numbers, names);
            public string Name => s_kinds[(int)Kind];
        }

        readonly List<Choice> _choices = new List<Choice>();
        /// <summary>The kinds this race and sex has something to pick of.</summary>
        public IReadOnlyList<Choice> Choices => _choices;

        readonly Func<Figure, PieceKind, int, bool> _there;

        /// <param name="there">Is the model of this piece there for this body? What is not finished yet is not offered. None: all are.</param>
        public Draft(Func<Figure, PieceKind, int, bool> there = null) { _there = there; List(); }

        public float Slider(int i) => (Value(i) + 127) / 254f;
        public void Slide(int i, float to) => Value(i) = (sbyte)MathF.Round(Math.Clamp(float.IsNaN(to) ? 0.5f : to, 0f, 1f) * 254f - 127f);

        ref sbyte Value(int i)
        {
            switch (i)
            {
                case 0: return ref Figure.Height;
                case 1: return ref Figure.Build;
                case 2: return ref Figure.Waist;
                case 3: return ref Figure.Shoulders;
                case 4: return ref Figure.Arms;
                case 5: return ref Figure.Legs;
                case 6: return ref Figure.Head;
                default: throw new ArgumentOutOfRangeException(nameof(i));
            }
        }

        public void Choose(PlayRace race, bool woman)
        {
            if (race <= PlayRace.None || race >= PlayRace.Count || race == Figure.Race && woman == Figure.Female) return;
            (Figure.Race, Figure.Female) = (race, woman);
            for (int k = 0; k < (int)PieceKind.Count; k++) if (!Pieces.Allowed(race, woman, (PieceKind)k, Figure.Picks[k])) Figure.Picks[k] = Pieces.AsMade;
            List();
        }

        /// <summary>Which of the names of <see cref="Choices"/>[<paramref name="choice"/>] is on.</summary>
        public int Picked(int choice) => Math.Max(0, Array.IndexOf(_choices[choice].Numbers, Figure.Picks[(int)_choices[choice].Kind]));
        public void Pick(int choice, int name)
        {
            var c = _choices[choice];
            if ((uint)name < (uint)c.Numbers.Length) Figure.Picks[(int)c.Kind] = c.Numbers[name];
        }

        void List()
        {
            Version++;
            _choices.Clear();
            for (var kind = PieceKind.Hair; kind < PieceKind.Count; kind++)
            {
                var numbers = new List<byte> { Pieces.AsMade, Pieces.Nothing };
                var names = new List<string> { "Usual", "None" };
                foreach (byte n in Pieces.For(Figure.Race, Figure.Female, kind)) if (_there == null || _there(Figure, kind, n)) { numbers.Add(n); names.Add(Pieces.Get(kind, n).Name); }
                if (numbers.Count > 2) _choices.Add(new Choice(kind, numbers.ToArray(), names.ToArray()));
            }
        }

        /// <summary>Another body of the same race and sex: mostly near the middle, so that it looks like somebody.</summary>
        public void Random(Random by)
        {
            for (int i = 0; i < Sliders; i++) Slide(i, 0.5f + (float)(by.NextDouble() + by.NextDouble() - 1.0) * 0.5f);
            for (int c = 0; c < _choices.Count; c++) Pick(c, by.Next(_choices[c].Names.Length));
            (Figure.Skin, Figure.HairTone) = ((byte)by.Next(Figure.Tones), (byte)by.Next(Figure.Tones));
        }

        /// <summary>The proportions as the race was made.</summary>
        public void Even() { for (int i = 0; i < Sliders; i++) Value(i) = 0; }
    }
}
