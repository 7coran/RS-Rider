using System.Numerics;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Player;
using Sapien.Mobs;
using Sapien.Zone;

namespace Sapien.Online;

/// <summary>
/// A dungeon's creatures over the line. Each is a body in the fight, so where it stands, its health and who sees it are told like anybody's;
/// this puts the rest of its <see cref="FoeState"/> into what is worn, and what it does into a happening. On a player's side a creature goes
/// by the number of its body.
/// </summary>
public static class FoeWire
{
    /// <summary>A creature's <see cref="Worn.Kind"/> is this and its <see cref="MobKind"/>.</summary>
    const int First = 256;
    /// <summary>What a player has summoned goes by the first and its <see cref="BodyKind"/>; from the second on they are bodies somebody has left behind.</summary>
    public const int Beasts = 128, Husks = 160;

    /// <summary>For <see cref="Host.Dress"/>, every tick.</summary>
    public static Worn Pack(in FoeState s, int level)
    {
        var w = new Worn
        {
            Kind = (ushort)(First + (int)s.Kind), Flags = Seen.Grounded,
            Act = (ushort)((int)s.State & 15 | (s.Attack & 15) << 4 | ((int)s.Mood & 15) << 8 | ((int)s.Pastime & 15) << 12), ActStart = s.Start,
        };
        w.Dress[0] = level;
        w.More[0] = Math.Clamp(s.Strike - s.Start, 0, 4095);
        w.More[1] = Math.Clamp((int)MathF.Round(s.Pitch), -90, 90) + 128 | Math.Clamp((int)MathF.Round(s.Ahead * 8f), -127, 127) + 128 << 8 | (s.Ducks ? 1 : 0) << 16 | (s.Reloads ? 1 : 0) << 17 | (s.Carried ? 1 : 0) << 18;
        w.More[2] = (int)s.Bark | s.Barks << 8;
        w.More[3] = s.Break;
        return w;
    }

    /// <summary>False: this is no creature of a dungeon.</summary>
    public static bool Read(in Other o, out FoeState s)
    {
        s = default;
        if (o.Player || o.Kind < First) return false;
        int more = o.More[1];
        s = new FoeState
        {
            Id = (ushort)o.Id, Kind = (MobKind)(o.Kind - First), State = (MobState)(o.Main & 15), Attack = (byte)(o.Main >> 4 & 15), Mood = (FoeMood)(o.Main >> 8 & 15), Pastime = (FoePastime)(o.Main >> 12),
            Pos = o.Feet, Yaw = o.Facing, Start = o.MainStart, Strike = o.MainStart + o.More[0],
            Pitch = (more & 255) - 128, Ahead = ((more >> 8 & 255) - 128) / 8f, Ducks = (more >> 16 & 1) != 0, Reloads = (more >> 17 & 1) != 0, Carried = (more >> 18 & 1) != 0,
            Bark = (Bark)(o.More[2] & 255), Barks = (byte)(o.More[2] >> 8), Break = (byte)o.More[3],
            Health = (byte)(o.MaxHealth <= 0 ? 0 : (o.Health * (long)FoeState.Whole + o.MaxHealth - 1) / o.MaxHealth),
        };
        return true;
    }

    /// <summary>Half its width and its height, for whoever walks into it; 0 = one goes through.</summary>
    public static (float wide, float tall) Build(in Other o)
    {
        if (o.Player || o.Kind < First) return Bystanders.Build(!o.Player && o.Kind is > Beasts and < Husks ? (BodyKind)(o.Kind - Beasts) : BodyKind.Person);
        var (tall, wide, _) = FoeShape.Build((MobKind)(o.Kind - First));
        return (wide, tall);
    }

    /// <summary>What a creature did, for <see cref="Host.Say"/>: by its body, to that player's.</summary>
    public static Happening Pack(in FoeEvent e, int by, int who) => new()
    {
        What = What.Game, By = by, Who = who, Number = (int)e.Kind | e.Attack << 8 | (int)e.Bark << 16, Amount = Lasts(e.Kind) ? Math.Max(0, e.Tick) & 0xFFFFF : e.Amount, At = e.At, End = e.To * (IsPlace(e.Kind) ? 1f : Fine), Seconds = e.Speed,
    };

    /// <summary>And back; <see cref="FoeEvent.Seat"/> is 0 when it was done to <paramref name="me"/>, otherwise -1.</summary>
    public static FoeEvent Read(in Happening h, int me)
    {
        var kind = (FoeEventKind)(h.Number & 255);
        return new FoeEvent
        {
            Kind = kind, Foe = (ushort)h.By, Seat = (sbyte)(h.Who == me && me != 0 ? 0 : -1), Attack = (byte)(h.Number >> 8), Bark = (Bark)(h.Number >> 16 & 255), Speed = h.Seconds, At = h.At, To = h.End / (IsPlace(kind) ? 1f : Fine),
            Amount = Lasts(kind) ? 0 : h.Amount, Tick = Lasts(kind) ? h.Tick + (h.Amount - h.Tick & 0xFFFFF) : h.Tick,
        };
    }

    static bool Lasts(FoeEventKind k) => k is FoeEventKind.Threw or FoeEventKind.Fire;
    static bool IsPlace(FoeEventKind k) => k == FoeEventKind.Threw;
    /// <summary>A way travels as a place does, to a 64th; so much finer.</summary>
    const float Fine = 64f;
}
