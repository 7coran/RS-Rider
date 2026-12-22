using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Courses;

namespace Sapien.Events
{
    /// <summary>What a parcel asks of whoever carries it. Each wants another way to run.</summary>
    public enum ParcelKind : byte
    {
        None,
        /// <summary>Only the time counts.</summary>
        Letter,
        /// <summary>Every blow and every hard landing cracks it. The time hardly counts.</summary>
        Glass,
        /// <summary>They cool whenever one is slow. How long the way is does not count.</summary>
        Pies,
    }

    /// <summary>Parcels from one square of a city to another: what they ask, how long one has, what they pay. The server's side is Server/Net/Errands.cs.</summary>
    public static class Errand
    {
        /// <summary>The three lie side by side at every post, so choosing is standing at one.</summary>
        public const int Offers = 3;
        /// <summary>Metres a second along the streets that make a letter's time. Sprinting through the streets alone is a little too slow: it takes shortcuts, hops and dashes.</summary>
        public const float Pace = 10f;
        /// <summary>Metres to the parcel, to whoever it is handed to, and to the post it goes to.</summary>
        public const float Reach = 2.4f, Hand = 3f, Arrive = 4f;
        public const float NearWay = 180f, FarWay = 750f;
        /// <summary>New ones lie there this often.</summary>
        public const int TurnTicks = 90 * 60;
        /// <summary>A pair of hands that has not carried it yet adds this share of the time, for so many of them.</summary>
        public const float FreshHands = 0.1f;
        public const int MostHands = 4;
        /// <summary>Who carried it less far than this is not paid.</summary>
        public const float LeastCarried = 25f;
        /// <summary>A landing faster than this cracks glass: a fall of some four metres.</summary>
        public const float HardLanding = 12.5f;
        /// <summary>Shares of a hundred.</summary>
        public const int Crack = 25;
        /// <summary>Pies cool below this speed, by so much a second.</summary>
        public const float WarmSpeed = 7.5f, Cools = 6f;

        public static int Seconds(float metres) => (int)MathF.Ceiling(metres / Pace);
        /// <summary>After this many times its seconds nobody wants it any more.</summary>
        public static float Patience(ParcelKind kind) => kind == ParcelKind.Letter ? 1.7f : 3f;

        /// <param name="used">The time it took as a share of its seconds.</param><param name="whole">0 to 100.</param>
        public static Medal Grade(ParcelKind kind, float used, float whole)
        {
            if (used > Patience(kind) || whole <= 0f) return Medal.None;
            return kind switch
            {
                ParcelKind.Letter => used <= 1f ? Medal.Gold : used <= 1.3f ? Medal.Silver : Medal.Bronze,
                ParcelKind.Glass => whole >= 99f ? used <= 1.4f ? Medal.Gold : Medal.Silver : whole >= 75f ? Medal.Silver : Medal.Bronze,
                _ => whole >= 85f ? Medal.Gold : whole >= 55f ? Medal.Silver : Medal.Bronze,
            };
        }

        /// <summary>Kills of one's own level its experience is worth, by how far it went.</summary>
        public static float Kills(Medal medal, float metres) => MathF.Min(metres, FarWay) / 100f * (medal switch { Medal.Gold => 0.8f, Medal.Silver => 0.5f, Medal.Bronze => 0.2f, _ => 0f });
    }

    /// <summary>
    /// Lamps on roofs that are hard to get to. Whoever reaches one lights it, for themselves and for good; the light shows where the next ones stand.
    /// The spots are found and climbed by Tests/RuleRuns ("roofs"). A lamp's number is its line in the file and is saved with characters: change lines, never take one out.
    /// </summary>
    public static class Lamps
    {
        public const int Most = 64;
        public const float Reach = 1.8f, Shown = 160f;
        /// <summary>Every so many lamps there is something better than a common piece.</summary>
        public const int Set = 10;

        public static List<Vector3> Of(string level)
        {
            var all = new List<Vector3>();
            using var file = typeof(Lamps).Assembly.GetManifestResourceStream("Lamps." + level);
            if (file == null) return all;
            using var lines = new StreamReader(file);
            while (lines.ReadLine() is { } line && all.Count < Most)
            {
                var w = line.Split(' ');
                float N(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                all.Add(new Vector3(N(0), N(1), N(2)));
            }
            return all;
        }
    }

    // ---------------------------------------------------------------- what players are told

    public struct LampSign { public Vector3 At; /// <summary>From 1; 0 = none here.</summary>
        public byte Number; public bool Lit; }
    [InlineArray(Size)] public struct LampSigns { public const int Size = 6; LampSign _first; }
    public struct ParcelOffer { public ParcelKind Kind; public short Seconds, Metres; public Vector3 At; public ShortText To; }
    [InlineArray(Errand.Offers)] public struct ParcelOffers { ParcelOffer _first; }

    public struct ErrandNews
    {
        public byte Lit, Lamps, LastLamp;
        public int LampTick;
        public LampSigns Near;
        /// <summary>At the post close by; <see cref="ParcelKind.None"/> = no post near.</summary>
        public ParcelOffers Offers;
        /// <summary>What one carries.</summary>
        public ParcelKind Carries;
        public Vector3 To;
        public ShortText ToName;
        /// <summary>The tick its seconds are over.</summary>
        public int Due;
        /// <summary>The tick nobody wants it any more.</summary>
        public int Ends;
        public byte Whole, Hands;
        /// <summary>Somebody stands near who could take it on.</summary>
        public bool CanHand;
        /// <summary>What the last one paid, and when.</summary>
        public Medal Paid;
        public int PaidTick;
    }
}
