using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sapien.Courses;

namespace Sapien.Loot
{
    /// <summary>
    /// The price on somebody's head. Nobody sets it, and no money is made by it: the sexton holds back part of what a killer of strangers
    /// brings out, and that is the price. Whoever brings out the killer's tag gets it. A killer nobody catches for a few runs gets it
    /// back. So a friend or a second account that collects it only hands over what was the killer's own.
    ///
    /// Only the first blow counts: whoever is attacked and wins owes nothing, and neither does whoever kills somebody with a price.
    /// </summary>
    public static class BloodPrice
    {
        /// <summary>Real runs without another murder until the price goes back to its owner.</summary>
        public const int Runs = 4;
        /// <summary>Held back of the run's marks for each stranger killed, and at most.</summary>
        public const float Each = 0.25f, Most = 0.6f;
        /// <summary>From here on the name is on the board at the gate.</summary>
        public const int Posted = 100;

        public static int Held(int marks, int murders) => murders <= 0 ? 0 : (int)MathF.Round(marks * MathF.Min(Most, Each * murders));
    }

    /// <summary>
    /// A score to settle: with the one who killed you last. Bringing out their tag within a few runs pays part of what you lost to them.
    /// It is worth far less than an ordinary run, so two friends who take turns dying would do better to play.
    /// </summary>
    public struct Score
    {
        public const int Runs = 5, Most = 200;
        public const float Share = 0.4f;
        /// <summary>The other's character, 0 = no score.</summary>
        public long Foe;
        public ShortText Name;
        public int Owed;
        public byte Left;
        /// <summary>They are down there now. Told only to those outside, never where.</summary>
        public bool Below;

        public static int Worth(int lost) => Math.Clamp((int)MathF.Round(lost * Share), 40, Most);
    }

    /// <summary>A name on the board at the gate.</summary>
    public struct WantedName { public ShortText Name; public int Price; public bool Below; }
    [InlineArray(Size)] public struct WantedBoard { public const int Size = 3; WantedName _first; }

    /// <summary>Who struck whom first among the parties of one run.</summary>
    public sealed class FirstBlows
    {
        readonly Dictionary<(int, int), int> _first = new Dictionary<(int, int), int>();
        public void Clear() => _first.Clear();
        /// <summary>Writes down a blow; the party that struck first of the two.</summary>
        public int Struck(int by, int other)
        {
            var pair = by < other ? (by, other) : (other, by);
            if (!_first.TryGetValue(pair, out int first)) _first[pair] = first = by;
            return first;
        }
    }
}
