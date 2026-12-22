using System;
using System.Collections.Generic;

namespace Sapien.Player
{
    /// <summary>What a body has that comes off and is picked by the player. Stable order: it is the place in <see cref="Figure.Picks"/>.</summary>
    public enum PieceKind : byte { Hair, Beard, Horns, Other, Count }

    /// <summary>
    /// Hair, beards, horns and whatever else a player may pick, by number. The number is saved with the character and sent, so a style keeps
    /// its number for good: only append. The same style has the same file name on every body (<c>content/people/NAME/FILE</c>). Which of them a body
    /// has as a model the drawing knows by its files; the server only asks whether the race may have it.
    /// </summary>
    public static class Pieces
    {
        /// <summary>The one the race was made with; <see cref="Nothing"/>: bald, shaven, without.</summary>
        public const byte AsMade = 0, Nothing = 255;

        public readonly struct Piece
        {
            /// <summary>File name beside the body, and the word on the button.</summary>
            public readonly string File, Name;
            readonly uint _men, _women;

            public Piece(string file, string name, uint men, uint women) => (File, Name, _men, _women) = (file, name, men, women);
            public bool For(PlayRace race, bool woman) => ((woman ? _women : _men) >> (int)race & 1) != 0;
        }

        static uint Bits(params PlayRace[] races)
        {
            uint b = 0;
            foreach (var r in races) b |= 1u << (int)r;
            return b;
        }

        const uint Nobody = 0;
        // which race grows what was settled by the thread that models them; bone, fur, scales and feathers grow none of it
        static readonly uint s_folk = Bits(PlayRace.Bloodmarked, PlayRace.Angelkin, PlayRace.StormElf, PlayRace.Starborn, PlayRace.Hellforged, PlayRace.EmberDwarf);
        static readonly uint s_bearded = Bits(PlayRace.Bloodmarked, PlayRace.Angelkin, PlayRace.StormElf, PlayRace.Hellforged, PlayRace.EmberDwarf);
        static readonly uint s_orcs = Bits(PlayRace.RedOrc, PlayRace.IronOrc), s_stone = Bits(PlayRace.Graveling), s_horned = Bits(PlayRace.Hellforged);

        static Piece Hair(string file, string name, uint who) => new Piece("hair_" + file, name, who, who);
        static Piece Beard(string file, string name, uint men) => new Piece("beard_" + file, name, men, Nobody);
        static Piece Horns(string file, string name) => new Piece("horns_" + file, name, s_horned, s_horned);

        // number 1 is the first of each row; only append
        static readonly Piece[][] s_all =
        {
            new[]
            {
                Hair("topknot", "Topknot", s_folk | s_orcs | s_stone), Hair("topknot_braids", "Topknot and braids", s_folk | s_orcs), Hair("side_braid", "Side braid", s_folk | s_orcs | s_stone),
                Hair("long_braid", "Long braid", s_folk | s_orcs), Hair("long_straight", "Long, straight", s_folk), Hair("long_wavy", "Long, wavy", s_folk), Hair("long_thin", "Long, thin", s_stone),
                Hair("mane", "Mane", s_folk | s_orcs), Hair("mane_short", "Short mane", s_folk | s_orcs | s_stone), Hair("short_wavy", "Short, wavy", s_folk | s_orcs), Hair("short_curls", "Short curls", s_folk),
            },
            new[] { Beard("full", "Full beard", s_bearded), Beard("short", "Short beard", s_bearded), Beard("long", "Long beard", s_bearded), Beard("orc", "Tusk beard", s_orcs) },
            new[] { Horns("bull", "Bull horns"), Horns("sweep", "Swept horns"), Horns("ram", "Ram horns") },
            Array.Empty<Piece>(),
        };

        /// <summary>How many numbers a kind has: 1 to this.</summary>
        public static int Count(PieceKind kind) => s_all[(int)kind].Length;
        public static ref readonly Piece Get(PieceKind kind, int number) => ref s_all[(int)kind][number - 1];

        /// <summary>The file beside the body; null for <see cref="AsMade"/>, <see cref="Nothing"/> and numbers nobody knows.</summary>
        public static string File(PieceKind kind, int number) => number >= 1 && number <= Count(kind) ? Get(kind, number).File : null;

        /// <summary>Puts on the piece of this file name. False when there is none.</summary>
        public static bool Pick(ref Figure figure, string file)
        {
            for (int k = 0; k < s_all.Length; k++)
                for (int n = 1; n <= s_all[k].Length; n++)
                    if (s_all[k][n - 1].File == file) { figure.Picks[k] = (byte)n; return true; }
            return false;
        }

        /// <summary>May this race and sex have it? As made and without are always allowed.</summary>
        public static bool Allowed(PlayRace race, bool woman, PieceKind kind, byte number) =>
            number is AsMade or Nothing || number <= Count(kind) && Get(kind, number).For(race, woman);

        /// <summary>All numbers this race and sex may pick of a kind.</summary>
        public static IEnumerable<byte> For(PlayRace race, bool woman, PieceKind kind)
        {
            for (int n = 1; n <= Count(kind); n++) if (Get(kind, n).For(race, woman)) yield return (byte)n;
        }
    }
}
