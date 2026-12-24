using System.Buffers.Binary;
using System.Security.Cryptography;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>Common to everything of Zwift's for the hands: one service, one way in, two ways out.</summary>
public abstract class SimZwift(string address, string name, byte kind) : SimThing(address, name)
{
    protected static Guid Id(int n) => new($"0000000{n}-19ca-4651-86e5-fa29dcdd09d1");
    protected static readonly Guid Out = Id(2), In = Id(3), Answer = Id(4), Number = new("00002a25-0000-1000-8000-00805f9b34fb");
    protected override Guid[] Services => [Id(1)];
    protected override Guid[] Has => [Out, In, Answer, Number];
    protected override byte[] Read(Guid what) => what == Number ? System.Text.Encoding.ASCII.GetBytes($"{kind:X2}-1C0FFEE00B1CE") : base.Read(what);
    protected static bool Hello(byte[] d) => d.AsSpan().StartsWith("RideOn"u8);
    protected static void Put(List<byte> to, ulong v) { while (v > 127) { to.Add((byte)(v | 128)); v >>= 7; } to.Add((byte)v); }
}

/// <summary>
/// One of the first pair of Zwift's hand controllers. Every message has all its buttons, 0 for pressed. With <paramref name="secretive"/> it has the old firmware: a bare greeting is not answered,
/// and everything after the exchange of keys is locked with a secret that only the two of them can work out. It keeps its own key to itself.
/// </summary>
public sealed class SimPlay(string address, bool left, bool secretive) : SimZwift(address, "Zwift Play", (byte)(left ? 3 : 2))
{
    /// <summary>Which are down: 2 to 5 the four of the cross or of the letters (up, left, right, down), 6 the one at the side, 7 on and off.</summary>
    public readonly HashSet<int> Down = [];
    /// <summary>-100 to 100; on the left one outwards is less than nothing, on the right one more.</summary>
    public int Paddle;
    public int Agreed { get; private set; }
    readonly ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    byte[]? stretched; uint count; bool talks; double since, idle; string last = "";

    protected override void Opened() { stretched = null; count = 0; talks = false; last = ""; }
    protected override void Take(Guid to, byte[] d)
    {
        if (to != In || !Hello(d)) return;
        if (!secretive) { Say(Answer, [.. "RideOn"u8, 1, 3]); talks = true; return; }
        if (d.Length != 72) return;
        var q = key.ExportParameters(false).Q; byte[] own = [.. q.X!, .. q.Y!], app = d[8..];
        using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = app[..32], Y = app[32..] } });
        // HKDF by hand, so that a mistake in how it is called on the other side doesn't hide here
        byte[] salt = [.. own, .. app]; var first = HMACSHA256.HashData(salt, key.DeriveRawSecretAgreement(other.PublicKey)); var one = HMACSHA256.HashData(first, new byte[] { 1 });
        stretched = [.. one, .. HMACSHA256.HashData(first, one.Append((byte)2).ToArray())[..4]];
        Say(Answer, [.. "RideOn"u8, 1, 4, .. own]); talks = true; Agreed++;
    }
    void Send(byte[] clear)
    {
        if (!secretive) { Say(Out, clear); return; }
        if (stretched == null) return;
        var n = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(n, count++);
        using var aes = new AesCcm(stretched.AsSpan(0, 32)); var hidden = new byte[clear.Length]; var proof = new byte[4];
        byte[] nonce = [.. stretched.AsSpan(32), .. n]; aes.Encrypt(nonce, clear, hidden, proof); Say(Out, [.. n, .. hidden, .. proof]);
    }
    protected override void Live(float dt)
    {
        if (!talks) return;
        since += dt; idle += dt;
        var now = string.Join(',', Down.Order()) + "/" + Paddle; var busy = Down.Count > 0 || Paddle != 0;
        if (now != last || busy && since > .1)
        {
            last = now; since = idle = 0; var b = new List<byte> { 7, 8, (byte)(left ? 1 : 0) };
            for (var i = 2; i <= 7; i++) { b.Add((byte)(i << 3)); b.Add((byte)(Down.Contains(i) ? 0 : 1)); }
            b.Add(8 << 3); Put(b, (uint)(Paddle << 1 ^ Paddle >> 31)); b.Add(9 << 3); b.Add(0); Send([.. b]);
        }
        else if (idle > 1) { idle = 0; Send([0x15]); }
    }
}

/// <summary>One half of Zwift's second clicker. The right one goes to sleep a minute after its last message and hears no button then, though the connection stands. The left one is locked after a minute without the day's permit.</summary>
public sealed class SimClickHalf(string address, bool left) : SimZwift(address, "Zwift Click", (byte)(left ? 0x0B : 0x0A))
{
    /// <summary>Bits as they are sent: 1, 2, 4, 8 the left half's left, up, right, down; 10, 20, 40, 80 the right half's A, B, Y, Z; 100 minus, 1000 plus.</summary>
    public uint Down;
    public bool Permit;
    public int Restarts { get; private set; }
    double quiet; uint last; bool talks;
    protected override void Opened() { quiet = 0; last = 0; talks = false; }
    protected override void Take(Guid to, byte[] d)
    {
        if (to == In && Hello(d)) { talks = true; Say(Answer, [.. "RideOn"u8, 2, 3]); }
        if (to == In && d is [0x18]) { Restarts++; Drop(); }
    }
    protected override void Live(float dt)
    {
        if (!talks) return;
        var was = quiet; quiet += dt;
        if (left && !Permit) { if (was <= 60 && quiet > 60) Say(Out, 0xFF, 5, 0, 0xEA, 5); }
        if (quiet > 62 && !(left && Permit) || Down == last) return;
        last = Down; if (!left || Permit) quiet = 0;
        var b = new List<byte> { 0x23, 8 }; Put(b, ~Down); Say(Out, [.. b]);
    }
}

/// <summary>A bike with Shimano's electric gears, some of whose buttons have been given to its four channels.</summary>
public sealed class SimDi2(string address) : SimThing(address, "RDR8150 1234")
{
    static Guid Id(string n) => new($"0000{n}-5348-494d-414e-4f5f424c4500");
    static readonly Guid Out = Id("2ac2");
    protected override Guid[] Services => [Id("18ef")];
    protected override Guid[] Has => [Out];
    readonly byte[] channels = [0xF0, 0xF0, 0xF0, 0xF0]; int sent = 7;
    /// <summary>Tells how things stand as soon as somebody listens, with the last push still in it.</summary>
    protected override void Heeded(Guid what) { if (what == Out) Tell(); }
    void Tell() => Say(Out, [(byte)(0x20 | sent++ & 15), .. channels]);
    /// <param name="what">1 a short push, 2 held (again and again while it lasts), 4 the second of two quick ones, 0 let go after a long one.</param>
    public void Do(int channel, int what) { channels[channel - 1] = (byte)(what << 4 | (channels[channel - 1] + 1) & 15); Tell(); }
    /// <summary>The radio said the same once more.</summary>
    public void Again() { sent--; Tell(); }
}

/// <summary>CYCPLUS's two buttons for the thumb.</summary>
public sealed class SimBc2(string address) : SimThing(address, "CYCPLUS BC2 1A2B")
{
    static Guid Id(int n) => new($"6e40000{n}-b5a3-f393-e0a9-e50e24dcca9e");
    protected override Guid[] Services => [Id(1)];
    protected override Guid[] Has => [Id(2), Id(3)];
    byte up = 3, down, ups = 0x96, downs = 0x56;
    void Tell()
    {
        byte[] b = [0xFE, 0xEF, 0xFF, 0xEE, 2, 6, up, down, ups, downs, 0x5E, 0, 0, 0]; var sum = 0; foreach (var x in b.AsSpan(5, 7)) sum += x;
        b[12] = (byte)(sum >> 8); b[13] = (byte)sum; Say(Id(3), b);
    }
    /// <param name="state">1 pressed, 4 held for long, 3 let go.</param>
    public void Up(byte state) { up = state; ups++; Tell(); }
    public void Under(byte state) { down = state; downs++; Tell(); }
    /// <summary>Another gadget's words on the same kind of line.</summary>
    public void Chat() => Say(Id(3), "OK+CONN 1 1 1 1 1"u8.ToArray());
}

/// <summary>Elite's frame with twenty buttons. Says at every change which are down.</summary>
public sealed class SimSquare(string address) : SimThing(address, "SQUARE 0A1B")
{
    static Guid Id(string n) => new($"347b{n}-7635-408b-8918-8ff3949ce592");
    protected override Guid[] Services => [Id("0001")];
    protected override Guid[] Has => [Id("0043")];
    uint down;
    public uint Down { set { down = value; Say(Id("0043"), 3, 1, 0x53, (byte)(down >> 24), (byte)(down >> 16), (byte)(down >> 8), (byte)down, 3, 0x18, 0xF4, 1); } }
}

/// <summary>ThinkRider's shift buttons: one message a push.</summary>
public sealed class SimThinkRider(string address) : SimThing(address, "THINK VS01-0000123")
{
    static Guid Id(string n) => new($"0000{n}-0000-1000-8000-00805f9b34fb");
    protected override Guid[] Services => [Id("fea0")];
    protected override Guid[] Has => [Id("fea1")];
    public void Push(bool up) => Say(Id("fea1"), 0xF3, 5, 3, (byte)(up ? 1 : 0), (byte)(up ? 0xFC : 0xFB));
}

/// <summary>Magene's cross of five buttons. Only its battery shows in a scan.</summary>
public sealed class SimOnelapKey(string address) : SimThing(address, "Onelap Key_12224")
{
    static Guid Id(int n) => new($"8ce5cc0{n}-0a4d-11e9-ab14-d663bd873d93");
    protected override Guid[] Services => [new("0000180f-0000-1000-8000-00805f9b34fb")];
    protected override Guid[] Has => [Id(2)];
    // 1 the middle, 2 left, 4 up, 8 right, 10 down
    void Tell(byte seven, byte click, byte held) => Say(Id(2), 0x8B, 0xF5, 0x10, 0xE5, 3, 0, 0, seven, click, 0, held);
    public void Click(byte which) => Tell(which, which, 0);
    public void Hold(byte which) => Tell(0, 0, which);
    public void Let(byte which) => Tell(which, 0, 0);
}
