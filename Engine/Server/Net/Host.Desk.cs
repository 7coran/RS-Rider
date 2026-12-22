using System.Net;

namespace Sapien.Online;

/// <summary>Somebody to talk to before a player is in the world, to choose or make a character. The server passes the words on without knowing what they mean.</summary>
public interface IDesk
{
    /// <summary>One wish; the next only comes after an answer.</summary>
    void Ask(ReadOnlySpan<byte> words);
    /// <summary>The answer to the last wish, once, as soon as there is one.</summary>
    bool Say(out byte[] answer);
    /// <summary>The player is still there; <see cref="Leave"/>: not any more.</summary>
    void Here(double now);
    void Leave();
    /// <summary>It has nothing more to say to them.</summary>
    bool Closed { get; }
}

// Players at a desk: no body, no ticks, only wishes and answers over the same encrypted line. Every wish has a number and is said until its answer
// has come; an answer is kept to be said again. A wish that comes twice is granted once.
public sealed partial class Host
{
    sealed class Caller
    {
        public SocketAddress Address = null!;
        public Cipher Line = null!;
        public IDesk Desk = null!;
        public double HeardAt;
        /// <summary>The number of the last wish, and of the last one answered.</summary>
        public uint Asked, Answered;
        public byte[] Answer = [];
    }

    readonly Dictionary<SocketAddress, Caller> _callers = [];
    public const int MostCallers = 2000;
    readonly byte[] _word = new byte[Protocol.Longest + Cipher.Tag];

    public int Callers => _callers.Count;

    void Receive(IDesk desk, Cipher line, double now)
    {
        if (_callers.Remove(_from, out var old)) old.Line.Dispose();
        if (_callers.Count >= MostCallers) { desk.Leave(); line.Dispose(); return; }
        var c = new Caller { Address = Address(), Line = line, Desk = desk, HeardAt = now };
        _callers[c.Address] = c;
        _sentOn.Remove(c.Address);
        Say(c);
    }

    /// <summary>The last answer, or an empty one: here you are.</summary>
    void Say(Caller c) => Say(c, c.Answered, c.Answer);

    void Say(Caller c, uint number, byte[] words)
    {
        var w = new BitWriter(_word);
        w.U(Protocol.Desk, 8); w.U(0, 32); w.U(number, 32); w.U((uint)words.Length, 16);
        foreach (byte b in words) w.U(b, 8);
        _wire.Send(_word.AsSpan(0, c.Line.Close(_word, w.Finish())), c.Address);
    }

    void Hear(int length, double now)
    {
        if (!_callers.TryGetValue(_from, out var c) || (length = c.Line.Open(_in.AsSpan(0, length))) == 0) return;
        var r = new BitReader(_in, Cipher.Head, length);
        uint number = r.U(32);
        var words = new byte[Math.Min(r.U(16), Protocol.Longest)];
        for (int i = 0; i < words.Length; i++) words[i] = (byte)r.U(8);
        if (r.Bad) return;
        c.HeardAt = now;
        c.Desk.Here(now);
        if (number == uint.MaxValue) { c.Desk.Leave(); Drop(c); return; }
        if (number == c.Asked + 1 && c.Asked == c.Answered) { c.Asked = number; c.Desk.Ask(words); }
        // number 0 only says that they are there, and wants to hear the same
        else if (number == 0) Say(c, 0, []);
        else if (number == c.Answered) Say(c);
    }

    void Answer(double now)
    {
        if (_callers.Count == 0) return;
        foreach (var c in _callers.Values)
        {
            if (c.Desk.Closed || now - c.HeardAt > Protocol.Patience) { c.Desk.Leave(); Drop(c); continue; }
            if (c.Asked == c.Answered || !c.Desk.Say(out var answer)) continue;
            (c.Answered, c.Answer) = (c.Asked, answer);
            Say(c);
        }
    }

    void Drop(Caller c)
    {
        _callers.Remove(c.Address);
        c.Line.Dispose();
    }
}
