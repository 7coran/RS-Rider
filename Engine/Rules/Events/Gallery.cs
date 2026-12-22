using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Sapien.Courses;

namespace Sapien.Events
{
    /// <summary>
    /// A shooting run through a city: from one place to another as fast as one can, past targets high on the walls. Aim is worth time, so slowing
    /// down for a target and flying past it are both right sometimes. Laid out by Tests/RuleRuns ("galleries") into Galleries/LEVEL.txt. Medals
    /// are saved with characters by a run's number: add new ones at the end, never take one out. The server's side is Server/Net/Galleries.cs.
    /// </summary>
    public sealed class Gallery
    {
        public const int Most = 16, MostTargets = 16;
        /// <summary>Metres to the start to begin, and to the end to arrive.</summary>
        public const float Reach = 2.6f, Arrive = 4.5f;
        /// <summary>The start is told of from here on.</summary>
        public const float Told = 60f;
        /// <summary>A target is up while the runner is this near.</summary>
        public const float Up = 60f;
        /// <summary>A target's half width, and that of the bright middle.</summary>
        public const float Size = 0.7f, Middle = 0.22f;
        /// <summary>Seconds: added for a target that still stands at the end and for a saint that was hit, taken off for a bright middle.</summary>
        public const float Missed = 3f, Wrong = 5f, Bull = 1f;
        /// <summary>Metres a second along the streets that make gold, everything counted.</summary>
        public const float Pace = 10f;
        /// <summary>Nobody waits longer than so many times the gold time.</summary>
        public const float Patience = 4f;

        public string From, To;
        public Vector3 Start, End;
        public float Metres;
        public readonly List<Vector3> Targets = new();

        /// <summary>One in four is a saint in his niche and is to be left alone.</summary>
        public static bool Saint(int target) => target % 4 == 2;
        public int Good { get { int n = 0; for (int i = 0; i < Targets.Count; i++) if (!Saint(i)) n++; return n; } }

        /// <summary>Seconds that earn this medal.</summary>
        public float Seconds(Medal medal) => Metres / Pace * (medal == Medal.Gold ? 1f : medal == Medal.Silver ? 1.35f : 2f);
        public Medal Grade(float seconds) => seconds <= Seconds(Medal.Gold) ? Medal.Gold : seconds <= Seconds(Medal.Silver) ? Medal.Silver : seconds <= Seconds(Medal.Bronze) ? Medal.Bronze : Medal.None;
        /// <summary>What counts: the time run, and what the aim made of it.</summary>
        public float Counted(float ran, int hits, int middles, int saints) => MathF.Max(1f, ran + (Good - hits) * Missed + saints * Wrong - middles * Bull);
        /// <summary>In kills of one's own level, altogether: a better medal later pays what it is worth more, the same one nothing.</summary>
        public static int Kills(Medal medal) => medal switch { Medal.Gold => 14, Medal.Silver => 8, Medal.Bronze => 4, _ => 0 };
        public static Medal Has(uint medals, int run) => (Medal)(medals >> run * 2 & 3);

        public static List<Gallery> Of(string level)
        {
            using var file = typeof(Gallery).Assembly.GetManifestResourceStream("Galleries." + level);
            return file == null ? new() : Read(new StreamReader(file));
        }

        /// <summary>A line a run: from; to; metres; and points, first the start, then the end, then the targets.</summary>
        public static List<Gallery> Read(TextReader lines)
        {
            var all = new List<Gallery>();
            while (lines.ReadLine() is { } line && all.Count < Most)
            {
                var part = line.Split(';');
                if (part.Length < 6) continue;
                var g = new Gallery { From = part[0].Trim(), To = part[1].Trim(), Metres = float.Parse(part[2], CultureInfo.InvariantCulture), Start = Point(part[3]), End = Point(part[4]) };
                for (int i = 5; i < part.Length && g.Targets.Count < MostTargets; i++) g.Targets.Add(Point(part[i]));
                all.Add(g);
            }
            return all;
        }

        static Vector3 Point(string words)
        {
            var n = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return new(float.Parse(n[0], CultureInfo.InvariantCulture), float.Parse(n[1], CultureInfo.InvariantCulture), float.Parse(n[2], CultureInfo.InvariantCulture));
        }
        static string Words(Vector3 p) => string.Create(CultureInfo.InvariantCulture, $" {p.X:0.00} {p.Y:0.00} {p.Z:0.00}");
        public string Line()
        {
            string line = string.Create(CultureInfo.InvariantCulture, $"{From}; {To}; {Metres:0};") + Words(Start) + ";" + Words(End);
            foreach (var t in Targets) line += ";" + Words(t);
            return line;
        }
    }

    public enum GalleryHit : byte { None, Target, Middle, Saint }

    /// <summary>What a player is told of shooting runs. Where the targets are they know themselves, from the same file.</summary>
    public struct GalleryNews
    {
        /// <summary>The run one is on, or whose start is near; from 1, 0 = none.</summary>
        public byte Run;
        public bool On;
        /// <summary>A bit for each target that has been hit, saints too.</summary>
        public ushort Hit;
        public byte Hits, Middles, Saints;
        public int Began;
        public GalleryHit Last;
        public int LastTick;
        /// <summary>One's own medal here, and the best counted times since the server started, tenths of a second; 0 = none.</summary>
        public Medal Mine;
        public int Best, MyBest;
        /// <summary>The last one brought to its end: when, what counted, and its medal.</summary>
        public int EndedTick, Counted;
        public Medal Got;
        public bool Better;
    }
}
