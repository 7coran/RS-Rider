using System;
using System.Buffers.Binary;

namespace Sapien.Player
{
    /// <summary>The playable races. Stable order: it is saved with every character and sent. Only append.</summary>
    public enum PlayRace : byte
    {
        None, Starborn, Graveling, Boneborn, Hellforged, Angelkin, CrocodileGuard, Ravenfolk, Wolfkin, RedOrc, IronOrc, Bloodmarked, EmberDwarf, StormElf, Count
    }

    /// <summary>What a character's body is: race, sex and its own proportions, chosen once. Saved with the character and seen by everybody.</summary>
    public struct Figure : IEquatable<Figure>
    {
        /// <summary>Bytes in a file or packet; before there was hair to pick, nine.</summary>
        public const int Size = 17, OldSize = 9;
        /// <summary>Tones to pick for skin and hair, 0 = as made. A place-holder until the art style is chosen.</summary>
        public const int Tones = 8;

        public PlayRace Race;
        public bool Female;
        /// <summary>Each -127 to 127, zero as the race was made: the same seven as <c>Motion.Sliders</c>.</summary>
        public sbyte Height, Build, Waist, Shoulders, Arms, Legs, Head;
        /// <summary>What was picked of each <see cref="PieceKind"/>, a number of <see cref="Pieces"/>.</summary>
        public Four Picks;
        public byte Skin, HairTone;

        /// <summary>One byte for each <see cref="PieceKind"/>.</summary>
        [System.Runtime.CompilerServices.InlineArray((int)PieceKind.Count)] public struct Four { byte _; }

        /// <summary>A body that this game knows and a player may have. Whatever comes from a player's computer is asked this.</summary>
        public readonly bool IsValid
        {
            get
            {
                if (Race <= PlayRace.None || Race >= PlayRace.Count || Skin >= Tones || HairTone >= Tones) return false;
                if (Height == -128 || Build == -128 || Waist == -128 || Shoulders == -128 || Arms == -128 || Legs == -128 || Head == -128) return false;
                for (int k = 0; k < (int)PieceKind.Count; k++) if (!Pieces.Allowed(Race, Female, (PieceKind)k, Picks[k])) return false;
                return true;
            }
        }

        static readonly string[] Names = { "", "starborn", "graveling", "boneborn", "hellforged", "angelkin", "crocguard", "ravenfolk", "wolfkin", "redorc", "ironorc", "bloodmarked", "emberdwarf", "stormelf" };
        /// <summary>Name of the body's model and way of moving, such as "redorc_m".</summary>
        public readonly string BodyName => Race < PlayRace.Count && Race != PlayRace.None ? Names[(int)Race] + (Female ? "_f" : "_m") : "";

        /// <summary>The race and sex as one number for others to see, as <c>Worn.Person</c> has it; 0 = nobody said.</summary>
        public readonly ushort Kind => (ushort)((int)Race | (Female ? 256 : 0));

        /// <summary>All 26 bodies as their race made them.</summary>
        public static System.Collections.Generic.IEnumerable<Figure> All
        {
            get { for (var r = PlayRace.None + 1; r < PlayRace.Count; r++) { yield return new Figure { Race = r }; yield return new Figure { Race = r, Female = true }; } }
        }

        /// <summary>Everything but <see cref="Kind"/>, in four numbers.</summary>
        public readonly void Pack(Span<int> to)
        {
            Span<byte> b = stackalloc byte[Size];
            Write(b);
            for (int i = 0; i < 4; i++) to[i] = BinaryPrimitives.ReadInt32LittleEndian(b.Slice(1 + 4 * i));
        }

        public static Figure From(ushort kind, ReadOnlySpan<int> packed)
        {
            Span<byte> b = stackalloc byte[Size];
            b[0] = (byte)((byte)kind << 1 | (kind >> 8 != 0 ? 1 : 0));
            for (int i = 0; i < 4; i++) BinaryPrimitives.WriteInt32LittleEndian(b.Slice(1 + 4 * i), packed[i]);
            return Read(b);
        }

        public readonly void Write(Span<byte> to)
        {
            (to[0], to[1], to[2], to[3], to[4]) = ((byte)((int)Race << 1 | (Female ? 1 : 0)), (byte)Height, (byte)Build, (byte)Waist, (byte)Shoulders);
            (to[5], to[6], to[7]) = ((byte)Arms, (byte)Legs, (byte)Head);
            for (int k = 0; k < (int)PieceKind.Count; k++) to[8 + k] = Picks[k];
            (to[12], to[13], to[14], to[15], to[16]) = (Skin, HairTone, 0, 0, 0);
        }

        /// <summary>From <see cref="Size"/> bytes, or from the <see cref="OldSize"/> there were first.</summary>
        public static Figure Read(ReadOnlySpan<byte> from)
        {
            var f = new Figure
            {
                Race = (PlayRace)(from[0] >> 1), Female = (from[0] & 1) != 0, Height = (sbyte)from[1], Build = (sbyte)from[2], Waist = (sbyte)from[3], Shoulders = (sbyte)from[4],
                Arms = (sbyte)from[5], Legs = (sbyte)from[6], Head = (sbyte)from[7],
            };
            if (from.Length < Size) return f;
            for (int k = 0; k < (int)PieceKind.Count; k++) f.Picks[k] = from[8 + k];
            (f.Skin, f.HairTone) = (from[12], from[13]);
            return f;
        }

        public readonly bool Equals(Figure o)
        {
            Span<byte> a = stackalloc byte[Size], b = stackalloc byte[Size];
            Write(a);
            o.Write(b);
            return a.SequenceEqual(b);
        }
        public override readonly bool Equals(object obj) => obj is Figure f && Equals(f);
        public override readonly int GetHashCode() => HashCode.Combine(Kind, Height, Build, Waist, Shoulders, HashCode.Combine(Arms, Legs, Head, Picks[0], Picks[1], Picks[2], Skin, HairTone));
    }
}
