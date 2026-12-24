using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>The twenty buttons of Elite's Square, a frame with handlebars but no front wheel; its trainer is a device of its own. Every message has the state of all of them, one bit each, set while pressed.</summary>
public sealed class Square : Tongue
{
    static Guid Id(int n) => new($"347b{n:x4}-7635-408b-8918-8ff3949ce592");
    public static readonly Guid Service = Id(1), State = Id(0x43);
    public override Guid Sign => State;
    const uint LeftBrake = 0x4000, RightBrake = 0x40000000, LeftThumb = 0x8000, RightThumb = 0x80000000, All = 0xFF03FF03;
    // it shifts like the ride bar: the left hand easier, the right hand harder
    static readonly (ulong bit, Press press)[] Means =
    [
        (0x1, Press.ShiftDown), (0x2, Press.ShiftDown), (0x10000, Press.ShiftUp), (0x20000, Press.ShiftUp),
        (0x100, Press.Left), (0x200, Press.Up), (0x400, Press.Right), (0x800, Press.Down), (0x1000, Press.UTurn), (0x2000, Press.Map),
        (0x1000000, Press.Ok), (0x2000000, Press.Action1), (0x4000000, Press.Action2), (0x8000000, Press.Back), (0x10000000, Press.Action3), (0x20000000, Press.Action4),
    ];

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(State).ConfigureAwait(false); return (Parts.Buttons | Parts.Steering, new()); }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != State) return false;
        if (heard.Data.Length < 11) return true;
        var now = BinaryPrimitives.ReadUInt32BigEndian(heard.Data.AsSpan(3)); if ((now & ~All) != 0) return true; // bits that no button has
        buttons.Hold(now, Means, press);
        buttons.Paddles((now & LeftThumb) != 0 ? 1 : 0, (now & RightThumb) != 0 ? 1 : 0, ((now & LeftBrake) != 0 ? .5f : 0) + ((now & RightBrake) != 0 ? .5f : 0));
        return true;
    }
}
