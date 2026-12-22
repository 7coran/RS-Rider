using System;
using System.Collections.Generic;
using Sapien;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Mobs;
using Sapien.Net;
using Sapien.Player;
using Sapien.Progression;
using System.Numerics;


namespace NetLab
{
    // The game of the test: players, creatures, shooting, loot, on the rules in Engine/Rules.

    /// <summary>Everything a client predicts about itself.</summary>
    public struct Own { public Vector3 Pos; public MotorState M; public AbilityState A; }

    /// <summary>Paths for creatures: Recast (Nav.cs).</summary>
    public interface INetLabNav { int Path(Vector3 a, Vector3 b, Vector3[] corners); }

    /// <summary>The part of a player's tick that server and client run alike.</summary>
    public static class PlayerSim
    {
        public const float Dt = 1f / 60f;
        public static readonly SpecTable Specs = SpecTable.FromCatalog();
        public static readonly MotorSettings Motor = MotorSettings.Default;
        public static readonly ushort[] Bar = { SkillIds.Attack, SkillIds.PinningShot, SkillIds.RainOfArrows, SkillIds.RicochetArrow, SkillIds.VaultShot, SkillIds.Dash, SkillIds.DecoyCloak, SkillIds.DeflectingVolley };

        public static AbilityLoadout Loadout()
        {
            var l = AbilityLoadout.Empty;
            for (int i = 0; i < Bar.Length; i++) l.SetSlot(i, Bar[i]);
            l.SetWeapons(0, WeaponKind.Longbow, WeaponKind.Unarmed); l.SetWeapons(1, WeaponKind.Sword, WeaponKind.Dagger);
            l.Level = 60; l.Rules = LoadoutRules.ComputeRules(in l);
            return l;
        }

        public static Own Fresh(Vector3 at, in AbilityLoadout l)
        {
            var o = new Own { Pos = MotorSimulation.Quantize(at), M = MotorState.Initial };
            o.A.Mana = l.ManaMax;
            return o;
        }

        public const float FlySpeed = 60f, GlideSpeed = 28f, FlyPull = 45f, Ceiling = 260f;

        /// <summary>A stand-in for flying (the game has none yet): goes where it looks, up to 60 m/s, stops at walls.</summary>
        static void Fly(ref Own s, in PlayerInput input)
        {
            var look = Solid.Turned(input.Pitch, input.Yaw); var mv = input.Move;
            Vector3 want = (Vector3.Transform(Vector3.UnitZ, look) * mv.Y + Vector3.Transform(Vector3.UnitX, look) * mv.X) * ((input.Held & Buttons.Sprint) != 0 ? FlySpeed : GlideSpeed);
            Vector3 v = s.M.Velocity, d = want - v; float l = d.Length(), most = FlyPull * Dt; v = l > most ? v + d / l * most : want;
            var step = v * Dt; float len = step.Length();
            if (len > 1e-4f && Solid.Hit(s.Pos + Vector3.UnitY * .9f, step / len, out var h, len + 1.2f)) { v -= h.Normal * Vector3.Dot(v, h.Normal); v += h.Normal * 2f; step = Vector3.Zero; }
            var p = s.Pos + step; if (p.Y < .5f) { p.Y = .5f; v.Y = MathF.Max(0f, v.Y); } if (p.Y > Ceiling) { p.Y = Ceiling; v.Y = MathF.Min(0f, v.Y); }
            s.Pos = MotorSimulation.Quantize(p); s.M.Velocity = v; s.M.ViewYaw = input.Yaw; s.M.ViewPitch = input.Pitch; s.M.Grounded = false;
        }

        public static void Step(ref Own s, PlayerInput input, in AbilityLoadout l, bool dead, int tick, ref AbilityEvents ev, bool flies = false)
        {
            input.Sanitize(Motor.minPitch, Motor.maxPitch);
            if (dead) { input.MoveX = input.MoveY = 0; input.Jump = input.Dash = input.Fire = default; input.Held = 0; input.Hotbar = 0; }
            var ai = new AbilityInput { Held = input.Hotbar };
            if (!s.M.Grounded) ai.Conditions |= CasterConditions.Airborne;
            if (dead) ai.Conditions |= CasterConditions.Incapacitated;
            AbilitySimulation.Step(ref s.A, in l, in ai, tick, Specs, ref ev);
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                if (e.Type != AbilityEventType.Delivered) continue;
                if (e.AbilityId == SkillIds.Dash) s.M.DashRequestTick = tick;
                else if (e.AbilityId == SkillIds.VaultShot) { s.M.Velocity.Y = 7f; s.M.Grounded = false; s.M.Jumping = true; }
                else if (e.AbilityId == SkillIds.DecoyCloak) s.A.StealthEnd = tick + 180;
            }
            if (flies) Fly(ref s, in input);
            else MotorSimulation.Step(ref s.M, ref s.Pos, in input, in Motor, tick, Dt, Solid.World);
        }
    }

    /// <summary>The three creatures of the test, in the numbers the game's MobDefinition holds.</summary>
    public sealed class Kind
    {
        public MobProfile P; public int Health, Damage; public float Walk = 1.6f, Run = 5.5f, Width;
        static MobAttackSpec A(AttackShape s, float min, float range, int wind, int rec, int cool) => new() { Shape = s, MinRange = min, Range = range, WindupTicks = wind, RecoverTicks = rec, CooldownTicks = cool, Hits = 1, HealthBelow = 1f };
        static MobProfile Pr(params MobAttackSpec[] a) => new() { AggroRadius = 14f, LeashRadius = 40f, RespawnTicks = 20 * 60, CorpseTicks = 240, Attacks = a };
        public static readonly Kind[] All =
        {
            new() { P = Pr(A(AttackShape.Melee, 0, 2.2f, 24, 36, 90)), Health = 160, Damage = 14, Width = 70f },
            new() { P = Pr(A(AttackShape.Charge, 4f, 12f, 40, 45, 300), A(AttackShape.Melee, 0, 2.4f, 30, 40, 100)), Health = 260, Damage = 22, Width = 1.2f },
            new() { P = Pr(A(AttackShape.Bolt, 0, 20f, 45, 40, 150)), Health = 120, Damage = 16, Width = 1.8f },
        };
        /// <summary>Of five creatures: three biters, a charger, a spitter.</summary>
        public static int Of(int i) => i % 5 == 3 ? 1 : i % 5 == 4 ? 2 : 0;
    }

    /// <summary>Items stored straight in the numbers that are sent to their owner.</summary>
    public struct OwnedSlots : IItemSlots
    {
        public GamePlayer P; public int First, Count, Tick;
        public int Length => Count;
        public Item Get(int i) => (uint)i < (uint)Count ? new Item(P.Owned[First + i]) : default;
        public void Set(int i, Item item) => P.SetOwned(First + i, item.Bits, Tick);
    }

    public sealed class Pile { public ulong Id; public Vector3 At; public Item[] Items = new Item[LootRoller.MaxItems]; public int Count; public int Until; }

    /// <summary>One player as the server's rules know them.</summary>
    public class GamePlayer
    {
        public const int OwnedWords = 80, PileAt = 64, PileCount = 8, AckAt = 72, XpAt = 73, HpAt = 74, HitsAt = 75, OpenAt = 76, BagSize = 64;
        /// <summary>Piles are told in 10 cm steps, which reaches 3.2 km from the middle.</summary>
        public const float PileScale = 10f;
        public int Id;
        public Own S; public AbilityLoadout L; public GearSlots Gear; public Wallet Wallet; public int Hp, Level = 20, RespawnTick; public Vector3 Home;
        public bool Dead => RespawnTick != 0;
        public bool Flies;
        public PlayerInput Input; public Vector3 Feet; public int LastExternal = -1000; public int Shots; public int[] GearLook = new int[4];
        public Pile[] Piles = new Pile[PileCount];
        /// <summary>The newest world moment this player can have on screen, as far as the server knows.</summary>
        public int Acked;
        /// <summary>Only for this player: bag, piles, health, experience.</summary>
        public readonly ulong[] Owned = new ulong[OwnedWords]; public readonly int[] OwnedChanged = new int[OwnedWords];
        public void SetOwned(int i, ulong v, int tick) { if (Owned[i] == v) return; Owned[i] = v; OwnedChanged[i] = tick; }
    }

    public sealed class Mob
    {
        public int Id, K; public Vector3 Pos, Home; public float Yaw; public MobBrainState Brain; public int Hp, Level; public bool Reached;
        public int Target = -1, Attacker = -1, Candidate = -1; public readonly int[] Helpers = new int[8]; public int HelperCount;
        public readonly Vector3[] Corners = new Vector3[32]; public int CornerCount, Corner, RepathTick; public Vector3 PathGoal;
        public Vector3 From, To, Aim; public int MoveStart, MoveEnd; public int BoltAt; public Vector3 BoltTo; public int StruckCount; public readonly int[] Struck = new int[16]; public int StrikeTick, Deaths;
    }

    public struct Shot { public int Owner, Born, View; public float Fraction; public Vector3 At, Dir; public ushort Skill; }

    /// <summary>The server's rules, one tick at a time. Movement is stepped by the caller through <see cref="Move"/>.</summary>
    public sealed class NetLabGame
    {
        const int MaxHp = 500;
        public readonly NetLabScene Scene; public readonly int Np, Nm, N; public readonly GamePlayer[] P; public readonly Mob[] M;
        public readonly Vector3[] Pos; public readonly bool[] Alive, Hidden; readonly int[] _aliveSince; readonly HitboxHistory[] _boxesOf;
        readonly List<Shot> _shots = new List<Shot>(); readonly INetLabNav _nav; readonly NetLabBox[] _boxes; readonly long _seed = 77;
        public int Tick; public long Kills, Looted, Hits, ShotCount, GunHits;
        public Action<string> Log; public bool Loud;
        /// <summary>Hit volumes are stored exactly as positions are sent: 1 / this many metres.</summary>
        public float SentScale = 1000f;
        /// <summary>How much older than the newest confirmed moment a claim may be.</summary>
        public int OldestClaim = 10;
        /// <summary>Our wire sends where a player aims from relative to their feet; the game's own input holds a place in the world.</summary>
        public bool AimFromFeet = true;
        static bool SameParty(int a, int b) => a / 5 == b / 5;

        // ---- many cores: a phase only reads others and changes its own; what it does to others is written down and applied after it
        /// <summary>Runs work(0..count) and returns when all is done. One thread unless the caller brings more.</summary>
        public Action<int, Action<int>> Par = (count, work) => { for (int i = 0; i < count; i++) work(i); };
        /// <summary>Which of the threads is asking (0 when there is one).</summary>
        [ThreadStatic] public static int Worker;
        struct Blow { public int Order, Victim, By, Amount; public float Slow; public bool Push; public Vector3 Shove; }
        readonly List<Blow>[] _blows = new List<Blow>[64]; readonly List<Shot>[] _loosed = new List<Shot>[64]; readonly List<Mob>[] _died = new List<Mob>[64];
        readonly List<Blow> _allBlows = new List<Blow>(); readonly List<Mob> _allDied = new List<Mob>(); static readonly Comparison<Blow> s_byOrder = (a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Victim.CompareTo(b.Victim);
        /// <summary>Everybody by place, so nobody has to ask the whole world.</summary>
        public readonly Grid All; readonly Grid _players;
        /// <summary>Arrows in the air.</summary>
        public List<Shot> Arrows => _shots;
        /// <summary>How far anything can have moved within the longest rewind.</summary>
        public float Slack = 7f;
        // ---- a world shared by several servers: who is ours, and what we do to those who are not
        public readonly bool[] Mine;
        /// <summary>Somebody on another server is hit: victim, by, amount, slow, push or zero.</summary>
        public Action<int, int, int, float, Vector3> FarHurt;
        /// <summary>A creature of ours died and somebody on another server helped.</summary>
        public Action<Mob, int> FarKill;
        /// <summary>For the books: 0 a pile landed, 1 it was lost (too old, or no room), 2 it was taken.</summary>
        public Action<GamePlayer, Pile, int> Book;
        /// <summary>A free spot to stand on near a place.</summary>
        public Func<Vector3, float, uint, Vector3> SpotNear;

        public NetLabGame(NetLabScene scene, NetLabBox[] boxes, INetLabNav nav, int tick, Func<GamePlayer> make, Func<Vector3, float, uint, Vector3> spot = null, Func<int, Vector3> place = null, float reach = 200f)
        {
            Scene = scene; _boxes = boxes; _nav = nav; Tick = tick; Np = scene.Players; Nm = scene.Creatures; N = Np + Nm;
            P = new GamePlayer[Np]; M = new Mob[Nm]; Pos = new Vector3[N]; Alive = new bool[N]; Hidden = new bool[N]; _aliveSince = new int[N]; _boxesOf = new HitboxHistory[N];
            for (int i = 0; i < N; i++) _boxesOf[i] = new HitboxHistory(32);
            for (int i = 0; i < 64; i++) { _blows[i] = new List<Blow>(); _loosed[i] = new List<Shot>(); _died[i] = new List<Mob>(); }
            Mine = new bool[N]; for (int i = 0; i < N; i++) Mine[i] = true;
            All = new Grid(N, reach); _players = new Grid(Np, reach); var world = scene;
            SpotNear = spot ?? ((at, radius, seed) => NetLabMap.Spawn(boxes, at, radius, seed)); place = place ?? (i => NetLabMap.Place(i % world.Places, world.Places));
            for (int i = 0; i < Np; i++)
            {
                Vector3 home = place(i);
                var c = P[i] = make(); c.Id = i; c.L = PlayerSim.Loadout(); c.Hp = MaxHp; c.Home = home;
                c.S = PlayerSim.Fresh(SpotNear(home, scene.Roam, (uint)i + 1), in c.L);
                c.SetOwned(GamePlayer.HpAt, MaxHp, tick - 1);
                for (int k = 0; k < 4; k++) c.GearLook[k] = i * 7919 + k * 104729 & 0xFFFFFF;
            }
            for (int i = 0; i < Nm; i++)
            {
                Vector3 home = place(Np + i);
                var m = M[i] = new Mob { Id = Np + i, K = Kind.Of(i), Level = 18 + i % 5 };
                m.Home = m.Pos = SpotNear(home, scene.Roam * 1.3f, (uint)i + 5001); m.Hp = Kind.All[m.K].Health; m.Brain = MobBrain.Create((uint)i + 1, tick);
            }
            for (int i = 0; i < N; i++) Pos[i] = i < Np ? P[i].S.Pos : M[i - Np].Pos;
        }

        Vector3 Sent(Vector3 p) => new Vector3(MathF.Round(p.X * SentScale), MathF.Round(p.Y * SentScale), MathF.Round(p.Z * SentScale)) / SentScale;

        /// <summary>One player's tick from their input (already in <see cref="GamePlayer.Input"/>).</summary>
        public void Move(GamePlayer c)
        {
            Step(c); Settle();
        }

        /// <summary>The same without applying what it does to others; call <see cref="Settle"/> once everybody has moved.</summary>
        public void Step(GamePlayer c)
        {
            var ev = new AbilityEvents(); c.Feet = c.S.Pos;
            PlayerSim.Step(ref c.S, c.Input, in c.L, c.Dead, Tick, ref ev, c.Flies);
            for (int i = 0; i < ev.Count; i++) if (ev[i].Type == AbilityEventType.Delivered) Deliver(c, ev[i].AbilityId);
        }

        void SeenAt(GamePlayer c, out int tick, out float fraction)
        {
            tick = (int)c.Input.InterpolationTick; fraction = c.Input.InterpolationFraction;
            // Nobody can have seen newer than what they confirmed (plus a short guess ahead), nor claim to live far in the past.
            if (tick == 0 || tick > c.Acked + 4 || tick < c.Acked - OldestClaim) { tick = c.Acked; fraction = 1f; }
            if (tick > Tick) { tick = Tick; fraction = 1f; }
            if (tick - 1 + fraction < Tick - 15) { tick = Tick - 15; fraction = 1f; }
        }

        static Vector3 Dir(in PlayerInput i) => Maths.Look(i.Yaw, i.Pitch);

        void Deliver(GamePlayer c, ushort skill)
        {
            Vector3 o = (Vector3)c.S.Pos + new Vector3(0, 1.5f, 0), d = Dir(in c.Input);
            if (skill == SkillIds.Attack || skill == SkillIds.PinningShot || skill == SkillIds.RicochetArrow)
            {
                SeenAt(c, out int vt, out float vf);
                _loosed[Worker].Add(new Shot { Owner = c.Id, Born = Tick, View = vt, Fraction = vf, At = o, Dir = d, Skill = skill });
            }
            else if (skill == SkillIds.RainOfArrows)
            {
                float reach = Solid.Hit(o, d, out var h, 40f) ? h.Far : 40f;
                Vector3 at = o + d * reach; SeenAt(c, out int vt, out float vf);
                float r = 4f + Slack; All.Box(at.X - r, at.Z - r, at.X + r, at.Z + r, out var box);
                while (box.Next(out int e))
                    if (Enemy(c.Id, e) && _boxesOf[e].Sample(vt, vf, out var f) && Vector3.Distance(f.Legs.A, at) < 4f) Hurt(e, c.Id, 20, 0f, c.Id);
            }
        }

        /// <summary>Nobody can hurt anybody, as in a city.</summary>
        public bool Peace;
        bool Enemy(int shooter, int e) => !Peace && e != shooter && Alive[e] && (e >= Np || !SameParty(shooter, e));

        /// <summary>First enemy along a ray, where the shooter saw it.</summary>
        int Trace(int shooter, Vector3 o, Vector3 d, float radius, ref float best, int vt, float vf, out HitRegion region)
        {
            int who = -1; region = HitRegion.None;
            Vector3 end = o + d * best;
            All.Box(Math.Min(o.X, end.X) - Slack, Math.Min(o.Z, end.Z) - Slack, Math.Max(o.X, end.X) + Slack, Math.Max(o.Z, end.Z) + Slack, out var box);
            while (box.Next(out int e))
            {
                if (!Enemy(shooter, e) || vt - 1 < _aliveSince[e]) continue; // on that screen it had not come back yet
                // Cheap refusal first.
                Vector3 to = (Vector3)Pos[e] + new Vector3(0, .9f, 0) - o; float along = Vector3.Dot(to, d);
                if (along < -Slack || along > best + Slack || Vector3.Dot(to, to) - along * along > Slack * Slack) continue;
                if (!_boxesOf[e].Sample(vt, vf, out var f)) continue;
                for (var g = HitRegion.Head; g <= HitRegion.Legs; g++)
                {
                    float t = CapsuleMath.SphereSweep(o, d, radius, best, f.Get(g));
                    if (t < 0f || t > best || who == e && t >= best - 1e-4f) continue;
                    best = t; who = e; region = g;
                }
            }
            return who;
        }

        public void Fight()
        {
            for (int i = 0; i < _loosed.Length; i++) { _shots.AddRange(_loosed[i]); _loosed[i].Clear(); }
            _shots.Sort((x, y) => x.Born != y.Born ? x.Born.CompareTo(y.Born) : x.Owner != y.Owner ? x.Owner.CompareTo(y.Owner) : x.Skill.CompareTo(y.Skill));
            // Hit volumes of this tick. Others' characters were written down when their server told us.
            Par(N, _stand ??= Stand); All.Build(Pos, N);
            // Trace in parallel, tell in order.
            if (_gun == null) { _gun = new Traced[Np]; _arrow = new Traced[0]; }
            Par(Np, _shoot ??= Shoot);
            foreach (var c in P)
            {
                ref var g = ref _gun[c.Id]; if (!g.Fired) continue;
                ShotCount++; if (g.Who >= 0) GunHits++;
                Log?.Invoke($"S {c.Id} {Tick} {g.View} {g.Fraction:F4} {g.Who} {(int)g.Region}{(Loud ? $" {g.O.X:F4} {g.O.Y:F4} {g.O.Z:F4} {g.D.X:F5} {g.D.Y:F5} {g.D.Z:F5} {g.Best:F3} {g.Wall:F3}" : "")}");
            }
            if (_arrow.Length < _shots.Count) _arrow = new Traced[_shots.Count * 2];
            Par(_shots.Count, _flight ??= Flight);
            int kept = 0; for (int i = 0; i < _shots.Count; i++) if (!_arrow[i].Fired) _shots[kept++] = _shots[i];
            _shots.RemoveRange(kept, _shots.Count - kept);
            Settle();
        }

        struct Traced { public bool Fired; public int View, Who; public float Fraction, Best, Wall; public HitRegion Region; public Vector3 O, D; }
        Traced[] _gun, _arrow; Action<int> _stand, _shoot, _flight, _think;

        void Stand(int e)
        {
            if (!Mine[e]) return;
            Vector3 p = Pos[e] = e < Np ? P[e].S.Pos : M[e - Np].Pos;
            bool big = e >= Np; float yaw = big ? M[e - Np].Yaw : P[e].S.M.ViewYaw;
            bool was = Alive[e]; Alive[e] = big ? M[e - Np].Brain.State != MobState.Dead : !P[e].Dead; if (Alive[e] && !was) _aliveSince[e] = Tick;
            Hidden[e] = !big && P[e].S.A.IsStealthed(Tick);
            // Stored exactly as it is sent, so an edge hit on the shooter's screen is an edge hit here.
            _boxesOf[e].Record(Volumes.Of(Sent(p), yaw, Tick));
        }

        void Shoot(int id)
        {
            var c = P[id]; ref var g = ref _gun[id]; g.Fired = Mine[id] && !c.Dead && c.Input.Fire.IsSet; if (!g.Fired) return;
            c.Shots++;
            Vector3 o = c.Input.AimOrigin, d = Dir(in c.Input);
            if (!AimFromFeet) o -= (Vector3)c.Feet;
            if ((o).Length() > 11f) o = new Vector3(0, 1.6f, 0);
            o += (Vector3)c.Feet;
            SeenAt(c, out g.View, out g.Fraction);
            g.Best = g.Wall = Solid.Hit(o, d, out var wh, 60f) ? wh.Far : 60f;
            g.Who = Trace(id, o, d, 0f, ref g.Best, g.View, g.Fraction, out g.Region); g.O = o; g.D = d;
            if (g.Who >= 0) Hurt(g.Who, id, g.Region == HitRegion.Head ? 24 : 12, 0f, id);
        }

        void Flight(int i)
        {
            var s = _shots[i]; int age = Tick - s.Born; float step = 60f * PlayerSim.Dt;
            int vt = Math.Min(Tick, s.View + age);
            float best = Solid.Hit(s.At, s.Dir, out var wh, step) ? wh.Far : step; bool wall = best < step;
            int who = Trace(s.Owner, s.At, s.Dir, 0.08f, ref best, vt, s.Fraction, out _);
            if (who >= 0) Hurt(who, s.Owner, 30, s.Skill == SkillIds.PinningShot ? 0.5f : 0f, Np + i);
            _arrow[i].Fired = who >= 0 || wall || age > 45; s.At += s.Dir * step; _shots[i] = s;
        }

        /// <summary>Somebody who lives on another server, as that server told us for a tick.</summary>
        public void Ghost(int e, Vector3 at, float yaw, bool alive, bool hidden, int tick)
        {
            if (e < Np) { P[e].S.Pos = at; P[e].S.M.ViewYaw = yaw; P[e].RespawnTick = alive ? 0 : int.MaxValue; } else { M[e - Np].Pos = at; M[e - Np].Yaw = yaw; }
            Pos[e] = at; if (alive && !Alive[e]) _aliveSince[e] = tick; Alive[e] = alive; Hidden[e] = hidden;
            if (alive || _boxesOf[e].NewestTick < tick) _boxesOf[e].Record(Volumes.Of(Sent(at), yaw, tick));
        }
        /// <summary>We no longer hear of them.</summary>
        public void Absent(int e) { Alive[e] = false; if (e < Np) P[e].RespawnTick = int.MaxValue; Pos[e] = new Vector3(0f, -5000f, 0f); }

        /// <summary>Do to others what the last phase wrote down, always in the same order however many threads ran.</summary>
        public void Settle()
        {
            _allBlows.Clear(); foreach (var l in _blows) { if (l.Count == 0) continue; _allBlows.AddRange(l); l.Clear(); }
            if (_allBlows.Count > 1) _allBlows.Sort(s_byOrder);
            foreach (var b in _allBlows) Land(b.Victim, b.By, b.Amount, b.Slow, b.Push ? b.Shove : Vector3.Zero);
            _allDied.Clear(); foreach (var l in _died) { if (l.Count == 0) continue; _allDied.AddRange(l); l.Clear(); }
            if (_allDied.Count > 1) _allDied.Sort((x, y) => x.Id.CompareTo(y.Id));
            foreach (var m in _allDied) Died(m);
        }

        void Hurt(int victim, int by, int amount, float slow, int order, bool push = false, Vector3 shove = default) =>
            _blows[Worker].Add(new Blow { Order = order, Victim = victim, By = by, Amount = amount, Slow = slow, Push = push, Shove = shove });

        /// <summary>One hit on one character, on the server it lives on.</summary>
        public void Land(int victim, int by, int amount, float slow, Vector3 shove)
        {
            Hits++; if (Mine[by] && by < Np && Fights != null) Fights(by, victim);
            if (!Mine[victim]) { FarHurt(victim, by, amount, slow, shove); if (by < Np) { var c = P[by]; c.SetOwned(GamePlayer.HitsAt, c.Owned[GamePlayer.HitsAt] + 1, Tick); } return; }
            if (victim >= Np)
            {
                var m = M[victim - Np]; if (m.Brain.State == MobState.Dead || m.Brain.State == MobState.Return) return;
                m.Hp -= amount; m.Attacker = by; bool known = false;
                for (int i = 0; i < m.HelperCount; i++) known |= m.Helpers[i] == by;
                if (!known && m.HelperCount < 8) m.Helpers[m.HelperCount++] = by;
            }
            else
            {
                var v = P[victim]; if (v.Dead) return;
                v.Hp -= amount; Fights?.Invoke(victim, by);
                if (shove.LengthSquared() > 0f) { v.S.M.Velocity += (Vector3)shove; v.S.M.Grounded = false; v.S.M.Jumping = true; v.LastExternal = Tick; }
                if (slow > 0f) { v.S.M.SlowPermille = 600; v.S.M.SlowEndTick = Tick + (int)(slow * 60); v.LastExternal = Tick; }
                if (v.Hp <= 0) { Log?.Invoke($"D {victim} {Tick}"); v.Hp = 0; v.RespawnTick = Tick + 300; v.LastExternal = Tick; }
                v.SetOwned(GamePlayer.HpAt, (ulong)v.Hp, Tick);
            }
            if (by < Np && Mine[by]) { var c = P[by]; c.SetOwned(GamePlayer.HitsAt, c.Owned[GamePlayer.HitsAt] + 1, Tick); }
        }
        /// <summary>Two are fighting: the first should hear a lot about the second.</summary>
        public Action<int, int> Fights;

        // ---------------------------------------------------------------- creatures (the game's MobBrain; the body is Mob.cs in short)
        static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
        public void Creatures()
        {
            _players.Build(Pos, Np); Par(Nm, _think ??= Think); Settle();
        }

        void Think(int index)
        {
            var m = M[index]; if (!Mine[m.Id]) return;
            {
                var k = Kind.All[m.K];
                var n = new MobSenses { Tick = Tick, X = m.Pos.X, Z = m.Pos.Z, HomeX = m.Home.X, HomeZ = m.Home.Z, HealthFraction = m.Hp / (float)k.Health, Dead = m.Hp <= 0, ReachedMoveGoal = m.Reached };
                if (m.Target >= 0) { float d = Flat(P[m.Target].S.Pos - m.Pos); n.TargetValid = !P[m.Target].Dead && d < k.P.LoseTargetDistance; n.TargetDistance = d; }
                if (m.Attacker >= 0 && !P[m.Attacker].Dead) { n.AttackerId = m.Attacker + 1; n.AttackerDistance = Flat(P[m.Attacker].S.Pos - m.Pos); }
                if ((m.Brain.State == MobState.Idle || m.Brain.State == MobState.Wander) && (Tick + m.Id) % 6 == 0)
                {
                    float best = k.P.AggroRadius; m.Candidate = -1;
                    float r = best + 2f; _players.Box(m.Pos.X - r, m.Pos.Z - r, m.Pos.X + r, m.Pos.Z + r, out var box);
                    while (box.Next(out int ci)) { var c = P[ci]; if (c.Dead || Math.Abs(c.S.Pos.Y - m.Pos.Y) > 12f) continue; float d = Flat(c.S.Pos - m.Pos); if (d < best && Sees(m.Pos, c.S.Pos)) { best = d; m.Candidate = c.Id; } }
                    if (m.Candidate >= 0) { n.CandidateId = m.Candidate + 1; n.CandidateDistance = best; }
                }
                var dec = MobBrain.Step(ref m.Brain, k.P, in n);
                if (dec.Has(MobEvents.Aggro)) m.Target = m.Brain.TargetId - 1;
                if (dec.Has(MobEvents.Died)) { m.Target = -1; m.BoltAt = m.MoveEnd = 0; _died[Worker].Add(m); }
                if (dec.Has(MobEvents.Respawned)) { m.Pos = m.Home; m.Hp = k.Health; m.CornerCount = 0; }
                if (dec.Has(MobEvents.Leashed) || dec.Has(MobEvents.TargetLost)) { m.Target = -1; m.BoltAt = m.MoveEnd = 0; }
                if (dec.Has(MobEvents.ReachedHome)) { m.Hp = k.Health; m.HelperCount = 0; }
                m.Attacker = -1;
                if (m.Brain.State == MobState.Dead) return;
                Vector3 tp = m.Target >= 0 ? P[m.Target].S.Pos : m.Pos;
                if (dec.Has(MobEvents.AttackStarted))
                {
                    var a = k.P.Attacks[dec.Attack]; m.StrikeTick = Tick + a.WindupTicks; var to = tp - m.Pos; to.Y = 0f; m.Aim = tp;
                    if (to.LengthSquared() > .01f) { m.Yaw = MathF.Atan2(to.X, to.Z) * Maths.ToDegrees; if (a.Shape == AttackShape.Charge) m.Aim = m.Pos + Maths.Unit(to) * a.Range; }
                }
                if (dec.Has(MobEvents.Strike)) Strike(m, k, k.P.Attacks[dec.Attack], tp);
                m.Reached = false; float speed = dec.Run ? k.Run : k.Walk;
                if (m.MoveEnd != 0)
                {
                    float t = Maths.Clamp01((Tick - m.MoveStart) / (float)(m.MoveEnd - m.MoveStart)); m.Pos = Vector3.Lerp(m.From, m.To, t);
                    float r = k.Width + 2f; _players.Box(m.Pos.X - r, m.Pos.Z - r, m.Pos.X + r, m.Pos.Z + r, out var box);
                    while (box.Next(out int ci))
                    {
                        var c = P[ci]; if (c.Dead || Flat(c.S.Pos - m.Pos) > k.Width + .4f || Math.Abs(c.S.Pos.Y - m.Pos.Y) > 2.5f || WasStruck(m, c.Id)) continue;
                        var push = c.S.Pos - m.Pos; push.Y = 0f;
                        Hurt(c.Id, m.Id, k.Damage, 0f, m.Id, true, Maths.Unit(push) * 6f + Vector3.UnitY * 3f);
                    }
                    if (Tick >= m.MoveEnd) m.MoveEnd = 0;
                }
                else if (m.Brain.State != MobState.Windup && m.Brain.State != MobState.Recover && dec.Move != MobMove.None)
                {
                    float a = m.Id * 2.39996f; var ring = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                    var goal = dec.Move == MobMove.Wander ? new Vector3(dec.WanderX, m.Home.Y, dec.WanderZ) : dec.Move == MobMove.Home ? m.Home : tp + ring * 0.8f;
                    Follow(m, goal, speed);
                }
                if (m.BoltAt != 0 && Tick >= m.BoltAt)
                {
                    m.BoltAt = 0;
                    float r = k.Width + 2f; _players.Box(m.BoltTo.X - r, m.BoltTo.Z - r, m.BoltTo.X + r, m.BoltTo.Z + r, out var box);
                    while (box.Next(out int ci)) { var c = P[ci]; if (!c.Dead && Flat(c.S.Pos - m.BoltTo) < k.Width && Math.Abs(c.S.Pos.Y - m.BoltTo.Y) < 1.6f) Hurt(c.Id, m.Id, k.Damage, 0.6f, m.Id); }
                }
            }
        }

        static bool WasStruck(Mob m, int id)
        {
            for (int i = 0; i < m.StruckCount; i++) if (m.Struck[i] == id) return true;
            if (m.StruckCount == m.Struck.Length) return true;
            m.Struck[m.StruckCount++] = id; return false;
        }

        static bool Sees(Vector3 a, Vector3 b)
        {
            var d = b - a; float l = d.Length();
            return l < 1f || !Solid.Hit(a + Vector3.UnitY * 1.2f, d / l, l);
        }

        void Strike(Mob m, Kind k, in MobAttackSpec a, Vector3 tp)
        {
            if (a.Shape == AttackShape.Melee) { if (m.Target >= 0 && Flat(tp - m.Pos) < a.Range + .45f) Hurt(m.Target, m.Id, k.Damage, 0f, m.Id); }
            else if (a.Shape == AttackShape.Charge) { m.StruckCount = 0; m.From = m.Pos; m.To = m.Aim; m.MoveStart = Tick; m.MoveEnd = Tick + Math.Max(6, (int)(Flat(m.To - m.From) / (k.Run * 2.6f) * 60)); }
            else { m.BoltTo = tp; m.BoltAt = Tick + Math.Max(6, (int)(Flat(tp - m.Pos) / 14f * 60)); }
        }

        void Follow(Mob m, Vector3 goal, float speed)
        {
            if ((goal - m.PathGoal).LengthSquared() > 1f || Tick >= m.RepathTick || m.CornerCount == 0)
            {
                if (Tick >= m.RepathTick - 10 || m.CornerCount == 0) { m.PathGoal = goal; m.RepathTick = Tick + 20 + (m.Id & 7); m.CornerCount = _nav.Path(m.Pos, goal, m.Corners); m.Corner = m.CornerCount > 1 ? 1 : 0; }
            }
            float step = speed * PlayerSim.Dt;
            while (step > 0f && m.Corner < m.CornerCount)
            {
                var to = m.Corners[m.Corner] - m.Pos; float l = to.Length();
                if (l > 1e-3f) m.Yaw = MathF.Atan2(to.X, to.Z) * Maths.ToDegrees;
                if (l <= step) { m.Pos = m.Corners[m.Corner++]; step -= l; } else { m.Pos += to / l * step; step = 0f; }
            }
            if (m.Corner >= m.CornerCount) m.Reached = true;
        }

        /// <summary>No two piles ever share it: which creature, its how manieth death, for whom.</summary>
        public static ulong PileId(Mob m, int player) => (ulong)m.Id << 48 | (ulong)(uint)m.Deaths << 16 | (uint)player;

        /// <summary>Experience and a pile of loot for one helper, on the server the helper lives on.</summary>
        public bool Reward(GamePlayer c, int level, int kind, Vector3 at0, ulong id)
        {
            if (Flat(c.S.Pos - at0) > 100f) return false;
            Span<Item> roll = stackalloc Item[LootRoller.MaxItems];
            c.SetOwned(GamePlayer.XpAt, c.Owned[GamePlayer.XpAt] + (ulong)XpCurve.KillXp(level), Tick);
            var rng = new LootRng(id * 0x9E3779B97F4A7C15UL ^ (ulong)_seed);
            int n = LootRoller.Roll(ref rng, kind == 1 ? LootSource.Elite : LootSource.Creature, c.Level, level, in c.Gear, roll); if (n == 0) return false;
            int at = 0; for (int p = 0; p < GamePlayer.PileCount; p++) { if (c.Piles[p] == null) { at = p; break; } if (c.Piles[p].Until < c.Piles[at].Until) at = p; }
            if (c.Piles[at] != null) Book?.Invoke(c, c.Piles[at], 1);
            var pile = c.Piles[at] = new Pile { Id = id, At = at0, Count = n, Until = Tick + 3600 }; for (int q = 0; q < n; q++) pile.Items[q] = roll[q];
            Book?.Invoke(c, pile, 0);
            c.SetOwned(GamePlayer.PileAt + at, (ulong)(ushort)(short)(at0.X * GamePlayer.PileScale) | (ulong)(ushort)(short)(at0.Z * GamePlayer.PileScale) << 16 | (ulong)n << 32 | 1UL << 40, Tick);
            return true;
        }

        void Died(Mob m)
        {
            Kills++; m.Deaths++; Log?.Invoke($"D {m.Id} {Tick}");
            for (int i = 0; i < m.HelperCount; i++) { if (Mine[m.Helpers[i]]) Reward(P[m.Helpers[i]], m.Level, m.K, m.Pos, PileId(m, m.Helpers[i])); else FarKill(m, m.Helpers[i]); }
            m.HelperCount = 0;
        }

        public void Loot()
        {
            Par(Np, _tidy ??= Tidy);
        }

        Action<int> _tidy;
        void Tidy(int id)
        {
            var c = P[id]; if (!Mine[id]) return;
            {
                if (c.Dead && Tick >= c.RespawnTick)
                {
                    c.RespawnTick = 0; c.Hp = MaxHp; c.S = PlayerSim.Fresh(SpotNear(c.Home, Scene.Roam, (uint)(c.Id * 31 + Tick)), in c.L);
                    c.LastExternal = Tick; c.SetOwned(GamePlayer.HpAt, MaxHp, Tick);
                }
                int near = -1; float best = 12f;
                for (int p = 0; p < GamePlayer.PileCount; p++)
                {
                    if (c.Piles[p] == null) continue;
                    if (Tick > c.Piles[p].Until) { Book?.Invoke(c, c.Piles[p], 1); c.Piles[p] = null; c.SetOwned(GamePlayer.PileAt + p, 0, Tick); continue; }
                    float d = Flat(c.Piles[p].At - c.S.Pos); if (d < best) { best = d; near = p; }
                }
                for (int i = 0; i < 4; i++) c.SetOwned(GamePlayer.OpenAt + i, near >= 0 && i < c.Piles[near].Count ? c.Piles[near].Items[i].Bits : 0UL, Tick);
                if (LootEdit.Op(c.Input.EditIndex) != LootOp.TakeAll) return;
                byte seq = LootEdit.Sequence(c.Input.EditValue); if (seq != LootEdit.Next((byte)c.Owned[GamePlayer.AckAt])) return;
                c.SetOwned(GamePlayer.AckAt, seq, Tick); if (near < 0) return;
                var bag = new OwnedSlots { P = c, First = 0, Count = GamePlayer.BagSize, Tick = Tick };
                for (int i = 0; i < c.Piles[near].Count; i++)
                {
                    var item = c.Piles[near].Items[i];
                    if (Inventory.Add(ref bag, ref c.Wallet, 60, in item) == LootResult.BagFull) { for (int q = 0; q < 60; q++) bag.Set(q, default); Inventory.Add(ref bag, ref c.Wallet, 60, in item); }
                    c.GearLook[(int)(item.Bits % 4)] = (int)(item.Bits & 0xFFFFFF); System.Threading.Interlocked.Increment(ref Looted);
                }
                Book?.Invoke(c, c.Piles[near], 2); c.Piles[near] = null; c.SetOwned(GamePlayer.PileAt + near, 0, Tick);
            }
        }
    }

    /// <summary>Characters sorted into 16 m squares once a tick; reading it is free for all threads.</summary>
    public sealed class Grid
    {
        const float Cell = 16f; readonly int _side; readonly float _half; readonly int[] _start, _ids, _of, _at;
        public Grid(int most, float half) { _half = half; _side = (int)Math.Ceiling(half * 2f / Cell); _start = new int[_side * _side + 1]; _at = new int[_side * _side]; _ids = new int[most]; _of = new int[most]; }
        int One(float v) => Math.Clamp((int)((v + _half) / Cell), 0, _side - 1);
        public void Build(Vector3[] pos, int count)
        {
            Array.Clear(_start, 0, _start.Length);
            for (int i = 0; i < count; i++) { int c = _of[i] = pos[i].Y < -1000f ? -1 : One(pos[i].Z) * _side + One(pos[i].X); if (c >= 0) _start[c + 1]++; }
            for (int c = 0; c < _at.Length; c++) { _at[c] = _start[c]; _start[c + 1] += _start[c]; }
            for (int i = 0; i < count; i++) if (_of[i] >= 0) _ids[_at[_of[i]]++] = i;
        }
        public void Box(float x0, float z0, float x1, float z1, out Walk w) { w = new Walk { G = this, X0 = One(x0), X1 = One(x1), Z = One(z0), Z1 = One(z1) }; w.Row(); }
        /// <summary>Walks through everybody in a box, and some just outside it.</summary>
        public struct Walk
        {
            public Grid G; public int X0, X1, Z, Z1; int _i, _end;
            public void Row() { int r = Z * G._side; _i = G._start[r + X0]; _end = G._start[r + X1 + 1]; }
            public bool Next(out int id) { while (_i >= _end) { if (++Z > Z1) { id = -1; return false; } Row(); } id = G._ids[_i++]; return true; }
        }
    }

    public static class Volumes
    {
        public static HitboxFrame Of(Vector3 p, float yaw, int tick)
        {
            var up = new Vector3(0f, 1f, 0f); float a = yaw * Maths.ToRadians;
            return new HitboxFrame { Tick = tick, Head = new HitCapsule(p + up * 1.63f, p + up * 1.63f, .14f), Torso = new HitCapsule(p + up * .98f, p + up * 1.38f, .22f), Legs = new HitCapsule(p + up * .15f, p + up * .85f, .2f), ViewDir = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) };
        }
    }
}
