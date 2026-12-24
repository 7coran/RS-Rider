using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>Wahoo's fan, as others have watched it. Modes: 1 off, 2 heart, 3 speed, 4 by hand, 5 asleep.</summary>
public sealed class SimHeadwind(string address) : SimThing(address, "HEADWIND 1A2B")
{
    public static readonly Guid Service = new("a026ee0c-0a7d-4ab3-97fa-f1500f9feb8b"), Point = new("a026e038-0a7d-4ab3-97fa-f1500f9feb8b");
    public byte Mode = 1, Speed, Remembered = 25;
    /// <summary>Every n-th letter is lost without a word.</summary>
    public int LosesEvery;
    /// <summary>Refuses every letter.</summary>
    public bool Refuses;
    int letters; float since;
    protected override Guid[] Services => []; // it only tells its name
    protected override Guid[] Has => [Point];
    protected override void Take(Guid to, byte[] d)
    {
        if (Refuses) throw new IOException("no");
        if (LosesEvery > 0 && ++letters % LosesEvery == 0) return;
        if (d is [4, var m]) { Mode = m; Speed = m == 4 ? Remembered : (byte)0; Say(Point, 0xFE, 4, 1, m); State(); }
        if (d is [2, var s]) { var ok = Mode == 4 && s <= 100; if (ok) Speed = Remembered = s; Say(Point, 0xFE, 2, (byte)(ok ? 1 : 2), Speed); State(); }
    }
    void State() => Say(Point, 0xFD, 1, Speed, Mode);
    /// <summary>The rider's finger on the fan.</summary>
    public void Press(byte mode, byte speed) { (Mode, Speed) = (mode, speed); State(); }
    protected override void Live(float dt) { if ((since += dt) >= 1) { since = 0; State(); } }
}

/// <summary>Elite's fan. Modes: 0 by hand, 1 speed, 2 power, 3 heart, 4 warmth. Says how it stands only when that changes.</summary>
public sealed class SimAria(string address) : SimThing(address, "ARIA")
{
    static Guid Id(string n) => new($"347b{n}-7635-408b-8918-8ff3949ce592");
    public static readonly Guid Point = Id("0040"), Status = Id("0042");
    public byte Mode = 3, Speed; public bool Asleep = true;
    protected override Guid[] Services => [Id("0001")];
    protected override Guid[] Has => [Point, Status, Id("0012"), Id("0013"), Id("0014")];
    protected override void Heeded(Guid what) => State();
    protected override void Take(Guid to, byte[] d)
    {
        if (to != Point) throw new IOException("not that one");
        if (d is [4, var sleep]) Asleep = sleep != 0;
        if (!Asleep && d is [5, var mode]) Mode = mode;
        if (!Asleep && Mode == 0 && d is [3, 1, var speed]) Speed = speed;
        State();
    }
    void State() => Say(Status, Mode, Speed, 0, (byte)(Asleep ? 3 : 2));
    public void Press(byte mode, byte speed) { (Mode, Speed) = (mode, speed); State(); }
}

/// <summary>Elite's steering plate: says nothing until its question is answered. A question can only be one of a few whose answers were seen on real ones.</summary>
public sealed class SimSterzo(string address) : SimThing(address, "STERZO")
{
    static Guid Id(string n) => new($"347b{n}-7635-408b-8918-8ff3949ce592");
    public static readonly Guid Angle = Id("0030"), Point = Id("0031"), Question = Id("0032");
    /// <summary>Question and answer, each as the bytes go through the air.</summary>
    public static readonly (byte[] Asked, byte[] Answer)[] Known = [([0x12, 0x34], [0xC0, 0xEE]), ([0x4A, 0x89], [0x75, 0x0D]), ([0xFF, 0xFF], [0x6A, 0x69]), ([0, 0], [0x96, 0x96]), ([0x01, 0xE9], [0x2B, 0]), ([0x7B, 0xCD], [0xE6, 0xFE])];
    public float Degrees; public bool Talks, Mute; public int Asked;
    float since;
    protected override Guid[] Services => [Id("0001")];
    protected override Guid[] Has => [Angle, Point, Question];
    protected override void Opened() => Talks = false;
    protected override void Take(Guid to, byte[] d)
    {
        if (to != Point) throw new IOException("not that one");
        if (d is [3, 0x10]) Say(Question, [3, 0x10, .. Known[Asked++ % Known.Length].Asked]);
        if (d is [3, 0x11, var a, var b] && Asked > 0 && Known[(Asked - 1) % Known.Length].Answer is var right && right[0] == a && right[1] == b) { Talks = true; Say(Question, 3, 0x11, 0xFF, 0xFF); }
    }
    protected override void Live(float dt)
    {
        if (!Talks || Mute || (since += dt) < 1 / 16f) return;
        since = 0; var b = new byte[4]; BinaryPrimitives.WriteSingleLittleEndian(b, Degrees); Say(Angle, b);
    }
}

/// <summary>Elite's lift and steering in one: no question before it steers, and a motor that takes its time.</summary>
public sealed class SimRizer(string address) : SimThing(address, "RIZER")
{
    static Guid Id(string n) => new($"347b{n}-7635-408b-8918-8ff3949ce592");
    public static readonly Guid Point = Id("0020");
    /// <summary>In percent.</summary>
    public float Asked, Stands; public float Degrees;
    float since;
    protected override Guid[] Services => [Id("0001")];
    protected override Guid[] Has => [Point, Id("0021"), Id("0022"), Id("0030"), Id("0031")];
    protected override void Take(Guid to, byte[] d)
    {
        if (to != Point) return;
        var v = d.Length == 3 && d[0] == 10 ? BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(1)) / 10f : float.NaN; var ok = v is >= -10 and <= 20;
        if (ok) Asked = v; Say(Id("0021"), 0, 10, (byte)(ok ? 2 : 1));
    }
    protected override void Live(float dt)
    {
        Stands += Math.Clamp(Asked - Stands, -2 * dt, 2 * dt);
        if ((since += dt) < .125f) return;
        since = 0; var b = new byte[4]; BinaryPrimitives.WriteSingleLittleEndian(b, Degrees); Say(Id("0030"), b); Say(Id("0022"), 0, (byte)(Stands * 2 + 100), 0, 0);
    }
}
