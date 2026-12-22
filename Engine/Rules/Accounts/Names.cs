using System;
using System.Text;

namespace Sapien.Accounts
{
    /// <summary>What came of a wish at the desk (<see cref="Desk"/>). Stable order: it is sent.</summary>
    public enum Verdict : byte
    {
        Ok,
        /// <summary>Not 2 to 20 letters with single spaces, hyphens or apostrophes between them, or the same letter three times in a row.</summary>
        NotAName,
        /// <summary>It sounds like somebody who works on the game.</summary>
        Reserved,
        NameTaken,
        /// <summary>No such race, proportions, piece or class, or not for this race.</summary>
        NotABody,
        /// <summary>As many characters as an account may have, or as many deleted ones as are kept.</summary>
        Full,
        /// <summary>No character of that number.</summary>
        NotThere,
        /// <summary>That character is in the world right now.</summary>
        Playing,
        /// <summary>The name typed to confirm is another one.</summary>
        NotTheName,
        /// <summary>Renamed only lately.</summary>
        TooSoon,
        /// <summary>Not a wish at all.</summary>
        Nonsense,
        /// <summary>Nobody should have to read it (<see cref="RudeNames"/>).</summary>
        Rude,
    }

    /// <summary>How characters may be called. Two names that read the same count as one: case, accents, spaces, hyphens and apostrophes make no difference.</summary>
    public static class Names
    {
        public const int Least = 2, Most = 20;

        static readonly string[] s_reserved = { "admin", "administrator", "moderator", "gamemaster", "developer", "support", "sapien", "system", "server" };

        // U+00C0 to U+017F, each as the plain letters it is read as; '.' is no letter (the signs for times and divided)
        const string Accented =
            "a a a a a a aec e e e e i i i i d n o o o o o . o u u u u y thss" +
            "a a a a a a aec e e e e i i i i d n o o o o o . o u u u u y thy " +
            "a a a a a a c c c c c c c c d d d d e e e e e e e e e e g g g g " +
            "g g g g h h h h i i i i i i i i i i ijijj j k k k l l l l l l l " +
            "l l l n n n n n n n n n o o o o o o oeoer r r r r r s s s s s s " +
            "s s t t t t t t u u u u u u u u u u u u w w y y y z z z z z z s ";

        static ReadOnlySpan<char> Plain(char c)
        {
            if (c is >= 'a' and <= 'z') return char.ToString(c);
            if (c is >= 'A' and <= 'Z') return char.ToString((char)(c + 32));
            if (c < 0xC0 || c > 0x17F) return default;
            var two = Accented.AsSpan((c - 0xC0) * 2, 2).TrimEnd(' ');
            return two[0] == '.' ? default : two;
        }

        /// <summary>The form names are compared in: plain small letters alone.</summary>
        public static string Fold(string name)
        {
            var to = new StringBuilder(name.Length);
            foreach (char c in name) to.Append(Plain(c));
            return to.ToString();
        }

        public static Verdict Check(string name)
        {
            if (name == null || name.Length < Least || name.Length > Most) return Verdict.NotAName;
            int same = 1;
            for (int i = 0; i < name.Length; i++)
            {
                bool letter = !Plain(name[i]).IsEmpty;
                if (!letter && (name[i] is not (' ' or '-' or '\'') || i == 0 || i == name.Length - 1 || Plain(name[i - 1]).IsEmpty)) return Verdict.NotAName;
                same = i > 0 && Plain(name[i]).SequenceEqual(Plain(name[i - 1])) ? same + 1 : 1;
                if (same > 2) return Verdict.NotAName;
            }
            string plain = Fold(name);
            foreach (string r in s_reserved) if (plain.StartsWith(r, StringComparison.Ordinal)) return Verdict.Reserved;
            return RudeNames.Is(name) ? Verdict.Rude : Verdict.Ok;
        }

        /// <summary>As it is written: a capital at the start of each word and small letters after it, so that nobody passes for somebody else with a capital I for a small l.</summary>
        public static string Written(string name)
        {
            var to = new StringBuilder(name.Length);
            bool first = true;
            foreach (char c in name)
            {
                to.Append(first ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
                first = c is ' ' or '-' or '\'';
            }
            return to.ToString();
        }

        /// <summary>Another name like this one, for a character that comes without a player to ask: the first is the name itself, the next have a syllable or two behind it.</summary>
        public static string Another(string name, int turn, Random random)
        {
            if (turn == 0) return name;
            const string first = "bdfgklmnrstvz", then = "aeiou";
            var to = new StringBuilder(name, 0, Math.Min(name.Length, Most - 7), Most);
            if (!char.IsLetter(to[to.Length - 1])) to.Length--;
            to.Append(' ');
            int behind = to.Length;
            // chance spells a rude word now and then
            do
            {
                to.Length = behind;
                for (int i = 0; i < 1 + Math.Min(turn, 2); i++) to.Append(first[random.Next(first.Length)]).Append(then[random.Next(then.Length)]);
            }
            while (RudeNames.Is(to.ToString()) && !RudeNames.Is(name));
            return Written(to.ToString());
        }
    }
}
