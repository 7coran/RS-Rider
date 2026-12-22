using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Online;

public enum What : byte
{
    /// <summary>A shot left By's hands, or goes on in another direction: Number, Skill, Weapon, Style, At, Way (velocity), Gravity, Seconds; End is a rope's other end.</summary>
    ShotLeft,
    /// <summary>By's shot Number is over: At, Way (the surface's normal), How.</summary>
    ShotEnded,
    /// <summary>A round from By's gun to At; Who was hit, or 0.</summary>
    Round,
    /// <summary>By did Amount damage to Who: Skill, Region, Marks, Periodic, At, Way.</summary>
    Hurt,
    /// <summary>By healed Who by Amount.</summary>
    Healed,
    /// <summary>A beam of Skill from From to Who, cast by By, until Until.</summary>
    Channelled,
    /// <summary>A switchable rule did something for a hit of By's on Who: Twists.</summary>
    Twisted,
    /// <summary>Something of the game's own (<see cref="Host.Say"/>): Number says what, By, Who, Amount, At, End (a place or a way), Seconds.</summary>
    Game,
}

/// <summary>Something that happened in the fight, once, at a tick. People are named by their ids; 0 = nobody.</summary>
public struct Happening
{
    public What What;
    public int Tick, By, Who, From, Number, Amount, Until;
    public ushort Skill;
    public WeaponKind Weapon;
    public ShotStyle Style;
    public ShotEnd How;
    public HitRegion Region;
    public HitMarks Marks;
    public FightMarks Twists;
    public bool Periodic;
    public Vector3 At, Way, End;
    public float Gravity, Seconds;

    const int IdBits = Protocol.IdBits;

    // A place to 1/64 m within 16 km, a velocity or normal by half floats.
    static void Place(ref BitWriter w, Vector3 v) { w.U((uint)(int)MathF.Round(v.X * 64f), 21); w.U((uint)(int)MathF.Round(v.Y * 64f), 18); w.U((uint)(int)MathF.Round(v.Z * 64f), 21); }
    static Vector3 Place(ref BitReader r) { float Axis(uint u, int bits) => ((int)(u << 32 - bits) >> 32 - bits) / 64f; float x = Axis(r.U(21), 21), y = Axis(r.U(18), 18); return new(x, y, Axis(r.U(21), 21)); }
    static void Half(ref BitWriter w, float v) => w.U(BitConverter.HalfToUInt16Bits((Half)v), 16);
    static float Half(ref BitReader r) => (float)BitConverter.UInt16BitsToHalf((ushort)r.U(16));
    static void Arrow(ref BitWriter w, Vector3 v) { Half(ref w, v.X); Half(ref w, v.Y); Half(ref w, v.Z); }
    static Vector3 Arrow(ref BitReader r) { float x = Half(ref r), y = Half(ref r); return new(x, y, Half(ref r)); }

    /// <summary>At most this many bits.</summary>
    public const int Most = 330;

    /// <param name="now">The packet's tick: this happened at most 127 ticks before.</param>
    public readonly void Write(ref BitWriter w, int now)
    {
        w.U((uint)What, 3); w.U((uint)Math.Clamp(now - Tick, 0, 127), 7); w.U((uint)By, IdBits);
        switch (What)
        {
            case What.ShotLeft:
                w.U((uint)Number, 32); w.U(Skill, 16); w.U((uint)Weapon, 8); w.U((uint)Style, 8); Place(ref w, At); Arrow(ref w, Way); Half(ref w, Gravity); Half(ref w, Seconds);
                w.B(Style == ShotStyle.Rope); if (Style == ShotStyle.Rope) Place(ref w, End);
                break;
            case What.ShotEnded: w.U((uint)Number, 32); w.U((uint)How, 3); Place(ref w, At); Arrow(ref w, Way); break;
            case What.Round: w.U((uint)Who, IdBits); Place(ref w, At); break;
            case What.Hurt:
                w.U((uint)Who, IdBits); w.U((uint)Math.Clamp(Amount, 0, 0xFFFFF), 20); w.U(Skill, 16); w.U((uint)Region, 3); w.U((uint)Marks, 8); w.B(Periodic); Place(ref w, At); Arrow(ref w, Way);
                break;
            case What.Healed: w.U((uint)Who, IdBits); w.U((uint)Math.Clamp(Amount, 0, 0xFFFFF), 20); break;
            case What.Channelled: w.U((uint)Who, IdBits); w.U((uint)From, IdBits); w.U(Skill, 16); w.U((uint)Math.Clamp(Until - Tick, 0, 4095), 12); break;
            case What.Twisted: w.U((uint)Who, IdBits); w.U((uint)Twists, 20); break;
            case What.Game: w.U((uint)Who, IdBits); w.U((uint)Number, 32); w.U((uint)Math.Clamp(Amount, 0, 0xFFFFF), 20); Place(ref w, At); Place(ref w, End); Half(ref w, Seconds); break;
        }
    }

    public static Happening Read(ref BitReader r, int now)
    {
        var h = new Happening { What = (What)r.U(3), Tick = now - (int)r.U(7), By = (int)r.U(IdBits) };
        switch (h.What)
        {
            case What.ShotLeft:
                h.Number = (int)r.U(32); h.Skill = (ushort)r.U(16); h.Weapon = (WeaponKind)r.U(8); h.Style = (ShotStyle)r.U(8); h.At = Place(ref r); h.Way = Arrow(ref r); h.Gravity = Half(ref r); h.Seconds = Half(ref r);
                if (r.B()) h.End = Place(ref r);
                break;
            case What.ShotEnded: h.Number = (int)r.U(32); h.How = (ShotEnd)r.U(3); h.At = Place(ref r); h.Way = Arrow(ref r); break;
            case What.Round: h.Who = (int)r.U(IdBits); h.At = Place(ref r); break;
            case What.Hurt:
                h.Who = (int)r.U(IdBits); h.Amount = (int)r.U(20); h.Skill = (ushort)r.U(16); h.Region = (HitRegion)r.U(3); h.Marks = (HitMarks)r.U(8); h.Periodic = r.B(); h.At = Place(ref r); h.Way = Arrow(ref r);
                break;
            case What.Healed: h.Who = (int)r.U(IdBits); h.Amount = (int)r.U(20); break;
            case What.Channelled: h.Who = (int)r.U(IdBits); h.From = (int)r.U(IdBits); h.Skill = (ushort)r.U(16); h.Until = h.Tick + (int)r.U(12); break;
            case What.Twisted: h.Who = (int)r.U(IdBits); h.Twists = (FightMarks)r.U(20); break;
            case What.Game: h.Who = (int)r.U(IdBits); h.Number = (int)r.U(32); h.Amount = (int)r.U(20); h.At = Place(ref r); h.End = Place(ref r); h.Seconds = Half(ref r); break;
        }
        return h;
    }
}

/// <summary>One thing a skill left standing: see <see cref="PlacedKind"/> for what A and B mean.</summary>
public struct Thing
{
    public PlacedKind Kind;
    public WeaponKind Weapon;
    public ushort Skill;
    /// <summary>Whose, by id.</summary>
    public int By;
    public int Start, End;
    public Vector3 A, B;
    public readonly bool Stands(int tick) => Kind != PlacedKind.None && tick >= Start && tick < End;
}

/// <summary>What the server decides about a player and tells nobody else.</summary>
public struct Private
{
    public int Health, MaxHealth, LastHurt;
    public RhythmState Rhythm;
    /// <summary>See <see cref="Body.Landed"/>.</summary>
    public int Landed;
    /// <summary>Health that can still be won back, until LostEnd; down, and dead at DownEnd (0 = standing).</summary>
    public float Lost;
    public int LostEnd, DownEnd;
    /// <summary>How the others see me: my race and sex, <see cref="Worn.Kind"/>.</summary>
    public ushort Kind;
    /// <summary>The game's own numbers: experience, marks, whatever it likes to show.</summary>
    public Worn.Four Mine;
}

static class Protocol
{
    /// <summary>Raise it whenever a packet reads differently: older games are then told to update instead of misreading.</summary>
    public const int Version = 19;
    /// <summary>Longest packet, in bytes: passes every line in one piece.</summary>
    public const int Longest = 1090;
    public const int IdBits = 16, MostBodies = (1 << IdBits) - 1, MostThings = 4096;
    public const int TicksPerSecond = 60;
    /// <summary>Seconds without a word before either side gives up.</summary>
    public const double Patience = 10;
    /// <summary>Seconds without an answer after which a player says who they are with every packet.</summary>
    public const double MayHaveMoved = 0.4;
    public const int MostTicket = 256;
    /// <summary>How many ticks of others a player keeps, and so how old a baseline may be.</summary>
    public const int Kept = 32;

    // first byte, from a player
    /// <remarks>Moved: input from a player who has had no answer for a while, with the number of their body in the clear behind it; their address may have changed.</remarks>
    public const byte Hello = 1, Input = 2, Bye = 3, Moved = 4, Wish = 5;
    // first byte, from the server
    public const byte Cookie = 1, News = 2, Refused = 3, Crowd = 4, GoOn = 5, Desk = 6;
}

public enum Refusal : byte
{
    None, OtherVersion, Full, NotAllowed, SentAway,
    /// <summary>The ticket is too old, for another server, or was used before: sign in again.</summary>
    BadTicket,
    /// <summary>The same account has joined from somewhere else and plays on there.</summary>
    TakenOver,
    /// <summary>This account is playing on another server.</summary>
    Elsewhere,
}
