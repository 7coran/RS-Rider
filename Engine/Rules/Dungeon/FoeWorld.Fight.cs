using System;
using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    // Fighting: cover, peeking, circling round, rushing, getting away, striking from behind.
    public sealed partial class FoeWorld
    {
        /// <summary>Takes up a fight with a player it saw (<paramref name="saw"/>) or was told of.</summary>
        void Engage(Foe f, int player, bool saw)
        {
            if (player < 0 || !Players[player].Here) return;
            bool stalks = f.Traits.Style == FoeStyle.Stalker;
            bool was = f.Mood is FoeMood.Fighting or FoeMood.Stalking;
            if (!was) Set(f, stalks ? FoeMood.Stalking : FoeMood.Fighting);
            f.Target = player;
            f.SeenTick = Tick;
            f.Nervous = 1f;
            if (was || stalks) return;
            if (saw) Shout(f, player, f.Squad.Traces[player].Pos, f.Post ? 48f : 34f, f.Post ? Bark.Whistle : f.Traits.Talks ? Bark.Contact : Bark.Rise);
        }

        void Fight(Foe f)
        {
            var t = f.Traits;
            var s = f.Squad;
            Pick(f);
            if (f.Target < 0) { Lose(f); return; }
            ref Trace trace = ref s.Traces[f.Target];
            int quiet = Tick - trace.Tick;
            if (t.Style == FoeStyle.Listener) { Listener(f, ref trace, quiet); return; }
            if (t.WithdrawAt > 0f && f.Health < t.WithdrawAt && f.Bandages > 0 && Tick - f.MoodTick > Ticks(0.5f)) { StartWithdraw(f); return; }
            // The last one of a group, hurt and not brave, goes to find the others.
            if (t.Talks && f.Health < 0.5f && s.Members.Count > 1 && s.Alive == 1 && t.Nerve < 0.6f && f.Bandages == 0 && Tick - f.HurtTick < Ticks(2f) && Friends(f) != null) { StartWithdraw(f); return; }

            // The last one of a group that is no hero does not wait for its turn either: it falls back to the next group and brings them along.
            if (t.Talks && t.Nerve < 0.5f && s.Members.Count > 1 && s.Alive == 1 && Tick - f.MoodTick > Ticks(4f) && !(f.SeesTarget && f.Rounds > 0 && f.Pressed < 0.2f) && Friends(f) != null) { StartWithdraw(f); return; }

            f.LookAt = trace.Pos; f.Looks = true;
            float far = Vec.Distance(f.Pos, trace.Pos);
            f.MayStrike = f.SeesTarget && MathF.Abs(Players[f.Target].Pos.Y - f.Pos.Y) < (Planar(Players[f.Target].Pos - f.Pos) < 4f ? 2f : 40f)
                // (somebody pressed against a wall may stand a hand deep in what the plan calls wall: whoever is close and sees their head can hit them)
                && (far < 3.5f || Open(f.Pos + s_eye, Players[f.Target].Pos + s_chest));
            if (t.Style is FoeStyle.Brawler or FoeStyle.Sleeper) Brawl(f, ref trace, quiet, far);
            else Shoot(f, ref trace, quiet, far);
        }

        /// <summary>Whom to fight: the one it sees, the nearer the better; else the one last heard of.</summary>
        void Pick(Foe f)
        {
            if (f.Target >= 0 && Players[f.Target].Here && (f.SeesTarget || Tick - f.Squad.Traces[f.Target].Tick < Ticks(4f)))
            {
                float mine = Vec.Distance(f.Pos, Players[f.Target].Pos);
                for (int p = 0; p < Players.Length; p++)
                    if (p != f.Target && Players[p].Here && f.Aware[p] >= 1f && Vec.Distance(f.Pos, Players[p].Pos) < mine * 0.55f) { f.Target = p; f.SeenTick = Tick; return; }
                return;
            }
            int best = f.Target >= 0 && Players[f.Target].Here ? f.Target : -1, when = best >= 0 ? f.Squad.Traces[best].Tick : -1000000;
            for (int p = 0; p < Players.Length; p++)
                if (Players[p].Here && f.Squad.Traces[p].Tick > when + 60) { when = f.Squad.Traces[p].Tick; best = p; }
            f.Target = best;
        }

        // ------------------------------------------------------------------ close up

        void Brawl(Foe f, ref Trace trace, int quiet, float far)
        {
            if (quiet > Ticks(3.5f)) { StartHunt(f); return; }
            bool flank = f.Traits.Style == FoeStyle.Brawler && far > 9f && Busy(f) && f.Squad.Traces[f.Target].Sure;
            // Each comes from its own side, so they do not queue up in one line.
            float a = f.Id * 2.39996f;
            Vec goal = trace.Pos + trace.Vel * Math.Min(0.4f, far * 0.04f);
            if (far > 3f) goal += new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * 0.9f;
            goal = Beside(f, trace.Pos, goal);
            if (far < 1.3f && f.SeesTarget) { Halt(f); return; }
            if (flank && f.Tactic != Tactic.Flank) { f.Tactic = Tactic.Flank; Say(f, Bark.Flanking, 6f); }
            else if (!flank) f.Tactic = Tactic.Rush;
            Vec mid = Vec.Lerp(f.Pos, trace.Pos, 0.5f);
            if (GoTo(f, goal, f.Traits.Run, flank ? Math.Min(14f, far * 0.45f) : 0f, mid)) return;
            if (GoTo(f, Beside(f, trace.Pos, trace.Pos), f.Traits.Run)) return;
            // No way there: out of the line of fire instead of standing below a ledge.
            if (f.NoWay > 2) Hide(f, trace.Pos);
        }

        /// <summary>Where it can stand to reach somebody who has their back to a wall: the floor nearest to them may be on the other side of it.</summary>
        Vec Beside(Foe f, Vec who, Vec wish)
        {
            var nav = NavOf(f.Traits);
            Vec head = who + s_eye, q = wish;
            int on = nav.At(wish);
            if (on >= 0 && nav.InMain(on) && Open(wish + s_eye, head) || nav.Near(ref q, 1.6f, true) < 0) return wish;
            if (Open(q + s_eye, head)) return q;
            float best = float.MaxValue;
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.PI / 4f, w = k < 8 ? 0.8f : 1.5f;
                Vec at = who + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * w;
                if (nav.Near(ref at, 0.8f, true) < 0) continue;
                float d = Vec.DistanceSquared(at, who);
                if (d < best && Open(at + s_eye, head)) { best = d; wish = at; }
            }
            return wish;
        }

        /// <summary>Somebody else of the group has the enemy in sight.</summary>
        bool Busy(Foe f)
        {
            foreach (var m in f.Squad.Members) if (m != f && !m.Dead && m.Target == f.Target && m.SeesTarget) return true;
            return false;
        }

        /// <summary>So many times its best range away, a gunman moves up.</summary>
        const float TooFar = 1.35f;

        /// <summary>Nobody else of the group is in this fight: there is no waiting for the others to keep the enemy busy.</summary>
        static bool Lone(Foe f)
        {
            foreach (var m in f.Squad.Members) if (m != f && !m.Dead && m.Mood == FoeMood.Fighting) return false;
            return true;
        }

        /// <summary>Gets out of somebody's sight and waits there a little, then comes on another way.</summary>
        void Hide(Foe f, Vec from)
        {
            if (f.Tactic != Tactic.Hide || Arrived(f) && Map.Clear(f.Pos + s_eye, from + s_eye))
            {
                f.Tactic = Tactic.Hide;
                if (FindCover(f, from, f.Traits.Run * 5f, 0f, false)) GoTo(f, Cover.Spots[f.Cover].At, f.Traits.Run);
                else if (Away(f, from, 10f, 30f, out Vec at)) GoTo(f, at, f.Traits.Run);
            }
            if (Tick - f.HurtTick > Ticks(6f) && Tick - f.SeenTick > Ticks(4f)) StartHunt(f);
        }

        // ------------------------------------------------------------------ from cover

        void Shoot(Foe f, ref Trace trace, int quiet, float far)
        {
            var t = f.Traits;
            if (Burn(f, ref trace, quiet, far)) return;
            bool down = f.ReloadEnds > 0 || f.Pressed > Pinned;
            if (far < 4.5f && f.SeesTarget)
            {
                // Too close for a crossbow: knife when it must, else make room.
                if (far < 2.2f) { Halt(f); return; }
                if (f.Tactic != Tactic.Fade && FindCover(f, trace.Pos, 16f, t.BestRange, true)) { f.Tactic = Tactic.ToCover; f.Until = Tick + Ticks(4f); }
            }
            // Somebody runs through a lookout's field: no cover first, it stands and takes aim.
            if (f.Post && f.SeesTarget && f.MayStrike && Tick >= f.Brain.GetCooldown(FoeTraits.Punish) && Planar(Players[f.Target].Vel) >= FoeCast.Running && far > 14f) { Halt(f); f.Tactic = Tactic.None; return; }
            switch (f.Tactic)
            {
                default:
                {
                    // Only heard, and that a long way off: it goes there instead of sitting behind its barrel.
                    if (quiet > Ticks(4f) || !f.Post && far > t.BestRange * TooFar && Tick - f.SeenTick > Ticks(5f)) { StartHunt(f); return; }
                    // One goes round the side while the others keep the enemy busy.
                    var s = f.Squad;
                    if (f.Peeks >= 2 && Busy(f) && (s.Flanker == null || s.Flanker.Dead || Tick > s.FlankUntil) && !f.Post && FindFlank(f, ref trace))
                    {
                        s.Flanker = f; s.FlankUntil = Tick + Ticks(9f);
                        f.Tactic = Tactic.Flank; f.Until = Tick + Ticks(9f); f.Peeks = 0;
                        Say(f, Bark.Flanking, 5f);
                        return;
                    }
                    float want = quiet > Ticks(2f) ? Math.Max(6f, far * 0.6f) : t.BestRange;
                    if (down) want = Math.Max(want, far);
                    // Too far off to hit much: on to the next cover towards them, one at a time while another keeps them busy.
                    else if (far > t.BestRange * TooFar && !f.Post && f.Health > 0.5f && (f.Peeks == 0 || Busy(f) || Lone(f)) && FindCover(f, trace.Pos, 20f, t.BestRange, true, far - 4f)) { f.Tactic = Tactic.ToCover; f.Until = Tick + Ticks(5f); f.Peeks = 0; return; }
                    if (FindCover(f, trace.Pos, 18f, want, true)) { f.Tactic = Tactic.ToCover; f.Until = Tick + Ticks(5f); f.Peeks = 0; return; }
                    // Nothing to hide behind: keep moving across their line and shoot.
                    f.Tactic = Tactic.Strike; f.Until = Tick + Ticks(Between(1.2f, 2.2f));
                    Sidestep(f, trace.Pos);
                    return;
                }
                case Tactic.Strike:
                    if (Arrived(f) || Tick > f.Until) f.Tactic = Tactic.None;
                    return;
                case Tactic.ToCover:
                    // Looking for a nearer place may have found that there is no way to this one any more.
                    if (f.Cover < 0 || !GoTo(f, Cover.Spots[f.Cover].At, t.Run) || Tick > f.Until) { f.Tactic = Tactic.None; f.Cover = -1; return; }
                    // Runs for it; shoots on the way only from some way off. Not from very far either: a shot stops it, and it wants to be nearer.
                    if (far < 8f || !f.Post && far > t.BestRange * TooFar || Vec.DistanceSquared(f.Pos, f.Goal) > 16f) f.MayStrike = false;
                    if (!Arrived(f)) return;
                    f.Tactic = Tactic.Down; f.CoverTick = Tick; f.Until = Tick + Ticks(Between(0.7f, 2f));
                    return;
                case Tactic.Down:
                {
                    // Reloading, or shots strike the edge: it stays where it is, but not for ever.
                    if (down && Tick - f.CoverTick < Ticks(5f) && !(f.SeesTarget && far < 9f)) { f.Until = Math.Max(f.Until, Tick + Ticks(0.3f)); return; }
                    bool bare = f.SeesTarget;
                    if (bare && Tick > f.SeenTick - 1 && Tick > f.Until - Ticks(0.2f)) { f.Strikes = 0; f.Tactic = Tactic.Peek; f.Until = Tick + Ticks(2.5f); f.PeekAt = f.Pos; return; }
                    if (Tick < f.Until) return;
                    if (quiet > Ticks(5f)) { if (f.Post && quiet < Ticks(14f)) { f.Until = Tick + Ticks(1f); return; } StartHunt(f); return; }
                    if (!PeekFrom(f, trace.Pos, out f.PeekAt)) { f.Tactic = Tactic.None; f.Peeks = Math.Max(2, f.Peeks); return; }
                    f.Strikes = 0; f.Tactic = Tactic.Peek; f.Until = Tick + Ticks(Between(2f, 3.6f));
                    return;
                }
                case Tactic.Peek:
                    GoTo(f, f.PeekAt, t.Wary * 1.4f);
                    int volley = f.Post ? 1 : 1 + (f.Id + f.Peeks) % 3;
                    bool hit = Tick - f.HurtTick < 12 && f.Health < 0.8f || down && f.Cover >= 0;
                    if (f.Strikes < volley && Tick < f.Until && !hit) return;
                    f.Peeks++;
                    if (f.Peeks >= 2 + f.Id % 3 || !f.Post && far > t.BestRange * TooFar) { f.Tactic = Tactic.None; f.Peeks = 2; return; } // somewhere else now
                    if (f.Cover >= 0 && GoTo(f, Cover.Spots[f.Cover].At, t.Run)) { f.Tactic = Tactic.ToCover; f.Until = Tick + Ticks(3f); f.MayStrike = false; }
                    else f.Tactic = Tactic.None;
                    return;
                case Tactic.Flank:
                    if (!GoTo(f, f.SearchAt, t.Run) || Tick > f.Until || f.SeesTarget && Vec.DistanceSquared(f.Pos, f.SearchAt) < 16f || Arrived(f))
                    {
                        if (f.Squad.Flanker == f) f.Squad.Flanker = null;
                        f.Tactic = Tactic.None; f.Peeks = 0;
                    }
                    return;
            }
        }

        /// <summary>A place beside the cover from which the enemy can be seen.</summary>
        bool PeekFrom(Foe f, Vec enemy, out Vec at)
        {
            Vec d = enemy - f.Pos; d.Y = 0f;
            float l = d.Length();
            at = f.Pos;
            if (l < 0.1f) return false;
            Vec side = new Vec(d.Z / l, 0f, -d.X / l);
            int first = Chance() < 0.5f ? 1 : -1;
            for (float w = 0.9f; w < 2.6f; w += 0.8f)
                for (int k = 0; k < 2; k++)
                {
                    Vec p = f.Pos + side * (w * (k == 0 ? first : -first));
                    int r = NavOf(f.Traits).At(p);
                    if (r < 0) continue;
                    p.Y = NavOf(f.Traits).Rects[r].YAt(p.X, p.Z);
                    if (!Map.Clear(p + s_eye, enemy + s_chest) || !Map.Clear(f.Pos + s_chest, p + s_chest)) continue;
                    at = p;
                    return true;
                }
            return false;
        }

        void Sidestep(Foe f, Vec enemy)
        {
            Vec d = enemy - f.Pos; d.Y = 0f;
            float l = Math.Max(0.1f, d.Length());
            Vec side = new Vec(d.Z / l, 0f, -d.X / l);
            // Far off with nothing to hide behind: across and forward, at a run.
            bool up = !f.Post && l > f.Traits.BestRange * TooFar && f.Health > 0.5f && f.ReloadEnds == 0;
            for (int k = 0; k < 5; k++)
            {
                float near = up ? 5.5f : l > f.Traits.BestRange * 1.2f ? 2.5f : l < f.Traits.BestRange * 0.5f ? -2.5f : 0f;
                Vec p = f.Pos + side * (Between(2.5f, 5.5f) * (Chance() < 0.5f ? 1f : -1f)) + d / l * near;
                int r = NavOf(f.Traits).At(p);
                if (r < 0 || !NavOf(f.Traits).InMain(r)) continue;
                p.Y = NavOf(f.Traits).Rects[r].YAt(p.X, p.Z);
                if (!Map.Clear(f.Pos + s_chest, p + s_chest)) continue;      // a step aside, not a walk round the house
                if (GoTo(f, p, up ? f.Traits.Run : f.Traits.Wary * 1.5f)) return;
            }
        }

        // ---- the search for cover: a cached delegate, so nothing is allocated
        readonly Func<int, bool> _visitCover;
        Foe _coverFor;
        Vec _coverFrom;
        float _coverRange, _coverBest, _coverMost;
        bool _coverPeeks;
        int _coverFound, _coverLooks;

        /// <param name="most">No further from the enemy than this: for moving up.</param>
        bool FindCover(Foe f, Vec from, float within, float range, bool peeks, float most = float.MaxValue)
        {
            _coverFor = f; _coverMost = most; _coverFrom = from; _coverRange = range; _coverPeeks = peeks; _coverBest = float.MaxValue; _coverFound = -1; _coverLooks = 0;
            Cover.Near(f.Pos, within, _visitCover);
            if (_coverFound < 0) return false;
            int old = f.Cover;
            f.Cover = _coverFound;
            // It may lie behind a wall with a long way round.
            var rules = f.Traits.Ways;
            Vec at = Cover.Spots[f.Cover].At;
            if (!NavOf(f.Traits).Find(f.Pos, at, in rules, f.Path) || f.Path.Length > Vec.Distance(f.Pos, at) * 1.8f + 6f) { f.Cover = old == _coverFound ? -1 : old; f.Going = false; return false; }
            f.Goal = at; f.Going = true; f.PathTick = Tick; f.Pace = f.Traits.Run; f.WatchPos = f.Pos; f.WatchTick = Tick;
            return true;
        }

        bool VisitCover(int i)
        {
            var c = Cover.Spots[i];
            var f = _coverFor;
            Vec d = _coverFrom - c.At;
            if ((c.Sheltered >> CoverMap.Direction(d) & 1) == 0 || i == f.Cover && f.Peeks >= 2) return true;
            float score = Vec.Distance(c.At, f.Pos) + (_coverRange > 0f ? MathF.Abs(d.Length() - _coverRange) * 0.7f : 0f) + (i * 7919 + f.Id * 104729 & 63) * 0.05f;
            if (Planar(d) < 5f) score += 15f;
            if (_coverMost < float.MaxValue) { if (d.Length() > _coverMost) return true; score += MathF.Abs(d.Length() - _coverRange) * 0.6f; }
            if (score >= _coverBest) return true;
            foreach (var m in f.Squad.Members)
                if (m != f && !m.Dead && (m.Cover == i || m.Cover >= 0 && Vec.DistanceSquared(Cover.Spots[m.Cover].At, c.At) < 5f)) return true;
            if (++_coverLooks > 24) return false;
            if (Map.Clear(c.At + s_eye, _coverFrom + s_eye)) return true;
            if (_coverPeeks)
            {
                float l = Math.Max(0.1f, Planar(d));
                Vec side = new Vec(d.Z / l, 0f, -d.X / l);
                bool any = false;
                for (int k = 0; k < 4 && !any; k++)
                {
                    Vec p = c.At + side * (k < 2 ? 1.2f : 2.2f) * ((k & 1) == 0 ? 1f : -1f);
                    any = Nav.At(p) >= 0 && Map.Clear(p + s_eye, _coverFrom + s_chest);
                }
                if (!any) return true;
            }
            _coverBest = score; _coverFound = i;
            return true;
        }

        /// <summary>A place that sees the enemy from another side than the group does, reached without crossing the line of fire.</summary>
        bool FindFlank(Foe f, ref Trace trace)
        {
            Vec to = f.Pos - trace.Pos;
            float mine = MathF.Atan2(to.X, to.Z), range = Math.Clamp(Planar(to) * 0.8f, 7f, 16f);
            int turn = Chance() < 0.5f ? 1 : -1;
            for (int k = 0; k < 6; k++)
            {
                float a = mine + (k & 1) switch { 0 => turn, _ => -turn } * (1.2f + 0.35f * (k >> 1));
                Vec p = trace.Pos + new Vec(MathF.Sin(a), 0f, MathF.Cos(a)) * range;
                if (Nav.Near(ref p, 2.5f, true) < 0 || !Map.Clear(p + s_eye, trace.Pos + s_chest)) continue;
                var rules = f.Traits.Ways;
                rules.Danger = Vec.Lerp(f.Pos, trace.Pos, 0.55f); rules.DangerRadius = Math.Min(12f, range * 0.8f);
                if (!Nav.Find(f.Pos, p, in rules, f.Path) || f.Path.Length > 55f) continue;
                f.SearchAt = f.Goal = p; f.Going = true; f.PathTick = Tick + Ticks(1f); f.Pace = f.Traits.Run; f.WatchPos = f.Pos; f.WatchTick = Tick;
                return true;
            }
            f.Going = false;
            return false;
        }

        // ------------------------------------------------------------------ getting away

        /// <summary>A place out of somebody's sight, between so and so far off, that does not lead past them.</summary>
        bool Away(Foe f, Vec from, float least, float most, out Vec at)
        {
            at = f.Pos;
            float score = float.MinValue, now = Vec.Distance(f.Pos, from);
            var nav = NavOf(f.Traits);
            for (int k = 0; k < 40; k++)
            {
                Vec p = Places[Below(Places.Length)].At;
                float d = Vec.Distance(p, f.Pos), e = Vec.Distance(p, from);
                if (k > 24) { float a = Chance() * MathF.PI * 2f; p = f.Pos + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * Between(least * 0.6f, most * 0.7f); d = Vec.Distance(p, f.Pos); e = Vec.Distance(p, from); }
                if (d > most || d < least * 0.6f || e < now * 0.8f && e < least) continue;
                if (f.Traits.Ways.Dry < 0f && !InWater(p)) continue;
                Vec q = p;
                if (nav.Near(ref q, 1.5f, true) < 0 || Map.Clear(q + s_eye, from + s_eye)) continue;
                float v = e - d * 0.4f + Chance() * 6f - Map.Light(q) * 6f;
                if (v > score) { score = v; at = q; }
            }
            return score > float.MinValue;
        }

        Foe Friends(Foe f)
        {
            Foe best = null;
            float d = 70f * 70f;
            for (int i = 0; i < Foes.Count; i++)
            {
                var o = Foes[i];
                if (o.Dead || o.Squad == f.Squad || o.Traits.Faction != f.Traits.Faction || o.Mood == FoeMood.Asleep) continue;
                float q = Vec.DistanceSquared(o.Pos, f.Pos) + 9f * (o.Pos.Y - f.Pos.Y) * (o.Pos.Y - f.Pos.Y);
                if (q < d) { d = q; best = o; }
            }
            return best;
        }

        void StartWithdraw(Foe f)
        {
            int who = f.Target;
            Set(f, FoeMood.Withdrawing);
            f.Target = who;
            f.Until = Tick + Ticks(14f);
            Vec from = who >= 0 ? f.Squad.Traces[who].Pos : f.Pos;
            var friend = f.Bandages == 0 || f.Squad.Alive == 1 ? Friends(f) : null;
            if (friend != null) { f.Mate = friend; f.SearchAt = friend.Pos; Say(f, Bark.Help, 1f); }
            else if (!Away(f, from, 9f, 34f, out f.SearchAt)) { f.Bandages = 0; f.Mood = FoeMood.Fighting; return; }
            f.Tactic = Tactic.Fade;
        }

        void Withdraw(Foe f)
        {
            Vec from = f.Target >= 0 ? f.Squad.Traces[f.Target].Pos : f.Pos;
            if (f.Tactic == Tactic.Bandage)
            {
                f.LookAt = from; f.Looks = true;
                if (f.SeesTarget && Vec.Distance(from, f.Pos) < 12f) { Back(f); return; }
                if (Tick < f.Until) return;
                f.Bandages--;
                f.Mended += f.Traits.Heals;
                Back(f);
                return;
            }
            if (f.Mate != null)
            {
                if (f.Mate.Dead) { f.Mate = null; Back(f); return; }
                if (Vec.DistanceSquared(f.Pos, f.Mate.Pos) < 36f)
                {
                    // Found somebody: it belongs to them now, and they know.
                    var old = f.Squad;
                    var s = f.Mate.Squad;
                    old.Members.Remove(f); s.Members.Add(f); f.Squad = s;
                    if (f.Target >= 0) { s.Traces[f.Target] = old.Traces[f.Target]; Shout(f, f.Target, from, 20f, Bark.Help); }
                    f.Mate = null;
                    if (f.Bandages > 0) { Halt(f); f.Tactic = Tactic.Bandage; f.Until = Tick + Ticks(3.5f); } else Back(f);
                    return;
                }
                f.SearchAt = f.Mate.Pos;
            }
            f.Looks = false;
            float far = Vec.Distance(f.Pos, from);
            bool way = GoTo(f, f.SearchAt, f.Traits.Run, Math.Min(12f, far * 0.6f), from);
            if (way && !Arrived(f) && Tick < f.Until) return;
            if (f.Bandages > 0 && way) { Halt(f); f.Tactic = Tactic.Bandage; f.Until = Tick + Ticks(3.5f); }
            else Back(f);
        }

        /// <summary>From withdrawing back to the business at hand.</summary>
        void Back(Foe f)
        {
            int who = f.Target;
            if (who < 0 || !Players[who].Here) { Lose(f); return; }
            if (f.SeesTarget || Tick - f.Squad.Traces[who].Tick < Ticks(5f)) { Set(f, FoeMood.Fighting); f.Target = who; }
            else StartHunt(f);
        }

        // ------------------------------------------------------------------ from behind

        void Stalk(Foe f)
        {
            Pick(f);
            if (f.Target < 0) { Lose(f); return; }
            ref PlayerView v = ref Players[f.Target];
            ref Trace trace = ref f.Squad.Traces[f.Target];
            int quiet = Tick - trace.Tick;
            float far = Vec.Distance(f.Pos, trace.Pos), a = v.Yaw * MathF.PI / 180f;
            Vec ahead = new Vec(MathF.Sin(a), 0f, MathF.Cos(a));
            bool watched = f.SeesTarget && far < 40f && MathF.Abs(Off(YawTo(f.Pos - v.Pos, 0f) - v.Yaw)) < 42f;
            f.MayStrike = f.Tactic == Tactic.Strike && f.SeesTarget && far < 3f;
            switch (f.Tactic)
            {
                case Tactic.Fade:
                    f.Looks = Arrived(f); f.LookAt = trace.Pos;
                    if (!Arrived(f) && GoTo(f, f.SearchAt, f.Traits.Run)) return;
                    if (Tick < f.Until && !(f.SeesTarget && far < 5f)) return;
                    f.Tactic = Tactic.Follow;
                    return;
                case Tactic.Strike:
                    if (f.Strikes > 0 || Tick > f.Until || Tick - f.HurtTick < 6) { Fade(f, trace.Pos); return; }
                    f.Looks = true; f.LookAt = trace.Pos;
                    if (!GoTo(f, trace.Pos, f.Traits.Run)) Fade(f, trace.Pos);
                    return;
                default:
                    f.Tactic = Tactic.Follow;
                    if (quiet > Ticks(f.Traits.SearchSeconds)) { StartHunt(f); return; }
                    if (f.SeesTarget && far < 7.5f && (!watched || far < 3.5f)) { f.Tactic = Tactic.Strike; f.Strikes = 0; f.Until = Tick + Ticks(3f); return; }
                    if (watched && far > 4f) { Fade(f, trace.Pos); return; }
                    if (Tick - f.HurtTick < 12) { Fade(f, trace.Pos); return; }
                    // Behind them, giving the side they look to a wide berth, and quietly.
                    Vec goal = f.SeesTarget ? trace.Pos - ahead * 2.2f : trace.Pos;
                    f.Looks = false;
                    if (!GoTo(f, goal, far > 26f ? f.Traits.Run : f.Traits.Wary, 11f, trace.Pos + ahead * 9f) || Arrived(f) && !f.SeesTarget) StartHunt(f);
                    return;
            }
        }

        void Fade(Foe f, Vec from)
        {
            f.MayStrike = false;
            f.Tactic = Tactic.Fade;
            f.Until = Tick + Ticks(Between(5f, 13f));
            if (!Away(f, from, 12f, 38f, out f.SearchAt)) f.SearchAt = f.Pos;
        }

        // ------------------------------------------------------------------ by ear

        void Listener(Foe f, ref Trace trace, int quiet)
        {
            float far = Vec.Distance(f.Pos, trace.Pos);
            float real = Vec.Distance(f.Pos, Players[f.Target].Pos);
            f.Looks = true; f.LookAt = trace.Pos;
            // Its own bell in its ears: it stands there and gropes about, and knows only whom it could touch.
            if (Tick < f.DeafUntil && real >= f.Traits.Feels) { f.MayStrike = false; Halt(f); trace.Tick = Tick; if (Tick >= f.LookUntil) { LookAbout(f); f.LookUntil = Tick + Ticks(0.8f); } f.Looks = false; return; }
            if (real < f.Traits.Feels && Map.Clear(f.Pos + s_chest, Players[f.Target].Pos + s_chest)) { Learn(f.Squad, f.Target, Players[f.Target].Pos, default, true); quiet = 0; }
            // It swings at what it heard a moment ago. Stand still and it loses you.
            f.MayStrike = quiet < Ticks(1.1f) && real < 14f && Planar(trace.Pos - Players[f.Target].Pos) < 3.5f && Map.Clear(f.Pos + s_eye, Players[f.Target].Pos + s_chest);
            if (quiet > Ticks(1.2f) && far < 2.5f || quiet > Ticks(9f)) { StartHunt(f); f.Tactic = Tactic.Look; f.Peeks = 2; f.LookUntil = Tick + Ticks(1.5f); return; }
            if (!GoTo(f, trace.Pos, (quiet < Ticks(3f) ? f.Traits.Run : f.Traits.Wary) * (f.Stage >= 2 ? 1.2f : 1f))) { if (f.NoWay > 3) StartHunt(f); }
        }
    }
}
