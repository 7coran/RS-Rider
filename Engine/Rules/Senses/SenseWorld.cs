using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Skills;

namespace Sapien.Senses
{
    /// <summary>
    /// The server's side of the tracking skills: once a tick it follows who walked where and who was loud, runs the skills, and puts what
    /// they find on the boards of those who earned it. The numbers are in <see cref="SenseRules"/>. It listens to the fight and passes everything on.
    /// </summary>
    public sealed class SenseWorld : IFightWatcher
    {
        /// <summary>Somebody a party can see for now.</summary>
        struct Sighting
        {
            public Body Who;
            public int Party, Until, LostAt;
            /// <summary>Called out: lasts while a party member sees them. Otherwise an eye saw them.</summary>
            public bool Called;
        }
        struct Heard { public Body Who; public Vector3 At; public bool Shot; }
        struct Strike { public Body By; public Vector3 At; }
        sealed class Steps { public Vector3 At; public float Walked; public int Tick; }

        /// <summary>Ticks between looks: ten a second. How many places of a trail are shown at most.</summary>
        const int Slow = 6, TrailMarks = 12;
        /// <summary>Creatures walk aloud above this (m/s); above the other nobody walks, they were put somewhere.</summary>
        const float CreatureQuiet = 1.1f, Jumped = 40f;
        const float Dt = 1f / 60f;

        readonly Fight _fight;
        readonly IFightWatcher _next;
        readonly List<Body> _players = new(), _gone = new();
        readonly List<Sighting> _seen = new();
        readonly List<Heard> _noises = new();
        readonly List<Strike> _strikes = new();
        readonly Dictionary<Body, Steps> _steps = new();
        readonly Dictionary<int, Body> _flying = new();
        readonly ushort _salt;

        /// <summary>Whether somebody's feet are in water: no trail leads through it.</summary>
        public Func<Vector3, bool> Wet = _ => false;

        /// <summary>From now on it hears what happens in this fight.</summary>
        public SenseWorld(Fight fight, ushort salt = 0)
        {
            (_fight, _next, _salt) = (fight, fight.Watcher, salt);
            fight.Watcher = this;
        }

        public void Join(Body player)
        {
            player.Senses = new() { WasAt = player.Feet };
            _players.Add(player);
        }

        public void Leave(Body player)
        {
            _players.Remove(player);
            _seen.RemoveAll(s => s.Who == player);
            foreach (var p in _players) if (p.Senses.Hounded == player) p.Senses.Hounded = null;
            player.Senses = null;
        }

        /// <summary>A number for somebody, the same as long as they are here and never 0. It is not their own, so that a mark does not say who it is.</summary>
        ushort NumberOf(Body who) => (ushort)((uint)(who.Id * 40503) ^ _salt | 1u);

        /// <summary>Before the fight's own step: what it says during that one is worked through in the next.</summary>
        public void Step(int tick)
        {
            bool listening = false;
            foreach (var p in _players)
            {
                Pins(p, tick);
                Follow(p, tick);
                listening |= tick < p.Senses.HarkUntil;
            }
            if (listening) CreatureSteps(tick);
            foreach (var p in _players)
            {
                var s = p.Senses;
                if (tick < s.HarkUntil) Listen(p, tick);
                if (tick < s.HoundUntil && tick % 30 == 0) ShowTrail(p, tick);
                if (tick < s.DowseUntil && tick % 15 == 0) PointAtKey(p, tick);
                if (tick % 30 == 0 && p.Seat.Kit.Loadout.HasPassive(SkillIds.WaryEyes)) Beware(p, tick);
            }
            _noises.Clear();
            if (tick % Slow == 0) { Eyes(tick); Sightings(tick); _strikes.Clear(); }
            _now = tick;
            Each(_players.Count, _sweeping ??= i =>
            {
                var s = _players[i].Senses;
                SenseBoard.Sweep(ref s.Board, _now);
                if (s.Board.Warning != 0 && _now >= s.Board.WarnUntil) s.Board.Warning = 0;
                if (SenseSlots.Same(in s.Board, in s.Mine)) return;
                s.Mine = s.Board;
                s.Version++;
            });
        }
        int _now;
        System.Action<int> _sweeping;
        /// <summary>See <see cref="Fight.Each"/>.</summary>
        public System.Action<int, System.Action<int>> Each = (n, one) => { for (int i = 0; i < n; i++) one(i); };

        // ------------------------------------------------------------------ the skills

        void Use(Body p, ushort skill, Vector3 at, Vector3 way, int tick)
        {
            var s = p.Senses;
            float lasts = 0f;
            var result = SenseResult.Working;
            switch (skill)
            {
                case SkillIds.CallOut:
                    if (Aimed(p, at, way, tick) is not { } target) { result = SenseResult.NoTarget; break; }
                    lasts = SenseRules.CallSeconds;
                    See(target, p.Party, tick + SenseRules.Ticks(lasts), true);
                    target.Senses?.Warn(SenseWarning.Marked, tick);
                    Sightings(tick);
                    break;
                case SkillIds.Hark:
                    lasts = SenseRules.HarkSeconds;
                    s.HarkUntil = tick + SenseRules.Ticks(lasts);
                    break;
                case SkillIds.Bloodhound:
                    s.Hounded = Freshest(p, tick);
                    if (s.Hounded == null) { result = SenseResult.NothingThere; break; }
                    lasts = SenseRules.HoundSeconds;
                    s.HoundUntil = tick + SenseRules.Ticks(lasts);
                    ShowTrail(p, tick);
                    break;
                case SkillIds.Veil:
                    lasts = SenseRules.VeilSeconds;
                    s.Board.VeilUntil = tick + SenseRules.Ticks(lasts);
                    s.Trail.Clear();
                    ushort me = NumberOf(p);
                    foreach (var o in _players) if (o != p) SenseBoard.Forget(ref o.Senses.Board, me);
                    _seen.RemoveAll(x => x.Who == p);
                    break;
                case SkillIds.Glimmer:
                    if (Glimmer(p, tick)) lasts = SenseRules.GlimmerSeconds; else result = SenseResult.NothingThere;
                    break;
                case SkillIds.Dowse:
                    lasts = SenseRules.DowseSeconds;
                    s.DowseUntil = tick + SenseRules.Ticks(lasts);
                    if (!PointAtKey(p, tick)) { result = SenseResult.NothingThere; s.DowseUntil = 0; lasts = 0f; }
                    break;
                default: return;
            }
            (s.Board.Skill, s.Board.Result, s.Board.SkillTick, s.Board.SkillUntil) = (skill, result, tick, tick + SenseRules.Ticks(lasts));
        }

        /// <summary>The enemy nearest to the crosshair, in plain sight.</summary>
        Body Aimed(Body p, Vector3 point, Vector3 way, int tick)
        {
            var eye = Head(p);
            var to = point - eye;
            if (to.LengthSquared() > 1f) way = Vector3.Normalize(to);
            Body best = null;
            float bestOff = 0.07f; // about four degrees
            foreach (var b in _fight.Bodies)
            {
                if (!Living(b) || !Foes(p, b)) continue;
                to = b.Centre - eye;
                float along = Vector3.Dot(to, way);
                if (along < 1f || along > SenseRules.CallReach) continue;
                float off = MathF.Max(0f, (to - way * along).Length() - 0.5f) / along;
                if (off >= bestOff || Veiled(b, tick) || !Sees(eye, b, tick)) continue;
                (bestOff, best) = (off, b);
            }
            return best;
        }

        Body Freshest(Body p, int tick)
        {
            var at = p.Feet;
            Body best = null;
            int age = int.MaxValue;
            foreach (var o in _players)
            {
                if (o == p || o.Party == p.Party) continue;
                int i = o.Senses.Trail.Find(at.X, at.Y, at.Z, SenseRules.HoundPick, tick);
                if (i < 0 || tick - o.Senses.Trail[i].Tick >= age) continue;
                (age, best) = (tick - o.Senses.Trail[i].Tick, o);
            }
            return best;
        }

        void ShowTrail(Body p, int tick)
        {
            if (p.Senses.Hounded is not { } o) { p.Senses.HoundUntil = 0; return; }
            var at = p.Feet;
            var trail = o.Senses.Trail;
            Span<int> ages = stackalloc int[TrailMarks];
            int n = trail.Piece(trail.Find(at.X, at.Y, at.Z, SenseRules.HoundPick, tick), at.X, at.Z, SenseRules.HoundShow, tick, ages);
            for (int i = 0; i < n; i++)
            {
                ref readonly var s = ref trail[ages[i]];
                Put(p, SenseKind.Scent, new(s.X, s.Y, s.Z), ScentTrail.Freshness(tick - s.Tick), (ushort)(i + 1), tick, p.Senses.HoundUntil, tick);
            }
            if (Vector3.DistanceSquared(o.Feet, at) < SenseRules.HoundWarn * SenseRules.HoundWarn) o.Senses.Warn(SenseWarning.Hunted, tick);
        }

        static RaidZone Inside(Body p) => p.Goods?.Raid is { Mine.Inside: true, Zone: { } zone } ? zone : null;
        static Vector3 Place(RaidZone zone, int container) { var s = zone.Layout.Stands(container, zone.Hoard.Seed); return new(s.X, s.Y, s.Z); }

        bool Glimmer(Body p, int tick)
        {
            if (Inside(p) is not { } zone) return false;
            var at = p.Feet;
            int end = tick + SenseRules.Ticks(SenseRules.GlimmerSeconds);
            bool any = false;
            for (int i = 0; i < zone.Layout.Containers.Length; i++)
                if (zone.Hoard.IsThere(i)) any |= Shine(p, zone, zone.Hoard.Find(i + 1), Place(zone, i), at, tick, end);
            for (int i = 0; i < RaidHoard.MaxLoose; i++)
                if (zone.Hoard.GetLoose(i) is { } e) any |= Shine(p, zone, e, new(e.X, e.Y, e.Z), at, tick, end);
            return any;
        }

        bool Shine(Body p, RaidZone zone, RaidHoard.Entry e, Vector3 where, Vector3 from, int tick, int end)
        {
            if (e == null || Vector3.DistanceSquared(where, from) > SenseRules.GlimmerReach * SenseRules.GlimmerReach) return false;
            int best = -1;
            for (int i = 0; i < e.Stash.Count; i++) if (!e.Stash.Items[i].IsEmpty) best = Math.Max(best, (int)RaidLoot.RarityOf(in e.Stash.Items[i]));
            if (best < 0) return false;
            foreach (var o in _players) if (o.Party == p.Party && Inside(o) == zone) Put(o, SenseKind.Loot, where, (byte)best, e.Id, tick, end, tick);
            return true;
        }

        /// <summary>Which way the nearest key is, in a container, on the floor or on somebody.</summary>
        bool PointAtKey(Body p, int tick)
        {
            if (Inside(p) is not { } zone) return false;
            Vector3 at = p.Feet, best = default;
            float near = SenseRules.DowseReach;
            Body holder = null;
            void Nearer(Vector3 where, Body who)
            {
                float d = Vector3.Distance(where, at);
                if (d < near) (near, best, holder) = (d, where, who);
            }
            for (int i = 0; i < zone.Layout.Containers.Length; i++)
                if (zone.Hoard.IsThere(i) && HoldsKey(zone.Hoard.Find(i + 1))) Nearer(Place(zone, i), null);
            for (int i = 0; i < RaidHoard.MaxLoose; i++)
                if (zone.Hoard.GetLoose(i) is { } e && HoldsKey(e)) Nearer(new(e.X, e.Y, e.Z), null);
            foreach (var o in _players)
                if (o.Party != p.Party && Inside(o) == zone && !o.Dead && !Veiled(o, tick) && CarriesKey(in o.Goods.Raid.Mine)) Nearer(o.Feet, o);
            if (near >= SenseRules.DowseReach) return false;
            holder?.Senses.Warn(SenseWarning.Humming, tick);
            // a new use counts from now; what follows only moves it
            SenseBoard.Put(ref p.Senses.Board, new SenseMark
            {
                X = (short)SenseRules.Sixteenth(best.X - at.X, best.Z - at.Z), Y = (short)Math.Clamp((int)MathF.Round((best.Y - at.Y) / 6f), -1, 1),
                Kind = (byte)SenseKind.Key, Level = (byte)SenseRules.Band(near), About = 1, Start = p.Senses.DowseUntil - SenseRules.Ticks(SenseRules.DowseSeconds), End = p.Senses.DowseUntil,
            }, tick);
            return true;
        }

        static bool IsKey(in Item it) => !it.IsEmpty && ItemCatalog.Get(it).Type == ItemType.Key;
        static bool HoldsKey(RaidHoard.Entry e)
        {
            for (int i = 0; e != null && i < e.Stash.Count; i++) if (IsKey(in e.Stash.Items[i])) return true;
            return false;
        }
        static bool CarriesKey(in RaidGoods g)
        {
            for (int i = 0; i < RaidDesk.BodyAt; i++) if (IsKey(g.Carried(i))) return true;
            return false;
        }

        // ------------------------------------------------------------------ pins

        /// <summary>One pin a player, on the maps of their party.</summary>
        void Pins(Body p, int tick)
        {
            ref var input = ref p.Seat.Input;
            if (!PinEdit.IsPin(input.EditIndex) || input.EditValue == p.Senses.Board.PinAck) return;
            p.Senses.Board.PinAck = input.EditValue;
            ushort about = NumberOf(p);
            PinEdit.Unpack(input.EditValue, out int x, out int z, out int floor);
            foreach (var o in _players)
            {
                if (o.Party != p.Party) continue;
                if (input.EditIndex == PinEdit.Clear) SenseBoard.Drop(ref o.Senses.Board, SenseKind.Pin, about);
                else Put(o, SenseKind.Pin, new(x, 0f, z), (byte)floor, about, tick, tick + SenseRules.Ticks(SenseRules.PinSeconds), tick);
            }
        }

        // ------------------------------------------------------------------ steps, trails and noises

        void Follow(Body p, int tick)
        {
            var s = p.Senses;
            Vector3 at = p.Feet, went = (at - s.WasAt) with { Y = 0f };
            s.WasAt = at;
            float d = went.Length();
            s.Speed = d / Dt;
            if (s.Veiled(tick) || p.Dead) { s.Walked = 0f; return; }
            bool grounded = p.Seat.State.Motor.Grounded;
            if (grounded && tick % 6 == 0) s.Trail.Walk(at.X, at.Y, at.Z, Wet(at), tick);
            if (!grounded || s.Speed >= Jumped) return;
            if (s.Speed < SenseRules.QuietSpeed) { s.Walked = SenseRules.Stride * 0.5f; return; }
            s.Walked += d;
            if (s.Walked < SenseRules.Stride) return;
            s.Walked = 0f;
            _noises.Add(new() { Who = p, At = at });
        }

        void CreatureSteps(int tick)
        {
            foreach (var b in _fight.Bodies)
            {
                if (b.Seat != null || b.Side != Side.Monsters || !Living(b)) continue;
                if (!_steps.TryGetValue(b, out var w)) _steps[b] = w = new() { At = b.Place, Tick = tick };
                var went = (b.Place - w.At) with { Y = 0f };
                bool fresh = tick - w.Tick <= 2;
                (w.At, w.Tick) = (b.Place, tick);
                float d = went.Length(), speed = d / Dt;
                if (!fresh || speed < CreatureQuiet || speed > Jumped) continue;
                w.Walked += d;
                if (w.Walked < SenseRules.Stride) continue;
                w.Walked = 0f;
                _noises.Add(new() { Who = b, At = b.Place });
            }
            if (tick % 600 != 0) return;
            foreach (var (b, w) in _steps) if (tick - w.Tick > 60) _gone.Add(b);
            foreach (var b in _gone) _steps.Remove(b);
            _gone.Clear();
        }

        void Listen(Body p, int tick)
        {
            var at = p.Feet;
            float reach = SenseRules.HarkReachAt(p.Senses.Speed);
            foreach (var n in _noises)
            {
                if (_fight.Allies(p, n.Who)) continue;
                var d = n.At - at;
                float far = SenseRules.SoundDistance(d.X, d.Y, d.Z);
                if (far <= reach)
                    Put(p, n.Shot ? SenseKind.Shot : SenseKind.Step, new(SenseRules.Rough(n.At.X, far), n.At.Y, SenseRules.Rough(n.At.Z, far)), 0, NumberOf(n.Who), tick,
                        tick + SenseRules.Ticks(SenseRules.HarkMarkSeconds), tick);
            }
        }

        /// <summary>A shot: heard by whoever listens, and the end of a veil.</summary>
        void Loud(Body by, Vector3 from, int tick)
        {
            Unveil(by, tick);
            if (by != null) _noises.Add(new() { Who = by, At = from, Shot = true });
        }
        static void Unveil(Body who, int tick) { if (who?.Senses is { } s && s.Veiled(tick)) s.Board.VeilUntil = tick; }

        // ------------------------------------------------------------------ eyes, traps and sightings

        void Eyes(int tick)
        {
            var things = _fight.Things;
            for (int i = 0; i < things.Length; i++)
            {
                var t = things[i];
                if (t.Kind != PlacedKind.WatchingEye || !t.Stands(tick) || t.Abroad != null || t.By == null) continue;
                if (Broken(t)) { _fight.TakeAway(i, tick); continue; }
                if (tick < t.Start + 30) continue; // opens after half a second
                var eye = t.A + t.B * 0.25f;
                foreach (var b in _fight.Bodies)
                {
                    if (!Living(b) || !Foes(t.By, b)) continue;
                    if (Vector3.DistanceSquared(b.Feet, t.A) < SenseRules.EyeCrush * SenseRules.EyeCrush || Vector3.DistanceSquared(b.Centre, eye) < SenseRules.EyeCrush * SenseRules.EyeCrush) { _fight.TakeAway(i, tick); break; }
                    if (Vector3.DistanceSquared(b.Centre, eye) > SenseRules.EyeReach * SenseRules.EyeReach || Veiled(b, tick) || !Sees(eye, b, tick)) continue;
                    See(b, t.By.Party, tick + SenseRules.Ticks(SenseRules.EyeMarkSeconds), false);
                }
            }
        }

        /// <summary>A shot of somebody else has struck there since the last look.</summary>
        bool Broken(Placed eye)
        {
            foreach (var s in _strikes) if (Vector3.DistanceSquared(s.At, eye.A) < SenseRules.EyeBreaks * SenseRules.EyeBreaks && !_fight.Allies(s.By, eye.By)) return true;
            return false;
        }

        void See(Body who, int party, int until, bool called)
        {
            for (int i = 0; i < _seen.Count; i++)
            {
                var s = _seen[i];
                if (s.Who != who || s.Party != party) continue;
                s.Until = Math.Max(s.Until, until);
                s.Called |= called;
                _seen[i] = s;
                return;
            }
            _seen.Add(new() { Who = who, Party = party, Until = until, Called = called });
        }

        void Sightings(int tick)
        {
            for (int i = _seen.Count - 1; i >= 0; i--)
            {
                var s = _seen[i];
                bool gone = !Living(s.Who) || _fight.Find(s.Who.Id) != s.Who || Veiled(s.Who, tick), over = gone || tick >= s.Until;
                if (!over && s.Called)
                {
                    bool seen = false;
                    foreach (var p in _players)
                    {
                        if (p.Party != s.Party || p.Dead || Vector3.DistanceSquared(s.Who.Centre, Head(p)) > SenseRules.CallReach * SenseRules.CallReach || !Sees(Head(p), s.Who, tick)) continue;
                        seen = true;
                        break;
                    }
                    if (seen) s.LostAt = 0; else if (s.LostAt == 0) s.LostAt = tick;
                    // half a second behind a pillar does not lose them
                    over = s.LostAt != 0 && tick - s.LostAt > 30;
                    _seen[i] = s;
                }
                if (over) _seen.RemoveAt(i);
                ushort about = NumberOf(s.Who);
                foreach (var p in _players)
                {
                    if (p.Party != s.Party) continue;
                    if (over) SenseBoard.Drop(ref p.Senses.Board, SenseKind.Called, about); // what is seen no longer stands in the way of where it was last
                    if (gone) continue;
                    if (over) Put(p, SenseKind.LastSeen, s.Who.Feet, 0, about, tick, tick + SenseRules.Ticks(SenseRules.LastSeenSeconds), tick);
                    else if (s.LostAt == 0) Put(p, SenseKind.Called, s.Who.Feet, 0, about, s.Until - SenseRules.Ticks(SenseRules.CallSeconds), s.Until + 30, tick);
                }
            }
        }

        void Beware(Body p, int tick)
        {
            var things = _fight.Things;
            for (int i = 0; i < things.Length; i++)
            {
                var t = things[i];
                if (t.Kind is not (PlacedKind.SnareTrap or PlacedKind.WatchingEye) || !t.Stands(tick) || t.By == null || _fight.Allies(p, t.By)) continue;
                if (Vector3.DistanceSquared(t.A, p.Feet) > SenseRules.WaryReach * SenseRules.WaryReach) continue;
                Put(p, t.Kind == PlacedKind.SnareTrap ? SenseKind.Snare : SenseKind.Eye, t.A, 0, (ushort)(i + 1), tick, tick + 60, tick);
            }
        }

        // ------------------------------------------------------------------ sight

        /// <summary>Whom a tracking skill is about. In a city, where nobody can be hurt, all others count.</summary>
        bool Foes(Body p, Body b) => !_fight.Allies(p, b);
        /// <summary>People and creatures, not what only stands there.</summary>
        static bool Living(Body b) => !b.Dead && b.Kind != BodyKind.Rock && (b.Side is Side.Players or Side.Monsters);
        static bool Veiled(Body b, int tick) => b.Senses?.Veiled(tick) == true;
        static Vector3 Head(Body b) => b.Feet + Vector3.UnitY * b.Shape.Head;

        /// <summary>Nothing solid and no smoke between an eye and somebody's chest.</summary>
        bool Sees(Vector3 eye, Body who, int tick)
        {
            var to = who.Centre;
            if (!_fight.Clear(eye, to)) return false;
            var d = to - eye;
            float far = MathF.Max(d.LengthSquared(), 1e-4f);
            foreach (var t in _fight.Things)
            {
                if (t.Kind != PlacedKind.Smoke || !t.Stands(tick)) continue;
                var c = t.A + Vector3.UnitY;
                if (Vector3.DistanceSquared(eye + d * Math.Clamp(Vector3.Dot(c - eye, d) / far, 0f, 1f), c) < t.B.X * t.B.X * 0.8f) return false;
            }
            return true;
        }

        static void Put(Body p, SenseKind kind, Vector3 at, byte level, ushort about, int start, int end, int now) =>
            SenseBoard.Put(ref p.Senses.Board, new SenseMark { X = SenseMark.Pack(at.X), Y = SenseMark.Pack(at.Y), Z = SenseMark.Pack(at.Z), Kind = (byte)kind, Level = level, About = about, Start = start, End = end }, now);

        // ------------------------------------------------------------------ what the fight says

        public void Sense(Body by, ushort skill, Vector3 at, Vector3 way) { _next.Sense(by, skill, at, way); if (by.Senses != null) Use(by, skill, at, way, _fight.Tick); }
        public void ShotLeft(int number, in ShotLaunch shot, int tick)
        {
            _next.ShotLeft(number, in shot, tick);
            if (_fight.Find(shot.Who) is not { } by) return;
            _flying[number] = by;
            // one that bounced off something leaves again there: only its start is a sound
            if (Vector3.DistanceSquared(shot.From, by.Centre) < 16f) Loud(by, shot.From, tick);
        }
        public void ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick)
        {
            _next.ShotEnded(number, at, normal, how, tick);
            if (_flying.Remove(number, out var by)) _strikes.Add(new() { By = by, At = at });
        }
        public void Round(Body by, Vector3 to, Body hit, int tick)
        {
            _next.Round(by, to, hit, tick);
            Loud(by, by.Centre, tick);
            _strikes.Add(new() { By = by, At = to });
        }
        public void Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick) { _next.Hurt(by, who, amount, in info, marks, tick); if (by != who) Unveil(by, tick); }
        public void Healed(Body by, Body who, int amount, int tick) => _next.Healed(by, who, amount, tick);
        public void Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick) => _next.Channelled(by, from, to, skill, untilTick, tick);
        public void Placed(int slot, in Placed thing, int tick) => _next.Placed(slot, in thing, tick);
        public void Noise(Body by, Vector3 at, float carries) => _next.Noise(by, at, carries);
        public void Summon(Body by, string kind, int count, float seconds, Vector3 at) => _next.Summon(by, kind, count, seconds, at);
        public void Command(Body by, Vector3 to) => _next.Command(by, to);
        public void Twisted(Body by, Body who, Twists.FightMarks marks, int tick) => _next.Twisted(by, who, marks, tick);
        public void CloseCall(Body who, int tick) => _next.CloseCall(who, tick);
    }
}
