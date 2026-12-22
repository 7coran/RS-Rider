using System;
using System.Collections.Generic;

namespace Sapien.Loot
{
    /// <summary>
    /// Truces between parties who met inside. Both hold out a hand within a few seconds, and a truce stands until the
    /// run is over. Nothing stops anybody from breaking one: it only makes them an oathbreaker for their next runs,
    /// and every stranger they offer a truce to is told so. Server only.
    /// </summary>
    public sealed class Truces
    {
        /// <summary>Seconds an offer stands, and how near one has to be (metres).</summary>
        public const float OfferSeconds = 12f, Within = 25f;
        /// <summary>Damage that is forgiven as a stray hit, both ways together never counted: each party has its own.</summary>
        public const int Forgiven = 25;
        /// <summary>Real runs until a broken word is forgotten.</summary>
        public const int Runs = 3;
        /// <summary>For each of two parties at truce who leave by the same exit together.</summary>
        public const int SharedMarks = 50;
        /// <summary>How near the other has to stand to lend a hand at an exit (metres).</summary>
        public const float HelpWithin = 7f;

        struct Pact { public int A, B, HarmA, HarmB; }

        readonly List<Pact> _pacts = new List<Pact>();
        readonly Dictionary<int, int> _offers = new Dictionary<int, int>();

        public void Clear()
        {
            _pacts.Clear();
            _offers.Clear();
        }

        int Find(int a, int b)
        {
            for (int i = 0; i < _pacts.Count; i++) if (_pacts[i].A == a && _pacts[i].B == b || _pacts[i].A == b && _pacts[i].B == a) return i;
            return -1;
        }

        public bool Sworn(int a, int b) => a != b && Find(a, b) >= 0;

        /// <summary>A party holds out a hand to those of <paramref name="near"/>. Returns how many truces that made; those parties are in <paramref name="made"/>.</summary>
        public int Offer(int party, ReadOnlySpan<int> near, int tick, int offerTicks, Span<int> made)
        {
            _offers[party] = tick;
            int n = 0;
            foreach (int other in near)
            {
                if (other == party || Find(party, other) >= 0) continue;
                if (!_offers.TryGetValue(other, out int when) || tick - when > offerTicks) continue;
                _pacts.Add(new Pact { A = party, B = other });
                if (n < made.Length) made[n] = other;
                n++;
            }
            return n;
        }

        /// <summary>One party has hurt another. True when that broke their truce, and it is the first who broke it.</summary>
        public bool Harm(int by, int target, int damage, bool killed)
        {
            int i = Find(by, target);
            if (i < 0 || by == target) return false;
            Pact p = _pacts[i];
            int sum = p.A == by ? p.HarmA += damage : p.HarmB += damage;
            _pacts[i] = p;
            if (!killed && sum < Forgiven) return false;
            _pacts.RemoveAt(i);
            _offers.Remove(by);
            _offers.Remove(target);
            return true;
        }
    }

    /// <summary>
    /// Lead tags: what is left of a name. Everybody who falls leaves one in their pack. The sexton pays whoever carries
    /// one out, and a tag brought home by the fallen player's own party gives them back all the points of that run.
    /// The item carries a number, the server knows whose it is. Lasts for one run of the dungeon.
    /// </summary>
    public sealed class LeadTags
    {
        public struct Tag
        {
            public object Owner;
            public int Party, Rank, PointsLost;
            /// <summary>Their run was long enough to count, so that dying at the door earns nobody anything.</summary>
            public bool Real;
            public bool Oathbreaker;
            /// <summary>Whose it is (<see cref="Raider.Who"/>), and the price that was on their head.</summary>
            public long Who; public int Price;
        }

        const int Most = Item.MaxCount;
        readonly Tag[] _tags = new Tag[Most + 1];
        int _last;

        public void Clear()
        {
            Array.Clear(_tags, 0, _tags.Length);
            _last = 0;
        }

        /// <summary>Prices on tags that nobody brought out go back to where they were.</summary>
        public void ReturnPrices()
        {
            for (int i = 0; i < _tags.Length; i++)
            {
                if (_tags[i].Price > 0) (_tags[i].Owner as Raider)?.TakeBack(_tags[i].Price);
                _tags[i].Price = 0;
            }
        }

        public Item Make(in Tag tag)
        {
            _last = _last >= Most ? 1 : _last + 1;
            _tags[_last] = tag;
            return Item.Stack(ItemCatalog.LeadTag, _last);
        }

        /// <summary>Whose tag it is; each can be handed in once.</summary>
        public bool HandIn(in Item it, out Tag tag)
        {
            tag = default;
            if (it.Def != ItemCatalog.LeadTag) return false;
            tag = _tags[it.Count];
            _tags[it.Count] = default;
            return tag.Owner != null;
        }

        /// <summary>What the sexton pays for burying a name. Less than most finds: a thank-you, not a reason to hunt.</summary>
        public static int Pay(in Tag tag) => !tag.Real ? 0 : (40 + 8 * tag.Rank) * (tag.Oathbreaker ? 3 : 1);
    }
}
