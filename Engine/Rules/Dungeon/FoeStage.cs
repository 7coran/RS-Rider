using System;
using Sapien.Combat;
using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    public enum FoeEventKind : byte
    {
        /// <summary>A creature is there now, or is gone (its body was cleared away).</summary>
        Came, Gone,
        /// <summary>It died. Loot, quests and credit are the game's business.</summary>
        Died,
        /// <summary>It struck a player: <see cref="FoeEvent.Seat"/>, <see cref="FoeEvent.Amount"/> damage at <see cref="FoeEvent.At"/>, thrown by <see cref="FoeEvent.To"/> (m/s).</summary>
        Blow,
        /// <summary>It fired: from At, this way (unit length, To), <see cref="FoeEvent.Speed"/> m/s.</summary>
        Fired,
        /// <summary>A bullet stopped in something solid at At, coming along To.</summary>
        Struck,
        /// <summary>A bullet went past a player's head at At: a crack in the ear, no harm.</summary>
        Passed,
        /// <summary>A flask of burning oil flies from At to To and lands at <see cref="FoeEvent.Tick"/>.</summary>
        Threw,
        /// <summary>It broke: a pool of fire at At, <see cref="FoeEvent.Speed"/> metres across to its edge, until Tick.</summary>
        Fire,
        /// <summary>It bound its wounds: Amount health back.</summary>
        Healed,
        /// <summary>The fire burns a creature: Amount damage.</summary>
        Burnt,
        /// <summary>It said something (<see cref="FoeEvent.Bark"/>).</summary>
        Voice,
    }

    public struct FoeEvent
    {
        public FoeEventKind Kind;
        public ushort Foe;
        /// <summary>Which player, or -1.</summary>
        public sbyte Seat;
        public byte Attack;
        public Bark Bark;
        public int Amount, Tick;
        public Vec At, To;
        public float Speed;
    }

    /// <summary>
    /// The creatures of one dungeon on the server, bodies and all: what they do to players and what is done to them.
    /// The game fills in where the players are (<see cref="Player"/>), reports noises, shots and health, calls
    /// <see cref="Step"/> once a tick and then reads <see cref="Events"/> and <see cref="States"/>.
    /// It takes no memory while running, and knows nothing of drawing, network or loot.
    /// </summary>
    public sealed class FoeStage
    {
        public const int Hz = FoeWorld.Hz;
        const float Dt = 1f / Hz;
        /// <summary>A player as bullets meet one: how wide, and how close a miss is still heard (metres).</summary>
        const float BodyRadius = 0.35f, Whizz = 1.6f;
        /// <summary>A bullet is gone after so many metres.</summary>
        const float BulletFlies = 90f;
        const float FireAcross = 2.4f, FireSeconds = 7f, FlaskSpeed = 13f;
        const int FireDamage = 7, FireEvery = Hz / 2;

        sealed class Body
        {
            public Foe Foe;
            public bool Used, Killed;
            public FoeState State;
            public int Attack, Start, Strike;
            public Vec Aim, From, To, Was, Went;
            public int MoveStart, MoveEnd;
            public ulong Hurt; // players this charge or leap has hit
            public float Health = 1f;
            public int Break, BreakRest;
            public bool Broken;
            public float Slow;
            public int SlowEnd, PinEnd, LastBark;
        }

        struct Bullet { public int Foe; public byte Attack; public Vec At, Way; public float Speed, Left, Thick; public ulong Heard; }
        struct Flask { public int Foe; public Vec To; public int Lands; }
        struct Pool { public int Foe; public Vec At; public int Ends, Next; }

        public readonly FoeWorld World;
        public readonly FoeDirector Director;
        readonly ISolids _solids;
        readonly Body[] _bodies = new Body[128];
        readonly FoeState[] _states = new FoeState[128];
        readonly Bullet[] _bullets = new Bullet[64];
        readonly Flask[] _flasks = new Flask[8];
        readonly Pool[] _pools = new Pool[8];
        FoeEvent[] _events = new FoeEvent[256];
        int _count, _bulletCount, _flaskCount, _poolCount, _eventCount, _tick;
        bool _resting = true;

        /// <param name="solids">What bullets stop at. Null: the plan's own walls, floors and doors.</param>
        public FoeStage(FoeWorld world, ISolids solids = null)
        {
            World = world;
            Director = new FoeDirector(world);
            _solids = solids;
            for (int i = 0; i < _bodies.Length; i++) _bodies[i] = new Body();
        }

        /// <summary>What happened in the last <see cref="Step"/>, in order.</summary>
        public ReadOnlySpan<FoeEvent> Events => _events.AsSpan(0, _eventCount);
        /// <summary>Everybody as they are after the last <see cref="Step"/>: send these, and record them for hits against the past.</summary>
        public ReadOnlySpan<FoeState> States => _states.AsSpan(0, _count);

        // ------------------------------------------------------------------ what the game tells

        /// <summary>One player as creatures see and hit them. Set <see cref="PlayerView.Here"/> to false when they die or leave.</summary>
        public ref PlayerView Player(int seat) => ref World.Players[seat];
        public void Forget(int seat) { World.Players[seat] = default; World.Forget(seat); }
        public void Noise(int seat, Vec at, float carries) => World.Noise(seat, at, carries);
        public void Door(int door, bool open) { if (World.Map.IsOpen(door) != open) World.Map.SetDoor(door, open); }

        /// <summary>A shot by a player: way of unit length, metres it flew, and the creature it hit or -1. Those it only just missed take note.</summary>
        public void Shot(int seat, Vec from, Vec way, float far, int hit = -1) => World.Shot(seat, from, way, far, Find(hit)?.Foe);

        /// <summary>Its health now, 0..1 (0 = dead), and who changed it (-1 = nobody). The game keeps the numbers.</summary>
        public void Health(int id, float share, int by)
        {
            var b = Find(id);
            if (b == null || b.Killed) return;
            bool less = share < b.Health;
            b.Health = Math.Clamp(share, 0f, 1f);
            b.Foe.Health = b.Health;
            if (less && by >= 0 && b.Health > 0f) World.Hurt(b.Foe, by);
        }

        /// <summary>Chips at its wind-up (<see cref="BreakRules"/>).</summary>
        public void Break(int id, int points)
        {
            var b = Find(id);
            if (b == null || b.Broken || b.Foe.Brain.State != MobState.Windup || b.Break < 0) return;
            b.Break += points;
            if (b.Break < Need(b)) return;
            b.Broken = true;
            if (b.Foe.Traits.Elite) b.BreakRest = _tick + (int)(BreakRules.EliteRestSeconds * Hz);
        }

        /// <summary>Slows it by this share. The stronger one counts; elites feel half.</summary>
        public void Slow(int id, float share, float seconds)
        {
            var b = Find(id);
            if (b == null) return;
            Break(id, BreakRules.ControlPoints);
            share = Math.Clamp(share, 0f, 1f) * (b.Foe.Traits.Elite ? 0.5f : 1f);
            int end = _tick + (int)(seconds * Hz);
            bool slowed = _tick < b.SlowEnd;
            if (slowed && share < b.Slow) return;
            b.SlowEnd = slowed && share == b.Slow ? Math.Max(b.SlowEnd, end) : end;
            b.Slow = share;
        }

        /// <summary>Holds it in place. Elites are too heavy: it slows them.</summary>
        public void Pin(int id, float seconds)
        {
            var b = Find(id);
            if (b == null) return;
            if (b.Foe.Traits.Elite) { Slow(id, 1f, seconds); return; }
            Break(id, BreakRules.ControlPoints);
            b.PinEnd = Math.Max(b.PinEnd, _tick + (int)(seconds * Hz));
        }

        /// <summary>A new cast for a new run.</summary>
        public void Roll(int tick) { Clear(); _resting = false; _tick = tick; Director.Roll(tick); }

        /// <summary>Everybody gone until the next <see cref="Roll"/>.</summary>
        public void Clear()
        {
            World.Clear();
            foreach (var b in _bodies) b.Used = false;
            _count = _bulletCount = _flaskCount = _poolCount = 0;
            _resting = true;
        }

        public bool TryGet(int id, out FoeState state) { var b = Find(id); state = b != null ? b.State : default; return b != null; }

        Body Find(int id)
        {
            if (id < 0) return null;
            foreach (var b in _bodies) if (b.Used && b.Foe.Id == id) return b;
            return null;
        }

        static int Need(Body b) => b.Foe.Traits.Elite ? BreakRules.Elite : BreakRules.Normal;

        // ------------------------------------------------------------------ the tick

        public void Step(int tick)
        {
            _tick = tick;
            _eventCount = 0;
            if (!_resting) Director.Step(tick);
            World.Step(tick);
            Bullets();
            Flasks();
            Burn();
            _count = 0;
            for (int i = World.Foes.Count - 1; i >= 0; i--)
            {
                var f = World.Foes[i];
                var b = f.Body as Body ?? Embody(f);
                if (b == null) continue; // no room: it waits, unseen
                if (!Live(b, f)) continue;
                Show(b, f);
                _states[_count++] = b.State;
            }
        }

        Body Embody(Foe f)
        {
            foreach (var b in _bodies)
            {
                if (b.Used) continue;
                b.Used = true; b.Killed = b.Broken = false; b.Foe = f; b.Health = 1f; b.State = default;
                b.MoveStart = b.MoveEnd = b.BreakRest = b.SlowEnd = b.PinEnd = b.Start = b.Strike = 0; b.Break = -1; b.LastBark = f.BarkTick;
                f.Body = b;
                Add(new FoeEvent { Kind = FoeEventKind.Came, Foe = (ushort)f.Id, Seat = -1, At = f.Pos });
                return b;
            }
            return null;
        }

        /// <summary>One tick of one body. False when it is gone.</summary>
        bool Live(Body b, Foe f)
        {
            f.Health = b.Health;
            f.Dead = b.Health <= 0f;
            bool carried = b.MoveEnd != 0;
            var d = World.Drive(f, b.Broken, _tick < b.PinEnd, _tick < b.SlowEnd ? 1f - b.Slow : 1f, carried);
            if (b.Broken) { b.Broken = false; b.Break = -1; }
            if (d.Has(MobEvents.Died)) { b.Killed = true; b.MoveEnd = 0; Tell(FoeEventKind.Died, f, f.Pos); }
            if (d.Has(MobEvents.HideCorpse)) { Tell(FoeEventKind.Gone, f, f.Pos); b.Used = false; World.Remove(f); return false; }
            if (f.Dead) return true;
            if (f.Mended > 0f)
            {
                Tell(FoeEventKind.Healed, f, f.Pos, (int)MathF.Round(f.Mended * f.Traits.Health));
                f.Mended = 0f;
            }
            if (f.Throws) { f.Throws = false; Throw(f); }
            if (d.Has(MobEvents.AttackStarted)) Begin(b, f, d.Attack);
            if (d.Has(MobEvents.Strike)) Hit(b, f, d.Attack);
            if (b.MoveEnd != 0) Carry(b, f);
            if (f.BarkTick != b.LastBark)
            {
                b.LastBark = f.BarkTick;
                b.State.Barks++;
                Add(new FoeEvent { Kind = FoeEventKind.Voice, Foe = (ushort)f.Id, Seat = -1, At = f.Pos, Bark = f.Bark });
            }
            return true;
        }

        void Show(Body b, Foe f)
        {
            byte barks = b.State.Barks;
            bool strikes = f.Brain.State is MobState.Windup or MobState.Recover;
            float pitch = 0f;
            if (strikes)
            {
                Vec to = f.Target >= 0 && World.Players[f.Target].Here ? World.Players[f.Target].Pos - f.Pos : b.Aim - f.Pos;
                pitch = MathF.Atan2(to.Y, Math.Max(1f, MathF.Sqrt(to.X * to.X + to.Z * to.Z))) * (180f / MathF.PI);
            }
            Vec went = (f.Pos - b.Was) * Hz;
            b.Went = went.LengthSquared() > 900f ? default : Vec.Lerp(b.Went, went, 0.25f); b.Was = f.Pos;
            Vec at = f.Pos;
            if (b.MoveEnd != 0 && f.Profile.Attacks[b.Attack].Shape == AttackShape.Leap) at.Y += MathF.Sin(Along(b) * MathF.PI) * LeapHeight;
            b.State = new FoeState
            {
                Id = (ushort)f.Id, Kind = f.Traits.Kind, State = f.Brain.State, Mood = f.Mood, Pastime = f.Pastime, Pos = at, Yaw = f.Yaw,
                Attack = (byte)b.Attack, Start = b.Start, Strike = b.Strike, Ducks = f.Ducks, Reloads = f.ReloadEnds > 0, Pitch = pitch, Carried = b.MoveEnd != 0, Ahead = Vec.Dot(b.Went, FoeStage.Ahead(f.Yaw)), Bark = f.Bark, Barks = barks,
                Health = f.Dead ? (byte)0 : (byte)Math.Max(1, (int)MathF.Round(b.Health * FoeState.Whole)),
                Break = b.Break < 0 || f.Brain.State != MobState.Windup ? FoeState.Unbreakable : (byte)(b.Break * FoeState.Whole / Need(b)),
            };
            if (f.Brain.State == MobState.Staggered) { b.State.Start = f.Brain.StateStart; b.State.Strike = f.Brain.StateEnd; }
            b.State.Round();
        }

        // ------------------------------------------------------------------ attacks

        const float LeapHeight = 1.6f;

        void Begin(Body b, Foe f, int index)
        {
            var a = f.Profile.Attacks[index];
            b.Attack = index; b.Start = _tick; b.Strike = _tick + a.WindupTicks;
            b.Break = a.WindupTicks >= BreakRules.MinWindupSeconds * Hz && _tick >= b.BreakRest ? 0 : -1;
            Vec ahead = Ahead(f.Yaw), aim = f.Target >= 0 ? World.Players[f.Target].Pos : f.Pos + ahead * a.Range;
            if (a.Shape is AttackShape.Charge or AttackShape.Leap)
            {
                f.Yaw = FoeWorld.YawTo(aim - f.Pos, f.Yaw);
                aim = World.Reach(f, aim, a.Range, a.Shape == AttackShape.Charge);
            }
            else if (a.Shape is AttackShape.Melee or AttackShape.Cone) f.Yaw = FoeWorld.YawTo(aim - f.Pos, f.Yaw);
            b.Aim = aim;
        }

        void Hit(Body b, Foe f, int index)
        {
            var a = f.Profile.Attacks[index];
            var h = f.Traits.Hits[index];
            switch (a.Shape)
            {
                case AttackShape.Melee:
                    if (f.Target >= 0 && Reaches(f, f.Target, f.Traits.ReachOf(index), h.width)) Blow(f, index, f.Target, World.Players[f.Target].Pos, default);
                    break;
                case AttackShape.Cone:
                    for (int p = 0; p < World.Players.Length; p++)
                        if (Reaches(f, p, f.Traits.ReachOf(index), h.width))
                        {
                            float thrown = f.Traits.Throws != null ? f.Traits.Throws[index] : 0f;
                            Blow(f, index, p, World.Players[p].Pos, thrown > 0f ? Away(f, p) * thrown + new Vec(0f, 3f, 0f) : default);
                        }
                    break;
                case AttackShape.Charge:
                case AttackShape.Leap:
                {
                    b.Hurt = 0; b.From = f.Pos; b.To = b.Aim; b.MoveStart = _tick;
                    float far = Vec.Distance(b.From, b.To), pace = a.Shape == AttackShape.Leap ? 16f : Math.Max(4f, f.Traits.Run * 2.6f);
                    b.MoveEnd = _tick + Math.Max(a.Shape == AttackShape.Leap ? 12 : 6, (int)(far / pace * Hz));
                    break;
                }
                case AttackShape.Summon:
                    // The blow of the bell goes out over open ground: a pillar, a wall or twelve metres save whoever has them.
                    for (int p = 0; p < World.Players.Length; p++)
                        if (Reaches(f, p, FoeCast.TollReaches, 360f)) Blow(f, index, p, World.Players[p].Pos, Away(f, p) * 7f + new Vec(0f, 3f, 0f));
                    World.Toll(f);
                    break;
                case AttackShape.Bolt:
                {
                    if (f.Target < 0 || _bulletCount == _bullets.Length) break;
                    ref var v = ref World.Players[f.Target];
                    Vec muzzle = f.Pos + new Vec(0f, 1.45f, 0f) + Ahead(f.Yaw) * 0.6f;
                    Vec to = World.AimAt(muzzle, v.Pos + new Vec(0f, Tall(in v) * 0.6f, 0f), v.Vel, h.speed, a.LeastSpeed > 0f, f.Pressed, v.LightKnown ? v.Light : World.Map.Light(v.Pos)) - muzzle;
                    float l = to.Length();
                    if (l < 0.05f) break;
                    _bullets[_bulletCount++] = new Bullet { Foe = f.Id, Attack = (byte)index, At = muzzle, Way = to / l, Speed = h.speed, Left = BulletFlies, Thick = h.width };
                    Add(new FoeEvent { Kind = FoeEventKind.Fired, Foe = (ushort)f.Id, Seat = -1, Attack = (byte)index, At = muzzle, To = to / l, Speed = h.speed });
                    break;
                }
            }
        }

        float Along(Body b) => Math.Clamp((_tick - b.MoveStart) / (float)Math.Max(1, b.MoveEnd - b.MoveStart), 0f, 1f);

        void Carry(Body b, Foe f)
        {
            var a = f.Profile.Attacks[b.Attack];
            float wide = f.Traits.Hits[b.Attack].width;
            Vec was = f.Pos;
            Vec way = b.To - b.From; way.Y = 0f;
            float l = way.Length();
            if (l > 0.01f) { f.Yaw = FoeWorld.YawTo(way, f.Yaw); way /= l; }
            // a leap comes down in front of them, not on them
            if (l > 0.01f && a.Shape == AttackShape.Leap && World.Short(f, b.To, way) is > 0f and var over) b.To = Vec.Lerp(b.To, b.From, Math.Min(1f, over / l));
            f.Pos = Vec.Lerp(b.From, b.To, Along(b));
            bool ends = _tick >= b.MoveEnd;
            if (a.Shape == AttackShape.Charge || ends)
                for (int p = 0; p < World.Players.Length; p++)
                {
                    ref var v = ref World.Players[p];
                    if (!v.Here || (b.Hurt >> p & 1) != 0 || MathF.Abs(v.Pos.Y - f.Pos.Y) > 2.5f) continue;
                    if (Beside(v.Pos, a.Shape == AttackShape.Charge ? was : f.Pos, f.Pos) > wide + (a.Shape == AttackShape.Charge ? 0.4f : 0f)) continue;
                    b.Hurt |= 1ul << p;
                    Vec off = v.Pos - f.Pos; off.Y = 0f;
                    off = off.LengthSquared() > 1e-4f ? Vec.Normalize(off) : way;
                    Blow(f, b.Attack, p, v.Pos, a.Shape == AttackShape.Charge ? off * 6f + new Vec(0f, 3f, 0f) : default, f.Traits.Grazes > 0 && Grazed(f, a.Shape, in v, wide));
                }
            // and a rush ends where it meets somebody
            if (l > 0.01f && a.Shape == AttackShape.Charge && World.Short(f, f.Pos, way) is > 0f and var met) { f.Pos = Vec.Lerp(f.Pos, b.From, Math.Min(1f, met / Math.Max(0.01f, Vec.Distance(f.Pos, b.From)))); ends = true; }
            if (ends) b.MoveEnd = 0;
        }

        Vec Away(Foe f, int p)
        {
            Vec d = World.Players[p].Pos - f.Pos; d.Y = 0f;
            return d.LengthSquared() > 1e-4f ? Vec.Normalize(d) : Ahead(f.Yaw);
        }

        bool Reaches(Foe f, int p, float range, float half)
        {
            ref var v = ref World.Players[p];
            if (!v.Here) return false;
            Vec d = v.Pos - f.Pos;
            if (MathF.Abs(d.Y) > 2.5f) return false;
            d.Y = 0f;
            float far = d.Length();
            if (far > range + 0.45f) return false;
            if (far > 0.5f && MathF.Abs(FoeWorld.Off(FoeWorld.YawTo(d, f.Yaw) - f.Yaw)) > half) return false;
            return World.Open(f.Pos + new Vec(0f, 1.1f, 0f), v.Pos + new Vec(0f, 1.1f, 0f)); // not through a wall
        }

        /// <summary>Not right under its leap, or not running when it runs them over.</summary>
        static bool Grazed(Foe f, AttackShape shape, in PlayerView v, float wide)
        {
            Vec d = shape == AttackShape.Leap ? v.Pos - f.Pos : v.Vel;
            float least = shape == AttackShape.Leap ? wide * 0.5f : FoeCast.Running;
            bool within = d.X * d.X + d.Z * d.Z < least * least;
            return shape == AttackShape.Leap ? !within : within;
        }

        void Blow(Foe f, int attack, int seat, Vec at, Vec push, bool grazes = false)
        {
            int damage = grazes ? f.Traits.Grazes : f.Traits.Hits[attack].damage;
            if (f.Traits.Punishes(attack))
            {
                // Whoever has stopped running by the time it lands is spared the worst.
                Vec v = World.Players[seat].Vel; v.Y = 0f;
                var a = f.Profile.Attacks[attack];
                float least = Math.Max(a.LeastSpeed, a.LeastClosing) * 0.8f;
                if (v.LengthSquared() < least * least) damage = f.Traits.Spared;
            }
            Add(new FoeEvent { Kind = FoeEventKind.Blow, Foe = (ushort)f.Id, Seat = (sbyte)seat, Attack = (byte)attack, Amount = damage, At = at + new Vec(0f, 1f, 0f), To = push });
        }

        // ------------------------------------------------------------------ bullets

        void Bullets()
        {
            for (int i = _bulletCount - 1; i >= 0; i--)
            {
                ref var b = ref _bullets[i];
                float step = Math.Min(b.Speed * Dt, b.Left);
                bool wall = Stops(b.At, b.Way, step, out float far);
                if (!wall) far = step;
                Vec end = b.At + b.Way * far;
                int hit = -1;
                float first = float.MaxValue;
                for (int p = 0; p < World.Players.Length; p++)
                {
                    ref var v = ref World.Players[p];
                    if (!v.Here) continue;
                    float tall = Tall(in v);
                    Vec low = v.Pos + new Vec(0f, BodyRadius, 0f), high = v.Pos + new Vec(0f, tall - BodyRadius * 0.6f, 0f);
                    if (FoeShape.Capsule(b.At, b.Way, low, high, BodyRadius + b.Thick, out float t) && t <= far) { if (t < first) { first = t; hit = p; } }
                    else if ((b.Heard >> p & 1) == 0)
                    {
                        // The closest it comes to the head, once it has gone by.
                        Vec to = high - b.At;
                        float along = Vec.Dot(to, b.Way);
                        if (along < 0f || along > far || (to - b.Way * along).LengthSquared() > Whizz * Whizz) continue;
                        b.Heard |= 1ul << p;
                        Add(new FoeEvent { Kind = FoeEventKind.Passed, Foe = (ushort)b.Foe, Seat = (sbyte)p, At = b.At + b.Way * along, To = b.Way });
                    }
                }
                var by = Find(b.Foe);
                if (hit >= 0 && by != null) Blow(by.Foe, b.Attack, hit, World.Players[hit].Pos, default);
                else if (hit < 0 && wall) Add(new FoeEvent { Kind = FoeEventKind.Struck, Foe = (ushort)b.Foe, Seat = -1, At = end, To = b.Way });
                b.At = end; b.Left -= far;
                if (hit >= 0 || wall || b.Left <= 0f) _bullets[i] = _bullets[--_bulletCount];
            }
        }

        bool Stops(Vec from, Vec way, float step, out float far)
        {
            far = step;
            if (_solids != null)
            {
                if (!_solids.Ray(from, way, step, out var touch)) return false;
                far = touch.Far;
                return true;
            }
            if (World.Map.Clear(from, from + way * step)) return false;
            // The plan only says yes or no: halve the way until it is near enough.
            float open = 0f, shut = step;
            for (int i = 0; i < 6; i++) { float mid = (open + shut) * 0.5f; if (World.Map.Clear(from, from + way * mid)) open = mid; else shut = mid; }
            far = open;
            return true;
        }

        static float Tall(in PlayerView v) => v.Tall > 0f ? v.Tall : 1.8f;

        // ------------------------------------------------------------------ fire

        void Throw(Foe f)
        {
            if (_flaskCount == _flasks.Length) return;
            int lands = _tick + Math.Max(Hz / 2, (int)(Vec.Distance(f.Pos, f.ThrowAt) / FlaskSpeed * Hz));
            _flasks[_flaskCount++] = new Flask { Foe = f.Id, To = f.ThrowAt, Lands = lands };
            Add(new FoeEvent { Kind = FoeEventKind.Threw, Foe = (ushort)f.Id, Seat = -1, At = f.Pos + new Vec(0f, 1.9f, 0f), To = f.ThrowAt, Tick = lands });
        }

        void Flasks()
        {
            for (int i = _flaskCount - 1; i >= 0; i--)
            {
                var k = _flasks[i];
                if (_tick < k.Lands) continue;
                _flasks[i] = _flasks[--_flaskCount];
                if (_poolCount == _pools.Length) continue;
                int ends = _tick + (int)(FireSeconds * Hz);
                _pools[_poolCount++] = new Pool { Foe = k.Foe, At = k.To, Ends = ends, Next = _tick + 12 };
                Add(new FoeEvent { Kind = FoeEventKind.Fire, Foe = (ushort)k.Foe, Seat = -1, At = k.To, Tick = ends, Speed = FireAcross });
            }
        }

        void Burn()
        {
            for (int i = _poolCount - 1; i >= 0; i--)
            {
                ref var k = ref _pools[i];
                if (_tick >= k.Ends) { _pools[i] = _pools[--_poolCount]; continue; }
                if (_tick < k.Next) continue;
                k.Next = _tick + FireEvery;
                for (int p = 0; p < World.Players.Length; p++)
                    if (World.Players[p].Here && InFire(in k, World.Players[p].Pos))
                        Add(new FoeEvent { Kind = FoeEventKind.Blow, Foe = (ushort)k.Foe, Seat = (sbyte)p, Attack = 255, Amount = FireDamage, At = World.Players[p].Pos });
                foreach (var f in World.Foes)
                    if (!f.Dead && InFire(in k, f.Pos)) Tell(FoeEventKind.Burnt, f, f.Pos, FireDamage);
            }
        }

        static bool InFire(in Pool k, Vec at) => at.Y > k.At.Y - 0.7f && at.Y < k.At.Y + 1.2f && (at.X - k.At.X) * (at.X - k.At.X) + (at.Z - k.At.Z) * (at.Z - k.At.Z) < FireAcross * FireAcross;

        // ------------------------------------------------------------------ small things

        static Vec Ahead(float yaw) { float a = yaw * (MathF.PI / 180f); return new Vec(MathF.Sin(a), 0f, MathF.Cos(a)); }

        /// <summary>Metres over the ground from a place to the stretch from a to b.</summary>
        static float Beside(Vec p, Vec a, Vec b)
        {
            p.Y = a.Y = b.Y = 0f;
            Vec d = b - a;
            float l = d.LengthSquared(), k = l > 1e-6f ? Math.Clamp(Vec.Dot(p - a, d) / l, 0f, 1f) : 0f;
            return Vec.Distance(p, a + d * k);
        }

        void Tell(FoeEventKind kind, Foe f, Vec at, int amount = 0) => Add(new FoeEvent { Kind = kind, Foe = (ushort)f.Id, Seat = -1, At = at, Amount = amount });

        void Add(in FoeEvent e)
        {
            if (_eventCount == _events.Length) Array.Resize(ref _events, _events.Length * 2); // never in an ordinary tick
            _events[_eventCount++] = e;
        }
    }
}
