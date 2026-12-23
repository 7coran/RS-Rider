using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// What all fans have in common: they follow the wind of the game, are still when it is, and belong to the rider as soon as they press anything on the fan itself.
/// A fan tells how it stands, so a letter that got lost is noticed and said again, and a press by hand is told from it: after a lost letter the fan is as before, after a press it is as nobody here asked.
/// </summary>
public abstract class Fan : Tongue
{
    protected enum Stand : byte { Told, Asleep, Other }
    /// <summary>Where it tells how it stands.</summary>
    protected abstract Guid Tells { get; }
    /// <summary>Makes it listen to us instead of its own sensors.</summary>
    protected abstract byte[] TakeOver { get; }
    /// <summary>Wakes it, when that is a letter of its own.</summary>
    protected virtual byte[]? Wake => null;
    protected abstract byte[] Blow(byte percent);
    /// <summary>What it is told last.</summary>
    protected abstract byte[] Off { get; }
    protected abstract bool Report(ReadOnlySpan<byte> d, out Stand stand, out int percent);

    // Many letters may be on their way at once, and what the fan says may be a second old: whatever it was told in the last seconds counts as ours.
    readonly (int Percent, double At)[] lately = new (int, double)[8]; int next;
    int told = -1, sure = -1, says = -1; Stand stands; double saidAt, tookAt, strange = -1, lastTold = -1e9; bool took, ours, hand, woken;

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Tells).ConfigureAwait(false); return (Parts.Fan, new()); }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Tells) return false;
        if (!Report(heard.Data, out var stand, out var percent)) return true;
        (stands, says) = (stand, percent);
        if (!took || hand) return true;
        var fine = true;
        if (stand == Stand.Told) { ours = true; if (Near(percent, told)) sure = percent; else fine = sure < 0 || Near(percent, sure) || lately.Any(l => at - l.At < 3 && Near(percent, l.Percent)); }
        else if (ours) fine = stand == Stand.Asleep && told <= 0; // it falls asleep by itself when it has long been still
        strange = fine ? -1 : strange < 0 ? at : strange;
        return true;
    }
    static bool Near(int a, int b) => Math.Abs(a - b) <= 2;

    public override Letter? Follow(in Around around, double now)
    {
        if (hand) return null;
        // one odd message may be rubbish; it is a press when nothing better comes after it
        if (strange >= 0) { if (now - strange > 1.5) hand = true; return null; }
        // a heart beats on after the legs have stopped and the game has hung: no road and no work, no wind
        var want = around.Speed > 0 || around.Effort > 0 ? (int)MathF.Round(RideModel.Clean(around.Wind, 0, 1) * 100) : 0;
        var asleep = stands == Stand.Asleep && says >= 0;
        // again when that letter was lost, or the fan never says that it obeys
        if (!took || !ours && now - tookAt > 4 || asleep && want > 0 && told <= 0)
        {
            if (want == 0 && (!took || asleep)) return null; // nobody wants wind yet, so it stays as the rider left it
            if (asleep && !woken && Wake is { } wake) { woken = true; return new(Sign, wake); }
            took = true; ours = woken = false; told = sure = -1; tookAt = now; return Say(TakeOver, now);
        }
        if (told < 0 || want != told && (want == 0 || told == 0 || Math.Abs(want - told) >= 3 || now - lastTold > 5)) return Tell(want, now);
        if (now - saidAt < 4 || told == 0 && asleep || stands == Stand.Told && says >= 0 && Near(says, told)) return null;
        return Tell(told, now); // it does not stand as it should: that letter was lost
    }
    Letter Tell(int percent, double now) { told = percent; lastTold = now; lately[next++ % lately.Length] = (percent, now); return Say(Blow((byte)percent), now); }
    Letter Say(byte[] data, double now) { saidAt = now; return new(Sign, data); }

    public override Letter? Leave(in Reach reach) => took && !hand && strange < 0 ? new(Sign, Off) : null;
    public override string? Words => hand ? "Connected. You set the fan by hand, so the game leaves it alone. Switch it off and on to give it back." : "Connected. It blows as you ride.";
}
