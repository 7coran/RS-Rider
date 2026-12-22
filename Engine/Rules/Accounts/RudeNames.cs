using System;

namespace Sapien.Accounts
{
    /// <summary>
    /// Names nobody should have to read over a head: slurs, coarse words, and those who murdered by the million. Compared in the folded form
    /// (<see cref="Names.Fold"/>), as it is and with letters that stand twice counted once, so spaces, accents and stretching hide nothing. It stops what is
    /// plain; what it misses, other players report.
    /// </summary>
    public static class RudeNames
    {
        /// <summary>Rude wherever they stand, since no ordinary name holds them (but <see cref="s_harmless"/>).</summary>
        static readonly string[] s_anywhere = ("fuck fuk phuck cunt nigger nigga faggot fagot shithe shitty shitfa bullshit bitch whore slut wank bollock bastard asshole arsehole dickhead cocksuck motherf " +
            "retard tranny kike chink gook wetback beaner raghead towelhead spastic pedophil paedophil pedofil molest rapist blowjob handjob dildo cumshot penis vagina clitoris " +
            "hitler himmler goebbels holocaust heilhit binladen " +
            "mierda pendejo maricon cabron salope encule connard fotze hurensohn arschloch wichser schwuchtel ficken scheiss kurwa blyat").Split(' ');

        /// <summary>Rude only as a whole word or the whole name: "Dickon", "Nazir" and "Yoshito" are fine.</summary>
        static readonly string[] s_alone = ("shit shits ass arse dick dicks cock cocks prick twat tit tits titty boob boobs cum semen jizz rape raper raped anal anus sex sexy porn porno piss pussy fag fags dyke homo spic " +
            "coon paki hoe pedo paedo nonce turd nazi nazis stalin neger puta putain merde polla culo").Split(' ');

        static readonly string[] s_harmless = { "scunthorpe", "therapist", "swank", "wankel", "chinkapin" };

        static string Squeeze(string plain)
        {
            Span<char> to = stackalloc char[Math.Max(plain.Length, 1)];
            int n = 0;
            foreach (char c in plain) if (n == 0 || to[n - 1] != c) to[n++] = c;
            return new string(to.Slice(0, n));
        }

        static bool Alone(string plain) => Array.IndexOf(s_alone, plain) >= 0 || Array.IndexOf(s_alone, Squeeze(plain)) >= 0;

        public static bool Is(string name)
        {
            string all = Names.Fold(name), once = Squeeze(all);
            if (Array.IndexOf(s_harmless, all) >= 0) return false;
            foreach (string w in s_anywhere) if (all.Contains(w, StringComparison.Ordinal) || once.Contains(w, StringComparison.Ordinal)) return true;
            if (Alone(all)) return true;
            foreach (string word in name.Split(' ', '-', '\'')) if (Alone(Names.Fold(word))) return true;
            return false;
        }
    }
}
