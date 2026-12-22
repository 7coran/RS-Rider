using System;
using Sapien.Abilities;

// Pure C#: nothing under Combat/Core may reference UnityEngine (Tests/CombatCore runs it without Unity).
namespace Sapien.Combat
{
    /// <summary>What a gun does with its trigger, magazine and sights. All times in ticks (60 a second).</summary>
    public sealed class GunSpec
    {
        /// <summary>One press, one shot. (In the MMO style every gun fires while the button is held.)</summary>
        public bool Single;
        /// <summary>Ticks from one shot to the next.</summary>
        public int ShotTicks;
        public int Magazine;
        /// <summary>Whole reload, and when the rounds are in: swapping weapons after that keeps them.</summary>
        public int ReloadTicks, LoadedTicks;
        /// <summary>Reloading an empty gun also works the slide or bolt.</summary>
        public int EmptyReloadTicks, EmptyLoadedTicks;
        /// <summary>Ticks from the hip to the sights.</summary>
        public int AimTicks;
        /// <summary>Share of the weapon's damage in the catalog that one round does.</summary>
        public float DamageShare;
        /// <summary>Degrees off the crosshair a hip shot can go, what each shot in a row adds, and the most.</summary>
        public float Spread, SpreadGrowth, SpreadMax;
        /// <summary>Degrees one shot pushes the view up, and at most sideways.</summary>
        public float KickUp, KickSide;
        /// <summary>The weight of a shot in the picture alone: degrees the view tips to a side and widens. Neither moves the aim.</summary>
        public float Tip, Widen;

        /// <summary>
        /// Its slugs stay in whoever they hit until the bolt goes home (<see cref="LoadedTicks"/>), and then all go off at once: the first
        /// for this share of the weapon's damage, each further one for <see cref="TollGrowth"/> of that more than the one before. 0 = ordinary rounds.
        /// </summary>
        public float Toll, TollGrowth;
        /// <summary>Damage share of so many slugs going off in one body; a slug in a weak spot counts for <paramref name="weak"/> more.</summary>
        public float TollShare(int slugs, int weak = 0) => slugs <= 0 ? 0f : Toll * (slugs + TollGrowth * slugs * (slugs - 1) / 2f) * (1f + WeakToll * weak / slugs);
        /// <summary>A whole magazine in one body stops what it is doing, however big it is.</summary>
        public bool TollBreaks(int slugs) => slugs >= Magazine;
        const float WeakToll = 0.35f;
        /// <summary>Slugs work themselves out after so many ticks.</summary>
        public const int SlugTicks = 900;

        /// <summary>Damage share a second, reloads included, when every round hits.</summary>
        public float SustainedShare => Magazine * DamageShare * 60f / ((Magazine - 1) * ShotTicks + ReloadTicks);
    }

    /// <summary>What a gunner carries from tick to tick. Predicted and replicated as one field.</summary>
    public struct GunState
    {
        public int NextShot, LastShot, PressTick;
        /// <summary>Reload in progress until this tick (0 = none), and the tick its rounds count from.</summary>
        public int ReloadEnd, LoadedTick;
        /// <summary>Rounds gone from the magazine of each weapon set: 0 is full, so a new gun is a full one.</summary>
        public byte Used0, Used1;
        /// <summary>0 at the hip, <see cref="GunSpec.AimTicks"/> at the sights.</summary>
        public byte Aim;
        /// <summary>Shots in a row; a pause takes them off again.</summary>
        public byte Run;
        public byte Set;
        public bool EmptyReload;
        /// <summary>Active Reload, this time: 0 not tried, 1 caught the moment, 2 missed it.</summary>
        public byte Tried;
        /// <summary>Tick the last swap put the other weapon away.</summary>
        public int AwaySince;

        public int Used(int set) => set == 0 ? Used0 : Used1;
        public void SetUsed(int set, int used) { if (set == 0) Used0 = (byte)used; else Used1 = (byte)used; }
        public bool Reloading(int tick) => tick < ReloadEnd;
    }

    /// <summary>One tick of input for a gun.</summary>
    public struct GunInput
    {
        public bool Held, Pressed, Reload, Aim, Shooter;
        /// <summary>Attack speed: 1 is normal.</summary>
        public float Haste;
        /// <summary>The hand that holds the gun is busy with a skill: no shot, no sights. A reload goes on.</summary>
        public bool Busy;
        /// <summary>Quick Hands: a gun that was put away loads itself in the time a reload takes.</summary>
        public bool LoadsAway;
        /// <summary>Active Reload: the reload key was pressed again on this tick.</summary>
        public bool Catch;
    }

    /// <summary>
    /// The guns. Crisp above all: the trigger answers on the tick it is pressed, a press a moment too early is
    /// kept for the next shot, nothing delays a shot after sprinting, and shots from the sights go exactly to
    /// the crosshair. Over a whole magazine a gun does about what the bow's basic attack does.
    /// </summary>
    public static class GunRules
    {
        /// <summary>A press up to this many ticks early still counts.</summary>
        public const int PressBufferTicks = 5;
        /// <summary>One shot in a row is forgotten each time this many ticks pass without one.</summary>
        public const int CoolTicks = 5;
        /// <summary>Hip spread in the MMO style, where nobody looks through sights.</summary>
        public const float ThirdPersonSpread = 0.35f;
        /// <summary>A gunner can chip at a breakable wind-up this often, however fast the gun fires.</summary>
        public const int BreakTicks = 22;
        /// <summary>Active Reload: the stretch of a reload in which a second press ends it, what a miss adds, and how long
        /// a press at its beginning is only somebody hitting the key twice.</summary>
        public const float SweetFrom = 0.42f, SweetTo = 0.58f, MissCosts = 0.3f;
        public const int CatchAfterTicks = 12;
        const int Never = int.MinValue / 2;

        static readonly GunSpec Rifle = new GunSpec
        {
            ShotTicks = 5, Magazine = 30, ReloadTicks = 122, LoadedTicks = 84, EmptyReloadTicks = 152, EmptyLoadedTicks = 84,
            AimTicks = 13, DamageShare = 0.395f, Spread = 2f, SpreadGrowth = 0.25f, SpreadMax = 4.5f, KickUp = 0.42f, KickSide = 0.26f, Tip = 0.55f, Widen = 0.85f,
        };
        static readonly GunSpec Pistol = new GunSpec
        {
            Single = true, ShotTicks = 8, Magazine = 12, ReloadTicks = 82, LoadedTicks = 54, EmptyReloadTicks = 100, EmptyLoadedTicks = 54,
            AimTicks = 9, DamageShare = 0.95f, Spread = 1.4f, SpreadGrowth = 0.5f, SpreadMax = 3.5f, KickUp = 0.95f, KickSide = 0.3f, Tip = 0.80f, Widen = 1.10f,
        };

        static readonly GunSpec Bellringer = new GunSpec
        {
            Single = true, ShotTicks = 20, Magazine = 8, ReloadTicks = 126, LoadedTicks = 92, EmptyReloadTicks = 126, EmptyLoadedTicks = 92, Toll = 0.40f, TollGrowth = 0.38f,
            AimTicks = 16, DamageShare = 0.90f, Spread = 1.6f, SpreadGrowth = 0.4f, SpreadMax = 3f, KickUp = 1.7f, KickSide = 0.45f, Tip = 1.5f, Widen = 2.0f,
        };

        public static GunState Fresh => new GunState { NextShot = Never, LastShot = Never, PressTick = Never, AwaySince = Never };

        /// <summary>The gun in the hand, or null for anything else.</summary>
        public static GunSpec Spec(WeaponKind kind) => kind == WeaponKind.Rifle ? Rifle : kind == WeaponKind.Pistol ? Pistol : kind == WeaponKind.Bellringer ? Bellringer : null;

        /// <summary>Ticks the reload in progress takes in all, without what a missed catch added.</summary>
        public static int Length(in GunState s, GunSpec gun) => s.EmptyReload ? gun.EmptyReloadTicks : gun.ReloadTicks;

        /// <summary>Ticks into the reload in progress; -1 without one. After a miss the hands go back to do it over.</summary>
        public static double Into(in GunState s, GunSpec gun, double tick) =>
            s.ReloadEnd == 0 || tick >= s.ReloadEnd ? -1.0 : Math.Max(0.0, tick - (s.ReloadEnd - Length(in s, gun)));

        public static int Rounds(in GunState s, GunSpec gun, int set) => Math.Max(0, gun.Magazine - s.Used(set));

        /// <summary>Shots in a row that still count at this tick.</summary>
        public static int Run(in GunState s, GunSpec gun, int tick)
        {
            int rest = tick - s.LastShot - gun.ShotTicks;
            return rest <= 0 ? s.Run : Math.Max(0, s.Run - rest / CoolTicks);
        }

        /// <summary>Degrees a shot fired now can stray from the crosshair.</summary>
        public static float Spread(in GunState s, GunSpec gun, int tick, bool shooter)
        {
            float hip = Math.Min(gun.SpreadMax, gun.Spread + gun.SpreadGrowth * Run(in s, gun, tick));
            return hip * (1f - s.Aim / (float)gun.AimTicks) * (shooter ? 1f : ThirdPersonSpread);
        }

        /// <summary>One tick. True when a shot leaves the gun on it.</summary>
        public static bool Step(ref GunState s, GunSpec gun, int set, in GunInput input, int tick)
        {
            if (input.Pressed) s.PressTick = tick;
            if (s.Set != set)
            {
                // Another weapon comes up at once; a reload that had not got its rounds in is lost.
                if (input.LoadsAway && gun != null && tick - s.AwaySince >= gun.ReloadTicks) s.SetUsed(set, 0);
                s.AwaySince = tick;
                s.Set = (byte)set;
                s.ReloadEnd = 0;
                s.Aim = 0;
                s.Run = 0;
            }
            if (gun == null) return false;

            if (s.ReloadEnd != 0)
            {
                if (tick >= s.LoadedTick) s.SetUsed(set, 0);
                if (tick >= s.ReloadEnd) s.ReloadEnd = 0;
            }
            if (s.ReloadEnd != 0 && input.Catch && s.Tried == 0 && tick < s.LoadedTick)
            {
                int length = Length(in s, gun), into = tick - (s.ReloadEnd - length);
                if (into >= length * SweetFrom && into <= length * SweetTo) { s.SetUsed(set, 0); s.ReloadEnd = 0; s.Tried = 1; }
                else if (into >= CatchAfterTicks)
                {
                    int more = (int)(length * MissCosts);
                    s.ReloadEnd += more; s.LoadedTick += more; s.Tried = 2;
                }
            }
            bool reloading = s.ReloadEnd != 0;
            // The sights come down for a reload, and wait until it is over.
            if (input.Aim && !reloading && !input.Busy) { if (s.Aim < gun.AimTicks) s.Aim++; }
            else if (s.Aim > 0) s.Aim--;
            if (reloading) return false;

            int used = s.Used(set);
            bool ready = tick >= s.NextShot && !input.Busy;
            if (used >= gun.Magazine || (input.Reload && used > 0))
            {
                if (tick < s.NextShot) return false; // let the last shot finish
                s.EmptyReload = used >= gun.Magazine;
                s.Tried = 0;
                s.ReloadEnd = tick + (s.EmptyReload ? gun.EmptyReloadTicks : gun.ReloadTicks);
                s.LoadedTick = tick + (s.EmptyReload ? gun.EmptyLoadedTicks : gun.LoadedTicks);
                return false;
            }
            bool pressed = tick - s.PressTick <= PressBufferTicks;
            if (!ready || !(pressed || (input.Held && !(gun.Single && input.Shooter)))) return false;

            s.Run = (byte)Math.Min(60, Run(in s, gun, tick) + 1);
            s.LastShot = tick;
            s.NextShot = tick + Math.Max(2, (int)Math.Round(gun.ShotTicks / Math.Max(0.1f, input.Haste)));
            s.PressTick = Never;
            s.SetUsed(set, used + 1);
            return true;
        }

        /// <summary>A skill puts a fifth of a magazine back into the guns that are carried, but never into one that is being reloaded.</summary>
        public static void Feed(ref GunState s, in Abilities.AbilityLoadout l)
        {
            for (int set = 0; set < 2; set++)
                if ((Spec(l.MainWeapon(set)) ?? Spec(l.OffWeapon(set))) is { } gun && s.Used(set) is > 0 and var used && !(s.Set == set && s.ReloadEnd != 0))
                    s.SetUsed(set, Math.Max(0, used - gun.Magazine / FeedShare));
        }
        const int FeedShare = 5;

        /// <summary>Full at once (Combat Roll, Kill Confirm): a reload in progress is over.</summary>
        public static void Load(ref GunState s, int set)
        {
            s.SetUsed(set, 0);
            if (s.Set == set) s.ReloadEnd = 0;
        }

        /// <summary>
        /// Where in its spread a shot goes, as degrees up and right: the same on the server and on the owner's
        /// machine, because it comes from the tick alone. Call before counting the shot.
        /// </summary>
        public static void Stray(float spread, int tick, int shooterId, out float up, out float right)
        {
            uint h = Hash(tick, shooterId);
            double r = spread * Math.Sqrt((h & 0xFFFF) / 65535.0), a = (h >> 16) / 65536.0 * Math.PI * 2;
            up = (float)(Math.Sin(a) * r);
            right = (float)(Math.Cos(a) * r);
        }

        /// <summary>How the view jumps for a shot: up, and a little to one side that wanders rather than flickers.</summary>
        public static void Kick(GunSpec gun, int tick, int run, float aim, bool shooter, out float up, out float right)
        {
            uint h = Hash(tick, 77);
            float wander = MathF.Sin(run * 0.55f) * 0.7f + ((h & 0xFF) / 127.5f - 1f) * 0.5f;
            float share = (shooter ? 1f : 0.35f) * (0.75f + 0.25f * aim);
            up = gun.KickUp * (0.85f + ((h >> 8) & 0xFF) / 850f) * share;
            right = gun.KickSide * wander * share;
        }

        /// <summary>The weight that goes with a kick; the view tips away from the side it is pushed to.</summary>
        public static void Weight(GunSpec gun, int tick, int run, float aim, bool shooter, out float tip, out float widen)
        {
            float share = (shooter ? 1f : 0.25f) * (1f - 0.35f * aim);
            float wander = MathF.Sin(run * 0.55f + 0.9f) * 0.6f + ((Hash(tick, 131) & 0xFF) / 127.5f - 1f) * 0.6f;
            tip = -gun.Tip * wander * share;
            widen = gun.Widen * share;
        }

        static uint Hash(int a, int b)
        {
            uint h = unchecked((uint)a * 2654435761u ^ (uint)b * 40503u);
            h ^= h >> 15; h = unchecked(h * 2246822519u);
            h ^= h >> 13; h = unchecked(h * 3266489917u);
            return h ^ (h >> 16);
        }
    }

    /// <summary>
    /// The push a shot gives the view. It really moves the aim, jumps within a few frames and comes back by
    /// itself; holding the trigger adds up to a climb of up to twice one shot's kick. Degrees, with the
    /// camera's signs (negative pitch looks up). The owner's machine only: the input carries the result.
    /// </summary>
    public struct ViewKick
    {
        /// <summary>
        /// Two speeds (1/s), because one cannot be crisp: with a plain spring that comes back as gently as this the
        /// top is only reached after four frames. Here it is there after two, and half gone after seven.
        /// </summary>
        const float Back = 10f, Up = 70f;
        /// <summary>Speed that makes the top exactly 1: 1 / (max of (e^-Back t - e^-Up t) / (Up - Back)).</summary>
        const float Push = 96.8f;
        public float Pitch, Yaw;
        float _pitchSpeed, _yawSpeed;

        public void Add(float pitch, float yaw)
        {
            _pitchSpeed += pitch * Push;
            _yawSpeed += yaw * Push;
        }

        public void Step(float dt)
        {
            if (Pitch == 0f && Yaw == 0f && _pitchSpeed == 0f && _yawSpeed == 0f) return;
            float back = MathF.Exp(-Back * dt), up = MathF.Exp(-Up * dt);
            Settle(ref Pitch, ref _pitchSpeed, Back, Up, back, up);
            Settle(ref Yaw, ref _yawSpeed, Back, Up, back, up);
        }

        // An overdamped spring, solved exactly: the same at any frame rate.
        internal static void Settle(ref float x, ref float v, float slowRate, float quickRate, float back, float up)
        {
            float quick = -(v + slowRate * x) / (quickRate - slowRate) * up, slow = (v + quickRate * x) / (quickRate - slowRate) * back;
            x = slow + quick;
            v = -slowRate * slow - quickRate * quick;
            if (MathF.Abs(x) < 1e-4f && MathF.Abs(v) < 1e-3f) x = v = 0f;
        }
    }

    /// <summary>
    /// The heavy half of a shot, under the quick <see cref="ViewKick"/>: the picture tips and widens for a moment and
    /// takes three times as long to come back. Both turn about the crosshair, so what it is on never changes.
    /// </summary>
    public struct ViewWeight
    {
        const float Back = 6.5f, Up = 55f;
        const float Push = 73.2f; // makes the top exactly 1, as in ViewKick
        public float Tip, Widen;
        float _tipSpeed, _widenSpeed;

        public void Add(float tip, float widen) { _tipSpeed += tip * Push; _widenSpeed += widen * Push; }

        public void Step(float dt)
        {
            if (Tip == 0f && Widen == 0f && _tipSpeed == 0f && _widenSpeed == 0f) return;
            float back = MathF.Exp(-Back * dt), up = MathF.Exp(-Up * dt);
            ViewKick.Settle(ref Tip, ref _tipSpeed, Back, Up, back, up);
            ViewKick.Settle(ref Widen, ref _widenSpeed, Back, Up, back, up);
        }
    }
}
