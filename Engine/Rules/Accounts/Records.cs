using System;
using System.Collections.Generic;

namespace Sapien.Accounts
{
    /// <summary>What a saved thing is. Stable order: it is written to the database.</summary>
    public enum RecordKind : byte { None, Account, Character, House, Shelf }

    /// <summary>One saved thing: a character, an account's own things, a house, or a shelf of the auction hall.</summary>
    public readonly struct RecordKey : IEquatable<RecordKey>
    {
        public readonly RecordKind Kind;
        public readonly long Id;

        public RecordKey(RecordKind kind, long id) { Kind = kind; Id = id; }
        public static RecordKey Character(long id) => new RecordKey(RecordKind.Character, id);
        public static RecordKey Account(long id) => new RecordKey(RecordKind.Account, id);
        public static RecordKey House(long id) => new RecordKey(RecordKind.House, id);

        public static RecordKey Shelf(int number) => new RecordKey(RecordKind.Shelf, number);

        public bool Equals(RecordKey o) => Kind == o.Kind && Id == o.Id;
        public override bool Equals(object obj) => obj is RecordKey k && Equals(k);
        public override int GetHashCode() => Id.GetHashCode() * 31 + (int)Kind;
        public static bool operator ==(RecordKey a, RecordKey b) => a.Equals(b);
        public static bool operator !=(RecordKey a, RecordKey b) => !a.Equals(b);
        public override string ToString() => $"{Kind} {Id}";
    }

    /// <summary>
    /// Something on its way to a record that this server may not own: effort for a guild house, an invitation, an item sent to
    /// somebody who is offline. It leaves the sender and reaches the receiver exactly once.
    /// </summary>
    public sealed class Letter
    {
        /// <summary>Made by the sending server, so it can be named before it is stored.</summary>
        public long Id;
        public RecordKey To;
        /// <summary>What <see cref="Body"/> means; the game's business.</summary>
        public byte Kind;
        public byte[] Body;
        /// <summary>
        /// Not 0: a thing lying in that server's world. It is only delivered if the server goes down before somebody picks the
        /// thing up, so what lay on the ground goes back to whoever dropped it.
        /// </summary>
        public int LiesOn;
    }

    /// <summary>One line in the book: which thing went from whom to whom, and why. Kept to trace cheating and to help players.</summary>
    public struct BookLine
    {
        public RecordKey From, To;
        public ulong Item;
        public int Count;
        public byte Reason;
    }

    /// <summary>A record as it is written: its new body, and whether it leaves this server.</summary>
    public struct RecordWrite
    {
        public RecordKey Key;
        /// <summary>Null keeps the stored body.</summary>
        public byte[] Body;
        public Leaving Leaving;
        /// <summary>The server it goes to with <see cref="Leaving.To"/>.</summary>
        public int NextOwner;
        /// <summary>For the keeper: how often it has changed hands after this. Not stored; the database counts for itself.</summary>
        internal int Moves;
    }

    /// <summary>A name somebody goes by, in the form it is compared in (<see cref="Names.Fold"/>).</summary>
    public readonly record struct OwnName(string Folded, long Character);

    public enum Leaving : byte { No, Free, To }

    /// <summary>
    /// Everything a server wants stored since the last time. It is stored completely or not at all, so what is on disk is
    /// always the world as it really was at the end of one tick.
    /// </summary>
    public sealed class Batch
    {
        /// <summary>1, 2, 3... for each server. Sending the same one twice does nothing the second time.</summary>
        public long Number;
        public readonly List<RecordWrite> Records = new List<RecordWrite>();
        public readonly List<Letter> Sent = new List<Letter>();
        /// <summary>Letters used up: delivered, or things picked up off the ground.</summary>
        public readonly List<long> Taken = new List<long>();
        public readonly List<BookLine> Book = new List<BookLine>();

        /// <summary>For the keeper: its place among all batches. Not stored.</summary>
        internal int Order;

        public bool IsEmpty => Records.Count + Sent.Count + Taken.Count + Book.Count == 0;
    }

    public enum ClaimResult : byte
    {
        Ok,
        /// <summary>Another running server has it: <see cref="Claimed.Owner"/>.</summary>
        Elsewhere,
    }

    public struct Claimed
    {
        public ClaimResult Result;
        /// <summary>Null when it has never been saved.</summary>
        public byte[] Body;
        public int Owner;
        /// <summary>How often the record has changed hands, so an old answer isn't taken for a new one.</summary>
        public int Moves;
        /// <summary>The server that handed it over to its owner in a crossing; 0 when the owner claimed it.</summary>
        public int SentBy;
        /// <summary>The server that had it last went down with it. Nobody chose to leave.</summary>
        public bool AfterCrash;
    }

    /// <summary>This server was declared dead, or asked for something only the owner may do. It must stop: nothing it holds counts any more.</summary>
    public sealed class NotOwnerException : Exception
    {
        public NotOwnerException(string message) : base(message) { }
    }

    /// <summary>
    /// Where records live. Calls block and may be slow; only <see cref="Keeper"/>'s threads and the sign-in service make them,
    /// never the game. An exception other than <see cref="NotOwnerException"/> means "not known whether it happened, try again":
    /// every call is safe to repeat.
    /// </summary>
    public interface IRecordStore
    {
        /// <summary>A server starts. Returns its number, never used before. It counts as dead after being silent for <paramref name="patience"/> seconds.</summary>
        int Open(string name, int patience);
        /// <summary>Stop in good order. What it still owns is free afterwards.</summary>
        void Close(int server);
        void StillHere(int server);
        /// <summary>The name a server was opened with: for public servers the address players reach it at. Null when it is not known.</summary>
        string NameOf(int server) => null;
        /// <summary>The newest living server that was opened with this name; 0 when there is none.</summary>
        int Find(string name) => 0;
        /// <summary>
        /// Whether a server has been heard of lately. A silent one probably went down, and nobody should be sent to it, but what it held stays
        /// its own until it is declared dead.
        /// </summary>
        bool Speaks(int server) => true;
        /// <summary>Declare servers dead that have been silent for too long. Any server may do it, at any time.</summary>
        int BuryTheDead();

        void Store(int server, Batch batch);
        Claimed Claim(int server, RecordKey key);
        /// <summary>Look without owning. <see cref="Claimed.Owner"/> is 0 when no running server has it.</summary>
        Claimed Look(RecordKey key);
        /// <summary>Letters waiting for records this server owns.</summary>
        List<Letter> Mail(int server);

        /// <summary>
        /// Takes a name for a character of an account that this server owns. False when another character has it. Asked again for the same
        /// character it is true; the names that character had before stay its own until <see cref="Tidy"/>.
        /// </summary>
        bool TakeName(int server, long account, OwnName name);
        /// <summary>The character that goes by this name; 0 when there is none.</summary>
        long Whose(string folded);
        /// <summary>Which of these accounts a running server has: whoever is playing or choosing a character.</summary>
        List<long> Playing(List<long> accounts);
        /// <summary>Whether nobody has this name yet.</summary>
        bool IsFree(string folded);
        /// <summary>
        /// The account's characters go by these names and no others, and these characters are gone for good, with everything they had. Only once
        /// the account's own record says the same in the store.
        /// </summary>
        void Tidy(int server, long account, List<OwnName> names, List<long> gone);

        /// <summary>
        /// The account behind a proven identity, made on first sight. <paramref name="owner"/> is who bought the copy when it is
        /// borrowed (Steam families): a borrowed copy counts as the owner's own hands.
        /// </summary>
        Account SignIn(string provider, string subject, string owner = null);
        /// <summary>From now on these two accounts count as one person. Both keep their characters and everything in them.</summary>
        void OnePerson(long account, long other);
        /// <summary>That was a mistake: this account is a person of its own again.</summary>
        void OwnPerson(long account);
    }

    public struct Account
    {
        public long Id;
        /// <summary>Whose hands: the first account known to be theirs. Guild houses count people, so they are given this number.</summary>
        public long Person;
    }
}
