using System.Buffers.Binary;

namespace Rider.Bike.Signals;

/// <summary>What a trainer can be told, and how far.</summary>
public struct Reach()
{
    public bool Slope, Power, Level, SpinDown;
    public float LeastWatts = 25, MostWatts = 2000, LeastSlope = -.10f, MostSlope = .20f, LeastLevel = 0, MostLevel = 10; // the standard only has room for 25.5, and too light is better than a wall
}

/// <summary>One thing the trainer is told.</summary>
public readonly record struct Order(bool Fixed, float Watts, float Slope)
{
    public static readonly Order Flat = new(false, 0, 0);
}

/// <summary>The standard fitness machine's control messages.</summary>
public static class Machine
{
    public const byte AskControl = 0, Reset = 1, Level = 4, Power = 5, Start = 7, Road = 0x11, SpinDown = 0x13, Answer = 0x80;
    public const byte Done = 1, NotKnown = 2, BadValue = 3, Failed = 4, NotAllowed = 5;
    /// <summary>What the trainer reckons with besides the slope: an upright rider on tarmac.</summary>
    public const float Rolling = .004f, Wind = .51f;

    public static byte[] Slope(float slope)
    {
        var b = new byte[7]; b[0] = Road; // bytes 1 and 2: no wind
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(3), (short)MathF.Round(Math.Clamp(slope, -.4f, .4f) * 10000));
        b[5] = (byte)MathF.Round(Rolling * 10000); b[6] = (byte)MathF.Round(Wind * 100);
        return b;
    }
    public static byte[] Watts(float watts)
    {
        var b = new byte[3]; b[0] = Power;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(1), (short)MathF.Round(Math.Clamp(watts, 0, 4000)));
        return b;
    }
    /// <summary>Braking strength, in the trainer's own steps of a tenth.</summary>
    public static byte[] Strength(float level) => [Level, (byte)Math.Clamp(MathF.Round(level * 10), 0, 255)];

    public static Reach Features(ReadOnlySpan<byte> feature)
    {
        var r = new Reading(feature); r.U32(); var can = r.U32();
        if (!r.Good) return new() { Slope = true, Power = true }; // no word on it: try, the answers will tell
        return new() { Level = (can & 1 << 2) != 0, Power = (can & 1 << 3) != 0, Slope = (can & 1 << 13) != 0, SpinDown = (can & 1 << 15) != 0 };
    }
    /// <summary>What a scan hears about the kind of machine: a treadmill, cross trainer, climber or rower that does not also call itself a bike is none. Whoever says it wrongly or not at all gets the benefit of the doubt.</summary>
    /// <param name="call">The fitness machine's service data after its name: a byte whether it is free, then a bit for each kind.</param>
    public static bool MayBeBike(ReadOnlySpan<byte> call) => call.Length < 3 || (call[1] & 0x1F) == 0 || (call[1] & 0x20) != 0;
    public static void PowerLimits(ReadOnlySpan<byte> d, ref Reach reach)
    {
        var r = new Reading(d); float lo = r.S16(), hi = r.S16();
        if (r.Good && hi > lo && hi >= 100) { reach.LeastWatts = Math.Max(0, lo); reach.MostWatts = hi; }
    }
    public static void LevelLimits(ReadOnlySpan<byte> d, ref Reach reach)
    {
        var r = new Reading(d); float lo = r.S16() / 10f, hi = r.S16() / 10f;
        // many machines count whole levels here, so eight of them come as 0.8, and are told the same way
        if (r.Good && hi > lo && hi > 0 && lo < 20) { reach.LeastLevel = Math.Max(0, lo); reach.MostLevel = Math.Min(hi, 25.5f); }
    }
}

/// <summary>Wahoo's own control, for a KICKR whose firmware is older than its fitness machine support (3.5.1 on the fourth KICKR, June 2021).</summary>
public static class Wahoo
{
    public static readonly byte[] Unlock = [0x20, 0xEE, 0xFC];
    public static byte[] Road(float mass)
    {
        var b = new byte[7]; b[0] = 0x43;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)MathF.Round(Math.Clamp(mass, 30, 300) * 100));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(3), (ushort)MathF.Round(Machine.Rolling * 10000));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(5), (ushort)MathF.Round(Machine.Wind * 1000));
        return b;
    }
    public static byte[] Slope(float slope)
    {
        var b = new byte[3]; b[0] = 0x46;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)MathF.Round((Math.Clamp(slope, -.4f, .4f) + 1) * 32767.5f));
        return b;
    }
    public static byte[] Watts(float watts)
    {
        var b = new byte[3]; b[0] = 0x42;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)MathF.Round(Math.Clamp(watts, 0, 4000)));
        return b;
    }
}

/// <summary>Handlebar shifters and controllers. Each press is told once, when the button goes down.</summary>
public sealed class Buttons
{
    ulong held; bool openLeft, openRight;
    /// <summary>-1 to 1 while a controller steers.</summary>
    public float Steer { get; internal set; }
    public float Brake { get; internal set; }

    /// <summary>The greeting that makes a clicker talk without a secret key.</summary>
    public static readonly byte[] Hello = "RideOn"u8.ToArray();

    static readonly (ulong bit, Press press)[] Bar =
    [
        (0x1, Press.Left), (0x2, Press.Up), (0x4, Press.Right), (0x8, Press.Down), (0x10, Press.Ok), (0x20, Press.Back), (0x40, Press.Action1), (0x80, Press.Action2),
        (0x100, Press.ShiftDown), (0x200, Press.ShiftDown), (0x1000, Press.ShiftUp), (0x2000, Press.ShiftUp), (0x400, Press.Action3), (0x4000, Press.Action4), (0x800, Press.Map), (0x8000, Press.Map),
    ];

    // one controller for each hand; by the number of the field
    static readonly (ulong bit, Press press)[]
        LeftHand = [(1 << 2, Press.Up), (1 << 3, Press.Left), (1 << 4, Press.Right), (1 << 5, Press.Down), (1 << 6, Press.ShiftDown), (1 << 7, Press.Map)],
        RightHand = [(1 << 2, Press.Action1), (1 << 3, Press.Action2), (1 << 4, Press.Ok), (1 << 5, Press.Back), (1 << 6, Press.ShiftUp), (1 << 7, Press.Map)];

    internal bool Held => held != 0;
    /// <summary>These are down now and all others are not. Told are those that weren't down before.</summary>
    internal void Hold(ulong now, ReadOnlySpan<(ulong bit, Press press)> all, Action<Press> press)
    {
        foreach (var (bit, p) in all) if ((now & ~held & bit) != 0) press(p);
        held = now;
    }
    /// <summary>Two paddles, 0 to 1 each way: pushed outwards they steer, pulled inwards they brake. A little is only a hand resting on them.</summary>
    internal void Paddles(float outLeft, float outRight, float pulled)
    {
        Steer = Math.Clamp(outRight, 0, 1) - Math.Clamp(outLeft, 0, 1); if (Math.Abs(Steer) < .15f) Steer = 0;
        Brake = Math.Clamp(pulled, 0, 1); if (Brake < .15f) Brake = 0;
    }

    /// <summary>A message of one kind byte and numbered fields: 0x37 the small two-button clicker, 0x07 one of the first pair of hand controllers, 0x23 the ride bar, the second clicker and hand controllers with firmware 2.</summary>
    public void Clicker(ReadOnlySpan<byte> d, Action<Press> press)
    {
        if (d.Length < 2) return;
        if (d[0] == 0x37)
        {
            ulong now = 0; // here 0 means pressed; a button that is left out is not touched
            var plus = 1ul; var minus = 1ul; var any = false;
            if (!Fields(d[1..], (n, v, _) => { any = true; if (n == 1) plus = v; if (n == 2) minus = v; }) || !any) return;
            if (plus == 0) now |= 1; if (minus == 0) now |= 2;
            Hold(now, [(1, Press.ShiftUp), (2, Press.ShiftDown)], press);
        }
        else if (d[0] == 0x07)
        {
            ulong now = 0, told = 0; long pull = 0; var odd = false; // all of them are in every message, 0 pressed and 1 not; anything else is rubbish
            if (!Fields(d[1..], (n, v, _) => { if (n is >= 1 and <= 7) { told |= 1ul << n; if (v == 0) now |= 1ul << n; else odd |= v != 1; } if (n == 8) pull = Signed(v); }) || odd || told != 0xFE) return;
            var left = (now & 2) == 0; var p = pull / 100f; // field 1 is the hand: 0 right, 1 left
            Hold(now & 0xFC, left ? LeftHand : RightHand, press);
            if (left) Paddles(-p, 0, p); else Paddles(0, p, -p);
        }
        else if (d[0] == 0x23)
        {
            var map = ulong.MaxValue; float left = 0, right = 0;
            if (!Fields(d[1..], (n, v, sub) =>
            {
                if (n == 1) map = v;
                if (n == 3) Paddle(sub);
                if (n == 2) Fields(sub, (m, _, one) => { if (m == 1) Paddle(one); }); // the first firmware packed both paddles into one field
            })) return;
            void Paddle(ReadOnlySpan<byte> one)
            {
                ulong side = 0; long pull = 0;
                Fields(one, (m, w, _) => { if (m == 1) side = w; if (m == 2) pull = Signed(w); });
                if (side == 0) left = pull / 100f; else if (side == 1) right = pull / 100f;
            }
            Hold(~map & 0xFFFF, Bar, press);
            Paddles(-left, right, Math.Max(left, 0) + Math.Max(-right, 0));
        }
    }

    static long Signed(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);
    delegate void Field(int number, ulong value, ReadOnlySpan<byte> inside);
    static bool Fields(ReadOnlySpan<byte> d, Field f)
    {
        while (d.Length > 0)
        {
            if (!Number(ref d, out var key)) return false;
            switch (key & 7)
            {
                case 0: if (!Number(ref d, out var v)) return false; f((int)(key >> 3), v, default); break;
                case 2: if (!Number(ref d, out var n) || n > (ulong)d.Length) return false; f((int)(key >> 3), 0, d[..(int)n]); d = d[(int)n..]; break;
                case 1: if (d.Length < 8) return false; d = d[8..]; break;
                case 5: if (d.Length < 4) return false; d = d[4..]; break;
                default: return false;
            }
        }
        return true;
    }
    static bool Number(ref ReadOnlySpan<byte> d, out ulong v)
    {
        v = 0;
        for (var i = 0; i < 10 && i < d.Length; i++) { v |= (ulong)(d[i] & 127) << 7 * i; if (d[i] < 128) { d = d[(i + 1)..]; return true; } }
        return false;
    }

    /// <summary>The open controller standard: pairs of button and value after a kind byte.</summary>
    public void Open(ReadOnlySpan<byte> d, Action<Press> press)
    {
        if (d.Length < 3 || d[0] != 1) return;
        for (var i = 1; i + 1 < d.Length; i += 2)
        {
            byte b = d[i], v = d[i + 1];
            if (b == 0x1A) { Brake = v == 1 ? 1 : v < 2 ? 0 : Math.Min((v - 1) / 100f, 1); continue; }
            if (b == 0x1B) { if (v != 1 && v != 255) Steer = v == 0 ? 0 : Math.Clamp((v - 128) * .5f / 35, -1, 1); continue; }
            if (b == 0x18) { openLeft = v != 0; Steer = (openRight ? 1 : 0) - (openLeft ? 1 : 0); continue; }
            if (b == 0x19) { openRight = v != 0; Steer = (openRight ? 1 : 0) - (openLeft ? 1 : 0); continue; }
            var (bit, p) = b switch
            {
                0x01 => (0, Press.ShiftUp), 0x02 => (1, Press.ShiftDown), 0x10 => (2, Press.Up), 0x11 => (3, Press.Down), 0x12 => (4, Press.Left), 0x13 => (5, Press.Right),
                0x14 => (6, Press.Ok), 0x15 => (7, Press.Back), 0x37 => (8, Press.UTurn), 0x45 => (9, Press.Map), 0x50 => (10, Press.Action1), 0x51 => (11, Press.Action2), 0x52 => (12, Press.Action3),
                _ => (-1, Press.None),
            };
            if (bit < 0) continue;
            var on = 1ul << bit + 20;
            if (v != 0 && (held & on) == 0) press(p);
            held = v != 0 ? held | on : held & ~on;
        }
    }

    /// <summary>Lets go of everything, when the controller is gone.</summary>
    public void Release() { held = 0; Steer = Brake = 0; openLeft = openRight = false; }
}
