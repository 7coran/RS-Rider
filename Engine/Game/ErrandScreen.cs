using System.Numerics;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Interface;

namespace Sapien.Game;

/// <summary>Lamps on the roofs and parcels to carry, as a player sees them. All of it is what the server said (<see cref="ErrandNews"/>).</summary>
sealed class ErrandScreen
{
    static readonly string[] Names = ["", "A letter", "Glass", "Hot pies"], Wants = ["", "Only the time counts", "No blows, no hard landings", "Never slow down"];
    readonly string[] _to = new string[Errand.Offers], _what = new string[Errand.Offers];
    readonly ShortText[] _toOf = new ShortText[Errand.Offers];
    readonly int[] _whatOf = new int[Errand.Offers];
    ShortText _goalOf; string _goal = "";
    int _paid, _lamp, _wholeOf = -1; string _whole = "";

    public void Draw(Boxes boxes, in ErrandNews n, Vector3 feet, double shown, uint glow, uint pale, uint dark, uint wood)
    {
        for (int i = 0; i < LampSigns.Size; i++)
        {
            var l = n.Near[i];
            if (l.Number == 0 || Vector3.DistanceSquared(l.At, feet) > 400f * 400f) continue;
            boxes.Stick(l.At - Vector3.UnitY * 0.3f, l.At + Vector3.UnitY * 1.9f, 0.12f, dark);
            boxes.Put(Pose.Still with { At = l.At + Vector3.UnitY * 2.15f }, new(l.Lit ? 0.42f : 0.34f), l.Lit ? glow : pale);
        }
        for (int k = 0; k < Errand.Offers; k++) if (n.Offers[k].Kind != ParcelKind.None) Parcel(boxes, n.Offers[k].Kind, n.Offers[k].At + Vector3.UnitY * 0.9f, pale, dark, wood, glow, true);
        if (n.Carries == ParcelKind.None) return;
        Parcel(boxes, n.Carries, feet + Vector3.UnitY * 2.3f, pale, dark, wood, glow, false);
        for (int i = 0; i < 12; i++) { var p = n.To + Maths.Turn(i * 30f, new Vector3(0f, 0f, Errand.Arrive)); boxes.Stick(p - Vector3.UnitY * 0.5f, p + Vector3.UnitY * 0.9f, 0.14f, glow); }
    }

    /// <summary>Flat and pale, tall and bright, a round heap: told apart from afar by shape.</summary>
    static void Parcel(Boxes boxes, ParcelKind kind, Vector3 at, uint pale, uint dark, uint wood, uint glow, bool stand)
    {
        if (stand) boxes.Put(Pose.Still with { At = at - Vector3.UnitY * 0.45f }, new(0.6f, 0.9f, 0.6f), dark);
        boxes.Put(Pose.Still with { At = at + Vector3.UnitY * 0.2f }, kind switch { ParcelKind.Letter => new Vector3(0.55f, 0.08f, 0.38f), ParcelKind.Glass => new(0.24f, 0.6f, 0.24f), _ => new(0.5f, 0.3f, 0.5f) } * (stand ? 1f : 0.6f), kind switch { ParcelKind.Letter => pale, ParcelKind.Glass => glow, _ => wood });
    }

    /// <summary>What E does here, or null.</summary>
    public string? Prompt(in ErrandNews n, Vector3 feet)
    {
        if (n.Carries != ParcelKind.None) return n.CanHand ? "Hand it over" : null;
        for (int k = 0; k < Errand.Offers; k++)
            if (n.Offers[k].Kind != ParcelKind.None && Vector3.DistanceSquared(n.Offers[k].At, feet) < Errand.Reach * Errand.Reach) return n.Offers[k].Kind switch { ParcelKind.Letter => "Take the letter", ParcelKind.Glass => "Take the glass", _ => "Take the pies" };
        return null;
    }

    /// <param name="clock">The race clock is free for a parcel.</param><param name="over">Told once: what happened, and what the player got.</param>
    public void Interface(DoingsScreen on, WorldSigns.Place find, in ErrandNews n, Vector3 feet, double tick, bool clock, Action<string, string> over)
    {
        if (n.LampTick != _lamp)
        {
            // what was there when one came in is no news
            if (_lamp != 0 || tick - n.LampTick < 120) over("Lamp lit", $"{n.Lit} OF {n.Lamps}");
            _lamp = n.LampTick;
        }
        if (n.PaidTick != _paid)
        {
            _paid = n.PaidTick;
            over(n.Paid == Medal.None ? "Nobody wants it any more" : "Delivered", n.Paid switch { Medal.Gold => "GOLD FOR YOU", Medal.Silver => "SILVER FOR YOU", Medal.Bronze => "BRONZE FOR YOU", _ => "NOTHING FOR YOU" });
        }
        for (int i = 0; i < LampSigns.Size; i++)
            if (n.Near[i] is { Number: > 0, Lit: false } l && clock && (i < 1 || i >= 4) && find(l.At + Vector3.UnitY * 3f, out var p)) on.Point(p, "Lamp", DoingsScreen.Metres(Vector3.Distance(l.At, feet)));

        if (n.Carries != ParcelKind.None)
        {
            if (!_goalOf.Is(in n.ToName)) (_goalOf, _goal) = (n.ToName, n.ToName.ToString());
            int state = (int)n.Carries * 1000 + n.Whole;
            if (state != _wholeOf) (_wholeOf, _whole) = (state, n.Carries switch { ParcelKind.Letter => "The letter", ParcelKind.Glass => n.Whole >= 100 ? "The glass is whole" : $"Cracked: {n.Whole}% whole", _ => $"The pies are {n.Whole}% warm" });
            double left = (n.Due - tick) / 6.0;
            // late: the clock counts what is left until nobody wants it
            bool late = left < 0;
            if (clock) on.SetRace((int)Math.Max(0, late ? (n.Ends - tick) / 6.0 : left), late ? "Late" : _whole, late || n.Whole < 60 ? DoingsScreen.Tone.Bad : DoingsScreen.Tone.Plain);
            if (find(n.To + Vector3.UnitY * 3f, out var p)) on.Point(p, _goal, DoingsScreen.Metres(Vector3.Distance(n.To, feet)));
            return;
        }
        for (int k = 0; k < Errand.Offers; k++)
        {
            var o = n.Offers[k];
            if (o.Kind == ParcelKind.None || Vector3.DistanceSquared(o.At, feet) > 15f * 15f || !find(o.At + Vector3.UnitY * 1.9f, out var p)) continue;
            if (_to[k] == null || !_toOf[k].Is(in o.To)) (_toOf[k], _to[k]) = (o.To, $"{Names[(int)o.Kind]}, {o.To}");
            if (_whatOf[k] != o.Metres) (_whatOf[k], _what[k]) = (o.Metres, $"{o.Metres} m, {o.Seconds / 60}:{o.Seconds % 60:00}. {Wants[(int)o.Kind]}");
            // up close only the one one stands at, or three texts lie over each other
            if (Vector3.DistanceSquared(o.At, feet) < 3f * 3f) on.Point(p, _to[k], _what[k], false); else on.Point(p, Names[(int)o.Kind], "", false);
        }
    }
}
