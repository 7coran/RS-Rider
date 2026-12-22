using System.Numerics;
using System.Runtime.Intrinsics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>What everybody near may see of somebody, as a row of numbers. Nothing private goes in here.</summary>
static class Look
{
    public const int X = 0, Y = 1, Z = 2, Yaw = 3, Pitch = 4, Flags = 5, Health = 6, Facing = 7, Main = 8, MainStart = 9, Off = 10, OffStart = 11, Rounds = 12, Move = 13, MoveStart = 14,
        MostHealth = 15, Kind = 16, Party = 17, Weapons = 18, Dress = 19, Shape = 23, Words = 27;
    /// <summary>Places travel in steps of 4 mm.</summary>
    const float Steps = Bystanders.Steps;
    public const int PoseAt = 20, JumpsAt = 23;
    /// <summary>A movement skill is told for this many ticks after it began.</summary>
    const int MoveShown = 120;
    /// <summary>A tick told by its last 12 bits, on or before another.</summary>
    /// <summary>Set in <see cref="Kind"/> for whoever is no player.</summary>
    public const int NoSeat = 1 << 28;
    public static int Since(int bits, int tick) => tick - (tick - bits & 4095);

    public static int Pack(float metres) => (int)MathF.Round(metres * Steps);
    public static Vector3 Place(ReadOnlySpan<int> s) => new Vector3(s[X], s[Y], s[Z]) / Steps;
    static int Turn(float degrees) => (int)MathF.Round(degrees * (1024f / 360f)) & 1023;

    /// <summary>In the air and faster than legs carry anybody: flyers, and whoever was thrown. They are seen from farther away, and shown without delay.</summary>
    public static bool Flies(Body b, in Worn worn) => b.Seat == null ? (worn.Flags & Seen.Flying) != 0 : !b.Seat.State.Motor.Grounded && b.Seat.State.Motor.Velocity.LengthSquared() > 14f * 14f;

    public static void Of(Body b, in Worn worn, int generation, int rounds, int tick, Span<int> s)
    {
        s.Clear();
        var at = b.Feet;
        (s[X], s[Y], s[Z]) = (Pack(at.X), Pack(at.Y), Pack(at.Z));
        (s[Health], s[MostHealth], s[Party]) = (Math.Max(0, b.Health), b.MaxHealth, b.Party);
        s[Kind] = worn.Kind | (int)b.Side << 16 | (generation & 255) << 20;
        for (int i = 0; i < 4; i++) s[Dress + i] = worn.Dress[i];
        for (int i = 0; i < 4; i++) s[Shape + i] = worn.Shape[i];
        var flags = b.Dead ? Seen.Dead : 0;
        if (b.Twist.WideOpen(tick)) flags |= Seen.WideOpen;
        if (b.Rounds.Primed(tick)) flags |= Seen.Primed;
        if (b.Twist.Down) flags |= Seen.Down;
        if (b.WindingUp) flags |= Seen.WindingUp;
        if (b.Seat == null)
        {
            s[Yaw] = s[Facing] = Turn(b.Yaw);
            flags |= worn.Flags;
            s[Kind] |= NoSeat;
            (s[Off], s[OffStart], s[Move], s[MoveStart]) = (worn.More[0], worn.More[1], worn.More[2], worn.More[3]);
            s[Main] = worn.Act;
            s[MainStart] = worn.Act != 0 ? worn.ActStart & 4095 : 0;
        }
        else
        {
            ref var m = ref b.Seat.State.Motor;
            ref var a = ref b.Seat.State.Skills;
            (s[Yaw], s[Pitch], s[Facing]) = (Turn(m.ViewYaw), (int)MathF.Round(m.ViewPitch), Turn(m.FacingYaw));
            if (m.Grounded) flags |= Seen.Grounded;
            if (Flies(b, in worn)) flags |= Seen.Flying;
            if (m.Sprinting) flags |= Seen.Sprinting;
            if (m.OnWall) flags |= Seen.OnWall;
            if (m.Aiming) flags |= Seen.Aiming;
            if (m.Shooter) flags |= Seen.Shooter;
            if (m.IsDashing(tick)) flags |= Seen.Dashing;
            if (m.IsSliding(tick)) flags |= Seen.Sliding;
            if (a.IsStealthed(tick)) flags |= Seen.Stealthed;
            if (tick < b.Seat.State.Gun.ReloadEnd) flags |= Seen.Reloading;
            flags |= (Seen)((int)m.Mode << 16 | ((m.Mode == MotorMode.Beast ? (int)m.AnchorB.X : (int)b.Seat.State.Twist.Pose) & 7) << PoseAt | Math.Clamp(m.JumpsUsed, 0, 7) << JumpsAt);
            if (a.Main.Busy) (s[Main], s[MainStart]) = (a.Main.Ability, a.Main.Start & 4095);
            if (a.Off.Busy) (s[Off], s[OffStart]) = (a.Off.Ability, a.Off.Start & 4095);
            if (b.Seat.State.MoveSkill != 0 && tick - b.Seat.State.MoveTick < MoveShown) (s[Move], s[MoveStart]) = (b.Seat.State.MoveSkill, b.Seat.State.MoveTick & 4095);
            s[Rounds] = rounds & 255;
            ref var l = ref b.Seat.Kit.Loadout;
            s[Weapons] = (int)l.WeaponFor(a.DrawnSet, Hand.Main) | (int)l.WeaponFor(a.DrawnSet, Hand.Off) << 8;
        }
        s[Flags] = (int)flags;
    }

    public static void Write(ref BitWriter w, ReadOnlySpan<int> s, ReadOnlySpan<int> b)
    {
        bool moved = s[X] != b[X] || s[Y] != b[Y] || s[Z] != b[Z], turned = s[Yaw] != b[Yaw] || s[Pitch] != b[Pitch] || s[Facing] != b[Facing];
        w.B(moved);
        if (moved) { w.Diff(s[X] - b[X]); w.Diff(s[Y] - b[Y]); w.Diff(s[Z] - b[Z]); }
        w.B(turned);
        if (turned) { w.Diff(Short(s[Yaw] - b[Yaw])); w.Diff(s[Pitch] - b[Pitch]); w.Diff(Short(s[Facing] - b[Facing])); }
        uint news = News(s, b), often = news & (1u << MostHealth) - (1u << Flags) & ~(1u << Facing), seldom = news >> MostHealth;
        w.B(often != 0);
        // a bit for each but the facing, and behind a 1 the difference
        if (often != 0)
        {
            Others(ref w, s, b, Flags, Facing, often);
            Others(ref w, s, b, Facing + 1, MostHealth, often);
        }
        w.B(seldom != 0);
        if (seldom != 0) Others(ref w, s, b, MostHealth, Words, news);
    }

    /// <summary>A bit for each number that differs.</summary>
    static uint News(ReadOnlySpan<int> s, ReadOnlySpan<int> b)
    {
        uint same = 0;
        int i = 0;
        for (; i + 8 <= Words; i += 8) same |= Vector256.ExtractMostSignificantBits(Vector256.Equals(Vector256.Create(s[i..]), Vector256.Create(b[i..]))) << i;
        for (; i < Words; i++) if (s[i] == b[i]) same |= 1u << i;
        return ~same & (1u << Words) - 1;
    }

    /// <summary>In a pack, instead of a skill: fired a round.</summary>
    public const int ActIsRound = 1023;

    /// <summary>Only what somebody looks like: kind, party, weapons, dress.</summary>
    public static void WriteLooks(ref BitWriter w, ReadOnlySpan<int> s) { for (int i = MostHealth; i < Words; i++) w.Diff(s[i]); }
    public static void ReadLooks(ref BitReader r, Span<int> s) { for (int i = MostHealth; i < Words; i++) s[i] = r.Diff(); }

    /// <summary>The short way round, in 1024ths of a turn.</summary>
    static int Short(int turn) => (turn + 512 & 1023) - 512;

    static void Others(ref BitWriter w, ReadOnlySpan<int> s, ReadOnlySpan<int> b, int from, int to, uint news)
    {
        for (news = news >> from & (1u << to - from) - 1; news != 0; )
        {
            // the zeros up to the next one, and its 1
            int same = BitOperations.TrailingZeroCount(news);
            w.U(1u << same, same + 1);
            from += same;
            w.Diff(s[from] - b[from]);
            from++;
            news >>= same + 1;
        }
        w.U(0, to - from);
    }

    public static void Read(ref BitReader r, Span<int> s, ReadOnlySpan<int> b)
    {
        b.CopyTo(s);
        if (r.B()) { s[X] += r.Diff(); s[Y] += r.Diff(); s[Z] += r.Diff(); }
        if (r.B()) { s[Yaw] = s[Yaw] + r.Diff() & 1023; s[Pitch] += r.Diff(); s[Facing] = s[Facing] + r.Diff() & 1023; }
        if (r.B()) for (int i = Flags; i < MostHealth; i++) if (i != Facing && r.B()) s[i] += r.Diff();
        if (r.B()) for (int i = MostHealth; i < Words; i++) if (r.B()) s[i] += r.Diff();
    }
}

/// <summary>What the game says about somebody's looks. The server passes it on without knowing what it means.</summary>
public struct Worn
{
    [System.Runtime.CompilerServices.InlineArray(4)] public struct Four { int _; }
    /// <summary>Kind of a creature; of a player their race and sex (<see cref="Person"/>).</summary>
    public ushort Kind;
    public static ushort Person(byte race, bool woman) => (ushort)(race | (woman ? 256 : 0));
    /// <summary>Gear, colours: four numbers of the game's own.</summary>
    public Four Dress;
    /// <summary>A player's own proportions, hair and the like, as <c>Figure.Pack</c> has them: told once, and again only when they change.</summary>
    public Four Shape;
    /// <summary>Creatures: what they are doing (0 = nothing) and since when.</summary>
    public ushort Act;
    public int ActStart;
    /// <summary>Creatures: four numbers of the game's own that change often. Small steps cost least.</summary>
    public Four More;
    /// <summary>Creatures: how it stands. Dead, open and down come by themselves.</summary>
    public Seen Flags;
}

[Flags]
public enum Seen
{
    Grounded = 1, Sprinting = 2, OnWall = 4, Aiming = 8, Shooter = 16, Dashing = 32, Sliding = 64, Stealthed = 128, Reloading = 256, Dead = 512,
    /// <summary>Every hit on them counts as a weak spot hit.</summary>
    WideOpen = 1024,
    /// <summary>Down, and dead soon unless something happens.</summary>
    Down = 2048,
    /// <summary>Up in the air by wings, not by a jump: shown from much farther.</summary>
    Flying = 4096,
    /// <summary>About to strike.</summary>
    WindingUp = 8192,
    /// <summary>Somebody's skill hit it: a bullet from anybody else sets it off.</summary>
    Primed = 16384,
}

/// <summary>Somebody else, at the moment that is being shown.</summary>
public struct Other
{
    public int Id;
    public Side Side;
    /// <summary>See <see cref="Worn.Kind"/>.</summary>
    public ushort Kind;
    /// <summary>Of a player: which race, 0 when it was not said.</summary>
    public readonly byte Race => Player ? (byte)Kind : (byte)0;
    public readonly bool Woman => Player && Kind >> 8 != 0;
    /// <summary>Somebody plays it: no creature, nothing summoned.</summary>
    public bool Player;
    public int Party;
    public Vector3 Feet;
    /// <summary>Where they look and where the body points, in degrees.</summary>
    public float Yaw, Pitch, Facing;
    /// <summary>Metres a second, from the way they went.</summary>
    public Vector3 Velocity;
    public Seen Flags;
    public MotorMode Mode;
    public TwistPose Pose;
    /// <summary>Jumps used since they left the ground.</summary>
    public byte Jumps;
    public int Health, MaxHealth;
    /// <summary>What each hand and the legs are doing, and the tick it began. 0 = nothing.</summary>
    public ushort Main, Off, Move;
    public int MainStart, OffStart, MoveStart;
    /// <summary>Counts the rounds they fired, up to 255 and round again.</summary>
    public byte Rounds;
    public WeaponKind Weapon, OffWeapon;
    public Worn.Four Dress;
    /// <summary>See <see cref="Worn.Shape"/>; players only.</summary>
    public Worn.Four Shape;
    /// <summary>See <see cref="Worn.More"/>; creatures only.</summary>
    public Worn.Four More;
    /// <summary>One of a crowd: place, way and what they do are nearly right, health is not told.</summary>
    public bool Coarse;
    /// <summary>1 = all there; less while somebody fades out in one place and in again in another.</summary>
    public float Visible;
    public readonly bool Is(Seen flag) => (Flags & flag) != 0;
}
