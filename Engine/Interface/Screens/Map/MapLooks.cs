using Sapien.Loot;

namespace Sapien.Interface;

/// <summary>What a player knows of an exit in this run.</summary>
public enum ExitLuck : byte { Open, Unknown, Shut }

/// <summary>How things of the game are marked on the map: picture, colour, size, and from which zoom.</summary>
public static class MapLooks
{
    /// <summary>Pixels a metre at which dots turn into pictures.</summary>
    public const float Near = 6.5f;
    /// <summary>A spot is coloured by the best quality that has at least this chance.</summary>
    public const float Fair = 0.12f;

    public const uint White = 0xF2EBDCFF, Gold = 0xF0C46AFF, Green = 0x8FD98AFF, Amber = 0xF0A94AFF, Grey = 0x8C8F96FF, Red = 0xE8705AFF, Blue = 0x7FB8F0FF;
    static readonly uint[] Quality = { 0xD9D4C8FF, 0x7CD16BFF, 0x5AA9F5FF, 0xBE7BF2FF, 0xF5A440FF };

    public static uint Of(int quality) => Quality[Math.Clamp(quality, 0, 4)];

    public static MapIcon Icon(RaidSource source) => source switch
    {
        RaidSource.Crate => MapIcon.Crate, RaidSource.Chest => MapIcon.Chest, RaidSource.Reliquary => MapIcon.Reliquary, RaidSource.Coffin => MapIcon.Coffin,
        RaidSource.Desk => MapIcon.Desk, RaidSource.Rack => MapIcon.Rack, RaidSource.Barrel => MapIcon.Barrel, RaidSource.Tools => MapIcon.Tools,
        RaidSource.Guardian => MapIcon.Guardian, RaidSource.Fallen => MapIcon.Fallen, _ => MapIcon.Pile,
    };

    /// <summary>Best quality with a fair chance at a spot.</summary>
    public static int Best(in RaidSpot spot)
    {
        Span<float> c = stackalloc float[5];
        RaidLoot.Preview(in spot, c);
        for (int q = 4; q > 0; q--) if (c[q] >= Fair) return q;
        return 0;
    }

    /// <summary>A place where something may lie: a dot from afar, its picture closer in. <paramref name="empty"/> = the player knows there is nothing.</summary>
    public static void Loot(List<MapMark> to, in RaidSpot spot, float x, float z, int floor, int about, bool empty)
    {
        uint tint = empty ? 0x6E717855u : Of(Best(in spot));
        to.Add(new MapMark { X = x, Z = z, Size = 15f, Until = Near, Tint = tint, Icon = MapIcon.Dot, Group = MapGroup.Loot, Floor = (byte)floor, About = about });
        to.Add(new MapMark { X = x, Z = z, Size = 32f, From = Near, Tint = tint, Icon = Icon(spot.Source), Group = MapGroup.Loot, Floor = (byte)floor, About = about });
    }

    public static void TellLoot(MapTip tip, in RaidSpot spot, bool empty)
    {
        tip.Title = RaidLoot.TableName(spot.Source);
        tip.Kind = spot.Locked ? "Behind a locked door" : "May be searched";
        if (empty) { tip.Kind = "Nothing left"; tip.Text = "You have seen that there is nothing here."; return; }
        RaidLoot.Preview(in spot, tip.Chances);
        tip.HasChances = true;
        tip.Text = "Chance to find at least one:";
        if (spot.Chance < 0.995f) tip.Note = "It stands here in " + Tenths(spot.Chance) + " of 10 runs. The numbers count that in.";
    }

    public static string Tenths(float c) => Math.Clamp((int)MathF.Round(c * 10f), 1, 9).ToString();

    /// <summary>A way out: 0 = open to you now, 1 = not yet, 2 = not for you.</summary>
    public static MapMark Exit(MapIcon icon, int shut, float x, float z, int floor, int about, string name) => new()
    { X = x, Z = z, Size = 40f, Tint = shut == 0 ? Green : shut == 1 ? Amber : Grey, Icon = icon, Group = MapGroup.Exits, Floor = (byte)floor, About = about, Name = name };

    /// <summary>Minutes and seconds.</summary>
    public static string Clock(float seconds)
    {
        int s = Math.Max(0, (int)seconds);
        return s / 60 + (s % 60 < 10 ? ":0" : ":") + s % 60;
    }

    /// <summary>
    /// What to say of a way out: which ones a run leaves open is rolled, and a player learns it one by one.
    /// <paramref name="wants"/> is what else it asks for (null = nothing), <paramref name="shut"/> as for <see cref="Exit"/>.
    /// </summary>
    public static string Way(ExitLuck luck, string wants, ref int shut)
    {
        switch (luck)
        {
            case ExitLuck.Shut: shut = 2; return "Shut this run";
            case ExitLuck.Unknown: shut = Math.Max(shut, 1); return wants == null ? "May be shut" : "May be shut. " + wants;
            default: return wants ?? "Open this run";
        }
    }

    /// <summary>When a boat comes next, or is gone for good. Whether it comes at all nobody knows before its hour, unless they were told.</summary>
    public static string Boat(ExitLuck luck, ReadOnlySpan<float> from, ReadOnlySpan<float> stays, float run, out int shut)
    {
        shut = 2;
        if (luck == ExitLuck.Shut) return "No boat tonight";
        bool maybe = luck == ExitLuck.Unknown;
        float next = float.MaxValue;
        for (int i = 0; i < from.Length; i++)
        {
            if (run >= from[i] && run < from[i] + stays[i]) { shut = maybe ? 1 : 0; return (maybe ? "May be here. Leaves in " : "Leaves in ") + Clock(from[i] + stays[i] - run); }
            if (from[i] > run) next = Math.Min(next, from[i]);
        }
        shut = next < float.MaxValue ? 1 : 2;
        return shut == 1 ? (maybe ? "May come in " : "Comes in ") + Clock(next - run) : "Gone for tonight";
    }

    /// <summary>Rounded so that it does not flicker: 5 m steps, 10 m from 100 m on.</summary>
    public static int Metres(float m)
    {
        int step = m < 100f ? 5 : 10;
        return Math.Max(step, (int)MathF.Round(m / step) * step);
    }
}
