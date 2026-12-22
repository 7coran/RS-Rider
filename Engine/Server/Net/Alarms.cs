using System.Numerics;

namespace Sapien.Online;

/// <summary>A fight that frightens the city's people: everybody runs who stands within Reach of At.</summary>
public struct Alarm { public int Tick; public Vector3 At; public int Reach; }

/// <summary>
/// The alarms of the last two minutes. Every player's game moves the city's people for itself, so everybody has to hear every alarm in the same
/// order, however far away, and whoever joins hears those before them too.
/// </summary>
public sealed partial class Host
{
    const int AlarmKept = 120 * Protocol.TicksPerSecond, AlarmAgain = 5 * Protocol.TicksPerSecond;
    /// <summary>Metres round somebody hurt in which people take fright. 0 = there is nobody to frighten.</summary>
    public int FrightReach;
    readonly List<Alarm> _alarms = [];
    /// <summary>The number of the first in the list; they count up from 1.</summary>
    int _firstAlarm = 1;

    /// <summary>One for a place and five seconds: who runs already needs no second.</summary>
    public void Frighten(Vector3 at, int reach)
    {
        at = Mm(at);
        for (int i = _alarms.Count - 1; i >= 0 && Tick - _alarms[i].Tick < AlarmAgain; i--)
            if (Vector3.DistanceSquared(_alarms[i].At, at) < reach * reach / 4f) return;
        _alarms.Add(new() { Tick = Tick, At = at, Reach = Math.Clamp(reach, 1, 1023) });
        if (!_mirroring) foreach (var n in _neighbours) n.Tell(_alarms[^1]);
    }
    static Vector3 Mm(Vector3 v) => new(MathF.Round(v.X * 1000f) / 1000f, MathF.Round(v.Y * 1000f) / 1000f, MathF.Round(v.Z * 1000f) / 1000f);

    void ForgetAlarms()
    {
        int old = 0;
        while (old < _alarms.Count && Tick - _alarms[old].Tick > AlarmKept) old++;
        if (old == 0) return;
        _alarms.RemoveRange(0, old);
        _firstAlarm += old;
    }

    /// <summary>The next few they have not confirmed, oldest first.</summary>
    void TellAlarms(ref BitWriter w, Guest g, Packet sent)
    {
        int next = Math.Max(g.Alarms + 1, _firstAlarm), n = Math.Min(3, _firstAlarm + _alarms.Count - next);
        w.U((uint)n, 2);
        if (n == 0) return;
        w.U((uint)next, 32);
        for (int i = next; i < next + n; i++)
        {
            var a = _alarms[i - _firstAlarm];
            w.U((uint)a.Tick, 32); w.U((uint)a.Reach, 10);
            w.U(BitConverter.SingleToUInt32Bits(a.At.X), 32); w.U(BitConverter.SingleToUInt32Bits(a.At.Y), 32); w.U(BitConverter.SingleToUInt32Bits(a.At.Z), 32);
        }
        sent.Alarms = next + n - 1;
    }
}

public sealed partial class Link
{
    readonly Queue<Alarm> _alarmsNew = new();
    int _alarmsHeard;

    /// <summary>Every alarm, in the server's order, once each. The first ones after joining may be up to two minutes old.</summary>
    public bool NextAlarm(out Alarm alarm) => _alarmsNew.TryDequeue(out alarm);

    void ReadAlarms(ref BitReader r)
    {
        int n = (int)r.U(2);
        if (n == 0) return;
        int number = (int)r.U(32);
        for (int i = 0; i < n; i++, number++)
        {
            var a = new Alarm { Tick = (int)r.U(32), Reach = (int)r.U(10) };
            a.At = new(BitConverter.UInt32BitsToSingle(r.U(32)), BitConverter.UInt32BitsToSingle(r.U(32)), BitConverter.UInt32BitsToSingle(r.U(32)));
            if (r.Bad) return;
            if (number <= _alarmsHeard) continue;
            _alarmsHeard = number;
            _alarmsNew.Enqueue(a);
        }
    }
}
