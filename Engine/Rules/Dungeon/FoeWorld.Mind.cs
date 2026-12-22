using System;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    // Senses, and what a creature does while nobody is fighting: rounds, pastimes, noises, searching.
    public sealed partial class FoeWorld
    {
        static readonly Vec s_eye = new Vec(0f, EyeHeight, 0f), s_chest = new Vec(0f, ChestHeight, 0f);

        static float Planar(Vec d) => MathF.Sqrt(d.X * d.X + d.Z * d.Z);

        /// <summary>Whether nothing stands between two points, where the place has something better to ask than its plan of boxes: they see exactly what can see them.</summary>
        public Func<Vec, Vec, bool> Eyes;

        internal bool Open(Vec from, Vec to) => Eyes != null ? Eyes(from, to) : Map.Clear(from, to);
        bool Sees(Foe f, int player) => Open(f.Pos + s_eye, Players[player].Pos + s_eye) || Open(f.Pos + s_eye, Players[player].Pos + s_chest);

        void Think(Foe f, float dt)
        {
            f.Nervous = Math.Max(0f, f.Nervous - dt / 90f);
            if (f.Target >= 0 && !Players[f.Target].Here) Lose(f);
            int seen = Sense(f, dt);
            if (seen >= 0) Learn(f.Squad, seen, Players[seen].Pos, Players[seen].Vel, true);

            if (f.NewsWho >= 0 && Tick >= f.NewsTick) Told(f);
            if (f.NoiseStrength > 0f) { if (!Answer(f)) Listen(f); f.NoiseStrength = f.ShotStrength = 0f; }

            if (seen >= 0 && f.Mood is not (FoeMood.Fighting or FoeMood.Withdrawing or FoeMood.Stalking)) Engage(f, seen, true);
            switch (f.Mood)
            {
                case FoeMood.Asleep: Halt(f); break;
                case FoeMood.Calm: Calm(f); break;
                case FoeMood.Wary: Wary(f); break;
                case FoeMood.Investigating: Investigate(f); break;
                case FoeMood.Fighting: Fight(f); break;
                case FoeMood.Hunting: Hunt(f); break;
                case FoeMood.Withdrawing: Withdraw(f); break;
                case FoeMood.Stalking: Stalk(f); break;
            }
        }

        // ------------------------------------------------------------------ senses

        /// <summary>Looks at every player. Returns the nearest one it is sure of now, or -1.</summary>
        int Sense(Foe f, float dt)
        {
            var t = f.Traits;
            int best = -1;
            float bestD = float.MaxValue;
            bool alert = f.Mood is not (FoeMood.Calm or FoeMood.Asleep);
            f.SeesTarget = false;
            for (int p = 0; p < Players.Length; p++)
            {
                ref PlayerView v = ref Players[p];
                ref float aware = ref f.Aware[p];
                if (!v.Here || Spares(f, p)) { aware = 0f; continue; }
                Vec d = v.Pos - f.Pos;
                float far = d.Length();
                if (far > t.Sight * 1.15f && far >= t.Feels) { aware = Math.Max(0f, aware - dt * (alert ? 0.12f : 0.3f)); continue; }
                // The dark hides: without a lamp one is made out at less than half as far.
                float light = v.LightKnown ? v.Light : Map.Light(v.Pos);
                float reach = (alert ? t.Sight * 1.15f : t.Sight) * (0.45f + 0.55f * light);
                bool feels = far < t.Feels, sees = false;
                if (far < reach || feels)
                {
                    float off = MathF.Abs(Off(YawTo(d, f.Yaw) - f.Yaw)), half = alert ? Math.Max(t.HalfAngle, 80f) : t.HalfAngle;
                    if (feels || off < half || p == f.Target && off < 110f) sees = Sees(f, p);
                    if (sees && !feels)
                    {
                        float moving = Planar(v.Vel);
                        float seconds = t.NoticeNear + (t.NoticeFar - t.NoticeNear) * MathF.Pow(far / reach, 1.4f);
                        seconds *= 1.7f - 0.7f * light;
                        if (moving < 0.5f) seconds *= 1.5f; else if (moving > 5f) seconds *= 0.75f;
                        if (off > half * 0.6f) seconds *= 1.6f;
                        if (alert) seconds *= 0.35f; else seconds *= 1f - 0.4f * f.Nervous;
                        aware += dt / Math.Max(0.05f, seconds);
                    }
                    else if (sees) aware = 1f;
                }
                if (!sees) { aware = Math.Max(0f, aware - dt * (alert ? 0.12f : 0.3f)); continue; }
                if (aware < 1f)
                {
                    // Half seen: it stops and stares before it is sure.
                    if (aware > 0.45f && f.Mood == FoeMood.Calm) { StartWary(f, v.Pos, aware); f.NoiseFrom = p; }
                    continue;
                }
                aware = 1f;
                if (p == f.Target) { f.SeesTarget = true; f.SeenTick = Tick; bestD = far * 0.6f < bestD ? far * 0.6f : bestD; if (bestD == far * 0.6f) best = p; }
                else if (far < bestD) { bestD = far; best = p; }
                Learn(f.Squad, p, v.Pos, v.Vel, true);
            }
            return best;
        }

        void Listen(Foe f)
        {
            var t = f.Traits;
            if (t.Style == FoeStyle.Listener)
            {
                if (f.NoiseFrom < 0) return;
                Learn(f.Squad, f.NoiseFrom, f.NoiseAt, default, f.NoiseStrength > 0.55f);
                if (f.Mood != FoeMood.Fighting && f.NoiseFrom >= 0 && Players[f.NoiseFrom].Here) { if (f.Mood == FoeMood.Calm) Say(f, Bark.Toll, 6f); Engage(f, f.NoiseFrom, false); }
                else if (f.NoiseFrom != f.Target && f.NoiseStrength > 0.7f) f.Target = f.NoiseFrom;
                f.SeenTick = Tick;
                return;
            }
            switch (f.Mood)
            {
                case FoeMood.Asleep:
                    if (f.NoiseStrength > 0.45f) Wake(f, f.NoiseFrom);
                    break;
                case FoeMood.Calm:
                    if (f.NoiseStrength < 0.12f * (1f - f.Nervous)) break;
                    if (t.Style == FoeStyle.Stalker && f.NoiseFrom >= 0) { Learn(f.Squad, f.NoiseFrom, f.NoiseAt, default, false); Engage(f, f.NoiseFrom, false); break; }
                    StartWary(f, f.NoiseAt, f.NoiseStrength);
                    break;
                case FoeMood.Wary:
                    if (Vec.DistanceSquared(f.NoiseAt, f.SearchAt) <= 9f) break;
                    f.SearchAt = f.LookAt = f.NoiseAt;
                    // Noise after noise gives a moment more to listen, but it never pins somebody to the spot.
                    f.Until = Math.Max(f.Until, Math.Min(Tick + Ticks(1f), f.MoodTick + Ticks(4f)));
                    break;
                case FoeMood.Investigating:
                    if (Vec.DistanceSquared(f.NoiseAt, f.SearchAt) <= 9f) break;
                    f.SearchAt = f.LookAt = f.NoiseAt;
                    if (Tick - f.MoodTick < Ticks(30f)) f.Tactic = Tactic.None; // looking about here: go there instead
                    break;
                case FoeMood.Hunting:
                    Learn(f.Squad, f.NoiseFrom, f.NoiseAt, default, false);
                    f.Until = Math.Max(f.Until, Tick + Ticks(8f));
                    // Somebody over its head or behind the wall: it has looked here already, so it goes on looking elsewhere instead of standing still for every step it hears.
                    if (Vec.DistanceSquared(f.NoiseAt, f.Pos) < 16f && Looked(f.Squad, f.NoiseAt)) break;
                    f.SearchAt = Beside(f, f.NoiseAt, f.NoiseAt); f.Tactic = Tactic.Search;
                    break;
                case FoeMood.Fighting:
                case FoeMood.Stalking:
                    if (!f.SeesTarget && f.NoiseFrom >= 0) Learn(f.Squad, f.NoiseFrom, f.NoiseAt, default, false);
                    break;
            }
        }

        /// <summary>
        /// Shots near enough are not one more noise to send somebody to: there is a fight, and everybody who hears it goes there, at a run
        /// as long as it is far. Only a lookout stays where it can see.
        /// </summary>
        bool Answer(Foe f)
        {
            if (f.ShotStrength <= 0f || !f.Traits.Talks || f.Post || f.NoiseFrom < 0 || !Players[f.NoiseFrom].Here) return false;
            if (f.Mood is not (FoeMood.Calm or FoeMood.Wary or FoeMood.Investigating)) return false;
            Learn(f.Squad, f.NoiseFrom, f.NoiseAt, default, false);
            f.Nervous = 1f; f.Target = f.NoiseFrom;
            StartHunt(f);
            f.SearchAt = Beside(f, f.NoiseAt, f.NoiseAt);
            // Not all in the same moment, and not in one line.
            f.UpAt = Math.Max(f.UpAt, Tick + Ticks(0.2f + 0.35f * (f.Id % 4)));
            return true;
        }

        void Told(Foe f)
        {
            int who = f.NewsWho;
            f.NewsWho = -1;
            if (!Players[who].Here) return;
            f.Nervous = 1f;
            if (Tick - f.Squad.Traces[who].Tick > Ticks(0.5f)) Learn(f.Squad, who, f.NewsAt, default, false);
            if (f.Mood == FoeMood.Asleep) { Wake(f, who); return; }
            if (f.Mood is FoeMood.Calm or FoeMood.Wary or FoeMood.Investigating or FoeMood.Hunting) Engage(f, who, false);
        }

        // ------------------------------------------------------------------ calm

        void StartWary(Foe f, Vec at, float strength)
        {
            if (f.Mood is not (FoeMood.Calm or FoeMood.Hunting)) { f.LookAt = f.SearchAt = at; return; }
            Set(f, FoeMood.Wary);
            Halt(f);
            f.SearchAt = f.LookAt = at; f.Looks = true;
            f.Pastime = FoePastime.None; f.Mate = null;
            f.Until = Tick + Ticks(Between(0.9f, 1.8f) * (1.3f - 0.6f * strength));
            Say(f, Bark.WhatWasThat);
        }

        void Set(Foe f, FoeMood mood)
        {
            f.Mood = mood; f.MoodTick = Tick; f.Tactic = Tactic.None; f.MayStrike = false; f.Looks = false; f.Cover = -1;
            if (mood is FoeMood.Calm or FoeMood.Wary or FoeMood.Investigating or FoeMood.Hunting) { if (mood != FoeMood.Hunting) f.Target = -1; }
            if (mood != FoeMood.Calm) { f.Pastime = FoePastime.None; f.Mate = null; }
            if (mood == FoeMood.Calm) { f.Place = -1; f.Until = 0; Array.Clear(f.Aware, 0, f.Aware.Length); }
        }

        void Wary(Foe f)
        {
            f.LookAt = f.SearchAt; f.Looks = true;
            if (Tick < f.Until) return;
            // One or two go and look; the others keep still and cover them.
            int going = 0;
            foreach (var m in f.Squad.Members) if (m != f && !m.Dead && m.Mood == FoeMood.Investigating) going++;
            if (going >= (f.GroupSize > 3 ? 2 : 1) || f.Post) { if (Tick < f.Until + Ticks(5f)) return; Set(f, FoeMood.Calm); return; }
            Set(f, FoeMood.Investigating);
        }

        void Investigate(Foe f)
        {
            if (f.Tactic != Tactic.Look)
            {
                bool way = GoTo(f, f.SearchAt, f.Traits.Wary);
                f.Looks = false;
                if (way && !Arrived(f) && Tick - f.MoodTick < Ticks(30f)) return;
                f.Tactic = Tactic.Look; f.Peeks = way ? 3 : 1; f.Until = Tick;
                Halt(f);
            }
            if (Tick < f.Until) { f.Looks = true; return; }
            if (f.Peeks-- <= 0) { f.Nervous = Math.Max(f.Nervous, 0.6f); Say(f, Bark.AllClear); Set(f, FoeMood.Calm); return; }
            LookAbout(f);
            f.Until = Tick + Ticks(Between(1f, 1.9f));
        }

        /// <summary>Turns to one of the open sides.</summary>
        void LookAbout(Foe f)
        {
            float best = -1f;
            for (int i = 0; i < 3; i++)
            {
                float a = (f.Yaw + Between(40f, 320f)) * MathF.PI / 180f;
                Vec dir = new Vec(MathF.Sin(a), 0f, MathF.Cos(a));
                float far = OpenFor(f.Pos + s_eye, dir, 24f);
                if (far <= best) continue;
                best = far;
                f.LookAt = f.Pos + dir * 5f;
            }
            f.Looks = true;
        }

        void Wake(Foe f, int by)
        {
            Say(f, Bark.Rise, 0.5f);
            foreach (var m in f.Squad.Members)
            {
                if (m.Dead || m.Mood != FoeMood.Asleep || m != f && Vec.DistanceSquared(m.Pos, f.Pos) > 144f) continue;
                Set(m, FoeMood.Hunting);
                m.UpAt = Tick + Ticks(m == f ? 1.1f : 1.3f + 0.25f * (m.Id % 4));
                m.Until = Tick + Ticks(m.Traits.SearchSeconds);
                if (by >= 0 && Players[by].Here)
                {
                    if (Tick - m.Squad.Traces[by].Tick > 6) Learn(m.Squad, by, m == f && f.NoiseStrength > 0f ? f.NoiseAt : Players[by].Pos, default, false);
                    Engage(m, by, false);
                }
            }
        }

        void Calm(Foe f)
        {
            var s = f.Squad;
            if (s.Leader == f) Lead(s);
            if (f.Pastime != FoePastime.None)
            {
                if (Tick < f.Until) { Pass(f); return; }
                f.Pastime = FoePastime.None; f.Mate = null; f.Looks = false;
                if (f.Dormant > 0 && --f.Dormant == 0) { Set(f, FoeMood.Asleep); return; }
                f.Place = -1;
            }
            if (s.Round != null) { Patrol(f, s); return; }
            if (f.Place < 0)
            {
                f.Place = PickPlace(f);
                if (f.Place < 0) { Idle(f, FoePastime.Looking, Between(1f, 2.5f)); return; }
                f.Going = false;
                f.Goal = default;
            }
            float pace = f.Traits.Walk;
            if (s.Leader != f && Vec.DistanceSquared(f.Pos, s.Spot) > 400f) pace = f.Traits.Wary; // catching up
            bool way = GoTo(f, Spread(f, Places[f.Place].At), pace);
            if (!way) { f.Place = -1; Idle(f, FoePastime.Looking, 0.8f); return; }
            if (!Arrived(f)) { if (Chance() < 0.004f) Say(f, Bark.Mutter, 12f); return; }
            var q = Places[f.Place];
            float seconds = q.Does switch { FoePastime.Searching => Between(5f, 9f), FoePastime.Watching => Between(6f, 12f), _ => Between(2.5f, 7f) };
            if (f.Post) seconds = Between(16f, 28f);
            if (q.Does == FoePastime.Searching && (!f.Traits.Talks || f.Post)) Idle(f, FoePastime.Looking, Math.Min(seconds, 5f));
            else Idle(f, f.Post ? FoePastime.Watching : q.Does, seconds);
            float a = q.Yaw * MathF.PI / 180f;
            f.LookAt = f.Pos + new Vec(MathF.Sin(a), 0f, MathF.Cos(a)) * 4f; f.Looks = true;
            f.LookUntil = Tick + Ticks(f.Pastime == FoePastime.Searching ? 20f : Between(2f, 4f));
            Talk(f, s);
        }

        /// <summary>A fixed round: the first walks it from place to place, the others keep close behind and spread out at each stop.</summary>
        void Patrol(Foe f, Squad s)
        {
            var l = s.Leader;
            if (l == f)
            {
                if (GoTo(f, s.Spot, f.Traits.Walk) && !Arrived(f)) { if (Chance() < 0.004f) Say(f, Bark.Mutter, 12f); return; }
                Idle(f, FoePastime.Looking, Between(3f, 9f));
                Talk(f, s);
                return;
            }
            Vec d = f.Pos - l.Pos;
            if (l.Going && l.Mood == FoeMood.Calm || Planar(d) > 7f || MathF.Abs(d.Y) > 2f)
            {
                float a = (l.Yaw + 180f + (f.Id % 3 - 1) * 35f) * MathF.PI / 180f;
                Vec at = l.Pos + new Vec(MathF.Sin(a), 0f, MathF.Cos(a)) * (1.8f + f.Id % 2);
                if (NavOf(f.Traits).At(at) < 0) at = l.Pos;
                float far = Planar(d);
                if (far > 1.6f && GoTo(f, at, far > 12f ? f.Traits.Run : far > 4.5f ? f.Traits.Wary : f.Traits.Walk)) return;
                Halt(f);
                return;
            }
            Idle(f, FoePastime.Looking, Between(1.5f, 4f));
            Talk(f, s);
        }

        /// <summary>Two at the same spot with nothing to do: they talk.</summary>
        void Talk(Foe f, Squad s)
        {
            if (!f.Traits.Talks || f.Pastime != FoePastime.Looking || Tick < f.TalkTick) return;
            foreach (var m in s.Members)
                if (m != f && !m.Dead && m.Mood == FoeMood.Calm && m.Pastime == FoePastime.Looking && m.Mate == null && Tick >= m.TalkTick && Vec.DistanceSquared(m.Pos, f.Pos) < 30f)
                {
                    f.Mate = m; m.Mate = f;
                    f.Pastime = m.Pastime = FoePastime.Talking;
                    f.Until = m.Until = Tick + Ticks(Between(7f, 14f));
                    f.TalkTick = m.TalkTick = f.Until + Ticks(Between(40f, 90f));
                    Say(f, Bark.Chat);
                    break;
                }
        }

        void Idle(Foe f, FoePastime what, float seconds) { Halt(f); f.Pastime = what; f.Until = Tick + Ticks(seconds); f.LookUntil = 0; }

        /// <summary>Where it stands is a matter of its number, so two do not stand in each other.</summary>
        Vec Spread(Foe f, Vec at)
        {
            if (f.Squad.Leader == f || Places[f.Place].Does == FoePastime.Searching) return at;
            float a = f.Id * 2.39996f;
            Vec p = at + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * 1.2f;
            return NavOf(f.Traits).At(p) >= 0 ? p : at;
        }

        void Pass(Foe f)
        {
            if (f.Pastime == FoePastime.Talking && f.Mate != null)
            {
                f.LookAt = f.Mate.Pos; f.Looks = true;
                if (Chance() < 0.03f) Say(f, Bark.Chat, 3f);
                return;
            }
            if (Tick < f.LookUntil) return;
            f.LookUntil = Tick + Ticks(Between(1.8f, 4.5f));
            if (f.Pastime != FoePastime.Searching) LookAbout(f);
        }

        /// <summary>The first of a group chooses where it goes next.</summary>
        void Lead(Squad s)
        {
            if (s.Round != null && s.Round.Length > 1)
            {
                var l = s.Leader;
                Vec d = l.Pos - s.Round[s.Leg];
                if (Planar(d) < 3f && MathF.Abs(d.Y) < 2f || Tick > s.Until && s.Until > 0)
                {
                    if (Tick <= s.Until || s.Until == 0) { if (s.Leg == s.Round.Length - 1) s.Laps++; }
                    s.Leg = (s.Leg + 1) % s.Round.Length;
                    s.Until = Tick + Ticks(150f);
                }
                s.Spot = s.Round[s.Leg];
                return;
            }
            if (s.SpotPlace >= 0 && Tick < s.Until) return;
            // A Mourner drifts after the living, wherever they are; the others keep to their ground.
            if (s.Leader.Traits.Style == FoeStyle.Stalker)
            {
                float near = 130f * 130f;
                for (int p = 0; p < Players.Length; p++) { float q = Vec.DistanceSquared(Players[p].Pos, s.Leader.Pos); if (Players[p].Here && q < near) { near = q; s.Home = Players[p].Pos; s.Roams = 45f; } }
            }
            int best = -1;
            float score = float.MinValue;
            for (int k = 0; k < 14; k++)
            {
                int i = Below(Places.Length);
                Vec at = Places[i].At;
                float home = Vec.Distance(at, s.Home) + 1.5f * MathF.Abs(at.Y - s.Home.Y);
                if (home > s.Roams) continue;
                float q = Chance() * 10f - MathF.Abs(Vec.Distance(at, s.Leader.Pos) - 22f) * 0.25f;
                for (int r = 0; r < s.Recent.Length; r++) if (s.Recent[r] == Places[i].Room) q -= 5f;
                if (s.Leader.Traits.Ways.Dry < 0f && !InWater(at)) continue;
                if (s.Faction != Faction.Warden && NearWarden(at, 26f)) q -= 30f;
                if (q > score) { score = q; best = i; }
            }
            if (best < 0) { s.SpotPlace = s.SpotPlace < 0 ? PlaceBy(s.Home) : s.SpotPlace; s.Spot = s.SpotPlace >= 0 ? Places[s.SpotPlace].At : s.Home; s.Until = Tick + Ticks(4f); return; }
            s.SpotPlace = best; s.Spot = Places[best].At;
            s.Recent[s.RecentAt++ % s.Recent.Length] = Places[best].Room;
            s.Until = Tick + Ticks(s.Leader.Post ? Between(50f, 90f) : s.Faction == Faction.Warden ? Between(18f, 30f) : Between(28f, 55f));
        }

        bool InWater(Vec at) { int r = Nav.At(at); return r >= 0 && Nav.Rects[r].Water; }

        bool NearWarden(Vec at, float within)
        {
            for (int i = 0; i < Foes.Count; i++) if (Foes[i].Traits.Faction == Faction.Warden && !Foes[i].Dead && Vec.DistanceSquared(Foes[i].Pos, at) < within * within) return true;
            return false;
        }

        int PlaceBy(Vec at)
        {
            int best = -1;
            float d = float.MaxValue;
            for (int i = 0; i < Places.Length; i++) { float q = Vec.DistanceSquared(Places[i].At, at); if (q < d) { d = q; best = i; } }
            return best;
        }

        /// <summary>One of the group's own places near where the group is.</summary>
        int PickPlace(Foe f)
        {
            var s = f.Squad;
            bool swims = f.Traits.Ways.Dry < 0f;
            if (s.Round == null && s.Leader == f && s.SpotPlace >= 0 && Vec.DistanceSquared(f.Pos, s.Spot) > 9f && (!swims || InWater(s.Spot))) return s.SpotPlace;
            int best = -1;
            float score = float.MinValue, room = s.Round != null ? 7f : 13f;
            // Walk the list from a random start; enough of it to find something near.
            int start = Below(Places.Length), looked = 0;
            for (int k = 0; k < Places.Length && looked < 10; k++)
            {
                int i = (start + k) % Places.Length;
                Vec at = Places[i].At;
                if (MathF.Abs(at.Y - s.Spot.Y) > 2.5f) continue;
                float d = Vec.Distance(at, s.Spot);
                if (d > room || swims && !InWater(at)) continue;
                looked++;
                float q = Chance() * 5f - d * 0.15f;
                if (Vec.DistanceSquared(at, f.Pos) < 6f) q -= 14f;
                if (Places[i].Does == FoePastime.Searching && f.Traits.Talks) q += 2f;
                if (f.Post) q += Places[i].View * 0.25f;
                foreach (var m in s.Members) if (m != f && !m.Dead && m.Place == i) q -= Places[i].Does == FoePastime.Searching ? 20f : 1f;
                if (q > score) { score = q; best = i; }
            }
            if (best < 0) return s.Round != null || Vec.DistanceSquared(f.Pos, s.Spot) > 9f ? PlaceBy(s.Spot) : -1;
            return best;
        }

        // ------------------------------------------------------------------ searching

        void Lose(Foe f)
        {
            f.Target = -1; f.MayStrike = false; f.SeesTarget = false;
            if (f.Mood is FoeMood.Fighting or FoeMood.Stalking or FoeMood.Hunting or FoeMood.Withdrawing) { Halt(f); Set(f, FoeMood.Calm); }
        }

        void StartHunt(Foe f)
        {
            int who = f.Target;
            bool first = f.Mood != FoeMood.Hunting;
            Set(f, FoeMood.Hunting);
            f.Target = who;
            f.Until = Tick + Ticks(f.Traits.SearchSeconds * Between(0.8f, 1.2f));
            f.Squad.SearchedCount = 0;
            if (who >= 0) { var t = f.Squad.Traces[who]; f.SearchAt = Beside(f, t.Pos, t.Pos + t.Vel * 0.8f); } else f.SearchAt = f.Pos;
            f.Tactic = Tactic.Search;
            if (first && Chance() < 0.5f) Say(f, Bark.LostThem);
        }

        void Hunt(Foe f)
        {
            if (Tick > f.Until && (f.Tactic != Tactic.Look || Tick > f.Until + Ticks(2f)) || f.Target < 0)
            {
                Say(f, Bark.AllClear);
                f.Dormant = f.Traits.Style == FoeStyle.Sleeper ? 2 + Below(3) : 0;
                Set(f, FoeMood.Calm);
                return;
            }
            if (f.Tactic == Tactic.Look)
            {
                f.Looks = true;
                if (Tick < f.LookUntil) return;
                if (f.Peeks-- > 0) { LookAbout(f); f.LookUntil = Tick + Ticks(Between(0.6f, 1.2f)); return; }
                NextSearch(f);
            }
            f.Looks = false;
            bool way = GoTo(f, f.SearchAt, Tick - f.MoodTick < Ticks(3f) || Vec.DistanceSquared(f.Pos, f.SearchAt) > 24f * 24f ? f.Traits.Run : f.Traits.Wary * 1.15f);
            if (way && !Arrived(f)) return;
            var s = f.Squad;
            s.Searched[s.SearchedCount++ % s.Searched.Length] = f.SearchAt;
            f.Tactic = Tactic.Look; f.Peeks = way ? 1 + Below(2) : 0; f.LookUntil = 0;
            Halt(f);
        }

        static bool Looked(Squad s, Vec at)
        {
            for (int i = 0; i < Math.Min(s.SearchedCount, s.Searched.Length); i++) if (Vec.DistanceSquared(s.Searched[i], at) < 16f) return true;
            return false;
        }

        /// <summary>Somewhere the lost one could have got to by now, that nobody of the group has looked at and nobody else is going to.</summary>
        void NextSearch(Foe f)
        {
            var s = f.Squad;
            Vec from = s.Traces[f.Target].Pos;
            float gone = Math.Min(42f, 9f + (Tick - s.Traces[f.Target].Tick) * 2.2f / Hz), score = float.MinValue;
            Vec best = f.Pos;
            bool swims = f.Traits.Ways.Dry < 0f;
            for (int k = 0; k < 24; k++)
            {
                Vec at = Places[Below(Places.Length)].At;
                if (k >= 12 && Cover.Spots.Length > 0) at = Cover.Spots[Below(Cover.Spots.Length)].At;
                float d = Vec.Distance(at, from) + 2f * MathF.Abs(at.Y - from.Y);
                if (d > gone || swims && !InWater(at)) continue;
                float q = Chance() * 6f - Vec.Distance(at, f.Pos) * 0.25f;
                for (int i = 0; i < Math.Min(s.SearchedCount, s.Searched.Length); i++) if (Vec.DistanceSquared(s.Searched[i], at) < 36f) q -= 12f;
                foreach (var m in s.Members) if (m != f && !m.Dead && Vec.DistanceSquared(m.SearchAt, at) < 64f) q -= 10f;
                if (Map.Clear(f.Pos + s_eye, at + s_chest)) q -= 4f; // can see from here that nobody stands there
                if (Vec.DistanceSquared(at, f.Pos) < 6f) q -= 14f; // it stands there already
                if (q > score) { score = q; best = at; }
            }
            if (score == float.MinValue)
            {
                // Nothing drawn near by: a few steps on, the way they went.
                float a = Chance() * MathF.PI * 2f;
                best = from + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * Between(4f, gone * 0.7f);
                if (NavOf(f.Traits).Near(ref best, 8f, true) < 0 || swims && !InWater(best)) best = f.Pos;
            }
            for (int k = 0; k < 4 && Vec.DistanceSquared(best, f.Pos) < 2f; k++)
            {
                // Nowhere better than here: a few steps to look round the next corner, never rooted to the spot.
                float a = Chance() * MathF.PI * 2f;
                Vec step = f.Pos + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * Between(3f, 7f);
                if (NavOf(f.Traits).Near(ref step, 3f, true) >= 0 && (!swims || InWater(step))) best = step;
            }
            f.SearchAt = best;
            f.Tactic = Tactic.Search;
        }
    }
}
