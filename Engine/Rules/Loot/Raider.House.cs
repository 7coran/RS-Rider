using System;
using Sapien.Guild;

namespace Sapien.Loot
{
    // What a home or a guild house does for the raid side: rows of the Locker, and the way between it and a guild's own.
    public sealed partial class Raider
    {
        /// <summary>The better of home and guild house has changed. Rows are added at once, and taken away only as far as nothing lies in them.</summary>
        public void Housed(in HousePerks perks)
        {
            int rows = perks.LockerRows;
            if (rows == Mine.HouseRows) return;
            if (rows < Mine.HouseRows)
            {
                int used = 0;
                for (int i = 0; i < Mine.Locker.Length; i++)
                {
                    Item it = Mine.Locker.Get(i);
                    if (it.IsEmpty) continue;
                    RaidPack.Shape(in it, it.Turned, out _, out int high);
                    used = Math.Max(used, it.Y + high);
                }
                rows = Math.Min(Mine.HouseRows, Math.Max(rows, used - RaidRules.LockerRows(Mine.Rank)));
                if (rows == Mine.HouseRows) return;
            }
            Mine.HouseRows = rows;
            Version++;
        }

        /// <summary>Takes what was clicked out of the Locker, for the guild's. The caller writes it into a letter in the same tick.</summary>
        public bool LockerGives(int at, in Item seen)
        {
            if (Mine.Inside || (uint)at >= (uint)Mine.Locker.Length || seen.IsEmpty || seen.Loan || Mine.Locker.Get(at) != seen) return false;
            Mine.Locker.Set(at, default);
            Goods.Traded();
            return true;
        }

        /// <summary>Lays something out of a letter into the Locker. False: there is no room now.</summary>
        public bool LockerTakes(in Item thing)
        {
            var cells = Mine.LockerCells;
            if (Mine.Inside || RaidPack.Add(ref Mine.Locker, in cells, thing) != LootResult.Ok) return false;
            Goods.Traded();
            return true;
        }
    }
}
