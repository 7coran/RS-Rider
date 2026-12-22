using System.Collections.Generic;

namespace Sapien.Social
{
    /// <summary>What somebody means to do in a fight. It binds nobody; it tells the others what to count on.</summary>
    public enum Role : byte { Any, Guard, Mender, Striker }

    /// <summary>One of a party. The place is kept a while for somebody whose line was cut.</summary>
    public sealed class Member
    {
        public long Character;
        public string Name;
        public byte Class;
        public Role Role;
        /// <summary>Null while they are away.</summary>
        public Person Here;
        public int AwaySince;
    }

    public sealed class Party
    {
        public const int Most = 5;
        /// <summary>Ticks a place is kept for somebody who is away, and an invitation waits.</summary>
        public const int KeptFor = 5 * 60 * 60, AskedFor = 45 * 60;
        /// <summary>Party numbers begin here; what is below stands for people alone (<see cref="Combat.Fight.AddPlayer"/>).</summary>
        public const int First = 1 << 20;

        /// <summary>What the fight goes by (<see cref="Combat.Body.Party"/>).</summary>
        public int Number;
        /// <summary>The first one leads.</summary>
        public readonly List<Member> Members = new();
        public Member Leader => Members[0];
        internal bool Changed = true;

        public Member Find(long character) { foreach (var m in Members) if (m.Character == character) return m; return null; }
    }
}
