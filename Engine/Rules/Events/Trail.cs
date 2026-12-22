using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Sapien.Events
{
    /// <summary>One note of a trail: what it says about the place where the next one lies.</summary>
    public readonly struct TrailStop
    {
        public readonly string Place, Riddle;
        public TrailStop(string place, string riddle) { Place = place; Riddle = riddle; }
    }

    /// <summary>
    /// Torn notes that lead through a city by riddles, never by a mark on the map. Written by hand in Trails/LEVEL.txt: a title, the place where the
    /// first note lies, and one line a stop. Trails are saved with characters by their number: add new ones at the end, never take one out.
    /// The server's side is Server/Net/Trails.cs.
    /// </summary>
    public sealed class Trail
    {
        public const int Most = 32;
        /// <summary>Metres: to take a note; to see one; how near a friend must be to come along.</summary>
        public const float Reach = 2.2f, Seen = 16f, Friends = 20f;
        /// <summary>A first note is pointed out from here, and from a lit lamp on a roof the nearest one however far it is.</summary>
        public const float FirstSeen = 40f;
        /// <summary>Kills of one's own level a note is worth, and what lies at the end.</summary>
        public const int NoteKills = 4, EndKills = 20;

        public string Title, Start;
        public readonly List<TrailStop> Stops = new();

        /// <summary>How close is one? The only help there is, and it never says which way.</summary>
        public static Warmth Feel(float metres) => metres < 45f ? Warmth.Hot : metres < 120f ? Warmth.Warm : metres < 300f ? Warmth.Cool : Warmth.Cold;

        public static List<Trail> Of(string level)
        {
            var all = new List<Trail>();
            using var file = typeof(Trail).Assembly.GetManifestResourceStream("Trails." + level);
            if (file == null) return all;
            using var lines = new StreamReader(file);
            while (lines.ReadLine() is { } line && all.Count <= Most)
            {
                if (line.Length == 0) continue;
                if (line[0] == '#') { all.Add(new Trail { Title = line.Substring(1).Trim() }); continue; }
                var now = all[^1];
                if (now.Start == null) { now.Start = line.Trim(); continue; }
                int cut = line.IndexOf(": ", StringComparison.Ordinal);
                now.Stops.Add(new TrailStop(line.Substring(0, cut), line.Substring(cut + 2).Trim()));
            }
            return all;
        }
    }

    public enum Warmth : byte { None, Cold, Cool, Warm, Hot }
    public enum TrailNote : byte { None, First, Next, Cache }

    /// <summary>What a player is told of trails: never where the next note is, until they stand almost on it.</summary>
    public struct TrailNews
    {
        /// <summary>From 1; 0 = not on one. And how many notes of it are found besides the first.</summary>
        public byte Trail, Step;
        public Warmth Feel;
        public byte Done, All;
        /// <summary>A note in sight, and whose trail it begins.</summary>
        public TrailNote Note;
        public byte Begins;
        public Vector3 At;
        /// <summary>The last note or cache: when, and which it was.</summary>
        public int FoundTick;
        public TrailNote Found;
    }
}
