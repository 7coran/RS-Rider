using System;

namespace Sapien.Loot
{
    /// <summary>
    /// Everything there is to search in one extraction dungeon, server only: the containers that belong to
    /// the place, and the loose things that creatures, the fallen and careless hands leave lying around.
    /// Each has an id: containers 1 to 320 in the zone's order, loose ones the 255 after
    /// that, going round. Which containers stand there at all is rolled for every run (<see cref="RaidSpot.Chance"/>).
    /// </summary>
    public sealed class RaidHoard
    {
        public const int MaxContainers = RaidMask.Size, MaxLoose = 32;

        public sealed class Entry
        {
            public readonly RaidStash Stash = new RaidStash();
            public ushort Id;
            public float X, Y, Z;
            /// <summary>Goes up whenever a viewer has something new to see.</summary>
            public int Version;
            /// <summary>Whoever fell here (<see cref="RaidSource.Fallen"/>), for what they had insured.</summary>
            public object Owner;
            internal int SearchedOn = -1, Age;
            public bool Loose => Id > MaxContainers;
        }

        readonly Entry[] _fixed;
        readonly RaidSpot[] _spots;
        readonly Entry[] _loose = new Entry[MaxLoose];
        /// <summary>Items that must lie somewhere in every fresh dungeon, one each (keys).</summary>
        public ushort[] Hidden = Array.Empty<ushort>();
        /// <summary>Special rounds lie about as well (a trial, see <see cref="RaidRound"/>).</summary>
        public bool Rounds;
        /// <summary>What kind of night it is: how lucky each source is.</summary>
        public RaidNight Night;
        /// <summary>Hide the saint's hand somewhere deep (<see cref="SaintsHand"/>).</summary>
        public bool Hand;
        /// <summary>The container it was put into in this run, or -1.</summary>
        public int HandIn { get; private set; } = -1;
        int _nextLoose = MaxContainers;
        int _age;

        /// <summary>Containers with nothing left in them.</summary>
        public ref readonly RaidMask Emptied => ref _emptied;
        RaidMask _emptied;
        /// <summary>Which spots this run rolled (<see cref="RaidSpot.IsThere"/>); clients work the same out from it.</summary>
        public int Seed { get; private set; }
        /// <summary>Goes up whenever <see cref="Emptied"/> or the loose things changed.</summary>
        public int Revision { get; private set; }

        public RaidHoard(params RaidSpot[] spots)
        {
            int n = Math.Min(spots.Length, MaxContainers);
            _spots = spots;
            _fixed = new Entry[n];
            for (int i = 0; i < n; i++) _fixed[i] = new Entry { Id = (ushort)(i + 1) };
        }

        public bool IsThere(int container) => (uint)container < (uint)_fixed.Length && RaidSpot.IsThere(Seed, container, _spots[container].Chance, _spots[container].Room);

        /// <summary>A fresh dungeon: other containers than last time, all of them filled, nothing on the floor.</summary>
        public void Restock(ref LootRng rng)
        {
            Span<Item> items = stackalloc Item[RaidStash.MaxItems];
            Seed = (int)(rng.Next() >> 32);
            for (int i = 0; i < _fixed.Length; i++)
            {
                int n = IsThere(i) ? RaidLoot.Roll(ref rng, in _spots[i], items, NightRules.Of(Night).LuckOf(_spots[i].Source)) : 0;
                if (Rounds && n > 0 && n < RaidStash.MaxItems && rng.Chance(RaidRound.Chance)) items[n++] = RaidRound.Roll(ref rng);
                _fixed[i].Stash.Fill(_spots[i].Source, items.Slice(0, n));
                _fixed[i].Version++;
            }
            foreach (ushort id in Hidden) Hide(ref rng, id, items);
            HandIn = Hand ? Hide(ref rng, ItemCatalog.SaintsHand, items, true) : -1;
            Array.Clear(_loose, 0, _loose.Length);
            _emptied = default;
            Revision++;
        }

        /// <summary>Put one thing into some container that anybody can get at: as the last thing found there. Returns which, or -1.</summary>
        int Hide(ref LootRng rng, ushort id, Span<Item> items, bool deep = false)
        {
            if (_fixed.Length == 0) return -1;
            int at = rng.Below(_fixed.Length);
            for (int tried = 0; tried < _fixed.Length; tried++, at = (at + 1) % _fixed.Length)
            {
                RaidStash s = _fixed[at].Stash;
                if (_spots[at].Locked || deep && !SaintsHand.May(in _spots[at]) || s.Count == 0 || s.Count >= RaidStash.MaxItems) continue;
                s.Items.AsSpan(0, s.Count).CopyTo(items);
                items[s.Count] = Item.Stack(id, 1);
                s.Fill(_spots[at].Source, items.Slice(0, s.Count + 1));
                return at;
            }
            return -1;
        }

        public Entry Find(int id)
        {
            if (id <= 0) return null;
            if (id <= MaxContainers) return id <= _fixed.Length ? _fixed[id - 1] : null;
            foreach (Entry e in _loose) if (e != null && e.Id == id) return e;
            return null;
        }

        public Entry GetLoose(int index) => _loose[index];

        /// <summary>Leave things on the floor. More than one pile holds makes several, side by side.</summary>
        public void Leave(RaidSource source, ReadOnlySpan<Item> items, float x, float y, float z, bool known = false, object owner = null)
        {
            for (int at = 0, k = 0; at < items.Length; at += RaidStash.MaxItems, k++)
            {
                Entry e = NewLoose(x + (k + 1) / 2 * (k % 2 == 0 ? -0.8f : 0.8f), y, z);
                e.Stash.Fill(source, items.Slice(at, Math.Min(RaidStash.MaxItems, items.Length - at)), known);
                e.Owner = owner;
            }
            Revision++;
        }

        /// <summary>Put one thing down: onto what already lies dropped within a step, else on its own.</summary>
        public void PutDown(in Item item, float x, float y, float z)
        {
            foreach (Entry e in _loose)
            {
                if (e == null || e.Stash.Source != RaidSource.Dropped) continue;
                float dx = e.X - x, dy = e.Y - y, dz = e.Z - z;
                if (dx * dx + dy * dy + dz * dz > 2.25f || !e.Stash.Put(in item)) continue;
                e.Version++;
                return;
            }
            Span<Item> one = stackalloc Item[] { item };
            Leave(RaidSource.Dropped, one, x, y, z, true);
        }

        /// <summary>The dungeon is empty: insured things still lying where their owner fell go back, once.</summary>
        public void ReturnInsured(Action<object, Item> give)
        {
            foreach (Entry e in _loose)
            {
                if (e?.Owner == null) continue;
                for (int i = 0; i < e.Stash.Count; i++)
                {
                    Item it = e.Stash.Items[i];
                    if (!it.Insured) continue;
                    e.Stash.Items[i] = default;
                    it.Insured = false;
                    give(e.Owner, it);
                }
                e.Owner = null;
            }
        }

        /// <summary>
        /// Somebody looks through a stash for this tick. However many look together, it goes at the speed
        /// of one. True when something came to light.
        /// </summary>
        public bool Search(Entry e, int tick)
        {
            if (e.SearchedOn == tick) return false;
            e.SearchedOn = tick;
            if (!e.Stash.Search()) return false;
            Touched(e);
            return true;
        }

        /// <summary>Where the saint's hand lies now: true with the entry while nobody has it.</summary>
        public bool FindHand(out Entry at)
        {
            at = HandIn >= 0 ? _fixed[HandIn] : null;
            if (at != null && Holds(at)) return true;
            foreach (Entry e in _loose) if (e != null && Holds(e)) { at = e; return true; }
            at = null;
            return false;
        }

        static bool Holds(Entry e)
        {
            for (int i = 0; i < e.Stash.Count; i++) if (e.Stash.Items[i].Def == ItemCatalog.SaintsHand) return true;
            return false;
        }

        /// <summary>Call after taking something out.</summary>
        public void Touched(Entry e)
        {
            e.Version++;
            if (!e.Stash.Emptied) return;
            if (e.Loose)
            {
                for (int i = 0; i < _loose.Length; i++) if (_loose[i] == e) _loose[i] = null;
                Revision++;
                return;
            }
            if (_emptied[e.Id - 1]) return;
            _emptied[e.Id - 1] = true;
            Revision++;
        }

        Entry NewLoose(float x, float y, float z)
        {
            int at = 0;
            for (int i = 1; i < _loose.Length && _loose[at] != null; i++)
                if (_loose[i] == null || Worth(_loose[i]) < Worth(_loose[at])) at = i;
            do _nextLoose = _nextLoose >= MaxContainers + 255 ? MaxContainers + 1 : _nextLoose + 1; while (Find(_nextLoose) != null);
            return _loose[at] = new Entry { Id = (ushort)_nextLoose, X = x, Y = y, Z = z, Age = ++_age };
        }

        // When the floor is full, creature remains go before dropped things, a fallen player's pack last; older first.
        static long Worth(Entry e)
        {
            for (int i = 0; i < e.Stash.Count; i++) if (e.Stash.Items[i].Def == ItemCatalog.SaintsHand) return long.MaxValue;
            int kind = e.Stash.Source switch { RaidSource.Creature => 0, RaidSource.Fallen => 2, _ => 1 };
            return ((long)kind << 32) + e.Age;
        }
    }
}
