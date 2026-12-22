using System;

namespace Sapien.Loot
{
    // To and from what is kept of a character. Whoever leaves inside has died there first (Gone).
    public sealed partial class Raider
    {
        internal void Capture(CharacterSave s)
        {
            CharacterSave.Take(in Mine.Kit, s.Kit);
            CharacterSave.Take(in Mine.Pack, s.Pack);
            CharacterSave.Take(in Mine.Pouch, s.Pouch);
            CharacterSave.Take(in Mine.Locker, s.Locker);
            (s.RankPoints, s.Marks, s.Tasks) = (Mine.RankPoints, Mine.Marks, Mine.Tasks);
            (s.OathDebt, s.BookSeed, s.Wager) = (Mine.OathDebt, Mine.BookSeed, Mine.Wager);
            (s.Orders, s.Price, s.PriceRuns, s.Score) = (Mine.Orders, Mine.Price, Mine.PriceRuns, Mine.Score);
            s.CrewRest = Math.Max(0, (int)MathF.Ceiling((Mine.CrewRest - _tick) / 60f));
            (s.OnRun, s.WithCrew, s.RunPoints) = (Mine.Inside, Mine.Inside && Mine.Crew, Mine.Inside ? Mine.RunPoints : 0);
        }

        /// <summary>
        /// Somebody whose server went down during their run did not choose to leave: they are out alive with everything they had on them,
        /// and the run counts for no task and no bet.
        /// </summary>
        internal void Restore(CharacterSave s)
        {
            CharacterSave.Give(s.Kit, ref Mine.Kit);
            CharacterSave.Give(s.Pack, ref Mine.Pack);
            CharacterSave.Give(s.Pouch, ref Mine.Pouch);
            CharacterSave.Give(s.Locker, ref Mine.Locker);
            (Mine.RankPoints, Mine.Marks, Mine.Tasks) = (s.RankPoints, s.Marks, s.Tasks);
            (Mine.OathDebt, Mine.Wager) = (s.OathDebt, (byte)s.Wager);
            if (s.BookSeed != 0) Mine.BookSeed = s.BookSeed;
            if (s.Orders.Seed != 0) Mine.Orders = s.Orders;
            (Mine.Price, Mine.PriceRuns, Mine.Score) = (s.Price, (byte)s.PriceRuns, s.Score);
            Mine.CrewRest = s.CrewRest > 0 ? _tick + Ticks(s.CrewRest) : 0;
            if (s.OnRun)
            {
                float share = s.WithCrew ? CrewRules.Share : 1f;
                var wallet = Goods.Goods.Wallet;
                DropTags(ref Mine.Pack);
                DropTags(ref Mine.Pouch);
                int marks = RaidShop.Pay(in Mine.Pack) + RaidShop.Pay(in Mine.Pouch);
                int points = s.RunPoints + RaidRules.HandIn(ref Mine.Pack, ref wallet, Mine.Rank) + RaidRules.HandIn(ref Mine.Pouch, ref wallet, Mine.Rank);
                RaidRules.ReturnLoans(ref Mine.Kit);
                RaidRules.ReturnLoans(ref Mine.Pack);
                RaidRules.ReturnLoans(ref Mine.Pouch);
                Goods.Goods.Wallet = wallet;
                Mine.Marks += (int)MathF.Round(marks * share);
                Mine.RankPoints += (int)MathF.Round(points * share);
                (s.OnRun, s.WithCrew, s.RunPoints) = (false, false, 0);
            }
            Changed();
        }

        /// <summary>The tags of the fallen meant something only to the server that is gone.</summary>
        static void DropTags<T>(ref T slots) where T : struct, IItemSlots
        {
            for (int i = 0; i < slots.Length; i++) if (slots.Get(i).Def == ItemCatalog.LeadTag) slots.Set(i, default);
        }
    }
}
