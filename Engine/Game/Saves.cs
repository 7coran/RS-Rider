using System.Net;
using System.Net.Http.Json;
using Sapien.Abilities;
using Sapien.Accounts;
using Sapien.Online;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>
/// Who plays, as the player's own computer knows it: the key that makes a guest the same guest every time, the character asked for, and
/// where games hosted here are kept. Scripted runs have none of it unless they name a folder with <c>-keep DIR</c>.
/// </summary>
sealed class Who
{
    /// <summary>Where this player's key and hosted worlds lie; null = nothing is kept.</summary>
    public readonly string? Folder;
    readonly byte[] _key;
    /// <summary>Which of the characters; the screen to choose from sets it.</summary>
    public byte Place;
    Newborn? _new;
    readonly string? _signIn, _as;

    public Who(string[] args, bool plays)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        Folder = Option("-keep") ?? (plays ? Mine : null);
        _key = Folder == null ? GuestKey.Make() : Kept(Path.Combine(Folder, "guest.key"), GuestKey.Make);
        Place = byte.TryParse(Option("-place"), out byte place) ? place : (byte)0;
        var made = new Newborn { Name = Option("-name") ?? "Traveller", Class = args.Contains("-gunner") ? SkillClass.Gunner : SkillClass.Archer, Figure = FigureOf(Option("-race"), Option("-sliders")) };
        if (!made.IsValid) throw new ArgumentException("-name wants 2 to 20 letters, -sliders seven numbers from -127 to 127");
        _new = made;
        (_signIn, _as) = (Option("-signin"), Option("-as"));
    }

    public static string Mine => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sapien");

    public static Figure FigureOf(string? race, string? sliders)
    {
        var f = new Figure { Race = PlayRace.Starborn };
        if (race != null)
        {
            // a list says what everybody looks like in a picture; the first of it is this player
            foreach (var g in Figure.All) if (g.BodyName == race.Split(',')[0]) f = g;
        }
        if (string.IsNullOrEmpty(sliders)) return f;
        var s = sliders.Split(',');
        if (s.Length != 7) return default;
        sbyte S(int i) => sbyte.TryParse(s[i], out sbyte v) ? v : (sbyte)0;
        (f.Height, f.Build, f.Waist, f.Shoulders, f.Arms, f.Legs, f.Head) = (S(0), S(1), S(2), S(3), S(4), S(5), S(6));
        return f;
    }

    static byte[] Kept(string path, Func<byte[]> make)
    {
        if (File.Exists(path)) return File.ReadAllBytes(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[] made = make();
        File.WriteAllBytes(path, made);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return made;
    }

    /// <summary>This one, who is there already, and nobody new.</summary>
    public void Choose(byte place) => (Place, _new) = (place, null);

    /// <summary>What a guest says to a server of this name.</summary>
    public byte[] Guest(ulong server, bool toDesk = false) => new Knock { Proof = GuestKey.CodeFor(_key, server.ToString("x16")), ToDesk = toDesk, Place = Place, New = toDesk ? null : _new }.Write();

    /// <summary>What to say with a ticket, from the sign-in service or from the server that sent this player on.</summary>
    public Papers With(byte[] ticket, bool toDesk = false) => ticket.Length != TicketSeal.Size ? throw new ArgumentException("not a ticket")
        : new(new Knock { Proof = ticket[..TicketSeal.OpenSize], ToDesk = toDesk, Place = Place, New = toDesk ? null : _new }.Write(), ticket[TicketSeal.OpenSize..]);

    /// <summary>The body this player asked for; whoever has a character already keeps its own.</summary>
    public Figure Chosen => _new?.Figure ?? default;

    public bool SignsIn => _signIn != null;

    /// <summary>Asks the sign-in service (<c>-signin URL</c>) for a ticket and the server to play on. Waits; before the game starts, never in it.</summary>
    public (IPEndPoint server, byte[] ticket) SignIn()
    {
        var url = new Uri(_signIn!);
        if (url.Scheme != "https" && !url.IsLoopback) throw new ArgumentException("the sign-in service must be reached over https");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // Steam's own ticket takes the place of this once the game is on Steam
        using var answer = http.PostAsJsonAsync(new Uri(url, "/signin"), new { provider = "dev", proof = _as ?? "somebody" }).GetAwaiter().GetResult();
        if (!answer.IsSuccessStatusCode) throw new IOException($"Sign-in failed: {(int)answer.StatusCode}");
        var said = answer.Content.ReadFromJsonAsync<Told>().GetAwaiter().GetResult()!;
        return (IPEndPoint.Parse(said.Address), Convert.FromBase64String(said.Ticket));
    }
    sealed record Told(string Ticket, int Server, string Address);

    /// <summary>What the world kept in this folder is known again by, and its save file.</summary>
    public static (byte[] key, string file) World(string folder) => (Kept(Path.Combine(folder, "world.key"), Host.NewKey), Path.Combine(folder, "world.save"));

    /// <summary>Loads somebody at once, for a game that starts with its own player. Waits; never in a frame.</summary>
    public static Resident Load(Roster roster, byte[] knock)
    {
        for (int tick = 0; tick < 3000; tick++)
        {
            var answer = roster.Ask(knock, tick * 0.01, out var r);
            if (answer == Answer.Come) return r;
            if (answer != Answer.Wait) throw new IOException($"This character can't be loaded: {answer}");
            Thread.Sleep(tick < 20 ? 1 : 10);
            roster.Step(tick, tick * 0.01);
        }
        throw new IOException("This character can't be loaded: no answer");
    }
}
