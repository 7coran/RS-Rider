using System;
using System.Numerics;
using System.Text;

namespace Sapien.Loot
{
    /// <summary>What an order asks of one run. Stable order: it follows from a saved number.</summary>
    public enum OrderKind : byte
    {
        /// <summary>Set foot in three named rooms and get out.</summary>
        Rooms,
        /// <summary>Carry out treasure without ever lighting the lantern.</summary>
        Dark,
        /// <summary>Carry out treasure without ever wearing a pack.</summary>
        Light,
        /// <summary>Leave by one exit together with somebody one made a truce with.</summary>
        Together,
        /// <summary>Open a locked door and get out.</summary>
        Door,
        /// <summary>Put out lamps by so many cords and get out.</summary>
        Lamps,
        /// <summary>Start the winch and get out: everybody hears it.</summary>
        Winch,
        Count,
    }

    /// <summary>One order. Everything in it is for a single run that ends alive.</summary>
    public readonly struct Order
    {
        public readonly OrderKind Kind;
        /// <summary>Marks' worth of treasure, or how many cords.</summary>
        public readonly int Of;
        /// <summary>For <see cref="OrderKind.Rooms"/>: places in the layout's list.</summary>
        public readonly int A, B, C;
        public readonly int Marks, Rank;
        public Order(OrderKind kind, int of, int marks, int rank, int a = -1, int b = -1, int c = -1) { Kind = kind; Of = of; Marks = marks; Rank = rank; A = a; B = b; C = c; }

        public string Text(RaidLayout l) => Kind switch
        {
            OrderKind.Rooms => $"See {l.RoomName(A)}, {l.RoomName(B)} and {l.RoomName(C)}",
            OrderKind.Dark => $"Bring out treasure worth {Of} marks and never light your lantern",
            OrderKind.Light => $"Bring out treasure worth {Of} marks and never wear a pack",
            OrderKind.Together => "Make a truce with a stranger and leave by the same exit",
            OrderKind.Door => "Open a locked door",
            OrderKind.Lamps => $"Put out the lamps in {Of} places",
            _ => "Start the winch",
        };
    }

    /// <summary>A player's orders. The offers follow from a number that only a finished order changes, so waiting or asking again shows no others.</summary>
    public struct OrderBook
    {
        public int Seed;
        /// <summary>The last day an order came in (days since 1970), 0 = never been here.</summary>
        public int Day;
        /// <summary>Orders that wait, the open one included.</summary>
        public byte Waiting;
        /// <summary>Which of the three offers is taken.</summary>
        public byte Pick;
        /// <summary>In this run: a bit for each of the three rooms, or a count.</summary>
        public byte Done;
        /// <summary>What the last finished one paid, and how many were finished in all.</summary>
        public ushort Paid; public int Finished;
    }

    /// <summary>
    /// One order a day for the undercroft, chosen from three that ask for different ways to play a run. A day away costs nothing: up
    /// to three wait. There is no row of days to keep up, and nothing here that cannot be earned by simply going in.
    /// </summary>
    public static class Orders
    {
        public const int Offers = 3, MostWaiting = 3;
        /// <summary>A day begins at this hour, UTC: in the middle of nobody's evening in Europe and America.</summary>
        const int DayBegins = 9 * 3600;

        public static int DayOf(long unixSeconds) => (int)((unixSeconds - DayBegins) / 86400);

        /// <summary>Counts the days that have passed. True when that changed something.</summary>
        public static bool Turn(ref OrderBook b, int today)
        {
            if (b.Day == 0) { (b.Day, b.Waiting) = (today, 1); return true; }
            if (today <= b.Day) return false;       // a clock that jumps back gives nothing
            b.Waiting = (byte)Math.Min(MostWaiting, b.Waiting + (today - b.Day));
            b.Day = today;
            return true;
        }

        public static Order Offer(int seed, int which, RaidLayout l)
        {
            var rng = new LootRng((ulong)(uint)seed * 0x9E3779B1UL + 77UL);
            Span<int> kinds = stackalloc int[(int)OrderKind.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = i;
            for (int i = kinds.Length - 1; i > 0; i--) { int j = rng.Below(i + 1); (kinds[i], kinds[j]) = (kinds[j], kinds[i]); }
            Order o = default;
            for (int i = 0, k = 0; i <= which && k < kinds.Length; k++)
            {
                var kind = (OrderKind)kinds[k];
                if (!Fits(kind, l)) continue;
                i++;
                switch (kind)
                {
                    case OrderKind.Rooms:
                        Span<int> open = stackalloc int[l.Rooms.Length];
                        int n = 0;
                        for (int r = 0; r < l.Rooms.Length; r++) if (Walkable(l, r)) open[n++] = r;
                        for (int j = 0; j < 3; j++) { int p = j + rng.Below(n - j); (open[j], open[p]) = (open[p], open[j]); }
                        o = new Order(kind, 3, 260, 60, open[0], open[1], open[2]);
                        break;
                    case OrderKind.Dark: o = new Order(kind, 400, 240, 60); break;
                    case OrderKind.Light: o = new Order(kind, 200, 280, 60); break;
                    case OrderKind.Together: o = new Order(kind, 1, 350, 80); break;
                    case OrderKind.Door: o = new Order(kind, 1, 320, 80); break;
                    case OrderKind.Lamps: { int cords = Math.Min(5, l.Cords.Length); o = new Order(kind, cords, 40 * cords, 60); break; }
                    default: o = new Order(kind, 1, 220, 60); break;
                }
            }
            return o;
        }

        /// <summary>A dungeon without a winch asks nobody to start one.</summary>
        static bool Fits(OrderKind kind, RaidLayout l)
        {
            switch (kind)
            {
                case OrderKind.Rooms: int n = 0; for (int r = 0; r < l.Rooms.Length; r++) if (Walkable(l, r)) n++; return n >= 3;
                case OrderKind.Together: return Array.Exists(l.Exits, e => e.TogetherSeconds > 0f);
                case OrderKind.Door: return l.Doors.Length > 0;
                case OrderKind.Lamps: return l.Cords.Length >= 3;
                case OrderKind.Winch: return l.Lever != null;
                default: return true;
            }
        }

        /// <summary>A named room with something to look through that is not behind a lock.</summary>
        static bool Walkable(RaidLayout l, int room)
        {
            if (string.IsNullOrEmpty(l.Rooms[room].Name)) return false;
            foreach (var c in l.Containers) if (c.Spot.Room == room && !c.Spot.Locked) return true;
            return false;
        }

        public static bool Met(in Order o, in OrderBook b, in RunFacts run, bool lit, bool wore) => run.GotOut && run.Real && o.Kind switch
        {
            OrderKind.Rooms => b.Done == 7,
            OrderKind.Dark => !lit && run.Worth >= o.Of,
            OrderKind.Light => !wore && run.Worth >= o.Of,
            _ => b.Done >= o.Of,
        };
    }
}
