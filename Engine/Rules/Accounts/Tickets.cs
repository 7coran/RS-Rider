using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Sapien.Accounts
{
    /// <summary>What the sign-in service tells a game server about somebody who is about to connect.</summary>
    public struct Ticket
    {
        public Account Who;
        /// <summary>The game server it is for.</summary>
        public int Server;
        /// <summary>Unix seconds.</summary>
        public long Until;
        /// <summary>Different every time, so a ticket opens one door once.</summary>
        public ulong Once;
    }

    /// <summary>
    /// Signs and checks tickets. The sign-in service proves who somebody is, once, and gives them a ticket; the game server
    /// checks it by itself, without asking anybody. The secret is known to our own servers only. The last <see cref="SealSize"/>
    /// bytes are the seal: a game server is shown the open part alone, and the connection proves that the player has the seal too.
    /// </summary>
    public sealed class TicketSeal : IDisposable
    {
        public const int OpenSize = 36, SealSize = 32, Size = OpenSize + SealSize;
        /// <summary>Seconds between getting a ticket and connecting with it.</summary>
        public const int Lasts = 60;

        readonly HMACSHA256 _seal;
        readonly RandomNumberGenerator _random = RandomNumberGenerator.Create();
        readonly Dictionary<ulong, long> _used = new Dictionary<ulong, long>();

        public TicketSeal(byte[] secret)
        {
            if (secret == null || secret.Length < 32) throw new ArgumentException("The secret must be 32 random bytes or more");
            _seal = new HMACSHA256(secret);
        }

        public byte[] Issue(Account who, int server, long now)
        {
            var t = new byte[Size];
            BinaryPrimitives.WriteInt64LittleEndian(t, who.Id);
            BinaryPrimitives.WriteInt64LittleEndian(t.AsSpan(8), who.Person);
            BinaryPrimitives.WriteInt32LittleEndian(t.AsSpan(16), server);
            BinaryPrimitives.WriteInt64LittleEndian(t.AsSpan(20), now + Lasts);
            _random.GetBytes(t, 28, 8);
            _seal.ComputeHash(t, 0, 36).CopyTo(t, 36);
            return t;
        }

        /// <summary>The whole ticket that starts with this open part: what somebody must have who may use it.</summary>
        public byte[] Whole(byte[] open)
        {
            var t = new byte[Size];
            Buffer.BlockCopy(open, 0, t, 0, OpenSize);
            _seal.ComputeHash(t, 0, OpenSize).CopyTo(t, OpenSize);
            return t;
        }

        /// <summary>On the game server, for every connection. True only the first time for each ticket.</summary>
        public bool Admit(byte[] bytes, int server, long now, out Ticket ticket) => Check(bytes, server, now, out ticket) && Use(in ticket, now);

        /// <summary>Is this ticket good, for this server, not too old and not used yet? Asking does not use it up.</summary>
        public bool Check(byte[] bytes, int server, long now, out Ticket ticket)
        {
            ticket = default;
            if (bytes == null || bytes.Length != Size) return false;
            if (!CryptographicOperations.FixedTimeEquals(_seal.ComputeHash(bytes, 0, 36), bytes.AsSpan(36))) return false;
            var t = new Ticket
            {
                Who = new Account { Id = BinaryPrimitives.ReadInt64LittleEndian(bytes), Person = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(8)) },
                Server = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16)),
                Until = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(20)),
                Once = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(28)),
            };
            if (t.Server != server || now > t.Until || _used.ContainsKey(t.Once)) return false;
            ticket = t;
            return true;
        }

        /// <summary>The player is in: nobody comes in with this ticket again. False when somebody has.</summary>
        public bool Use(in Ticket t, long now)
        {
            if (_used.Count > 4096)
                foreach (var old in new List<KeyValuePair<ulong, long>>(_used)) if (old.Value < now) _used.Remove(old.Key);
            return _used.TryAdd(t.Once, t.Until);
        }

        public void Dispose() { _seal.Dispose(); _random.Dispose(); }
    }

    /// <summary>
    /// Recognises a guest without any sign-in service, for somebody hosting for friends. Each player's computer makes one random
    /// key and keeps it. A host is shown a different code made from it, so no host can pass for the player at another host's.
    /// It says "the same computer as last time", no more; it is not for public servers.
    /// </summary>
    public static class GuestKey
    {
        public const string Provider = "guest";
        public const int CodeSize = 32;

        public static byte[] Make()
        {
            var key = new byte[32];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(key);
            return key;
        }

        /// <summary>On the guest's computer: the code for this host. <paramref name="host"/> is the random name in the host's save file.</summary>
        public static byte[] CodeFor(byte[] key, string host)
        {
            using var h = new HMACSHA256(key);
            return h.ComputeHash(Encoding.UTF8.GetBytes(host));
        }

        /// <summary>On the host: what to sign in with. The file holds this and not the code itself, so reading the file doesn't help to pass for somebody.</summary>
        public static string Subject(byte[] code)
        {
            using var h = SHA256.Create();
            return Convert.ToBase64String(h.ComputeHash(code));
        }
    }
}
