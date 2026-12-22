using Sapien.Mobs;
using Sapien.Zone;

namespace Sapien.Dungeon
{
    /// <summary>How a creature goes about killing somebody.</summary>
    public enum FoeStyle : byte
    {
        /// <summary>Shoots from cover, changes places, circles round while others keep the enemy busy.</summary>
        Gunman,
        /// <summary>Closes in, round the side when somebody else has the enemy's eye.</summary>
        Brawler,
        /// <summary>Lies still until something comes near or makes a noise, then runs at it.</summary>
        Sleeper,
        /// <summary>Follows out of sight, strikes from behind, is gone again.</summary>
        Stalker,
        /// <summary>Blind. Goes for what it hears.</summary>
        Listener,
    }

    public enum Faction : byte { Smugglers, Dead, Warden }

    /// <summary>Senses, nerve and pace of one kind of creature. Distances in metres, times in seconds.</summary>
    public sealed class FoeTraits
    {
        public MobKind Kind;
        public FoeStyle Style;
        public Faction Faction;
        public bool Talks;

        /// <summary>How far it can make somebody out in good light, and half the angle it takes in while calm.</summary>
        public float Sight = 40f, HalfAngle = 62f;
        /// <summary>Time to be sure of what it sees: right in front, and at the end of its sight.</summary>
        public float NoticeNear = 0.25f, NoticeFar = 2.4f;
        /// <summary>1 = as well as a person.</summary>
        public float Hearing = 1f;
        /// <summary>Notices anybody this close without looking.</summary>
        public float Feels = 1.6f;

        public float Walk = 1.5f, Wary = 2.4f, Run = 5f;
        /// <summary>Takes the wide ways only.</summary>
        public bool Wide;
        public WayRules Ways = WayRules.Any;

        /// <summary>Distance it likes to shoot from.</summary>
        public float BestRange = 14f;
        /// <summary>Withdraws below this share of its health, so many times, and binds its wounds for this share.</summary>
        public float WithdrawAt;
        public int Bandages;
        /// <summary>Shots between two reloads (0 = never runs out), and how long one takes.</summary>
        public int Magazine;
        public float ReloadSeconds = 2.4f;
        /// <summary>One in so many carries a fire flask, for people who won't come out (0 = none).</summary>
        public int FlaskOneIn;
        /// <summary>How much near misses trouble it: 0 not at all.</summary>
        public float Fears;
        public float Heals = 0.4f;
        /// <summary>0..1: comes when others call, does not run when left alone.</summary>
        public float Nerve = 0.6f;
        /// <summary>How long it keeps looking for somebody it lost.</summary>
        public float SearchSeconds = 35f;

        // ---- for the mob definition
        public int Health = 60;
        public bool Elite;
        public MobProfile Profile;
        /// <summary>Shares of health at which it changes how it fights (<see cref="Foe.Stage"/>), highest first; and what it does from then on (the same attacks at the same places, null = as before).</summary>
        public float[] Turns = System.Array.Empty<float>();
        public MobProfile[] Later = System.Array.Empty<MobProfile>();
        /// <summary>Extra health for every player beyond the first who fights it, as a share.</summary>
        public float PerPlayer;
        /// <summary>Damage, hit width (degrees or metres) and bolt speed per attack, beside <see cref="Profile"/>.</summary>
        public (string name, int damage, float width, float speed)[] Hits;
        /// <summary>Metres a blow reaches when that is less than where it is begun (0 = the attack's range).</summary>
        public float[] Reach;
        /// <summary>Metres a second somebody is thrown back by a blow (null or 0 = they keep their feet).</summary>
        public float[] Throws;

        /// <summary>Damage of an attack for runners to somebody who has stopped running by the time it lands.</summary>
        public int Spared = 30;

        /// <summary>
        /// Damage of a leap to somebody not right under it, and of a charge to somebody who was not running from it (0 = everybody takes the same).
        /// So whoever sees it coming and gets half out of the way lives.
        /// </summary>
        public int Grazes;

        /// <summary>Place of the attack for runners in <see cref="Hits"/>, for those who have one.</summary>
        public const int Punish = 1;
        /// <summary>An attack that is only for somebody running, and kills them outright unless they can take it.</summary>
        public bool Punishes(int attack) => attack < Profile.Attacks.Length && (Profile.Attacks[attack].LeastSpeed > 0f || Profile.Attacks[attack].LeastClosing > 0f);
        public float ReachOf(int attack) => Reach != null && attack < Reach.Length && Reach[attack] > 0f ? Reach[attack] : Profile.Attacks[attack].Range;
    }

    /// <summary>
    /// Who lives in the undercroft. Three trades of smuggler who use the old works as a warehouse; what is left of
    /// the people buried there; and the one thing both sides keep away from.
    /// </summary>
    public static class FoeCast
    {
        const float Hz = 60f;

        /// <summary>
        /// What a quick run through the place risks. Everybody has 100 health inside and the best kit adds a quarter, so
        /// this kills whoever comes in without good armour (blue helm and armour just survive it, borrowed kit does not)
        /// and nobody else at full health. Each of these blows is called out and takes its time. A turn, a wall or a dash
        /// aside makes it miss, and whoever stops running takes an ordinary hit. A jog does not draw them.
        /// </summary>
        public const int OneHit = 110;
        /// <summary>Faster than a jog, slower than a sprint (m/s).</summary>
        public const float Running = 7.5f;

        static MobAttackSpec A(AttackShape shape, float range, float windup, float recover, float cooldown, float min = 0f, int hits = 1, float every = 0.25f, float running = 0f, float closing = 0f) => new MobAttackSpec
        {
            Shape = shape, Range = range, MinRange = min, WindupTicks = (int)(windup * Hz), RecoverTicks = (int)(recover * Hz), CooldownTicks = (int)(cooldown * Hz),
            Hits = hits, HitIntervalTicks = (int)(every * Hz), HealthBelow = 1f, LeastSpeed = running, LeastClosing = closing,
        };

        static MobProfile P(params MobAttackSpec[] attacks) => new MobProfile { Minded = true, Wanders = false, RespawnTicks = int.MaxValue / 2, CorpseTicks = 60 * 60, Attacks = attacks };

        public static readonly FoeTraits Hand = new FoeTraits
        {
            Kind = MobKind.SmugglerHand, Style = FoeStyle.Gunman, Faction = Faction.Smugglers, Talks = true,
            Health = 60, WithdrawAt = 0.35f, Bandages = 1, Nerve = 0.55f, Magazine = 6, ReloadSeconds = 2.4f, FlaskOneIn = 3, Fears = 1f,
            Profile = P(A(AttackShape.Melee, 1.9f, 0.35f, 0.5f, 1.2f), A(AttackShape.Bolt, 28f, 0.5f, 0.35f, 0.9f)),
            Hits = new[] { ("Knife", 12, 60f, 0f), ("Pistol", 13, 0.12f, 70f) },
        };

        public static readonly FoeTraits Lookout = new FoeTraits
        {
            Kind = MobKind.SmugglerLookout, Style = FoeStyle.Gunman, Faction = Faction.Smugglers, Talks = true,
            Sight = 58f, HalfAngle = 50f, NoticeFar = 2f, BestRange = 30f, Health = 45, WithdrawAt = 0.4f, Bandages = 1, Nerve = 0.4f, Magazine = 4, ReloadSeconds = 3.2f, Fears = 1.2f,
            Profile = P(A(AttackShape.Melee, 1.9f, 0.35f, 0.6f, 1.4f), A(AttackShape.Bolt, 55f, 1.5f, 0.9f, 8f, 14f, running: Running), A(AttackShape.Bolt, 55f, 1.1f, 0.7f, 2.6f)),
            Hits = new[] { ("Knife", 10, 60f, 0f), ("Shot at a runner", OneHit, 0.15f, 70f), ("Long rifle", 30, 0.12f, 95f) },
        };

        /// <summary>
        /// The bruiser's big one, which comes before all else when it may: the maul goes far back and stays there. More than a second to
        /// step aside, to back off, or to stop it (weak spot, Rhythm, a skill that holds): then it reels, and that is the opening.
        /// </summary>
        static MobAttackSpec Long() { var a = A(AttackShape.Cone, 3f, 1.2f, 1.1f, 8f); a.First = true; return a; }

        public static readonly FoeTraits Bruiser = new FoeTraits
        {
            Kind = MobKind.SmugglerBruiser, Style = FoeStyle.Brawler, Faction = Faction.Smugglers, Talks = true,
            Run = 5.8f, Health = 110, Nerve = 0.9f, Fears = 0.35f,
            Profile = P(A(AttackShape.Cone, 2.4f, 0.45f, 0.6f, 1.1f), A(AttackShape.Cone, 9f, 0.7f, 0.9f, 5f, 4.5f, closing: Running), A(AttackShape.Charge, 8f, 0.8f, 0.9f, 7f, 4f), Long()),
            Reach = new[] { 0f, 2.6f, 0f, 3.3f }, Throws = new[] { 0f, 0f, 0f, 6f },
            Hits = new[] { ("Maul", 20, 65f, 0f), ("Stands in the way", OneHit, 60f, 0f), ("Shoulder rush", 24, 0.9f, 0f), ("Long blow", 45, 45f, 0f) },
        };

        public static readonly FoeTraits Bonewalker = new FoeTraits
        {
            Kind = MobKind.Bonewalker, Style = FoeStyle.Sleeper, Faction = Faction.Dead,
            Sight = 18f, HalfAngle = 90f, NoticeFar = 1f, Hearing = 1.2f, Walk = 1.2f, Wary = 2f, Run = 5.4f, Health = 40, Nerve = 1f, SearchSeconds = 14f,
            Profile = P(A(AttackShape.Melee, 1.9f, 0.4f, 0.45f, 0.9f, 0f, 2, 0.28f)),
            Hits = new[] { ("Rusted sword", 14, 65f, 0f) },
        };

        public static readonly FoeTraits Drowned = new FoeTraits
        {
            Kind = MobKind.Drowned, Style = FoeStyle.Sleeper, Faction = Faction.Dead,
            Sight = 14f, HalfAngle = 110f, NoticeFar = 1.2f, Hearing = 1.3f, Walk = 1.4f, Wary = 2.6f, Run = 5.6f, Health = 80, Nerve = 1f, SearchSeconds = 18f,
            Ways = new WayRules { Water = 1f, Dry = -1f, FlatOnly = true },
            Profile = P(A(AttackShape.Leap, 7f, 0.65f, 0.8f, 6f, 3f), A(AttackShape.Melee, 2f, 0.5f, 0.5f, 1.2f)),
            Hits = new[] { ("Lunge from the water", 18, 1.6f, 0f), ("Grasp", 15, 65f, 0f) },
        };

        public static readonly FoeTraits Mourner = new FoeTraits
        {
            Kind = MobKind.Mourner, Style = FoeStyle.Stalker, Faction = Faction.Dead,
            Sight = 45f, HalfAngle = 95f, NoticeFar = 1.4f, Hearing = 1.6f, Walk = 1.6f, Wary = 3.6f, Run = 6.6f, Health = 75, Nerve = 1f, SearchSeconds = 60f,
            Profile = P(A(AttackShape.Melee, 2f, 0.32f, 0.35f, 0.8f)),
            Hits = new[] { ("Burial knife", 45, 60f, 0f) },
        };

        /// <summary>The Warden rings its bell: how far the blow of it reaches, over open ground only, and how far off the dead are woken (metres).</summary>
        public const float TollReaches = 12f, TollWakes = 45f;
        /// <summary>For so long after a toll it hears nothing but its own bell: the time to get away, or to get behind it.</summary>
        public const float TollDeafens = 4.5f;
        /// <summary>It reels for so long when a stage ends.</summary>
        public const float Reels = 2f;

        static MobAttackSpec Toll(float cooldown) { var a = A(AttackShape.Summon, 60f, 2.4f, 1.6f, cooldown); a.HealthBelow = 0.67f; a.First = true; return a; }

        // Three stages, told apart by how it stands (FoePosture): it walks upright and listens; bent under the bell it rings it, and
        // the dead come; at last it runs, swings three times instead of twice and leaps again and again. No wind-up gets shorter than one can answer.
        public static readonly FoeTraits Warden = new FoeTraits
        {
            Kind = MobKind.BellWarden, Style = FoeStyle.Listener, Faction = Faction.Warden,
            Sight = 0f, Hearing = 1.7f, Feels = 3.2f, Walk = 1.9f, Wary = 3f, Run = 5.6f, Wide = true, Health = 2000, PerPlayer = 0.7f, Grazes = 40, Elite = true, Nerve = 1f, SearchSeconds = 16f,
            Ways = new WayRules { Water = 1f, Dry = 1f, FlatOnly = true },
            Turns = new[] { 0.67f, 0.34f },
            Profile = P(A(AttackShape.Charge, 13f, 1.1f, 1.2f, 9f, 6f), A(AttackShape.Leap, 6.5f, 1.2f, 1.1f, 7f, 2f), A(AttackShape.Cone, 3.6f, 0.8f, 0.8f, 1.6f, 0f, 2, 0.5f), Toll(26f)),
            Later = new[]
            {
                P(A(AttackShape.Charge, 13f, 1.1f, 1.2f, 8f, 6f), A(AttackShape.Leap, 6.5f, 1.2f, 1.1f, 6f, 2f), A(AttackShape.Cone, 3.6f, 0.8f, 0.8f, 1.6f, 0f, 2, 0.5f), Toll(26f)),
                P(A(AttackShape.Charge, 16f, 1f, 1f, 5.5f, 6f), A(AttackShape.Leap, 8f, 1f, 0.8f, 3.2f, 2f), A(AttackShape.Cone, 3.6f, 0.8f, 1.3f, 1.4f, 0f, 3, 0.5f), Toll(34f)),
            },
            Hits = new[] { ("Runs it down", OneHit, 1.4f, 0f), ("Bell drop", OneHit, 3.4f, 0f), ("Chain", 32, 80f, 0f), ("Toll", 45, 0f, 0f) },
        };

        /// <summary>What players call it.</summary>
        public static string Title(MobKind kind) => kind switch
        {
            MobKind.SmugglerHand => "Smuggler", MobKind.SmugglerLookout => "Lookout", MobKind.SmugglerBruiser => "Bruiser", MobKind.Bonewalker => "Bone walker",
            MobKind.Drowned => "Drowned", MobKind.Mourner => "Mourner", MobKind.BellWarden => "Bell Warden", _ => "Creature",
        };

        public static readonly FoeTraits[] All = { Hand, Lookout, Bruiser, Bonewalker, Drowned, Mourner, Warden };

        public static FoeTraits Of(MobKind kind)
        {
            foreach (var t in All) if (t.Kind == kind) return t;
            return null;
        }
    }
}
