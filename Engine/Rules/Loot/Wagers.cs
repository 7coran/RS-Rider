using System;

namespace Sapien.Loot
{
    public enum WagerKind : byte
    {
        /// <summary>Out alive before so many minutes have passed, with valuables worth something.</summary>
        Quick,
        /// <summary>Carry out valuables worth so much.</summary>
        Haul,
        /// <summary>Leave by a named exit.</summary>
        Door,
        /// <summary>Kill the Warden and get out.</summary>
        Warden,
        /// <summary>Carry out valuables without having killed anything.</summary>
        Quiet,
        Count,
    }

    public readonly struct Wager
    {
        public readonly WagerKind Kind;
        /// <summary>Minutes, worth, or the place in <see cref="Wagers.Doors"/>.</summary>
        public readonly int Of;
        public readonly int Stake, Pays;
        public Wager(WagerKind kind, int of, int stake, int pays) { Kind = kind; Of = of; Stake = stake; Pays = pays; }

        public string Text => Kind switch
        {
            WagerKind.Quick => "Out within " + Of + " minutes, with " + Wagers.QuickWorth + " marks of treasure",
            WagerKind.Haul => "Carry out treasure worth " + Of + " marks",
            WagerKind.Door => "Leave by the " + Wagers.Doors[Of].name,
            WagerKind.Warden => "Kill the Warden and get out",
            _ => "Carry out treasure worth " + Of + " marks and kill nothing",
        };
    }

    /// <summary>
    /// The boatman keeps a book. Before a run he offers three bets on how the player will do; one can be taken, the stake
    /// is paid at once, and the next run settles it. The offers follow from a number the player keeps, and a new one
    /// comes only after a real run or a settled bet, so asking again changes nothing.
    /// </summary>
    public static class Wagers
    {
        public const int Offers = 3, QuickWorth = 300;
        static readonly int[] Stakes = { 60, 150, 400 };
        /// <summary>Exits he bets on, and what a stake comes back as.</summary>
        public static readonly (string name, float odds)[] Doors = { ("Night boat", 3f), ("Coffin lift", 3f), ("Well hoist", 2f), ("Bone chute", 2.5f) };
        static readonly (int of, float odds)[] Quick = { (4, 4f), (6, 2.1f) };
        static readonly (int of, float odds)[] Haul = { (500, 1.5f), (800, 2.2f), (1200, 3.5f) };
        static readonly (int of, float odds)[] Quiet = { (300, 2.5f), (800, 4f) };
        const float WardenOdds = 4f;

        /// <summary>One of the three offers that belong to a number: three different kinds, the stake growing.</summary>
        public static Wager Offer(int seed, int which)
        {
            var rng = new LootRng((ulong)(uint)seed * 0x9E3779B1UL + 7UL);
            Span<int> kinds = stackalloc int[(int)WagerKind.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = i;
            for (int i = kinds.Length - 1; i > 0; i--) { int j = rng.Below(i + 1); (kinds[i], kinds[j]) = (kinds[j], kinds[i]); }
            Wager w = default;
            for (int i = 0; i <= which && i < Offers; i++)
            {
                var kind = (WagerKind)kinds[i];
                int of = 0;
                float odds = WardenOdds;
                switch (kind)
                {
                    case WagerKind.Quick: (of, odds) = Quick[rng.Below(Quick.Length)]; break;
                    case WagerKind.Haul: (of, odds) = Haul[rng.Below(Haul.Length)]; break;
                    case WagerKind.Quiet: (of, odds) = Quiet[rng.Below(Quiet.Length)]; break;
                    case WagerKind.Door: of = rng.Below(Doors.Length); odds = Doors[of].odds; break;
                }
                w = new Wager(kind, of, Stakes[i], (int)Math.Round(Stakes[i] * odds / 10f) * 10);
            }
            return w;
        }

        /// <summary>Whether it is a bet on leaving by this exit.</summary>
        public static bool WantsExit(in Wager w, string exit) => w.Kind == WagerKind.Door && string.Equals(Doors[w.Of].name, exit, StringComparison.Ordinal);

        /// <summary>A door that never opened settles nothing: the bet is for the next run.</summary>
        public static bool Stands(in Wager w, in RunFacts run) => w.Kind == WagerKind.Door && run.DoorShut;

        public static bool Won(in Wager w, in RunFacts run)
        {
            if (!run.GotOut || !run.Real) return false;
            return w.Kind switch
            {
                WagerKind.Quick => run.Seconds <= w.Of * 60f && run.Worth >= QuickWorth,
                WagerKind.Haul => run.Worth >= w.Of,
                WagerKind.Door => string.Equals(run.Exit, Doors[w.Of].name, StringComparison.Ordinal),
                WagerKind.Warden => run.Guardian,
                WagerKind.Quiet => run.Worth >= w.Of && run.Kills == 0,
                _ => false,
            };
        }
    }

    /// <summary>
    /// The bone chute carries one thing a run up to the city, ahead of its owner, who may still die for the rest. For
    /// that somebody up there takes a cut. It takes the dearest thing in the pack that fits.
    /// </summary>
    public static class SendAhead
    {
        /// <summary>Cells it can cover.</summary>
        public const int Cells = 4;
        /// <summary>Of a valuable's worth, what still arrives; and the fee for anything else, of its selling price.</summary>
        public const float Arrives = 0.7f, Fee = 0.3f;
        /// <summary>How far the rattle carries (metres).</summary>
        public const float Heard = 30f;

        public static bool Fits(in Item it)
        {
            if (it.IsEmpty || it.Loan || it.Def == ItemCatalog.SaintsHand || RaidShop.SellPrice(in it) <= 0) return false;
            ref readonly var d = ref ItemCatalog.Get(in it);
            return d.Wide * d.High <= Cells;
        }

        public static int FeeOf(in Item it) => ItemCatalog.Get(in it).Type == ItemType.Relic ? 0 : (int)Math.Ceiling(RaidShop.SellPrice(in it) * Fee);

        /// <summary>Place of what would go, or -1.</summary>
        public static int Best<T>(in T pack, int marks) where T : struct, IItemSlots
        {
            int best = -1, most = 0;
            for (int i = 0; i < pack.Length; i++)
            {
                Item it = pack.Get(i);
                if (!Fits(in it) || FeeOf(in it) > marks) continue;
                int worth = RaidShop.SellPrice(in it);
                if (worth <= most) continue;
                most = worth;
                best = i;
            }
            return best;
        }
    }
}
