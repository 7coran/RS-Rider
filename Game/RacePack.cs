using Rider.Bike;
using Rider.Bike.Pack;

namespace Rider.Game;

/// <summary>
/// Company on the automatic ride: the same field a race has, for the picture and the names, but it is a <see cref="Bunch"/> that moves it, and the rider with it.
/// Nobody here is ever alone for long: whoever stops to drink finds them waiting, and when the bunch is out of sight others come up from behind.
/// </summary>
public sealed partial class Race
{
    /// <summary>Null in an ordinary race.</summary>
    public Bunch? Pack { get; private set; } Lane? _lane; readonly Racer[] _cast = []; readonly float _ftp, _kilograms; readonly ulong _seed; float _watts, _stood; bool _waiting; double _copied = -1; Air2[] _air = [];
    /// <summary>The rider among them.</summary>
    public Member You => Pack!.Guest!;
    /// <summary>Metres after which nobody would find back by themselves.</summary>
    const float Lost = 220;
    public const int Others = 14;

    public Race(Track track, Roads roads, in Mover legs, Level level, in RiderProfile rider, ulong seed)
    {
        (_track, _roads, _legs, _ftp, _kilograms, _seed) = (track, roads, legs with { Roll = 1 }, rider.FtpInUse, rider.Mass - rider.BikeKilograms, seed); var dice = new Random((int)(seed ^ seed >> 32));
        _cast = [.. Racer.All.OrderBy(_ => dice.Next()).Take(Others)]; Field = [.. _cast.Select((c, i) => new Rival { Who = c, Number = i, Behind = true })]; _lane = PackRoad.Of(track, roads); Among(level);
    }
    /// <summary>How hard they ride. In the middle of a ride everybody stays where they are, only their legs change.</summary>
    public void Among(Level level)
    {
        var me = new Member { Number = Others, Name = "You", Build = Build.Of(_kilograms, _legs.Mass - _kilograms), Ftp = _ftp, ReserveJoules = _kilograms * 270, MadeUp = false };
        var pack = new Bunch(_lane!, level, [.. Bunch.Field(_cast.Select(c => (c.Name, (Habit)(int)c.Temper, c.Strength)), _ftp, _kilograms, level, _seed), me], me, _seed);
        if (Pack is { } old) pack.Goes(old); Pack = pack; Copy();
    }
    /// <summary>The way ahead is longer or shorter from now on. The slow part of it is done here, the rest by what is returned, between two steps.</summary>
    public Action Onto(Track track) { var lane = PackRoad.Of(track, _roads); return () => { (_track, _lane) = (track, lane); Pack!.Onto(lane); }; }
    /// <summary>Two by two around whoever rolls over the line.</summary>
    void Sets(float speed) { Pack!.Line(Metres + 6.9, MathF.Max(speed, 3)); Copy(); }

    /// <param name="watts">What the legs do. The place across the road, the brakes and the wind are the bunch's business.</param>
    /// <returns>Metres ridden.</returns>
    public float Rides(ref float speed, float watts, float brake, float dt)
    {
        _watts = watts; float went = 0;
        for (float left = dt; left > 1e-6f; left -= 1 / 60f) { float h = MathF.Min(left, 1 / 60f); went += Pack!.Moves(You, ref speed, watts, h); speed = MathF.Max(0, speed - brake * 5 * h); }
        return went;
    }
    void Packed(float dt, float pace)
    {
        Clock += dt; bool stands = Speed < .4f && _watts < 15; _stood = stands ? _stood + dt : 0;
        // six seconds on one foot, and they stand around the rider until it goes on. Only a race waits for nobody, but it has more than one group
        if (_stood > 6) { if (!_waiting && Metres > 40) Pack!.Bring(Metres + 9.2, 0); _waiting = true; Copy(); return; } _waiting = false;
        Pack!.Step(dt * pace, () => Pack.Told(You, Metres, Speed, _watts));
        if (Metres > 120 && (Pack.Tail - Metres > Lost || Metres - Pack.Ahead > Lost)) Pack.Bring(Metres - 30, Speed + 1.2f);
        _left = Pack.Since; Copy();
    }
    void Copy()
    {
        bool on = Pack!.Clock != _copied; _copied = Pack.Clock; // the picture glides from where the last step saw them next to where this one does
        foreach (var m in Pack.All) if (m != You) { var r = Field[m.Number]; (r.Metres, r.Speed, r.Across, r.Effort, r.Shelter, r.Turned, r.Done) = ((float)Math.Clamp(m.Metres, 0, _track.Length), _waiting ? 0 : m.Speed, m.Across, m.Effort, 1 - m.Share, (float)m.Turned, m.Done); if (!on && !_waiting) continue; var next = (r.Metres + r.Speed * Bunch.Dt, r.Across); r.From = _waiting || MathF.Abs(r.To.Metres - r.Metres) > 1.5f ? next : r.To; r.To = next; }
    }
    /// <summary>They stand around the rider, who has stopped.</summary>
    public bool Waits => _waiting;

    /// <summary>Wind, wheels and shelter at this moment, as the slope a trainer can say them with.</summary>
    public float Eases => Physics.AsSlope(MathF.Max(Speed, 1), You.Build, Pack!.Lane.Under(You.Metres), You.Share);
    /// <summary>What it takes to stay, as the bar on the screen shows it.</summary>
    public Need Stays()
    {
        var me = You; var (low, high) = Pack!.Stays(me); float saved = 1 - me.Share; string who = me.Behind?.Name ?? "";
        bool last = Pack.Tail < double.MaxValue && Pack.Tail - Metres > 4;
        string word = _waiting ? "" : _watts < low ? last ? "Push, they wait" : "A bit more" : _watts <= high ? me.Seat == Seat.Front ? "You lead them" : "You sit in well" : me.Wants ? "You come past" : "More than you need";
        return new()
        {
            Low = _waiting ? 0 : low / _ftp, High = MathF.Max(low + 10, high) / _ftp, Must = true, Done = -1, Says = word,
            Call = _waiting ? "They wait for you" : last ? "Back to the group" : me.Seat switch { Seat.Front => "In front", Seat.Tail => "Last wheel", Seat.Alone => "On your own", _ => "In the group" },
            For = who == "" ? "Nobody ahead of you" : $"Behind {who}, {saved * 100:0}% less wind",
        };
    }
}
