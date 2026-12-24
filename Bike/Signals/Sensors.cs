namespace Rider.Bike.Signals;

/// <summary>What one message said. NaN: it said nothing about that.</summary>
public struct Said()
{
    public float Watts = float.NaN, Cadence = float.NaN, WheelSpeed = float.NaN, Heart = float.NaN;
}

/// <summary>Works out turns a minute from a counter and the moment of its last turn, both of which start over at zero now and then.</summary>
public struct Turning(uint wrap, double ticks)
{
    uint count; ushort time; bool any; double lastTurn;
    float rate = 0;

    /// <returns>Turns a second, 0 once no turn has come for a while, NaN while not known yet.</returns>
    public float Next(uint newCount, ushort newTime, double now, double stoppedAfter)
    {
        if (!any) { any = true; count = newCount; time = newTime; lastTurn = now; return float.NaN; }
        var turns = (newCount - count) & wrap;
        var dt = (ushort)(newTime - time);
        if (turns == 0 || dt == 0) return now - lastTurn > stoppedAfter ? rate = 0 : rate;
        count = newCount; time = newTime;
        // the clock inside starts over every 32 or 64 seconds, so after a longer pause this one difference means nothing
        var paused = now - lastTurn > 25;
        lastTurn = now;
        var r = (float)(turns * ticks / dt);
        return paused || turns > 200 ? rate : rate = r;
    }
}

/// <summary>Bluetooth's standard cycling messages.</summary>
public sealed class Sensors
{
    /// <summary>Metres a wheel turn covers; the usual 700 x 25 tyre.</summary>
    public float Wheel = 2.105f;
    Turning powerCrank = new(0xFFFF, 1024), powerWheel = new(0xFFFFFFFF, 2048), crank = new(0xFFFF, 1024), wheel = new(0xFFFFFFFF, 1024);

    public static bool BikeData(ReadOnlySpan<byte> data, out Said s)
    {
        s = new(); var r = new Reading(data);
        var has = r.U16();
        if ((has & 1) == 0) s.WheelSpeed = r.U16() / 360f; // the first bit is the only one that means "left out"
        if ((has & 2) != 0) r.Skip(2);
        if ((has & 4) != 0) s.Cadence = r.U16() / 2f;
        if ((has & 8) != 0) r.Skip(2);
        if ((has & 16) != 0) r.Skip(3);
        if ((has & 32) != 0) r.Skip(2);
        if ((has & 64) != 0) s.Watts = r.S16();
        var enough = r.Good && (has & 64) != 0; // gym bikes promise averages, energy and pulse in the first two bytes and then leave them off the end
        if ((has & 128) != 0) r.Skip(2);
        if ((has & 256) != 0) r.Skip(5);
        if ((has & 512) != 0) { var h = r.U8(); if (h > 0) s.Heart = h; }
        return r.Good || enough;
    }

    public bool PowerData(ReadOnlySpan<byte> data, double now, out Said s)
    {
        s = new(); var r = new Reading(data);
        var has = r.U16(); var watts = r.S16();
        if ((has & 1) != 0) r.Skip(1);
        if ((has & 4) != 0) r.Skip(2);
        if (!r.Good) return false;
        s.Watts = watts;
        if ((has & 16) != 0) { var n = r.U32(); var t = r.U16(); if (!r.Good) return false; s.WheelSpeed = powerWheel.Next(n, t, now, 3) * Wheel; }
        if ((has & 32) != 0)
        {
            var n = r.U16(); var t = r.U16(); if (!r.Good) return false;
            s.Cadence = powerCrank.Next(n, t, now, 2.5) * 60;
            if (s.Cadence == 0) s.Watts = 0; // the crank stands still: some meters repeat their last power until they fall asleep
        }
        return true;
    }

    public bool SpeedCadence(ReadOnlySpan<byte> data, double now, out Said s)
    {
        s = new(); var r = new Reading(data);
        var has = r.U8();
        if ((has & 1) != 0) { var n = r.U32(); var t = r.U16(); if (!r.Good) return false; s.WheelSpeed = wheel.Next(n, t, now, 3) * Wheel; }
        if ((has & 2) != 0) { var n = r.U16(); var t = r.U16(); if (!r.Good) return false; s.Cadence = crank.Next(n, t, now, 2.5) * 60; }
        return r.Good;
    }

    public static bool HeartData(ReadOnlySpan<byte> data, out Said s)
    {
        s = new(); var r = new Reading(data);
        var has = r.U8();
        s.Heart = (has & 1) != 0 ? r.U16() : r.U8();
        if ((has & 6) == 4) s.Heart = float.NaN; // it can tell whether it touches skin, and says no
        return r.Good;
    }

    /// <summary>Counters start from nothing after a reconnect.</summary>
    public void Forget() { powerCrank = new(0xFFFF, 1024); powerWheel = new(0xFFFFFFFF, 2048); crank = new(0xFFFF, 1024); wheel = new(0xFFFFFFFF, 1024); }
}
