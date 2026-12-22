using System;
using System.Collections.Generic;

namespace Sapien.Guild
{
    /// <summary>What a chamber of an expedition asks of its crew.</summary>
    public enum Chamber : byte { Fight, Carry, Hold, Climb, Dark, Giant }

    /// <summary>
    /// The weekly expedition of a Keep: thirty people, three crews, three ways down at once. No crew can go far alone, because the door of its
    /// next chamber is opened by the crew beside it. So the quickest waits, sends people across, and the whole guild moves at one pace. People
    /// may change crews at the doors. Nobody's own gear is at stake: the expedition shares its falls, and when they are used up it turns back
    /// and may try again the same week.
    /// </summary>
    public sealed class Expedition
    {
        public const int Crews = 3, Depth = 4, Least = 18, Most = 36, SmallestCrew = 5;
        /// <summary>The falls all of them together may take, by head; and the time.</summary>
        public const int FallsEach = 1, Minutes = 50;
        /// <summary>Chests that wait at the house for everybody who came back, once a week.</summary>
        public const int Rewards = 2;

        public enum Stand : byte { Gathering, Under, Back, TurnedBack }
        public Stand State { get; private set; }
        public int FallsLeft { get; private set; }
        public long Ends { get; private set; }
        /// <summary>Chambers each crew has finished.</summary>
        public readonly int[] Done = new int[Crews];
        readonly Dictionary<ulong, int> _crew = new();
        readonly Chamber[] _chambers = new Chamber[Crews * Depth];
        public int Count => _crew.Count;
        public IEnumerable<ulong> People => _crew.Keys;

        /// <summary>Another way down each week: no crew has the same thing twice in a row, no two crews the same thing at once, and the giant is the last of one of them.</summary>
        public Expedition(ulong house, int week)
        {
            uint h = (uint)(house * 2654435761u) ^ (uint)week * 3266489917u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            int turn = (int)(h % 5), step = 1 + (int)(h / 5 % 2);
            for (int d = 0; d < Depth; d++)
                for (int c = 0; c < Crews; c++) _chambers[c * Depth + d] = (Chamber)((turn + d * (3 - step) + c * step) % 5);
            _chambers[(int)(h / 11 % Crews) * Depth + Depth - 1] = Chamber.Giant;
        }

        public Chamber At(int crew, int depth) => _chambers[crew * Depth + depth];
        public int CrewOf(ulong who) => _crew.TryGetValue(who, out int c) ? c : -1;
        public int Size(int crew) { int n = 0; foreach (int c in _crew.Values) if (c == crew) n++; return n; }

        /// <summary>Into a crew, or from one to another. Under way only while neither crew is inside a chamber.</summary>
        public HouseResult Join(House house, ulong who, int crew, long now)
        {
            if ((uint)crew >= Crews) return HouseResult.NothingThere;
            if (house.Member(who) == null) return HouseResult.NotAMember;
            if (!house.Perks(who, now).Expedition) return HouseResult.GiveMoreShares;
            bool known = _crew.TryGetValue(who, out int from);
            if (State > Stand.Under || State == Stand.Under && (!known || !(Waits(from) && Waits(crew)))) return HouseResult.NotNow;
            if (!known && _crew.Count >= Most) return HouseResult.Full;
            _crew[who] = crew;
            return HouseResult.Ok;
        }
        public void Leave(ulong who) => _crew.Remove(who);
        /// <summary>Under way a crew is whoever is in its way: people change where the passages meet.</summary>
        public void Walk(ulong who, int crew) { if (State == Stand.Under && _crew.ContainsKey(who)) _crew[who] = crew; }

        /// <param name="few">For trying it out: however many there are, with falls to spare.</param>
        public HouseResult Start(long now, bool few = false)
        {
            if (State != Stand.Gathering) return HouseResult.NotNow;
            if (!few && _crew.Count < Least) return HouseResult.TooFewBuilders;
            for (int c = 0; c < Crews; c++) if (!few && Size(c) < SmallestCrew) return HouseResult.TooFewBuilders;
            (State, FallsLeft, Ends) = (Stand.Under, few ? Least : _crew.Count * FallsEach, now + Minutes * 60);
            return HouseResult.Ok;
        }

        /// <summary>The first chambers stand open. After that the crew beside must have finished as many as this one has.</summary>
        public bool DoorOpen(int crew) => State == Stand.Under && Done[crew] < Depth && (Done[crew] == 0 || Done[(crew + 1) % Crews] >= Done[crew]);
        bool Waits(int crew) => !DoorOpen(crew);

        /// <summary>A crew has done what its chamber asked. True when that was the last of all.</summary>
        public bool Finished(int crew, long now)
        {
            Step(now);
            if (!DoorOpen(crew)) return false;
            Done[crew]++;
            foreach (int d in Done) if (d < Depth) return false;
            State = Stand.Back;
            return true;
        }

        public int Falls { get; private set; }

        public void Fell(long now)
        {
            Step(now);
            if (State != Stand.Under) return;
            Falls++;
            if (--FallsLeft <= 0) State = Stand.TurnedBack;
        }

        public void Step(long now) { if (State == Stand.Under && now >= Ends) State = Stand.TurnedBack; }
    }
}
