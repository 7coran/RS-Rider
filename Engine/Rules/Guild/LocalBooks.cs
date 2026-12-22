using System;
using System.Collections.Generic;
using Sapien.Combat;

namespace Sapien.Guild
{
    /// <summary>Guild houses where nothing is kept: tests, tries, made-up company. Every letter arrives at once; nobody else holds a house.</summary>
    public sealed class LocalBooks : IGuildBooks
    {
        readonly Dictionary<Body, (long account, Membership of)> _here = new();
        readonly Dictionary<string, long> _names = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<long> _held = new();
        /// <summary>Unix seconds.</summary>
        public Func<long> Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        internal void Come(Body b, long account) => _here[b] = (account, new Membership());
        internal void Go(Body b) => _here.Remove(b);

        public long Now => Clock();
        public (long Account, long Person) Who(Body b) => _here.TryGetValue(b, out var h) ? (h.account, h.account) : default;
        public Membership Of(Body b) => _here.TryGetValue(b, out var h) ? h.of : null;
        public Body Player(long account) { foreach (var (b, h) in _here) if (h.account == account) return b; return null; }

        public void Found(Body founder, string name, Action<long> answer)
        {
            long house = _names.Count + 1;
            if (!_names.TryAdd(name, house)) { answer(0); return; }
            _held.Add(house);
            Opened(house, null);
            answer(house);
        }

        public void Want(long house) { }
        public bool Holds(long house) => _held.Contains(house);
        public void LetGo(long house) { }
        public byte[] Copy(long house) => null;
        public void Changed(long house) { }
        public Func<long, byte[], bool> Opened { private get; set; }
        public Func<long, byte[]> Write { private get; set; }
        public Func<long, byte[], bool> AtHouse { private get; set; }
        public Func<Body, byte[], bool> AtAccount { private get; set; }
        public void ToHouse(long house, byte[] words) => AtHouse(house, words);
        public void ToAccount(long account, byte[] words) { if (Player(account) is { } b) AtAccount(b, words); }
    }
}
