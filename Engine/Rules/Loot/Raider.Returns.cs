using System;
using Sapien.Courses;
using Sapien.Twists;

namespace Sapien.Loot
{
    // Reasons to come back: orders (Orders), prices on heads (BloodPrice) and scores to settle (Score). Each has its own switch.
    public sealed partial class Raider
    {
        /// <summary>The character, and what others call them. Set by whoever lets them in.</summary>
        public long Who;
        public string Name = "";
        bool _lit, _wore;
        ulong _cords;
        int _murders;
        /// <summary>The one whose hand it was, from the blow until the run is closed.</summary>
        Raider _slayer;

        bool Has(Twist rule) => Zone != null && Zone.Fight.Twists.Has(rule);
        Order Taken => Orders.Offer(Mine.Orders.Seed, Mine.Orders.Pick, Zone.Layout);
        bool Under(OrderKind kind) => Has(Twist.Orders) && Mine.Inside && !Mine.Crew && Mine.Orders.Waiting > 0 && Taken.Kind == kind;

        /// <summary>Once a second: a new day, and who of those one looks for is down there.</summary>
        void Returns(int tick)
        {
            if (Mine.Inside) { _wore |= Mine.WearsPack; _lit |= Mine.Lantern; }
            if ((tick + Body.Id) % 60 != 0) return;
            if (Has(Twist.Orders) && !Mine.Inside && Orders.Turn(ref Mine.Orders, Orders.DayOf(Zone.Clock()))) Changed();
            if (Mine.Score.Foe == 0) return;
            bool below = !Mine.Inside && Has(Twist.Scores) && Zone.Inside.Exists(p => p.Who == Mine.Score.Foe);
            if (below != Mine.Score.Below) { Mine.Score.Below = below; Changed(); }
        }

        /// <summary>Takes another of the three offers. What a run has begun it finishes.</summary>
        LootResult TakeOrder(int which)
        {
            if (!Has(Twist.Orders) || Mine.Inside) return LootResult.NotNow;
            if ((uint)which >= Orders.Offers || Mine.Orders.Waiting == 0) return LootResult.NothingThere;
            Mine.Orders.Pick = (byte)which;
            return LootResult.Ok;
        }

        void BeginReturns()
        {
            _lit = false;
            _wore = Mine.WearsPack;
            (_cords, _murders, _slayer) = (0, 0, null);
            Mine.Orders.Done = 0;
            Mine.Score.Below = false;
        }

        void SawRoom(int room)
        {
            if (!Under(OrderKind.Rooms)) return;
            var o = Taken;
            int bit = room == o.A ? 1 : room == o.B ? 2 : room == o.C ? 4 : 0;
            if ((Mine.Orders.Done | bit) == Mine.Orders.Done) return;
            Mine.Orders.Done |= (byte)bit;
            Changed();
        }

        void Counted(OrderKind kind) { if (Under(kind) && Mine.Orders.Done < 255) { Mine.Orders.Done++; Changed(); } }

        /// <summary>A cord pulled: only putting lamps out counts, and each cord once.</summary>
        void PulledCord(int cord)
        {
            if (!Zone.Scene.IsOut(cord) || (_cords >> cord & 1) != 0) return;
            _cords |= 1UL << cord;
            Counted(OrderKind.Lamps);
        }

        /// <summary>Marks for a finished order; the next offers are others.</summary>
        int EndOrder(in RunFacts run, bool crew)
        {
            if (!Has(Twist.Orders) || crew || Mine.Orders.Waiting == 0) return 0;
            var o = Taken;
            bool met = Orders.Met(in o, in Mine.Orders, in run, _lit, _wore);
            Mine.Orders.Done = 0;
            if (!met) return 0;
            Mine.RankPoints += o.Rank;
            (Mine.Orders.Seed, Mine.Orders.Pick, Mine.Orders.Paid) = (Mine.Orders.Seed + 1, 0, (ushort)o.Marks);
            Mine.Orders.Waiting--;
            Mine.Orders.Finished++;
            return o.Marks;
        }

        // ---------------------------------------------------------------- killers

        /// <summary>A blow between two parties, before a truce is looked at.</summary>
        void StruckBy(Raider by, bool killed)
        {
            if (by.Party == Party) return;
            int first = Zone.Blows.Struck(by.Party, Party);
            if (!killed) return;
            _slayer = by;
            if (Has(Twist.Wanted) && first == by.Party && Mine.Price == 0) by._murders++;
        }

        /// <summary>What the sexton holds back of this run's marks, or gives back after enough quiet ones.</summary>
        int HoldBack(int marks, bool gotOut, bool real, bool crew)
        {
            if (!Has(Twist.Wanted) || crew) return 0;
            if (_murders > 0)
            {
                int held = gotOut ? BloodPrice.Held(marks, _murders) : 0;
                Mine.Price += held;
                if (Mine.Price > 0) Mine.PriceRuns = BloodPrice.Runs;
                if (held > 0) Tell(RaidNote.PriceSet, Mine.Price);
                return -held;
            }
            if (!gotOut || !real || Mine.Price == 0 || --Mine.PriceRuns > 0) return 0;
            int back = Mine.Price;
            Mine.Price = 0;
            Tell(RaidNote.PriceBack, back);
            return back;
        }

        /// <summary>The tag of the fallen carries the price that was on their head.</summary>
        int GivePrice() { int p = Mine.Price; (Mine.Price, Mine.PriceRuns) = (0, 0); return p; }

        /// <summary>Remembers who did it, and what one lost by it.</summary>
        void Remember(int lost)
        {
            if (!Has(Twist.Scores) || _slayer == null || _slayer.Who == 0) return;
            Mine.Score = new Score { Foe = _slayer.Who, Name = ShortText.Of(_slayer.Name), Owed = Score.Worth(lost), Left = Score.Runs };
            Tell(RaidNote.ScoreOpen, Mine.Score.Owed);
        }

        void EndScore(bool real)
        {
            if (Mine.Score.Foe == 0 || !real || --Mine.Score.Left > 0) return;
            Mine.Score = default;
        }

        /// <summary>What a tag brings besides the sexton's thanks: the price on that head, and a settled score.</summary>
        int Collect(in LeadTags.Tag tag)
        {
            int marks = 0;
            if (tag.Price > 0)
            {
                if (tag.Party == Party && tag.Owner is Raider mate) { mate.TakeBack(tag.Price); }
                else { marks += tag.Price; Tell(RaidNote.PricePaid, tag.Price); }
            }
            if (Mine.Score.Foe != 0 && tag.Who == Mine.Score.Foe && Has(Twist.Scores))
            {
                marks += Mine.Score.Owed;
                Tell(RaidNote.ScoreSettled, Mine.Score.Owed);
                Mine.Score = default;
            }
            return marks;
        }

        /// <summary>Nobody but friends brought the tag out: the price stays on the head it was on.</summary>
        internal void TakeBack(int price) { Mine.Price += price; Mine.PriceRuns = Math.Max(Mine.PriceRuns, (byte)1); Changed(); }

        /// <summary>What everything worn and packed would sell for: loans are nobody's loss.</summary>
        int CarriedWorth()
        {
            int sum = 0;
            for (int i = 0; i < GearSlots.Size; i++) sum += RaidShop.SellPrice(Mine.Kit.Get(i));
            for (int i = 0; i < PackSlots.Size; i++) sum += RaidShop.SellPrice(Mine.Pack.Get(i));
            for (int i = RaidRules.PouchSlots; i < PouchSlots.Size; i++) sum += RaidShop.SellPrice(Mine.Pouch.Get(i));
            return sum;
        }
    }
}
