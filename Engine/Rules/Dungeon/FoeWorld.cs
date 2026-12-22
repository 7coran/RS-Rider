using System;
using System.Collections.Generic;
using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>A player as creatures perceive them.</summary>
    public struct PlayerView
    {
        /// <summary>Inside the dungeon and alive.</summary>
        public bool Here;
        public Vec Pos, Vel;
        /// <summary>Where they look: degrees, clockwise from north.</summary>
        public float Yaw;
        /// <summary>How well they show, 0 in the dark to 1 under a lamp, where the owner has worked it out; otherwise the plan's lamps are asked.</summary>
        public bool LightKnown;
        /// <summary>Goes for one of the smugglers: they neither see nor hear an enemy in this one.</summary>
        public bool Friend;
        public float Light;
        /// <summary>Metres from the feet to the crown (0 = standing).</summary>
        public float Tall;
    }

    /// <summary>
    /// The mind of a dungeon's creatures, on the server. Ways, sight, hearing and cover come from the plan
    /// (<see cref="DungeonMap"/>, <see cref="DungeonNav"/>, <see cref="CoverMap"/>), so the same code runs in the game
    /// and in Tests/DungeonCore for thousands of minutes at a time.
    ///
    /// Each creature thinks ten times a second, or twice where no player is near, and is moved every tick by
    /// <see cref="Drive"/>. It knows only what it saw, heard or was told: groups share news by shouting, which
    /// other groups hear too. No allocations while running.
    /// </summary>
    public sealed partial class FoeWorld
    {
        public const int Hz = 60;
        const float EyeHeight = 1.6f, ChestHeight = 1.1f;

        public readonly DungeonPlan Plan;
        public readonly DungeonMap Map;
        /// <summary>For people, and for the Warden's wide body.</summary>
        public readonly DungeonNav Nav, WideNav;
        public readonly CoverMap Cover;
        public readonly PlayerView[] Players;
        public readonly List<Foe> Foes = new List<Foe>(96);
        public readonly List<Squad> Squads = new List<Squad>(40);
        /// <summary>Raised for each bark (sound, subtitles, tests).</summary>
        public Action<Foe, Bark> Barked;
        /// <summary>Creatures within this distance of a player think at full rate.</summary>
        public float FullRateWithin = 75f;

        /// <summary>Somewhere to be, with something to do there.</summary>
        public struct Place
        {
            public Vec At;
            public float Yaw;
            public FoePastime Does;
            public short Room;
            /// <summary>Far view, for a lookout.</summary>
            public float View;
        }
        public readonly Place[] Places;

        uint _rng;
        int _ids;   // the first is 1: a body in the news with 0 is no creature
        public int Tick { get; private set; }

        public FoeWorld(DungeonPlan plan, int players, uint seed)
        {
            Plan = plan;
            Map = new DungeonMap(plan);
            Nav = new DungeonNav(Map, 0.5f, 1.8f);
            WideNav = new DungeonNav(Map, 1f, 2.7f);
            Cover = new CoverMap(Nav);
            Players = new PlayerView[players];
            _rng = seed == 0 ? 0x9E3779B9u : seed;
            Places = FindPlaces();
            _visitCover = VisitCover;
        }

        // ------------------------------------------------------------------ chance

        internal float Chance()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216f;
        }
        internal float Between(float a, float b) => a + (b - a) * Chance();
        internal int Below(int n) => Math.Min(n - 1, (int)(Chance() * n));
        static int Ticks(float seconds) => (int)(seconds * Hz);

        // ------------------------------------------------------------------ places

        Place[] FindPlaces()
        {
            var list = new List<Place>();
            foreach (var l in Plan.loot)
            {
                float a = l.yaw * MathF.PI / 180f;
                Vec chest = new Vec(l.at[0], l.at[1], l.at[2]), p = chest + new Vec(MathF.Sin(a), 0f, MathF.Cos(a)) * 1.1f;
                int r = Nav.Near(ref p, 1.8f, true);
                if (r >= 0) list.Add(new Place { At = p, Yaw = YawTo(chest - p, l.yaw + 180f), Does = FoePastime.Searching, Room = Nav.Rects[r].Room });
            }
            foreach (var set in new[] { Plan.exits, Plan.levers })
                foreach (var l in set)
                {
                    float a = l.yaw * MathF.PI / 180f;
                    Vec p = new Vec(l.at[0], l.at[1], l.at[2]) + new Vec(MathF.Sin(a), 0f, MathF.Cos(a)) * 1.6f;
                    int r = Nav.Near(ref p, 2.5f, true);
                    if (r >= 0) list.Add(new Place { At = p, Yaw = l.yaw, Does = FoePastime.Watching, Room = Nav.Rects[r].Room });
                }
            // Standing room: about one place for every 50 square metres, so nowhere stays empty for ever.
            for (int k = 0; k < Plan.rooms.Length; k++)
            {
                var room = Plan.rooms[k];
                if (room.kind is "in" or "yard") continue;      // a yard is somewhere to follow to, not to stroll to
                float w = room.rect[2] - room.rect[0], d = room.rect[3] - room.rect[1];
                int nx = Math.Max(1, (int)MathF.Round(w / 8f)), nz = Math.Max(1, (int)MathF.Round(d / 8f));
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        Vec p = new Vec(room.rect[0] + (i + 0.3f + 0.4f * Chance()) * w / nx, room.y, room.rect[1] + (j + 0.3f + 0.4f * Chance()) * d / nz);
                        int r = Nav.Near(ref p, 2f, true);
                        if (r < 0 || Nav.Rects[r].Room != k || MathF.Abs(p.Y - room.y) > 0.5f) continue;
                        list.Add(new Place { At = p, Yaw = Chance() * 360f, Does = FoePastime.Looking, Room = (short)k });
                    }
            }
            for (int i = 0; i < list.Count; i++)
            {
                var q = list[i];
                float sum = 0f, best = 0f;
                for (int a = 0; a < 12; a++)
                {
                    float t = a * MathF.PI / 6f, far = OpenFor(q.At + new Vec(0f, EyeHeight, 0f), new Vec(MathF.Sin(t), 0f, MathF.Cos(t)), 40f);
                    sum += far;
                    if (far > best) { best = far; if (q.Does != FoePastime.Searching) q.Yaw = t * 180f / MathF.PI; }
                }
                q.View = best + sum / 24f;
                list[i] = q;
            }
            return list.ToArray();
        }

        /// <summary>How far one can see that way, in steps of 4 m.</summary>
        float OpenFor(Vec eye, Vec dir, float most)
        {
            for (float d = 4f; d <= most; d += 4f) if (!Map.Clear(eye, eye + dir * d)) return d - 4f;
            return most;
        }

        // ------------------------------------------------------------------ who is here

        public Squad AddSquad(Faction faction, Vec home, float roams)
        {
            var s = new Squad(Players.Length) { Id = Squads.Count, Faction = faction, Home = home, Spot = home, Roams = roams };
            Squads.Add(s);
            return s;
        }

        public Foe Add(FoeTraits traits, Squad squad, Vec at, float yaw, bool asleep = false)
        {
            var nav = NavOf(traits);
            nav.Near(ref at, 8f, true);
            var f = new Foe(++_ids, traits, Players.Length)
            {
                Squad = squad, Pos = at, Yaw = yaw, Mood = asleep ? FoeMood.Asleep : FoeMood.Calm, Bandages = traits.Bandages,
                Brain = MobBrain.Create((uint)(_ids * 7919 + 13), Tick), WatchPos = at, WatchTick = Tick, NextThink = Tick + _ids % 6, Post = traits.BestRange > 25f,
                Rounds = traits.Magazine, Flasks = traits.FlaskOneIn > 0 && _ids % traits.FlaskOneIn == 0 ? 1 : 0,
            };
            squad.Members.Add(f);
            Foes.Add(f);
            return f;
        }

        /// <summary>Everybody gone, for a new run.</summary>
        public void Clear() { Foes.Clear(); Squads.Clear(); }

        public void Remove(Foe f) { Foes.Remove(f); f.Squad?.Members.Remove(f); }

        /// <summary>A player is gone for good; the next one with this number is somebody nobody knows.</summary>
        public void Forget(int player)
        {
            foreach (var s in Squads) s.Traces[player] = new Trace { Tick = -1000000 };
            foreach (var f in Foes)
            {
                f.Aware[player] = 0f;
                if (f.Target == player) f.Target = -1;
                if (f.NoiseFrom == player) { f.NoiseFrom = -1; f.NoiseStrength = 0f; }     // nobody's noise any more
                if (f.NewsWho == player) f.NewsWho = -1;
            }
        }

        internal DungeonNav NavOf(FoeTraits t) => t.Wide ? WideNav : Nav;

        // ------------------------------------------------------------------ the tick

        /// <summary>Once per server tick, after <see cref="Players"/> has been filled and before any <see cref="Drive"/>.</summary>
        public void Step(int tick)
        {
            Tick = tick;
            for (int i = 0; i < Foes.Count; i++)
            {
                var f = Foes[i];
                if (f.Dead || tick < f.NextThink) continue;
                bool near = false;
                for (int p = 0; p < Players.Length && !near; p++) near = Players[p].Here && Vec.DistanceSquared(Players[p].Pos, f.Pos) < FullRateWithin * FullRateWithin;
                bool awake = near || f.Mood is not (FoeMood.Calm or FoeMood.Asleep);
                f.NextThink = tick + (awake ? 6 : 30);
                Think(f, awake ? 0.1f : 0.5f);
            }
        }

        /// <summary>
        /// One tick of one creature: decides on attacks (the shared <see cref="MobBrain"/>), walks, turns. The owner
        /// carries out what the decision asks for (strikes, bolts, death) and may set <see cref="Foe.Pos"/> itself
        /// while a charge or leap carries the body (<paramref name="carried"/>).
        /// </summary>
        public MobDecision Drive(Foe f, bool broken, bool pinned, float haste, bool carried)
        {
            if (f.Dead && f.Mood != FoeMood.Dead) Died(f);
            Handle(f);
            pinned |= Tick < f.UpAt;
            bool on = f.Target >= 0 && Players[f.Target].Here;
            Vec to = on ? Players[f.Target].Pos - f.Pos : default;
            float far = MathF.Sqrt(to.X * to.X + to.Z * to.Z);
            if (!carried) Turns(f);
            // It does not need to know where anybody is to ring its bell.
            bool tolls = on && !carried && Rings(f);
            var n = new MobSenses
            {
                Tick = Tick, X = f.Pos.X, Z = f.Pos.Z, HomeX = f.Pos.X, HomeZ = f.Pos.Z, HealthFraction = f.Health, Dead = f.Dead,
                TargetValid = on && f.Brain.TargetId == f.Target + 1, TargetDistance = far, CandidateId = on ? f.Target + 1 : 0, CandidateDistance = far,
                Broken = broken, Pinned = pinned, HoldFire = !tolls && (!on || !f.MayStrike || f.OnLink || carried || Tick < f.UpAt || far > KnifeReach && (f.ReloadEnds > 0 || f.Pressed > Pinned && f.Traits.Style == FoeStyle.Gunman)),
            };
            if (on)
            {
                Vec v = Players[f.Target].Vel;
                n.TargetSpeed = DungeonPlan.In(Plan.calm, Players[f.Target].Pos.X, Players[f.Target].Pos.Y, Players[f.Target].Pos.Z) ? 0f : Planar(v);
                n.TargetClosing = far > 0.1f ? -(v.X * to.X + v.Z * to.Z) / far : 0f;
            }
            if (on && f.Brain.TargetId != 0 && f.Brain.TargetId != f.Target + 1 && f.Brain.State == MobState.Chase) { f.Brain.TargetId = f.Target + 1; n.TargetValid = true; }
            var d = MobBrain.Step(ref f.Brain, f.Profile, in n);
            if (d.Has(MobEvents.Strike)) { f.Strikes++; f.Shots++; Spend(f, d.Attack); }
            // What can kill a runner outright is called out first.
            if (d.Has(MobEvents.AttackStarted) && f.Traits.Punishes(d.Attack)) Say(f, f.Traits.Style == FoeStyle.Gunman ? Bark.Whistle : Bark.Contact, 0f);
            f.Speed = 0f;
            if (f.Dead || carried) return d;
            bool rooted = f.Brain.State is MobState.Windup or MobState.Recover or MobState.Staggered;
            if (!rooted || f.OnLink) Move(f, pinned ? 0f : haste);
            else { f.WatchPos = f.Pos; f.WatchTick = Tick; }
            // While winding up it keeps its aim on somebody it can see, slower than a player can sidestep.
            float turn = rooted ? 150f : f.Mood is FoeMood.Calm ? 220f : 420f;
            if (f.Brain.State is MobState.Recover or MobState.Staggered) turn = 0f;
            Vec look = rooted && on ? to : f.Looks ? f.LookAt - f.Pos : f.Speed > 0.1f ? _went : default;
            if (look.X * look.X + look.Z * look.Z > 0.01f) f.Yaw = Turn(f.Yaw, YawTo(look, f.Yaw), turn / Hz);
            return d;
        }

        /// <summary>
        /// Where a bolt at somebody's chest is sent. A common shot is off by a little, more from afar, and guesses how far
        /// they will have got; a <paramref name="steady"/> one goes exactly where they will be if they keep running as
        /// they are, so a turn, a stop or a wall saves them and nothing else does.
        /// </summary>
        public Vec AimAt(Vec from, Vec chest, Vec vel, float speed, bool steady, float pressed = 0f, float light = 0.6f)
        {
            float far = Vec.Distance(from, chest);
            vel.Y *= 0.3f;
            if (steady)
            {
                float t = far / Math.Max(1f, speed);
                for (int i = 0; i < 3; i++) t = Vec.Distance(from, chest + vel * t) / Math.Max(1f, speed);
                return chest + vel * t + new Vec(Between(-0.12f, 0.12f), Between(-0.12f, 0.12f), Between(-0.12f, 0.12f));
            }
            float off = (0.1f + far * 0.022f) * (1f + 1.6f * pressed) * (1.3f - 0.5f * light) /* a lamp in the hand is something to aim at */ + Planar(vel) * 0.05f; // whoever runs is hard to hit
            return chest + vel * (far / Math.Max(1f, speed) * Between(0.35f, 1.05f)) + new Vec(Between(-off, off), Between(-off, off) * 0.6f, Between(-off, off));
        }

        internal static float YawTo(Vec d, float otherwise) => d.X * d.X + d.Z * d.Z < 1e-5f ? otherwise : MathF.Atan2(d.X, d.Z) * (180f / MathF.PI);

        static float Turn(float from, float to, float most)
        {
            float d = Off(to - from);
            return from + Math.Clamp(d, -most, most);
        }

        /// <summary>An angle brought between -180 and 180.</summary>
        internal static float Off(float a) { a %= 360f; return a > 180f ? a - 360f : a < -180f ? a + 360f : a; }

        // ------------------------------------------------------------------ walking

        Vec _went;

        /// <summary>Sets out for a place. Cheap to call every thought: it only looks for a new way when the goal has moved.</summary>
        bool GoTo(Foe f, Vec goal, float pace, float danger = 0f, Vec from = default)
        {
            f.Pace = pace;
            float moved = Vec.DistanceSquared(goal, f.Goal);
            // A place on a bench or a sloping floor lies a little over the feet that stand on it: only what is more than a step up is somewhere else.
            Vec left = goal - f.Pos;
            float over = Math.Max(0f, MathF.Abs(left.Y) - 0.6f);
            if (!f.OnLink && left.X * left.X + left.Z * left.Z + over * over < (f.Going ? 0.0025f : 0.2f)) { f.Goal = goal; Halt(f); return true; }
            if (f.Going && moved < 0.25f) return true;
            if (f.Going && moved < 9f && Tick - f.PathTick < 18) return true;
            if (f.OnLink) return true;
            f.Goal = goal;
            f.PathTick = Tick;
            var rules = f.Traits.Ways;
            if (danger > 0f) { rules.Danger = from; rules.DangerRadius = danger; }
            f.Going = NavOf(f.Traits).Find(f.Pos, goal, in rules, f.Path);
            if (f.Going) f.NoWay = 0; else f.NoWay++;
            if (f.Going && f.Path.Done) { f.Going = false; return true; }
            f.WatchPos = f.Pos; f.WatchTick = Tick;
            return f.Going;
        }

        void Halt(Foe f) { if (!f.OnLink) { f.Going = false; f.Path.Clear(); } }

        bool Arrived(Foe f) => !f.Going && !f.OnLink;

        void Move(Foe f, float haste)
        {
            _went = default;
            const float dt = 1f / Hz;
            if (f.OnLink) { Link(f, dt); return; }
            if (!f.Going) { Crowd(f, default, dt); Apart(f, 0f); return; }
            float step = f.Pace * haste * dt, whole = step;
            var nav = NavOf(f.Traits);
            if (step <= 0f) return;
            Vec start = f.Pos, at = f.Pos;
            while (step > 0f && !f.Path.Done)
            {
                Vec c = f.Path.At[f.Path.Next];
                if (f.Path.How[f.Path.Next] != StepKind.Walk)
                {
                    f.Pos = at;
                    f.LinkHow = f.Path.How[f.Path.Next]; f.LinkFrom = at; f.LinkTo = c; f.LinkT = 0f;
                    float up = c.Y - at.Y;
                    f.LinkEnd = f.LinkHow == StepKind.Ladder ? Math.Max(0.4f, Vec.Distance(at, c) / 1.9f) : f.LinkHow == StepKind.Climb ? 0.75f : Math.Max(0.35f, MathF.Sqrt(2f * -up / 20f) + 0.15f);
                    f.Path.Next++;
                    return;
                }
                float dx = c.X - at.X, dz = c.Z - at.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (d <= step) { at = new Vec(c.X, c.Y, c.Z); step -= d; f.Path.Next++; continue; }
                at.X += dx / d * step; at.Z += dz / d * step;
                step = 0f;
            }
            int r = nav.At(new Vec(at.X, start.Y, at.Z));
            if (r < 0) r = nav.At(at);
            if (r >= 0) at.Y = nav.Rects[r].YAt(at.X, at.Z);
            else
            {
                // Pushed off its line and the straight way on is through a corner: slide along, or look again.
                Vec a = new Vec(at.X, start.Y, start.Z), b = new Vec(start.X, start.Y, at.Z);
                int ra = nav.At(a), rb = nav.At(b);
                if (ra >= 0 && MathF.Abs(at.X - start.X) > 1e-4f) { at = a; at.Y = nav.Rects[ra].YAt(a.X, a.Z); }
                else if (rb >= 0 && MathF.Abs(at.Z - start.Z) > 1e-4f) { at = b; at.Y = nav.Rects[rb].YAt(b.X, b.Z); }
                else { at = start; if (Tick - f.PathTick > 12) Again(f, nav); }
            }
            f.Pos = at;
            _went = at - start;
            Crowd(f, _went, dt);
            Apart(f, whole);
            f.Speed = MathF.Sqrt(_went.X * _went.X + _went.Z * _went.Z) * Hz;
            if (f.Path.Done) { f.Going = false; f.WatchPos = f.Pos; f.WatchTick = Tick; f.StuckRow = 0; return; }
            if (Tick - f.WatchTick < Ticks(1.5f)) return;
            if (Vec.DistanceSquared(f.Pos, f.WatchPos) < 0.16f && haste > 0.3f)
            {
                f.Stuck++;
                if (++f.StuckRow >= 3) { f.StuckRow = 0; f.Rescued++; nav.Near(ref f.Pos, 6f, true); Halt(f); }
                else Again(f, nav);
            }
            else f.StuckRow = 0;
            f.WatchPos = f.Pos; f.WatchTick = Tick;
        }

        void Again(Foe f, DungeonNav nav)
        {
            f.PathTick = Tick;
            Vec from = f.Pos;
            if (nav.Near(ref from, 2f) >= 0) f.Pos = from;
            f.Going = nav.Find(f.Pos, f.Goal, f.Traits.Ways, f.Path);
        }

        void Link(Foe f, float dt)
        {
            f.LinkT += dt;
            float t = Math.Min(1f, f.LinkT / f.LinkEnd);
            Vec p = Vec.Lerp(f.LinkFrom, f.LinkTo, t);
            if (f.LinkHow == StepKind.Climb) p.Y = f.LinkFrom.Y + (f.LinkTo.Y - f.LinkFrom.Y) * Math.Min(1f, t * 1.6f);
            else if (f.LinkHow == StepKind.Drop) p.Y = f.LinkFrom.Y + (f.LinkTo.Y - f.LinkFrom.Y) * t * t;
            _went = p - f.Pos;
            f.Pos = p;
            f.Speed = f.LinkHow == StepKind.Ladder ? 1.9f : 3f;
            f.WatchPos = p; f.WatchTick = Tick;
            if (t < 1f) return;
            f.LinkEnd = 0f;
            if (f.Path.Done) f.Going = false;
        }

        /// <summary>How near its middle comes to an enemy's: a hand less than a player may come to it (<see cref="Player.Bystanders"/>), or both would push.</summary>
        public static float KeepOf(Foe f) => Player.Bystanders.KeepOf(FoeShape.Build(f.Traits.Kind).wide) - 0.05f;

        /// <summary>It does not walk into those it fights, and gives way when one of them stands in it: no quicker than a slow step, and what it just walked.</summary>
        void Apart(Foe f, float walked)
        {
            float keep = KeepOf(f);
            for (int i = 0; i < Players.Length; i++)
            {
                ref readonly var v = ref Players[i];
                if (!v.Here) continue;
                float x = f.Pos.X - v.Pos.X, z = f.Pos.Z - v.Pos.Z, d = x * x + z * z;
                if (d >= keep * keep || d < 1e-4f || MathF.Abs(f.Pos.Y - v.Pos.Y) > 1.6f) continue;
                d = MathF.Sqrt(d);
                float by = MathF.Min(keep - d, walked + 1.5f / Hz) / d;
                Vec p = f.Pos + new Vec(x * by, 0f, z * by);
                var nav = NavOf(f.Traits);
                int r = nav.At(p);
                if (r < 0) continue;
                p.Y = nav.Rects[r].YAt(p.X, p.Z);
                f.Pos = p;
            }
        }

        /// <summary>A rush or a leap that would end inside an enemy ends in front of them: how far back along its way that is, in metres.</summary>
        public float Short(Foe f, Vec at, Vec way)
        {
            float keep = KeepOf(f), back = 0f;
            for (int i = 0; i < Players.Length; i++)
            {
                ref readonly var v = ref Players[i];
                if (!v.Here || MathF.Abs(v.Pos.Y - at.Y) > 1.6f) continue;
                float x = v.Pos.X - at.X, z = v.Pos.Z - at.Z, along = x * way.X + z * way.Z, beside = x * x + z * z - along * along;
                // whoever it has gone past, or passes by, does not stop it
                if (beside < keep * keep && MathF.Sqrt(keep * keep - beside) is var half && along < half && along > -0.3f) back = MathF.Max(back, half - along);
            }
            return back;
        }

        /// <summary>Bodies give way to each other. Sideways only, never enough to hold anybody up in a doorway.</summary>
        void Crowd(Foe f, Vec going, float dt)
        {
            if (((Tick + f.Id) & 1) != 0) return;
            float px = 0f, pz = 0f;
            var mates = f.Squad.Members;
            for (int i = 0; i < mates.Count; i++)
            {
                var o = mates[i];
                if (o == f || o.Dead) continue;
                float dx = f.Pos.X - o.Pos.X, dz = f.Pos.Z - o.Pos.Z, d2 = dx * dx + dz * dz;
                if (d2 > 1.2f || MathF.Abs(f.Pos.Y - o.Pos.Y) > 1f) continue;
                float d = MathF.Sqrt(d2);
                if (d < 0.02f) { dx = (f.Id & 1) == 0 ? 0.02f : -0.02f; dz = 0.01f; d = 0.0224f; }
                float push = (1.1f - d) / 1.1f;
                px += dx / d * push; pz += dz / d * push;
            }
            if (px == 0f && pz == 0f) return;
            float g = MathF.Sqrt(going.X * going.X + going.Z * going.Z);
            if (g > 1e-4f)
            {
                float along = (px * going.X + pz * going.Z) / (g * g);
                if (along < 0f) { px -= along * going.X; pz -= along * going.Z; }
            }
            Vec p = f.Pos + new Vec(px, 0f, pz) * (dt * 2f * 1.6f);
            var nav = NavOf(f.Traits);
            int r = nav.At(p);
            if (r < 0) return;
            p.Y = nav.Rects[r].YAt(p.X, p.Z);
            f.Pos = p;
        }

        // ------------------------------------------------------------------ noise and news

        /// <summary>
        /// A player made a noise that carries so many metres along the rooms (through stone, a third of that).
        /// Loud ones that everybody should know of (the winch) pass a large number.
        /// </summary>
        public void Noise(int player, Vec at, float carries)
        {
            bool spread = false;
            float reach = carries * 1.7f;
            for (int i = 0; i < Foes.Count; i++)
            {
                var f = Foes[i];
                if (f.Dead || Tick < f.DeafUntil || Spares(f, player)) continue;
                float straight = Vec.Distance(f.Pos, at), mine = carries * f.Traits.Hearing;
                if (straight > reach || straight > mine) continue;
                if (!spread) { spread = true; Nav.Spread(at, reach); }
                float d = Math.Min(Nav.Heard(Nav.At(f.Pos), f.Pos, out Vec via), straight * 3f);
                if (d >= mine) continue;
                float strength = 1f - d / mine;
                if (carries >= Shots && d < f.Squad.Answers) f.ShotStrength = strength;
                if (strength <= f.NoiseStrength) continue;
                f.NoiseStrength = strength;
                f.NoiseFrom = player;
                // The further off, the vaguer.
                float blur = d < 8f ? 0.5f : d * 0.18f;
                f.NoiseAt = at + new Vec(Between(-blur, blur), 0f, Between(-blur, blur));
                // vague, but not in the next house
                if (!Open(at + s_eye, f.NoiseAt + s_eye)) f.NoiseAt = at + (f.NoiseAt - at) * 0.1f;
            }
        }

        /// <summary>What carries so far is shooting.</summary>
        const float Shots = 50f;

        bool Spares(Foe f, int player) => player >= 0 && Players[player].Friend && f.Traits.Faction == Faction.Smugglers;

        /// <summary>How far a running step carries on the floor here (a little less than players hear each other).</summary>
        public float StepCarries(Vec at)
        {
            int r = Nav.At(at);
            return r < 0 ? 16f : Nav.Rects[r].Water ? 28f : Nav.Rects[r].Bones ? 26f : 16f;
        }

        /// <summary>Where a charge or a leap towards a place ends: as far as the floor goes on, at most so far.</summary>
        public Vec Reach(Foe f, Vec to, float most, bool through)
        {
            Vec d = to - f.Pos; d.Y = 0f;
            float l = d.Length();
            if (l < 0.05f) return f.Pos;
            d /= l;
            float far = through ? most : Math.Min(most, l);
            var nav = NavOf(f.Traits);
            Vec at = f.Pos;
            for (float s = 0.3f; s <= far + 0.01f; s += 0.3f)
            {
                Vec p = f.Pos + d * s; p.Y = at.Y;
                int r = nav.At(p);
                if (r < 0 || !nav.InMain(r) || f.Traits.Ways.Dry < 0f && !nav.Rects[r].Water) break;
                p.Y = nav.Rects[r].YAt(p.X, p.Z);
                at = p;
            }
            return at;
        }

        void Say(Foe f, Bark what, float quietFor = 2f)
        {
            if (!f.Traits.Talks && what is not (Bark.Rise or Bark.Toll) || Tick - f.BarkTick < Ticks(quietFor) && f.Bark != Bark.None) return;
            f.Bark = what; f.BarkTick = Tick;
            Barked?.Invoke(f, what);
        }

        /// <summary>Shouts where an enemy is. Its own people within earshot know; other groups of the same kind may come.</summary>
        void Shout(Foe f, int player, Vec at, float carries, Bark what)
        {
            Say(f, what, 1f);
            Nav.Spread(f.Pos, carries);
            for (int i = 0; i < Foes.Count; i++)
            {
                var o = Foes[i];
                if (o == f || o.Dead || o.Traits.Faction != f.Traits.Faction || o.Mood == FoeMood.Asleep && f.Traits.Talks) continue;
                if (Vec.DistanceSquared(o.Pos, f.Pos) > carries * carries) continue;
                float d = Nav.Heard(Nav.At(o.Pos), o.Pos, out _);
                if (d > carries) continue;
                bool own = o.Squad == f.Squad;
                if (!own && (o.Mood is FoeMood.Fighting or FoeMood.Withdrawing || o.Traits.Nerve < 0.35f + Chance() * 0.5f)) continue;
                if (o.NewsWho >= 0) continue;
                o.NewsWho = player; o.NewsAt = at;
                o.NewsTick = Tick + Ticks(Between(0.25f, 0.6f) + d / 40f + (own ? 0f : Between(0.5f, 2f)));
            }
        }

        /// <summary>Somebody hurt it. Call after its health went down.</summary>
        public void Hurt(Foe f, int player)
        {
            if (f.Dead) return;
            f.HurtTick = Tick;
            f.Nervous = 1f;
            if (player < 0 || Spares(f, player) || Tick < f.DeafUntil) return;
            Vec at = Players[player].Pos;
            bool sees = Sees(f, player);
            float blur = sees ? 0f : Math.Min(8f, Vec.Distance(at, f.Pos) * 0.2f);
            f.Aware[player] = Math.Max(f.Aware[player], sees ? 1f : 0.8f);
            Learn(f.Squad, player, at + new Vec(Between(-blur, blur), 0f, Between(-blur, blur)), default, sees);
            if (Chance() < 0.4f) Say(f, Bark.Hurt);
            if (f.Mood is not (FoeMood.Fighting or FoeMood.Withdrawing or FoeMood.Stalking)) Engage(f, player, true);
            f.NextThink = Math.Min(f.NextThink, Tick + 2);
        }

        void Died(Foe f)
        {
            f.Mood = FoeMood.Dead;
            f.MayStrike = false; f.Target = -1; f.Cover = -1;
            Halt(f);
            f.LinkEnd = 0f;
            foreach (var m in f.Squad.Members)
            {
                if (m.Mate == f) m.Mate = null;
                if (m.Dead) continue;
                if (Vec.DistanceSquared(m.Pos, f.Pos) > 30f * 30f || !Map.Clear(m.Pos + new Vec(0f, EyeHeight, 0f), f.Pos + new Vec(0f, 0.6f, 0f))) continue;
                m.Nervous = 1f;
                Say(m, Bark.ManDown, 1f);
                if (m.Mood is FoeMood.Calm) StartWary(m, f.Pos, 0.8f);
            }
            if (f.Squad.Flanker == f) f.Squad.Flanker = null;
        }

        void Learn(Squad s, int player, Vec at, Vec vel, bool sure)
        {
            if (player < 0) return;       // a noise whose maker has left since
            ref Trace t = ref s.Traces[player];
            if (!sure && t.Sure && Tick - t.Tick < Ticks(1.5f)) return;
            t.Pos = at; t.Vel = vel; t.Tick = Tick; t.Sure = sure;
            float moved = sure ? 2.5f : 6f; // what is only heard is vague
            if (Vec.DistanceSquared(at, t.SatAt) > moved * moved) { t.SatAt = at; t.Sat = Tick; }
        }
    }
}
