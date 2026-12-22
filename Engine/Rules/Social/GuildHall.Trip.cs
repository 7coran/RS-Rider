using System;
using System.Collections.Generic;
using System.Linq;
using Sapien.Combat;
using Sapien.Guild;

namespace Sapien.Social
{
    // The weekly expedition: gathering for it, going down, coming back. It is held on the server where its people are, whoever holds the house.
    public sealed partial class GuildHall
    {
        readonly Dictionary<long, Expedition> _trips = new();

        /// <summary>Takes them down (<c>DepthsRun.Start</c>): the guild, its expedition, who has signed up.</summary>
        public Func<long, Expedition, IEnumerable<(Body body, ulong who)>, HouseResult> Descend = (_, _, _) => HouseResult.NothingThere;

        void Join(Guest g, int crew)
        {
            if (See(g.House, true) is not { } h) { _crowd.Tell(g.P, Told.OneMoment); return; }
            _trips.TryGetValue(g.House, out var trip);
            if (trip == null)
            {
                int week = HouseRules.Week(Now);
                if (h.TripWeek >= week) { _crowd.Tell(g.P, Told.TripDone); return; }
                trip = new Expedition(h.Id, week);
            }
            var r = trip.Join(h, g.Who, crew, Now);
            if (r != HouseResult.Ok) { _crowd.Tell(g.P, r == HouseResult.GiveMoreShares && h.Working(Now) < HouseRules.Tiers ? Told.HouseTooSmall : Words(r)); return; }
            if (_trips.TryAdd(g.House, trip)) Say(g.House, Told.TripGathers, g.P.Name);
            TripPages(g.House);
        }

        /// <summary>Doesn't come along after all. Under way that is <c>DepthsRun</c>'s to say.</summary>
        void Forsake(Guest g)
        {
            if (!_trips.TryGetValue(g.House, out var trip) || trip.State != Expedition.Stand.Gathering || trip.CrewOf(g.Who) < 0) return;
            trip.Leave(g.Who);
            if (trip.Count == 0) _trips.Remove(g.House);
            TripPages(g.House);
        }

        void Start(Guest g)
        {
            if (See(g.House)?.Member(g.Who) is not { Role: >= HouseRole.Officer }) { _crowd.Tell(g.P, Told.NotYourRank); return; }
            if (!_trips.TryGetValue(g.House, out var trip) || trip.State != Expedition.Stand.Gathering) { _crowd.Tell(g.P, Told.OneMoment); return; }
            long house = g.House;
            var r = Descend(house, trip, _here.Values.Where(o => o.House == house).Select(o => (o.P.Body, o.Who)).ToList());
            if (r != HouseResult.Ok) _crowd.Tell(g.P, r switch { HouseResult.TooFewBuilders => Told.TripTooFew, HouseResult.NotNow => Told.DepthsTaken, _ => Told.NotHere });
            TripPages(house);
        }

        /// <summary>It is over, with those who are still there.</summary>
        public void Ended(long house, Expedition trip, IReadOnlyList<Body> there)
        {
            _trips.Remove(house);
            bool back = trip.State == Expedition.Stand.Back;
            if (back)
            {
                var people = there.Select(b => _here.GetValueOrDefault(b)).Where(g => g != null && g.House == house).ToList();
                Books.ToHouse(house, Letter(w =>
                {
                    w.Write((byte)Wish.CameBack); w.Write(0L); w.Write(0UL); w.Write("");
                    w.Write(trip.Falls); w.Write((byte)people.Count);
                    foreach (var g in people) w.Write(g.Who);
                }));
                foreach (var g in people) Did(g, Deed.GroupDungeon);
            }
            Say(house, back ? Told.TripBack : Told.TripTurnedBack, "");
            TripPages(house);
        }

        void TripPages(long house) { foreach (var g in _here.Values) if (g.House == house) Turn(g.P, Page.Trip, 0); }
    }
}
