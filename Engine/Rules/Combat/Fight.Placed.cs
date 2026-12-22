using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Threading;
using Sapien.Abilities;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Combat
{
    /// <summary>One thing a skill left in the world: see <see cref="PlacedKind"/> for what A and B mean.</summary>
    public sealed class Placed
    {
        public PlacedKind Kind;
        public WeaponKind Weapon;
        public ushort Skill;
        public Body By;
        /// <summary>Another server looks after it; null = ours.</summary>
        public IAbroad Abroad;
        public int Start, End;
        public Vector3 A, B;
        public bool Stands(int tick) => Kind != PlacedKind.None && tick >= Start && tick < End;
    }

    public sealed partial class Fight
    {
        public const int MaxTraps = 3, BlastShownTicks = 30;
        public const float TrapRadius = 1.6f, TrapSnareSeconds = 1.5f, TrapChainRadius = 6f, RevealSeconds = 4f, HasteSeconds = 10f;
        public const float WallThickness = 0.7f, WallBurnDamage = 6f, DeflectRadius = 3.2f, PickupRadius = 1.4f, PickupMana = 4f;

        Placed[] _placed = new Placed[64];
        public ReadOnlySpan<Placed> Things => _placed;
        /// <summary>The slots of each kind, lowest first: in a great fight thousands of things stand about, and a shot asks only for two kinds.</summary>
        readonly List<int>[] _ofKind = NewLists();
        static List<int>[] NewLists() { var all = new List<int>[Enum.GetValues<PlacedKind>().Length]; for (int i = 0; i < all.Length; i++) all[i] = new(); return all; }
        List<int> Of(PlacedKind kind) => _ofKind[(int)kind];
        /// <summary>No slot below this one is free.</summary>
        int _freeFrom;

        // kegs and covers by place, for the shots; made anew when one came or went
        readonly Balls _kegs = new(), _covers = new();
        bool _stale;

        /// <summary>The kegs, or the covers, that a shot from a to b may touch. Their numbers count within <see cref="Of"/>.</summary>
        Line Touched(PlacedKind kind, Vector3 a, Vector3 b, float radius)
        {
            if (_stale)
            {
                _stale = false;
                Lay(_kegs, Of(PlacedKind.Keg), GunnerRules.KegMiddle, _ => GunnerRules.KegSize + 0.05f);
                Lay(_covers, Of(PlacedKind.Cover), 0f, p => MathF.Abs(p.B.X) + MathF.Abs(p.B.Y) + 0.4f);
            }
            var way = b - a;
            float far = way.Length();
            return new Line(kind == PlacedKind.Keg ? _kegs : _covers, a, far > 1e-5f ? way / far : Vector3.Zero, far, radius);
        }

        void Lay(Balls into, List<int> slots, float up, Func<Placed, float> reach)
        {
            into.Room(slots.Count);
            into.Count = slots.Count;
            for (int i = 0; i < slots.Count; i++) into.Set(i, _placed[slots[i]].A + Vector3.UnitY * up, reach(_placed[slots[i]]));
        }

        void SetKind(int slot, PlacedKind kind)
        {
            var p = _placed[slot];
            _stale |= p.Kind is PlacedKind.Keg or PlacedKind.Cover || kind is PlacedKind.Keg or PlacedKind.Cover;
            _ropesStale |= p.Kind == PlacedKind.Zipline || kind == PlacedKind.Zipline;
            if (p.Kind == kind) return;
            if (p.Kind != PlacedKind.None) { var had = Of(p.Kind); had.RemoveAt(had.BinarySearch(slot)); }
            p.Kind = kind;
            if (kind != PlacedKind.None) { var now = Of(kind); now.Insert(~now.BinarySearch(slot), slot); }
        }

        void Tell(int slot) => Watcher.Placed(slot, _placed[slot], Tick);

        void Place(Body by, in PlaceRequest r)
        {
            // only so many at once: the oldest goes
            int most = r.Kind switch { PlacedKind.SnareTrap => MaxTraps, PlacedKind.Keg => GunnerRules.MaxKegs, PlacedKind.Cover or PlacedKind.Deflector or PlacedKind.WatchingEye => 1, _ => 0 };
            int live = 0, oldest = -1, free = Math.Max(_freeFrom, FirstThing);
            while (free < _placed.Length && _placed[free].Stands(Tick)) free++;
            foreach (int i in Of(r.Kind))
            {
                var p = _placed[i];
                if (!p.Stands(Tick) || p.By != by || p.Kind == PlacedKind.Cover && p.Skill != r.Skill || p.Kind == PlacedKind.Keg && p.B.Y < 0f) continue;
                live++;
                if (oldest < 0 || p.Start < _placed[oldest].Start) oldest = i;
            }
            if (most > 0 && live >= most) { _placed[oldest].End = Tick; Tell(oldest); }
            RoomFor(free);
            _freeFrom = free + 1;
            SetKind(free, r.Kind);
            var n = _placed[free];
            n.Abroad = null;
            (n.Weapon, n.Skill, n.By, n.Start, n.End, n.A, n.B) = (r.Weapon, r.Skill, by, Tick, Tick + Math.Max(1, AbilityTime.ToTicks(r.Seconds)), r.A, r.B);
            Tell(free);
        }

        /// <summary>Something that stands is gone from now on.</summary>
        internal void TakeAway(int slot, int tick) { _placed[slot].End = tick; Tell(slot); }

        void RoomFor(int slot)
        {
            int had = _placed.Length;
            if (slot < had) return;
            Array.Resize(ref _placed, Math.Max(slot + 64, had * 2));
            for (int i = had; i < _placed.Length; i++) _placed[i] = new Placed();
        }

        void StepPlaced()
        {
            for (int i = 0; i < _placed.Length; i++)
            {
                var p = _placed[i];
                if (p.Kind == PlacedKind.None) { _freeFrom = Math.Min(_freeFrom, i); continue; }
                if (!p.Stands(Tick)) { SetKind(i, PlacedKind.None); _freeFrom = Math.Min(_freeFrom, i); continue; }
                if (p.Abroad != null) continue;
                switch (p.Kind)
                {
                    case PlacedKind.HailstormWall: if (Tick % 6 == 0) BurnAndHasten(p); break;
                    case PlacedKind.SnareTrap:
                        if (p.B.Y > 0.5f || Tick % 2 != 0 || Tick < p.Start + 30 || !Trodden(p)) break;
                        Spring(i);
                        if (p.By.Seat?.Kit.Loadout.HasPassive(SkillIds.TrappersKit) == true)
                            foreach (int k in Of(PlacedKind.SnareTrap).ToArray())
                                if (_placed[k] is { B.Y: <= 0.5f } o && o.By == p.By && o.Stands(Tick) && Vector3.DistanceSquared(o.A, p.A) <= TrapChainRadius * TrapChainRadius) Spring(k);
                        break;
                    case PlacedKind.Keg:
                        if (p.B.Y <= 0f || Tick < p.Start + (int)p.B.Y) break;
                        p.B.Y = -1f;
                        p.End = Tick + BlastShownTicks;
                        Tell(i);
                        var at = p.A + Vector3.UnitY * GunnerRules.KegMiddle;
                        Area(p.By, new AreaHit { Skill = p.Skill, Centre = at, End = at, Radius = p.B.X, Damage = p.B.Z, Knockback = 6f, Launch = 3f }, false);
                        ThrowFriends(p.By, at, p.B.X);
                        break;
                    case PlacedKind.Field: StepField(p); break;
                    case PlacedKind.Deflector: Deflect(p.By, p.By.Feet + Vector3.UnitY * 1.2f, DeflectRadius); break;
                    case PlacedKind.Pickup:
                        if (p.By.Seat == null || Vector3.DistanceSquared(p.A, p.By.Feet + Vector3.UnitY * 0.5f) >= PickupRadius * PickupRadius * 2.5f) break;
                        AddMana(p.By.Seat, PickupMana);
                        p.End = Tick;
                        Tell(i);
                        break;
                }
            }
        }

        bool Trodden(Placed p)
        {
            var near = new Along(this, p.A, Vector3.Zero, 0f, TrapRadius + 2f);
            while (near.Next())
            {
                var b = near.Now;
                if (b.Dead || b.Side == Side.Props || !Enemies(p.By, b)) continue;
                var d = b.Feet - p.A;
                if (MathF.Abs(d.Y) <= 2f && d.X * d.X + d.Z * d.Z < TrapRadius * TrapRadius) return true;
            }
            return false;
        }

        void Spring(int slot)
        {
            var p = _placed[slot];
            p.B.Y = 1f; // sprung: the darts are drawn, then it fades
            p.End = Tick + 40;
            Tell(slot);
            var near = new Along(this, p.A, Vector3.Zero, 0f, TrapRadius + 3f);
            while (near.Next())
            {
                var b = near.Now;
                if (b.Dead || !Enemies(p.By, b) || Vector3.DistanceSquared(b.Feet, p.A) > (TrapRadius + 0.6f) * (TrapRadius + 0.6f) + 4f) continue;
                b.Pin(TrapSnareSeconds, Tick);
                Reveal(b, p.By.Party);
                Settle(p.By, b, 12f, new HitInfo { Region = HitRegion.Legs, At = p.A, Way = Vector3.UnitY });
            }
        }

        /// <summary>Is a point inside a Hailstorm wall, with a margin for the body?</summary>
        public static bool InsideWall(Placed w, Vector3 p, float margin)
        {
            var l = Maths.Turn(-w.B.Z, p - w.A);
            return MathF.Abs(l.X) < w.B.X + margin && MathF.Abs(l.Z) < WallThickness * 0.5f + margin && l.Y > -0.5f && l.Y < w.B.Y + 0.5f;
        }

        void BurnAndHasten(Placed w)
        {
            var near = new Along(this, w.A, Vector3.Zero, 0f, w.B.X + w.B.Y + 1.5f);
            while (near.Next())
            {
                var b = near.Now;
                var p = b.Feet + Vector3.UnitY;
                if (b.Dead || !InsideWall(w, p, 0.45f)) continue;
                if (Allies(w.By, b))
                {
                    if (b.Seat == null || Tick < b.NextWallStack) continue;
                    b.NextWallStack = Tick + AbilityTime.TickRate; // one stack a second inside
                    AbilitySimulation.AddHaste(ref b.Seat.State.Skills, 1, Tick + AbilityTime.ToTicks(HasteSeconds));
                }
                else if (Tick % 30 == 0 && Enemies(w.By, b)) Settle(w.By, b, WallBurnDamage, new HitInfo { Region = HitRegion.Torso, At = p, Way = Vector3.UnitY });
            }
        }

        bool PartyWallStands(Body by)
        {
            foreach (int i in Of(PlacedKind.HailstormWall)) if (_placed[i].Stands(Tick) && Allies(by, _placed[i].By)) return true;
            return false;
        }

        /// <summary>
        /// Anybody's shot (a segment) or blast (a point) sets off every keg it touches, <paramref name="delay"/> ticks from now; the
        /// blast is its owner's. <paramref name="at"/> is where along the segment the first one was met.
        /// </summary>
        bool LightKegs(Vector3 a, Vector3 b, float radius, int delay, out Vector3 at)
        {
            at = b;
            float first = float.MaxValue;
            var near = Touched(PlacedKind.Keg, a, b, radius);
            while (near.Next())
            {
                int i = Of(PlacedKind.Keg)[near.Now];
                var p = _placed[i];
                if (!p.Stands(Tick) || p.B.Y < 0f) continue;
                if (!GunnerRules.KegStruck(a.X, a.Y, a.Z, b.X, b.Y, b.Z, p.A.X, p.A.Y, p.A.Z, radius, out float t)) continue;
                if (t < first) { first = t; at = Vector3.Lerp(a, b, t); }
                if (p.B.Y > 0f) continue; // lit already
                p.B.Y = Math.Max(1, Tick + delay - p.Start);
                Tell(i);
            }
            return first <= 1f;
        }

        /// <summary>Does an enemy's cover stop a shot from a to b? What it stops wears it down. Creatures' shots are stopped by players' covers.</summary>
        public bool CoverStops(Body by, Vector3 a, Vector3 b, float damage, out Vector3 at)
        {
            at = b;
            float first = float.MaxValue;
            int slot = -1;
            var near = Touched(PlacedKind.Cover, a, b, 0f);
            while (near.Next())
            {
                int i = Of(PlacedKind.Cover)[near.Now];
                var p = _placed[i];
                if (!p.Stands(Tick) || by != null && Allies(by, p.By)) continue;
                if (!GunnerRules.CoverStops(a.X, a.Y, a.Z, b.X, b.Y, b.Z, p.A.X, p.A.Y, p.A.Z, p.B.X, p.B.Y, p.B.Z, out float t) || t >= first) continue;
                (first, slot) = (t, i);
            }
            if (slot < 0) return false;
            at = Vector3.Lerp(a, b, first);
            _placed[slot].End = Math.Max(Tick, _placed[slot].End - AbilityTime.ToTicks(damage * GunnerRules.CoverSecondsPerDamage));
            Tell(slot);
            return true;
        }

        /// <summary>Does something of a player's stop a creature's bolt on its way to where it lands: a cover, or a Deflecting Volley?</summary>
        public bool StopsBolt(Vector3 from, Vector3 to, float damage)
        {
            foreach (int i in Of(PlacedKind.Deflector))
                if (_placed[i] is var p && p.Stands(Tick) && Vector3.DistanceSquared(p.By.Feet + Vector3.UnitY * 1.2f, to) <= DeflectRadius * DeflectRadius) return true;
            return CoverStops(null, from, to, damage, out _);
        }

        /// <summary>The ropes that hang from skills right now, for the motor.</summary>
        public sealed class Ropes(Fight fight, (Vector3 a, Vector3 b)[] fixedOnes) : IZiplineSet
        {
            public int Count => fixedOnes.Length + fight.Of(PlacedKind.Zipline).Count;
            public bool TryGet(int i, out Vector3 a, out Vector3 b)
            {
                if (i < fixedOnes.Length) { (a, b) = fixedOnes[i]; return true; }
                var p = fight._placed[fight.Of(PlacedKind.Zipline)[i - fixedOnes.Length]];
                (a, b) = (p.A, p.B);
                return p.Stands(fight.Tick);
            }

            // where each begins, which way it goes and how long it is, side by side in memory; laid anew when one was hung or taken down
            float[][] _lines;
            readonly object _laying = new();

            void Lay()
            {
                lock (_laying)
                {
                    if (!fight._ropesStale && _lines != null) return;
                    int n = Count;
                    var lines = new float[7][];
                    for (int k = 0; k < 7; k++) lines[k] = new float[(n + 7) & ~7]; // no length: never near
                    for (int i = 0; i < n; i++)
                    {
                        TryGet(i, out var a, out var b);
                        float length = (b - a).Length();
                        if (length < 0.1f) continue;
                        var way = (b - a) / length;
                        for (int k = 0; k < 3; k++) (lines[k][i], lines[3 + k][i]) = (a[k], way[k]);
                        lines[6][i] = length;
                    }
                    Volatile.Write(ref _lines, lines);
                    Volatile.Write(ref fight._ropesStale, false);
                }
            }

            /// <summary>Eight ropes at a time: in a great fight hundreds hang about, and everybody asks at every tick.</summary>
            public int Next(int from, Vector3 at, float reach)
            {
                if (Volatile.Read(ref fight._ropesStale) || Volatile.Read(ref _lines) == null) Lay();
                var lines = _lines;
                Vector256<float> x = Vector256.Create(at.X), y = Vector256.Create(at.Y), z = Vector256.Create(at.Z), most = Vector256.Create((reach + 0.1f) * (reach + 0.1f));
                float[] ax = lines[0], ay = lines[1], az = lines[2], wx = lines[3], wy = lines[4], wz = lines[5], length = lines[6];
                for (int i = from & ~7; i < ax.Length; i += 8)
                {
                    Vector256<float> dx = x - Vector256.Create(ax, i), dy = y - Vector256.Create(ay, i), dz = z - Vector256.Create(az, i);
                    Vector256<float> vx = Vector256.Create(wx, i), vy = Vector256.Create(wy, i), vz = Vector256.Create(wz, i);
                    var along = dx * vx + dy * vy + dz * vz;
                    (dx, dy, dz) = (dx - along * vx, dy - along * vy, dz - along * vz);
                    uint hit = Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(dx * dx + dy * dy + dz * dz, most) & Vector256.GreaterThan(along, Vector256<float>.Zero) & Vector256.LessThan(along, Vector256.Create(length, i)));
                    if (i < from) hit &= ~0u << (from - i);
                    if (hit != 0) return i + BitOperations.TrailingZeroCount(hit);
                }
                return int.MaxValue;
            }
        }
        bool _ropesStale;
    }
}
