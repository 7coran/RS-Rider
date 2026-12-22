using System;
using System.Collections.Generic;

namespace Sapien.Guild
{
    /// <summary>A house whose people are in this copy of the city.</summary>
    public struct FaceClaim
    {
        public ulong House;
        /// <summary>The tier in use, which is the shape the street sees.</summary>
        public int Tier;
        public int Present, Laid;
        public byte Address;
    }

    /// <summary>One guild plot in this copy of the city.</summary>
    public struct Plot
    {
        /// <summary>The house standing here, 0 for the plain one the city puts up.</summary>
        public ulong House;
        public int Tier;
        /// <summary>Nobody is near enough to see the building change, or to stand where a wall would come up.</summary>
        public bool Clear;
        /// <summary>Guild Island: only a finished Keep stands here.</summary>
        public bool Great;
    }

    /// <summary>
    /// Which houses stand on the city's few guild plots. Any number of guilds share them: every plot's door opens everybody's
    /// own house, a private copy of the inside, and the buildings on show are those of guilds who are in town. Everybody in one
    /// copy of the city sees the same buildings, so walls and cover are the same for both sides of a fight.
    /// </summary>
    public static class PlotFaces
    {
        /// <summary>Give the plots out again. Buildings only change where nobody is looking. Returns how many changed.</summary>
        public static int Assign(Plot[] plots, List<FaceClaim> claims)
        {
            claims.Sort((a, b) => a.Tier != b.Tier ? b.Tier - a.Tier : a.Present != b.Present ? b.Present - a.Present : a.Laid != b.Laid ? b.Laid.CompareTo(a.Laid) : a.House.CompareTo(b.House));
            // Whoever stands and is still in town keeps their plot, unless a house of a higher tier has none.
            var stays = new bool[plots.Length];
            var waiting = new List<FaceClaim>();
            foreach (FaceClaim c in claims)
            {
                int at = Array.FindIndex(plots, p => p.House == c.House);
                if (at < 0) waiting.Add(c);
                else if (!plots[at].Great || c.Tier == HouseRules.Tiers) stays[at] = true;
            }
            int changed = 0;
            foreach (FaceClaim c in waiting)
            {
                int at = Free(plots, stays, in c);
                if (at < 0) at = Lowest(plots, c.Tier);
                if (at < 0) continue;
                stays[at] = true;
                plots[at].House = c.House;
                plots[at].Tier = c.Tier;
                changed++;
            }
            for (int i = 0; i < plots.Length; i++)
            {
                if (!plots[i].Clear || plots[i].House == 0) continue;
                int c = claims.FindIndex(x => x.House == plots[i].House);
                int tier = stays[i] && c >= 0 ? claims[c].Tier : 0;
                if (tier == plots[i].Tier) continue; // still the same shape, or it has grown since
                plots[i].Tier = tier;
                if (tier == 0) plots[i].House = 0;
                changed++;
            }
            return changed;
        }

        static int Free(Plot[] plots, bool[] stays, in FaceClaim c)
        {
            bool Fits(int i, int tier) => !stays[i] && plots[i].Clear && (!plots[i].Great || tier == HouseRules.Tiers);
            if (c.Tier == HouseRules.Tiers)
                for (int i = 0; i < plots.Length; i++) if (plots[i].Great && Fits(i, c.Tier)) return i;
            if (c.Address < plots.Length && Fits(c.Address, c.Tier)) return c.Address;
            for (int i = 0; i < plots.Length; i++) if (Fits(i, c.Tier)) return i;
            return -1;
        }

        static int Lowest(Plot[] plots, int below)
        {
            int best = -1;
            for (int i = 0; i < plots.Length; i++)
            {
                if (!plots[i].Clear || plots[i].Great || plots[i].Tier >= below) continue;
                if (best < 0 || plots[i].Tier < plots[best].Tier) best = i;
            }
            return best;
        }
    }

    /// <summary>
    /// The private insides of houses on one server: a fixed number of berths far away from the city, each big enough for a Keep.
    /// A house opens in a free one when its first visitor comes and closes a while after the last has gone. When all are taken the
    /// visitor goes to another server's.
    /// </summary>
    public sealed class HouseCopies
    {
        public const int StaysOpen = 120;

        struct Berth { public ulong House; public int Inside; public long EmptySince; }

        readonly Berth[] _berths;

        public HouseCopies(int berths) { _berths = new Berth[berths]; }

        /// <summary>The berth to send a visitor to, or -1 when this server has none left. The house is open from then on.</summary>
        public int Enter(ulong house, long now)
        {
            int free = -1;
            for (int i = 0; i < _berths.Length; i++)
            {
                ref Berth b = ref _berths[i];
                if (b.House == house) { b.Inside++; return i; }
                if (b.House != 0 && b.Inside == 0 && now - b.EmptySince >= StaysOpen) b.House = 0;
                if (b.House == 0 && free < 0) free = i;
            }
            // Only once it is sure the house isn't open anywhere here: one house never has two insides.
            if (free >= 0) _berths[free] = new Berth { House = house, Inside = 1 };
            return free;
        }

        public void Leave(ulong house, long now)
        {
            for (int i = 0; i < _berths.Length; i++)
            {
                ref Berth b = ref _berths[i];
                if (b.House != house || b.Inside == 0) continue;
                if (--b.Inside == 0) b.EmptySince = now;
            }
        }

        public int Open
        {
            get
            {
                int n = 0;
                foreach (Berth b in _berths) if (b.House != 0) n++;
                return n;
            }
        }
    }
}
