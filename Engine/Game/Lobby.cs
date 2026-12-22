using System.Net;
using Sapien.Accounts;
using Sapien.Online;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>The desk of the accounts as the server's line knows one.</summary>
sealed class AtDesk(Desk desk) : IDesk
{
    public void Ask(ReadOnlySpan<byte> words) => desk.Ask(words);
    public bool Say(out byte[] answer) => desk.Say(out answer);
    public void Here(double now) => desk.Here(Realm.Clock);
    public void Leave() => desk.Leave();
    public bool Closed => desk.Closed;
}

/// <summary>
/// A player's characters before they are in the world, wherever they are kept: on a server far away, or in this player's own world on their
/// computer. The screens ask, and look every picture whether something came: nothing here waits for anything.
/// </summary>
sealed class Lobby : IDisposable
{
    readonly Who _who;
    readonly Queue<byte[]> _wishes = [];
    readonly List<Listed> _coming = [];
    DeskCall? _call;
    // one's own world: the same desk, without a line in between
    readonly LocalStore? _store;
    readonly Roster? _roster;
    Desk? _desk;
    byte[]? _asked;
    int _tick;
    string? _checking;

    /// <summary>The characters: the last played first, the deleted ones at the end.</summary>
    public readonly List<Listed> All = [];
    /// <summary>The list has come. It changes by itself after every wish that was granted.</summary>
    public bool Ready { get; private set; }
    /// <summary>Goes up when <see cref="All"/> is another than before.</summary>
    public int News { get; private set; }
    /// <summary>Something was asked for that has not been answered yet.</summary>
    public bool Busy => _asked != null || _wishes.Count > 0;
    /// <summary>What came of the last wish, and the character it was about; read it once with <see cref="Told"/>.</summary>
    (DeskWish wish, Verdict verdict, byte number)? _told;
    /// <summary>What is wrong with the name last asked about with <see cref="Check"/>; null while that is not known yet.</summary>
    public (string name, Verdict verdict)? Name { get; private set; }
    /// <summary>Why it is over: the server does not answer, or does not want us. Null as long as all is well.</summary>
    public string? Trouble { get; private set; }

    /// <param name="address">Of a server to join; null = this player's own world, or where the sign-in service says.</param>
    public Lobby(Who who, string? address, string level)
    {
        _who = who;
        if (who.SignsIn)
        {
            var (door, ticket) = who.SignIn();
            _call = new(new UdpWire(), door.Serialize(), _ => who.With(ticket, true));
        }
        else if (address != null) _call = new(new UdpWire(), GameRun.Address(address).Serialize(), name => who.Guest(name, true));
        else
        {
            _store = new LocalStore(Who.World(Path.Combine(who.Folder ?? throw new ArgumentException("nothing is kept without a folder"), "own")).file);
            _roster = new Roster(_store, "", null, true, level) { Log = Console.Error.WriteLine };
        }
        List();
    }

    void List() => _wishes.Enqueue(DeskWords.List(0));

    public void Make(Newborn who) => _wishes.Enqueue(DeskWords.Make(who));
    public void Rename(byte number, string name) => _wishes.Enqueue(DeskWords.Rename(number, name));
    public void Delete(byte number, string typed) => _wishes.Enqueue(DeskWords.Delete(number, typed));
    public void BringBack(byte number) => _wishes.Enqueue(DeskWords.BringBack(number));

    /// <summary>Is this name free? What only has the wrong letters is told at once, without asking anybody.</summary>
    public void Check(string name)
    {
        _checking = null;
        if (Names.Check(name) is not Verdict.Ok and var wrong) Name = (name, wrong); else (Name, _checking) = (null, name);
    }

    public bool Told(out DeskWish wish, out Verdict verdict, out byte number)
    {
        bool had = _told != null;
        ((wish, verdict, number), _told) = (_told ?? default, null);
        return had;
    }

    /// <summary>Once a picture.</summary>
    public void Poll(double now)
    {
        if (Trouble != null) return;
        if (_call != null) Line(now); else Own(now);
        if (_asked != null) return;
        if (_wishes.Count == 0 && _checking != null) _wishes.Enqueue(DeskWords.IsFree(_checking));
        if (_wishes.Count == 0 || (_call != null ? _call.State != LinkState.Playing : _desk == null)) return;
        _asked = _wishes.Dequeue();
        if (_call != null) _call.Ask(_asked); else _desk!.Ask(_asked);
    }

    void Line(double now)
    {
        _call!.Poll(now);
        if (_call.Next(out var answer)) Hear(answer);
        if (_call.State == LinkState.SentOn)
        {
            var last = _call;
            _call = new(new UdpWire(), last.GoTo!.Serialize(), _ => _who.With(last.Pass, true));
            last.Dispose();
            _asked = null;
            List();
        }
        else if (_call.State == LinkState.Refused) Trouble = _call.Refusal switch
        {
            Refusal.OtherVersion => "This server runs another version of the game.", Refusal.BadTicket => "Your sign-in has run out. Sign in again.",
            Refusal.Elsewhere => "You are still playing on another server.", _ => "The server did not let you in.",
        };
        else if (_call.State == LinkState.Lost) Trouble = "The server does not answer.";
    }

    void Own(double now)
    {
        _roster!.Step(++_tick, now);
        if (_desk == null)
        {
            var answer = _roster.Ask(_who.Guest(0, true), now, out var r);
            if (answer == Answer.AtDesk) _desk = r.Desk;
            else if (answer != Answer.Wait) Trouble = "Your characters could not be read. The file was left as it is.";
            return;
        }
        _desk.Here(now);
        if (_desk.Say(out var said)) Hear(said);
    }

    void Hear(byte[] answer)
    {
        var asked = _asked;
        _asked = null;
        if (!DeskWords.Read(answer, out var wish, out var verdict, out byte number)) return;
        switch (wish)
        {
            case DeskWish.List:
                if (asked![1] == 0) _coming.Clear();
                if (!DeskWords.ReadList(answer, _coming)) { _asked = null; Next(DeskWords.List(_coming.Count)); return; }
                All.Clear();
                All.AddRange(_coming);
                (Ready, News) = (true, News + 1);
                break;
            case DeskWish.IsFree:
                using (var r = new BinaryReader(new MemoryStream(asked!, 1, asked!.Length - 1)))
                    if (r.ReadString() is var name && name == _checking) (Name, _checking) = ((name, verdict), null);
                break;
            default:
                _told = (wish, verdict, number);
                if (verdict == Verdict.Ok) List();
                break;
        }

        void Next(byte[] first)
        {
            var rest = _wishes.ToArray();
            _wishes.Clear();
            _wishes.Enqueue(first);
            foreach (var w in rest) _wishes.Enqueue(w);
        }
    }

    /// <summary>What a player is told about a wish; "" when all is well.</summary>
    public static string Say(Verdict v) => v switch
    {
        Verdict.Ok => "",
        Verdict.NotAName => $"A name has {Names.Least} to {Names.Most} letters, with single spaces, hyphens or apostrophes between them.",
        Verdict.Rude => "Choose a name that everybody can read without a blush.",
        Verdict.Reserved => "This name is kept for the people who make the game.",
        Verdict.NameTaken => "Somebody already has this name.",
        Verdict.NotABody => "This body can't be made. Choose again.",
        Verdict.Full => $"You have as many characters as fit ({AccountSave.Most}, and {AccountSave.MostDeleted} deleted ones).",
        Verdict.NotThere => "This character is not there any more.",
        Verdict.Playing => "This character is still in the world. Try again in a minute.",
        Verdict.NotTheName => "Type the character's name to delete it.",
        Verdict.TooSoon => "A character can get a new name once a week.",
        _ => "That did not work.",
    };

    /// <summary>Everything is stored and let go, so that the game can open it: call it before the game starts.</summary>
    public void Dispose()
    {
        _call?.Dispose();
        _desk?.Leave();
        _roster?.Finish();
        _roster?.Dispose();
        _store?.Dispose();
    }
}
