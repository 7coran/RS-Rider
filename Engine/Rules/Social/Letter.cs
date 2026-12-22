using System;
using System.Text;

namespace Sapien.Social
{
    /// <summary>What a letter is about: its first byte. Stable order.</summary>
    public enum About : byte
    {
        None,
        // from a player
        /// <summary>Channel, words.</summary>
        Say,
        /// <summary>Name, words.</summary>
        Whisper,
        /// <summary>Numbers of bodies whose names are wanted.</summary>
        WhoAre,
        /// <summary>A body's number, or 0 and a name.</summary>
        AskIn, Answer, Go, SendOut, MakeLeader, TakeRole,
        /// <summary>A place to look at, for the party.</summary>
        Point,
        /// <summary>What is wanted (<see cref="Page"/>) and from which place on.</summary>
        Turn,
        /// <summary>Name.</summary>
        Befriend, Unfriend, Ignore, Unignore,
        /// <summary>Name, a few words.</summary>
        NoteOn,
        /// <summary>The name of a new guild.</summary>
        Found,
        /// <summary>A body's number, or 0 and a name.</summary>
        AskGuild,
        /// <summary>Name; Rank also the new one.</summary>
        SendHome, Rank,
        TakeLead, Raise, Work,
        /// <summary>One of the week's three contracts; and one of the rewards that wait at the house.</summary>
        Vote, Fetch,
        /// <summary>A place in the own Locker, or in the guild's, and the thing seen there.</summary>
        LockerIn, LockerOut, LockerTidy,
        /// <summary>A crew, from 0.</summary>
        TripJoin, TripLeave, TripStart,
        // to a player
        Heard = 64, Names, Invited, PartyIs, PartyPulse, Pointed, Told, FriendsAre, IgnoredAre, GuildIs, GuildFolk, WeekIs, BookIs, LockerIs, TripIs, HomeIs,
    }

    /// <summary>Lists too long to be told whole at every change: a window that shows one asks for it. Stable order.</summary>
    public enum Page : byte { Friends, Ignored, Guild, Week, Book, Locker, Trip }

    /// <summary>
    /// A small message between a player and their server, of at most <see cref="Most"/> bytes: this writes one. What does not fit any more
    /// is left out and <see cref="Full"/> says so.
    /// </summary>
    public ref struct LetterWriter
    {
        public const int Most = 900;
        readonly Span<byte> _to;
        int _at;
        public bool Full { get; private set; }

        public LetterWriter(Span<byte> to, About about) { _to = to; _at = 0; Full = false; Byte((byte)about); }

        bool Room(int n) { if (_at + n <= _to.Length) return true; Full = true; return false; }
        public void Byte(int v) { if (Room(1)) _to[_at++] = (byte)v; }
        public void Short(int v) { if (Room(2)) { _to[_at++] = (byte)v; _to[_at++] = (byte)(v >> 8); } }
        public void Int(int v) { Short(v); Short(v >> 16); }
        public void Long(ulong v) { Int((int)v); Int((int)(v >> 32)); }
        /// <summary>At most 255 bytes of it.</summary>
        public void Words(string s)
        {
            s ??= "";
            while (Encoding.UTF8.GetByteCount(s) > 255) s = s.Substring(0, s.Length - 1);
            int n = Encoding.UTF8.GetByteCount(s);
            if (!Room(n + 1)) return;
            _to[_at++] = (byte)n;
            _at += Encoding.UTF8.GetBytes(s, _to.Slice(_at));
        }
        /// <summary>Whole metres, up to 32 km from the middle of the level.</summary>
        public void Place(System.Numerics.Vector3 p) { Short(Metres(p.X)); Short(Metres(p.Y)); Short(Metres(p.Z)); }
        static int Metres(float v) => float.IsFinite(v) ? (int)MathF.Round(Math.Clamp(v, -32000f, 32000f)) : 0;
        public readonly ReadOnlySpan<byte> Done => _to.Slice(0, _at);
    }

    /// <summary>Reads one. Past its end everything is 0 and <see cref="Bad"/> is true; nothing a stranger sends can do worse.</summary>
    public ref struct LetterReader
    {
        readonly ReadOnlySpan<byte> _from;
        int _at;
        public bool Bad { get; private set; }
        public readonly About About;

        public LetterReader(ReadOnlySpan<byte> from) { _from = from; _at = 0; Bad = false; About = About.None; About = (About)Byte(); }

        bool Has(int n) { if (_at + n <= _from.Length) return true; Bad = true; return false; }
        public int Byte() => Has(1) ? _from[_at++] : 0;
        public int Short() { if (!Has(2)) return 0; int v = (short)(_from[_at] | _from[_at + 1] << 8); _at += 2; return v; }
        public int Int() { if (!Has(4)) { _at = _from.Length; return 0; } int low = Short() & 0xffff; return low | Short() << 16; }
        public ulong Long() { uint low = (uint)Int(); return low | (ulong)(uint)Int() << 32; }
        public string Words()
        {
            int n = Byte();
            if (!Has(n)) return "";
            string s = Encoding.UTF8.GetString(_from.Slice(_at, n));
            _at += n;
            return s;
        }
        /// <summary>Long words, which come in pieces to the end of the letter.</summary>
        public string Rest() { string s = ""; while (More) s += Words(); return s; }
        public System.Numerics.Vector3 Place() { float x = Short(), y = Short(); return new(x, y, Short()); }
        public readonly bool More => !Bad && _at < _from.Length;
    }
}
