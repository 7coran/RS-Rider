using System.Collections.Generic;

namespace Sapien.Guild
{
    /// <summary>What a guild's book tells. Stable order: it is saved.</summary>
    public enum Entry : byte { Founded, Raised, Contract, Expedition, FirstGiant, FirstExpedition, Record, Joined }

    public readonly struct Line
    {
        public readonly int Week;
        public readonly Entry What;
        public readonly string Name;
        public readonly int Number;
        public Line(int week, Entry what, string name, int number) => (Week, What, Name, Number) = (week, what, name, number);
    }

    /// <summary>
    /// The book in a guild's hall: what it did, week by week, and who was there. It gives nothing and is never lost, so that a year together
    /// can be read. Firsts, tiers and records stay for good; the ordinary weeks make room when it is full, oldest first.
    /// </summary>
    public sealed class Chronicle
    {
        public const int Most = 400;
        public readonly List<Line> Lines = new List<Line>();

        static bool Lasts(Entry e) => e is not (Entry.Contract or Entry.Expedition or Entry.Joined);

        public void Write(int week, Entry what, string name, int number)
        {
            Lines.Add(new Line(week, what, name ?? "", number));
            if (Lines.Count <= Most) return;
            int old = Lines.FindIndex(l => !Lasts(l.What));
            Lines.RemoveAt(old < 0 ? 0 : old);
        }

        /// <summary>Once in the guild's life, for a first.</summary>
        public bool First(int week, Entry what, string name, int number)
        {
            foreach (var l in Lines) if (l.What == what) return false;
            Write(week, what, name, number);
            return true;
        }

        /// <summary>A record is written when it beats the last one of that name. Lower is better: seconds, or falls.</summary>
        public bool Record(int week, string name, int number)
        {
            for (int i = Lines.Count - 1; i >= 0; i--) if (Lines[i].What == Entry.Record && Lines[i].Name == name) { if (Lines[i].Number <= number) return false; break; }
            Write(week, Entry.Record, name, number);
            return true;
        }

        /// <summary>The lines of one year since the first, for the evening the guild reads them aloud.</summary>
        public IEnumerable<Line> Year(int year)
        {
            if (Lines.Count == 0) yield break;
            int from = Lines[0].Week + year * 52;
            foreach (var l in Lines) if (l.Week >= from && l.Week < from + 52) yield return l;
        }

        public static string Say(in Line l) => l.What switch
        {
            Entry.Founded => $"{l.Name} founded the guild",
            Entry.Raised => $"{l.Number} pairs of hands raised the {l.Name}",
            Entry.Contract => $"{l.Name}: done by {l.Number}",
            Entry.Expedition => $"{l.Number} went down together and came back",
            Entry.FirstExpedition => $"The first expedition came back, {l.Number} strong",
            Entry.FirstGiant => $"{l.Name} helped to fell a giant, the guild's first",
            Entry.Record => $"{l.Name}: {l.Number}",
            _ => $"{l.Name} joined",
        };
    }
}
