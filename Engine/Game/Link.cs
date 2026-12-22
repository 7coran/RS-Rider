using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>Somebody else at one tick, as much as anybody near may see.</summary>
struct BodyNews
{
    /// <summary>Its number in the fight; also what an input names as target.</summary>
    public int Id;
    public Side Side;
    /// <summary>Players: their race (<see cref="Sapien.Sound.PlayRace"/>), 0 when it was not said.</summary>
    public byte Race;
    public bool Woman;
    /// <summary>Players: the armour and looks they wear, their level.</summary>
    public Sapien.Online.Outfit Wears;
    public int Party;
    /// <summary>People: race, sex and proportions.</summary>
    public Figure Figure;
    public Vector3 Feet, Velocity;
    public float Yaw;
    public int Health, MaxHealth;
    /// <summary>Creatures: their home level (<see cref="LootFight.Shown"/>).</summary>
    public int Level;
    /// <summary>Where it looks, below 0 up.</summary>
    public float Pitch;
    public bool Grounded, OnWall, Sliding, Dashing, Aiming, Reloading;
    public MotorMode Mode;
    /// <summary>Every hit counts as a weak spot hit; down and dead soon; about to strike; waiting for a friend's bullet (Rules/Twists).</summary>
    public bool WideOpen, Down, WindingUp, Primed;
    /// <summary>A raider of an open event (None for everybody else), gathering itself for a leap, or in it.</summary>
    public Sapien.Events.RaiderLook Raider;
    public bool Coils, Flies;
    public TwistPose Pose;
    public byte Jumps;
    /// <summary>A person, or what a summoner called up.</summary>
    public BodyKind Kind;
    /// <summary>Creatures of a dungeon: all there is to know of one, its place in the world's coordinates. Id 0: not one of them.</summary>
    public FoeState Foe;
    /// <summary>Counts the rounds it fired.</summary>
    public byte Rounds;
    public WeaponKind Weapon, OffWeapon;
    /// <summary>What each hand and the legs are doing, 0 for nothing, and the tick it began.</summary>
    public ushort Main, Off, Move;
    public int MainStart, OffStart, MoveStart;
    /// <summary>The way out of the wall it runs on; whoever draws it looks for that wall.</summary>
    public Vector3 Wall;
    public readonly bool Dead => Health <= 0;
}

/// <summary>What the server says of this player at one tick: the truth its own guess is held against.</summary>
struct OwnNews
{
    public int Tick;
    public PlayerState State;
    public PlayerKit Kit;
    /// <summary>As in <see cref="BodyNews"/>.</summary>
    public byte Race;
    public bool Woman;
    public int Health, MaxHealth;
    /// <summary>Health that can still be won back, until LostEnd; down, and dead at DownEnd (0 = standing).</summary>
    public float Lost;
    public int LostEnd, DownEnd;
}

enum NoteKind : byte { ShotLeft, ShotEnded, Round, Hurt, Healed, Channelled, Placed, Noise,
    /// <summary>A fight that frightens the city's people round it: At, and Amount metres.</summary>
    Alarm, Twisted,
    /// <summary>A dungeon's creature did something: <see cref="Note.Foe"/>, and By its body.</summary>
    Foe }

/// <summary>Something that happened. Which fields count is said by its kind.</summary>
struct Note
{
    public NoteKind Kind;
    public int Tick, By, Who, Number, Amount;
    public ShotLaunch Shot;
    public ShotEnd How;
    public Vector3 At, Way;
    public HitMarks Marks;
    /// <summary>Twisted: what a switchable rule did for By.</summary>
    public FightMarks Twists;
    /// <summary>Hurt: damage over time, not a blow.</summary>
    public bool Periodic;
    /// <summary>Placed: a copy of the thing in slot <see cref="Number"/>.</summary>
    public PlacedKind Thing; public Vector3 B; public int Start, End;
    public ushort Skill;
    public FoeEvent Foe;
}

/// <summary>
/// The line to a server, whatever is on the other end: a host in this program or one far away. The game runs ahead on its own guess
/// (<see cref="OwnPlayer"/>), sends one input for every tick, and draws everybody else at <see cref="Shown"/>.
/// </summary>
interface ILink : IDisposable
{
    /// <summary>This player's number, 0 until let in.</summary>
    int Me { get; }
    /// <summary>This player's own body: race, sex and proportions.</summary>
    Figure Figure { get; }
    /// <summary>The tick this player's next input should be for when it starts or has lost step.</summary>
    int StartTick { get; }
    /// <summary>A new picture begins: called before anything else is asked.</summary>
    void Frame() { }
    /// <summary>How much faster or slower than sixty a second to tick right now, so that input is at the server just in time.</summary>
    double Pace => 1;
    void Send(int tick, in PlayerInput input);
    /// <summary>Takes in what has arrived. Call after every tick that was sent, and once a frame.</summary>
    void Poll();
    /// <summary>The newest word on this player, once each.</summary>
    bool Own(out OwnNews news);
    /// <summary>The newest word on what this player owns, once each. Comes only when something changed.</summary>
    bool Owned(ref Goods goods) => false;
    /// <summary>True once after this player was sent on to another server: they stand anew, in another count of ticks, by this news.</summary>
    bool Anew(out OwnNews news) { news = default; return false; }
    /// <summary>What to tell a player whose server does not answer any more; null = all is well.</summary>
    string? Trouble => null;
    /// <summary>The newest word on this player's raid kit and run, and on the dungeon they are in or in front of. Comes only when something changed.</summary>
    bool Raided(ref RaidGoods goods, ref RaidScene scene) => false;
    /// <summary>The newest word on a trade this player is in or was asked for. Comes only when something changed.</summary>
    bool Traded(ref TradeNews news) => false;
    /// <summary>The newest word on this account's bank. Comes from when they first are near one, and only when something changed.</summary>
    bool Banked(ref BankNews news) => false;
    /// <summary>The newest word on the auction hall's page and the mailbox. Comes only when something changed.</summary>
    bool Marketed(ref Market.MarketNews news) => false;
    /// <summary>What this player's tracking skills and their party's have found. Comes only when something changed.</summary>
    bool Sensed(ref Senses.SenseSlots news) => false;
    /// <summary>The newest word on races and events, once each. Comes only when something changed.</summary>
    bool Heard(ref Doings doings) => false;
    /// <summary>A letter to the server (<see cref="Sapien.Social"/>). False when it can't be taken now.</summary>
    bool Write(ReadOnlySpan<byte> letter) => false;
    /// <summary>The next letter to this player, in order, once each.</summary>
    bool Read([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out byte[]? letter) { letter = null; return false; }
    /// <summary>What happened, in order, once each.</summary>
    bool Next(out Note note);
    /// <summary>Who is in this player's way at the moment an input was given.</summary>
    void Beside(in PlayerInput input, System.Numerics.Vector3 at, ref Bystanders near);
    /// <summary>The moment at which others are drawn now: a tick and how far from the one before. Inputs carry it, so that hits count where they were seen.</summary>
    double Shown(double ownTick);
    /// <summary>Everybody else at that moment.</summary>
    void See(double shown, List<BodyNews> into);
}
