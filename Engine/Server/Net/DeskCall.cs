using System.Net;

namespace Sapien.Online;

/// <summary>
/// A player's side of a server's <see cref="IDesk"/>: knocks like <see cref="Link"/>, then says one wish after another until each is answered.
/// <c>Poll</c> it as often as there are pictures; nothing here waits.
/// </summary>
public sealed class DeskCall : IDisposable
{
    readonly IWire _wire;
    readonly SocketAddress _server, _from = new(System.Net.Sockets.AddressFamily.InterNetwork);
    readonly Func<ulong, Papers> _papersFor;
    readonly Knocking _knocking;
    readonly uint _salt;
    readonly byte[] _in = new byte[2048], _out = new byte[Protocol.Longest + Cipher.Tag];
    double _saidAt = double.MinValue, _heardAt = double.NaN;
    uint _asked, _answered;
    byte[] _wish = [];
    byte[]? _answer;

    /// <summary><see cref="LinkState.Playing"/> means: at the desk.</summary>
    public LinkState State { get; private set; }
    public Refusal Refusal { get; private set; }
    public IPEndPoint? GoTo { get; private set; }
    public byte[] Pass { get; private set; } = [];

    public DeskCall(IWire wire, SocketAddress server, Func<ulong, Papers> papersFor)
    {
        (_wire, _server, _papersFor) = (wire, server, papersFor);
        _salt = (uint)System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue);
        _knocking = new Knocking(_salt);
    }

    /// <summary>A wish is on its way, and has not been answered.</summary>
    public bool Busy => _asked != _answered;

    public void Ask(byte[] words)
    {
        if (Busy) throw new InvalidOperationException("one wish at a time");
        if (words.Length > Protocol.Longest - 32) throw new ArgumentException("too long for a packet");
        (_wish, _answer, _asked, _saidAt) = (words, null, _asked + 1, double.MinValue);
    }

    /// <summary>The answer to the last wish, once.</summary>
    public bool Next(out byte[] answer)
    {
        (answer, _answer, var had) = (_answer ?? [], null, _answer != null);
        return had;
    }

    public void Poll(double now)
    {
        if (double.IsNaN(_heardAt)) _heardAt = now;
        int n;
        while ((n = _wire.Receive(_in, _from)) > 0)
        {
            if (!_from.Equals(_server)) continue;
            var r = new BitReader(_in, 0, n);
            switch (r.U(8))
            {
                case Protocol.Cookie when State == LinkState.Joining && _knocking.Cookie(ref r, _papersFor): _saidAt = double.MinValue; break;
                case Protocol.Refused when r.U(32) == _salt: (State, Refusal) = (LinkState.Refused, (Refusal)r.U(8)); break;
                case Protocol.GoOn when State == LinkState.Joining && Open(ref r, n):
                    if (Link.ReadWay(ref r) is { } way) (GoTo, Pass, State) = (way.to, way.pass, LinkState.SentOn);
                    break;
                case Protocol.Desk when State is LinkState.Joining or LinkState.Playing && Open(ref r, n):
                    (_heardAt, State) = (now, LinkState.Playing);
                    uint number = r.U(32);
                    var words = new byte[r.U(16)];
                    if (words.Length > n) break;
                    for (int i = 0; i < words.Length; i++) words[i] = (byte)r.U(8);
                    if (!r.Bad && number == _asked && Busy) (_answered, _answer) = (number, words);
                    break;
            }
        }
        if (State == LinkState.Joining && now - _saidAt > 0.25) { _saidAt = now; _wire.Send(_knocking.Knock, _server); }
        if (State == LinkState.Playing && now - _saidAt > (Busy ? 0.25 : 1)) { _saidAt = now; Say(Busy ? _asked : 0, Busy ? _wish : []); }
        if (State is LinkState.Joining or LinkState.Playing && now - _heardAt > Protocol.Patience) State = LinkState.Lost;
    }

    bool Open(ref BitReader r, int length)
    {
        length = _knocking.Line?.Open(_in.AsSpan(0, length)) ?? 0;
        r = new BitReader(_in, Cipher.Head, length);
        return length > 0;
    }

    void Say(uint number, byte[] words)
    {
        var w = new BitWriter(_out);
        w.U(Protocol.Wish, 8); w.U(0, 32); w.U(number, 32); w.U((uint)words.Length, 16);
        foreach (byte b in words) w.U(b, 8);
        _wire.Send(_out.AsSpan(0, _knocking.Line!.Close(_out, w.Finish())), _server);
    }

    public void Dispose()
    {
        // thrice, in case some are lost; the server finds out by itself after a while
        if (State == LinkState.Playing) for (int i = 0; i < 3; i++) Say(uint.MaxValue, []);
        _wire.Flush();
        _knocking.Dispose();
        _wire.Dispose();
    }
}
