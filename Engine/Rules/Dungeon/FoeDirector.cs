using System;
using System.Collections.Generic;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>
    /// Rolls who is down there, afresh for every run, from what the rooms are: smugglers hold the places worth
    /// holding and walk the rounds between, the dead lie where the dead were laid, the drowned keep to the water, a
    /// Mourner or two follows whoever is alone, and the Warden starts from one of its places. Nobody is put in sight
    /// of a way in. Later in the run more smugglers come in by the ways out, never where a player could see it.
    /// </summary>
    public sealed class FoeDirector
    {
        /// <summary>Most creatures at the start, and at any time.</summary>
        public int AtStart = 66, Most = 76;
        /// <summary>Chance that a room worth fighting over is held, that another one is, and that a round is walked.</summary>
        public float HotHeld = 0.8f, OtherHeld = 0.16f, RoundWalked = 0.85f;
        public float BonesStir = 0.85f, WaterStirs = 0.6f, CryptStirs = 0.3f, MournerComes = 0.65f;
        /// <summary>Lookouts who watch a long view alone, somewhere else every run: what a straight sprint has to reckon with.</summary>
        public int Watchers = 5;
        /// <summary>The Warden walks in this share of runs.</summary>
        public float WardenWalks = 1f;
        /// <summary>Seconds between new groups of smugglers.</summary>
        public float WaveLeast = 210f, WaveMost = 330f;
        public float ClearOfWaysIn = 24f;
        /// <summary>What kind of night it is: times the usual chances that smugglers are about and that the dead stir, and times the wait for more smugglers.</summary>
        public float Smuggling = 1f, Stirring = 1f, Waiting = 1f;
        /// <summary>Seconds until the tide; 0 = as the plan says.</summary>
        public float Seconds;

        readonly FoeWorld _w;
        readonly List<Vec> _in = new List<Vec>();
        readonly List<Vec> _doors = new List<Vec>();
        int _started, _nextWave, _guardianAt = -1;
        public int Waves { get; private set; }
        /// <summary>The Warden of this run, or null.</summary>
        public Foe Warden { get; private set; }

        public FoeDirector(FoeWorld world)
        {
            _w = world;
            foreach (var s in world.Plan.ins)
            {
                // Where somebody lands who comes in here: the first floor that connects to the rest.
                Vec at = new Vec(s.at[0], s.at[1], s.at[2]);
                world.Nav.Near(ref at, 40f, true);
                _in.Add(at);
            }
            foreach (var e in world.Plan.exits)
            {
                Vec at = new Vec(e.at[0], e.at[1], e.at[2]);
                if (world.Nav.Near(ref at, 3f, true) >= 0) _doors.Add(at);
            }
        }

        bool NearWayIn(Vec at)
        {
            foreach (var p in _in) if (Vec.DistanceSquared(p, at) < ClearOfWaysIn * ClearOfWaysIn) return true;
            return false;
        }

        /// <summary>Clears the dungeon and fills it for a new run. Returns how many there are.</summary>
        public int Roll(int tick)
        {
            _w.Clear();
            _started = tick;
            Waves = 0;
            Warden = null;
            _nextWave = tick + (int)(_w.Between(WaveLeast, WaveMost) * Waiting * FoeWorld.Hz);
            var plan = _w.Plan;

            if (plan.guardian.Length > 0 && _w.Chance() < WardenWalks)
            {
                int n = plan.guardian.Length;
                _guardianAt = _guardianAt < 0 || n == 1 ? _w.Below(n) : (_guardianAt + 1 + _w.Below(n - 1)) % n;
                var g = plan.guardian[_guardianAt];
                Vec at = new Vec(g.at[0], g.at[1], g.at[2]);
                Warden = _w.Add(FoeCast.Warden, _w.AddSquad(Faction.Warden, at, 400f), at, 0f);
            }
            for (int i = 0; i < 2; i++)
            {
                if (_w.Chance() > MournerComes * Stirring || !Pick(r => !r.hot && r.step != "water", out Vec at)) continue;
                _w.Add(FoeCast.Mourner, _w.AddSquad(Faction.Dead, at, 120f), at, 0f);
            }
            foreach (var r in plan.rounds)
            {
                if (_w.Chance() > RoundWalked * Smuggling) continue;
                var way = new Vec[r.walk.Length / 2];
                int good = 0;
                for (int i = 0; i < way.Length; i++) { Vec p = new Vec(r.walk[i * 2], r.at[1], r.walk[i * 2 + 1]); if (_w.Nav.Near(ref p, 4f, true) >= 0) way[good++] = p; }
                if (good < 2) continue;
                Array.Resize(ref way, good);
                int from = _w.Below(good);
                for (int k = 0; k < good && NearWayIn(way[from]); k++) from = (from + 1) % good;
                var s = _w.AddSquad(Faction.Smugglers, way[from], 60f);
                s.Round = way; s.Leg = (from + 1) % good;
                Smugglers(s, way[from], 2 + _w.Below(2), false);
            }
            Watch();
            // Every room gets its turn in a shuffled order, so the most of them is not spent on the first floor.
            var order = new int[plan.rooms.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            for (int i = order.Length - 1; i > 0; i--) { int j = _w.Below(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            for (int pass = 0; pass < 2; pass++)
                foreach (int i in order)
                {
                    var r = plan.rooms[i];
                    if (r.hot != (pass == 0) || r.kind is "in" or "locked" || _w.Foes.Count >= AtStart) continue;
                    Vec at = Middle(r);
                    if (_w.Nav.Near(ref at, 6f, true) < 0) continue;
                    if (r.step == "bones") { if (_w.Chance() < BonesStir * Stirring) Dead(r, FoeCast.Bonewalker, 3 + _w.Below(3)); if (!r.hot) continue; }
                    if (r.step == "water") { if (_w.Chance() < WaterStirs * Stirring) Dead(r, FoeCast.Drowned, 2 + _w.Below(2)); continue; }
                    if (_w.Chance() < (r.hot ? HotHeld : OtherHeld) * Smuggling)
                    {
                        if (NearWayIn(at)) continue;
                        // The bigger the room, the more hold it.
                        float area = (r.rect[2] - r.rect[0]) * (r.rect[3] - r.rect[1]);
                        Smugglers(_w.AddSquad(Faction.Smugglers, at, r.hot ? 30f : 48f), at, r.hot ? 2 + _w.Below(area > 1200f ? 3 : 2) : 1 + _w.Below(2), r.hot);
                    }
                    else if (r.floor == 0 && r.kind is "small" or "vault" && _w.Chance() < CryptStirs * Stirring) Dead(r, FoeCast.Bonewalker, 2);
                }
            return _w.Foes.Count;
        }

        /// <summary>Lone lookouts at long views, most of them over floors that are meant to be risky to run across.</summary>
        void Watch()
        {
            var at = _w.Places;
            int first = _w.Foes.Count;
            for (int k = 0, set = 0; k < 400 && set < Watchers && at.Length > 0; k++)
            {
                var p = at[_w.Below(at.Length)];
                if (p.View < 38f || p.Does == FoePastime.Searching || p.Room >= 0 && _w.Plan.rooms[p.Room].kind is "in" or "locked" || NearWayIn(p.At) || DungeonPlan.In(_w.Plan.calm, p.At.X, p.At.Y, p.At.Z)) continue;
                if (set < 3 && k < 250 && _w.Plan.risky.Length > 0 && !DungeonPlan.In(_w.Plan.risky, p.At.X, p.At.Y, p.At.Z)) continue;
                bool near = false;
                for (int i = first; i < _w.Foes.Count && !near; i++) near = Vec.DistanceSquared(_w.Foes[i].Pos, p.At) < 50f * 50f;
                if (near) continue;
                _w.Add(FoeCast.Lookout, _w.AddSquad(Faction.Smugglers, p.At, 14f), p.At, p.Yaw);
                set++;
            }
        }

        static Vec Middle(DungeonPlan.Room r) => new Vec((r.rect[0] + r.rect[2]) * 0.5f, r.y, (r.rect[1] + r.rect[3]) * 0.5f);

        bool Pick(Func<DungeonPlan.Room, bool> fits, out Vec at)
        {
            for (int k = 0; k < 60; k++)
            {
                var r = _w.Plan.rooms[_w.Below(_w.Plan.rooms.Length)];
                at = Middle(r);
                if (r.kind is "in" or "locked" || !fits(r) || _w.Nav.Near(ref at, 6f, true) < 0 || NearWayIn(at)) continue;
                return true;
            }
            at = default;
            return false;
        }

        void Smugglers(Squad s, Vec at, int count, bool holds)
        {
            bool lookout = holds && _w.Chance() < 0.5f, bruiser = count > 1 && _w.Chance() < 0.5f;
            for (int i = 0; i < count; i++)
            {
                var who = i == 1 && bruiser ? FoeCast.Bruiser : i == 2 && lookout ? FoeCast.Lookout : FoeCast.Hand;
                float a = i * 2.4f;
                _w.Add(who, s, at + new Vec(MathF.Cos(a), 0f, MathF.Sin(a)) * (i == 0 ? 0f : 1.6f), _w.Chance() * 360f);
            }
        }

        void Dead(DungeonPlan.Room r, FoeTraits who, int count)
        {
            Vec mid = Middle(r);
            if (_w.Nav.Near(ref mid, 6f, true) < 0) return;
            Squad s = null;
            for (int i = 0; i < count; i++)
                for (int k = 0; k < 12; k++)
                {
                    Vec p = new Vec(_w.Between(r.rect[0] + 2f, r.rect[2] - 2f), r.y, _w.Between(r.rect[1] + 2f, r.rect[3] - 2f));
                    int rect = _w.Nav.Near(ref p, 2f, true);
                    if (rect < 0 || MathF.Abs(p.Y - r.y) > 0.5f || NearWayIn(p) || who.Ways.Dry < 0f && !_w.Nav.Rects[rect].Water) continue;
                    s ??= _w.AddSquad(Faction.Dead, p, 40f);
                    _w.Add(who, s, p, _w.Chance() * 360f, true);
                    break;
                }
        }

        /// <summary>Once in a while, on the server: more smugglers when their time has come.</summary>
        public void Step(int tick)
        {
            if (tick < _nextWave || tick > _started + (int)(((Seconds > 0f ? Seconds : _w.Plan.seconds) - 180f) * FoeWorld.Hz)) return;
            _nextWave = tick + (int)(5f * FoeWorld.Hz); // when nothing fits now, try again soon
            if (_w.Chance() > Smuggling) // on a night when they stay away, some groups never come
            {
                _nextWave = tick + (int)(_w.Between(WaveLeast, WaveMost) * Waiting * FoeWorld.Hz);
                return;
            }
            int alive = 0;
            foreach (var f in _w.Foes) if (!f.Dead) alive++;
            if (alive + 3 > Most || _doors.Count == 0) return;
            Vec at = _doors[_w.Below(_doors.Count)];
            foreach (var p in _w.Players)
                if (p.Here && (Vec.DistanceSquared(p.Pos, at) < 45f * 45f && MathF.Abs(p.Pos.Y - at.Y) < 8f || _w.Map.Clear(p.Pos + new Vec(0f, 1.6f, 0f), at + new Vec(0f, 1.6f, 0f)))) return;
            if (!Pick(r => r.hot, out Vec home)) return;
            var s = _w.AddSquad(Faction.Smugglers, home, 30f);
            Smugglers(s, at, 2 + _w.Below(2), true);
            Waves++;
            _nextWave = tick + (int)(_w.Between(WaveLeast, WaveMost) * Waiting * FoeWorld.Hz);
        }
    }
}
