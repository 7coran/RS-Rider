using System;
using Sapien.Combat;

namespace Sapien.Guild
{
    /// <summary>What an account keeps of guilds, for all of its characters.</summary>
    public sealed class Membership
    {
        /// <summary>The guild it belongs to; 0 = none. The house's own list has the last word: this says only where to ask.</summary>
        public long House { get; private set; }
        /// <summary>This week's share, their own home and whatever else belongs to the account. The game's business; may be empty.</summary>
        public byte[] Own { get; private set; } = Array.Empty<byte>();
        public int Version { get; private set; }

        public void Join(long house) { if (House != house) (House, Version) = (house, Version + 1); }
        public void Keep(byte[] own) => (Own, Version) = (own, Version + 1);

        internal void Load(long house, byte[] own) => (House, Own) = (house, own);
    }

    /// <summary>
    /// How guild houses are kept. One running server holds a house, whichever asked first and the next one when that goes down, and only
    /// that one changes it. Everybody else reaches it by letter, and it answers its members by letter: each arrives once, a tenth of a
    /// second later on the same server and one or two seconds later on another, or when the receiver is next there. Written like that, one
    /// server and many are the same to the game.
    ///
    ///     wish -> <see cref="ToHouse"/> -> <see cref="AtHouse"/> on the server that holds it -> <see cref="ToAccount"/> -> <see cref="AtAccount"/>
    ///
    /// Whoever handles a letter does all of it before returning: the letter, the house or the account, and the letters written meanwhile are
    /// stored together or not at all. A thing or cores put into a letter must have left their owner in the same tick (<c>Belongings.Traded</c>).
    /// All of it on the game's thread; nothing waits.
    /// </summary>
    public interface IGuildBooks
    {
        /// <summary>Unix seconds.</summary>
        long Now { get; }

        /// <summary>The account behind a player; 0 for somebody who is not kept. Its <c>Person</c> is whose hands they are.</summary>
        (long Account, long Person) Who(Body player);
        /// <summary>What their account keeps of guilds, or null.</summary>
        Membership Of(Body player);
        /// <summary>The player here with this account, or null.</summary>
        Body Player(long account);

        /// <summary>
        /// Makes a house for a guild with a name nobody has: it is held here, and <see cref="Opened"/> has been called with no bytes before
        /// the answer comes. The answer is its number, or 0 when the name is taken or the store can't be reached.
        /// </summary>
        void Found(Body founder, string name, Action<long> answer);

        /// <summary>A member is here: hold their guild's house if nobody does, and keep a copy at hand if another server does. Once every few seconds while a member is here.</summary>
        void Want(long house);
        /// <summary>Held by this server: it may be changed here.</summary>
        bool Holds(long house);
        /// <summary>Nobody here needs it now. It is stored and free for others.</summary>
        void LetGo(long house);
        /// <summary>The house as its holder stored it, some seconds old, for looking at only. Asking keeps it fresh, so do it only while somebody looks. Null until it has come. The same array while nothing is new.</summary>
        byte[] Copy(long house);
        /// <summary>It changed. Not needed inside <see cref="AtHouse"/>.</summary>
        void Changed(long house);

        /// <summary>A house is held here from now on; the bytes are as last written, or null for a new one. False: it can't be read, and is left as it is.</summary>
        Func<long, byte[], bool> Opened { set; }
        /// <summary>Writes a house that is held here.</summary>
        Func<long, byte[]> Write { set; }

        void ToHouse(long house, byte[] words);
        void ToAccount(long account, byte[] words);
        /// <summary>A letter for a house held here. False: not now, it is offered again in a second.</summary>
        Func<long, byte[], bool> AtHouse { set; }
        /// <summary>A letter for somebody who is playing here, with their account. False: not now.</summary>
        Func<Body, byte[], bool> AtAccount { set; }
    }
}
