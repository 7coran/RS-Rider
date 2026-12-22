using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Combat
{
    /// <summary>
    /// The server on the other side of a border. Of its people near the border this one has copies, which stand, are seen and are hit here like
    /// anybody else; what a hit then comes to is decided where they belong.
    /// </summary>
    public interface IAbroad
    {
        /// <summary>One of theirs was hit here.</summary>
        void Hurt(Body by, Body who, float damage, in HitInfo info);
        /// <summary>One of theirs landed a hit on one of ours; one of theirs had a part in killing it.</summary>
        void Landed(Body who, bool precise, ushort skill) { }
        void Paid(Body who, Loot.LootSource worth, int level, Vector3 at) { }
    }

    /// <summary>Everything a fight knows about somebody beside <see cref="PlayerState"/> and <see cref="PlayerKit"/>, as plain numbers.</summary>
    public struct BodyFacts
    {
        public Vector3 Place;
        public float Yaw, AirTop;
        public int Health, MaxHealth, LastHurt, Hurts, Landed, LandedTick, NextBreak, NextWallStack, RevealedUntil, RevealParty, Party, HeldUntil, AirSince, Level;
        public int SafeUntil, FreeUntil, ParryUntil, GuardUntil, LungeUntil, WhirlUntil, LeapFrom, SanctUntil, CritterUntil, ArtHeldUntil, LastMagUntil, LastMagRest, Streak, StreakUntil, PortalRest, NextLift, Ward, Imbued, GrudgeLeft;
        /// <summary>Ids, 0 = nobody.</summary>
        public int Guard, Grudge;
        public RhythmState Rhythm;
        public FightTwistState Twist;
        public BodyShape Shape;
        public BodyKind Kind;
        public Side Side;
        public Loot.LootSource Worth;
        public bool Iron, Untouchable, WindingUp, Unpaid;
        public Vector3 SpotA, SpotB, SpotFacing;
        public float SpotRadius, SpotMinCos, SpotScale, SpotLift;
        public int SpotId;
    }

    public sealed partial class Fight
    {
        /// <summary>
        /// With servers side by side every number may be given out by one of them only: bodies, things and shots count from here.
        /// Set them before anybody comes in.
        /// </summary>
        public int FirstId = 1, FirstThing, FirstShot;
        /// <summary>Numbers of ours whose bodies now belong to another server.</summary>
        public readonly HashSet<int> Lent = new();

        /// <summary>A copy of somebody who belongs to another server.</summary>
        public Body AddCopy(int id, Side side, bool player, IAbroad of)
        {
            if (Find(id) != null) throw new InvalidOperationException($"there is a body {id} already");
            var b = Add(id, side, player ? new Seat(this) : null);
            if (player) b.Seat.Body = b;
            b.Abroad = of;
            return b;
        }

        public void Write(Body b, out BodyFacts f)
        {
            f = new BodyFacts
            {
                Place = b.Place, Yaw = b.Yaw, AirTop = b.AirTop, Health = b.Health, MaxHealth = b.MaxHealth, LastHurt = b.LastHurt, Hurts = b.Hurts, Landed = b.Landed, LandedTick = b.LandedTick,
                NextBreak = b.NextBreak, NextWallStack = b.NextWallStack, RevealedUntil = b.RevealedUntil, RevealParty = b.RevealParty, Party = b.Party, HeldUntil = b.Seat?.HeldUntil ?? 0, AirSince = b.AirSince, Level = b.Level,
                SafeUntil = b.Arts.SafeUntil, FreeUntil = b.Arts.FreeUntil, ParryUntil = b.Arts.ParryUntil, GuardUntil = b.Arts.GuardUntil, LungeUntil = b.Arts.LungeUntil, WhirlUntil = b.Arts.WhirlUntil, LeapFrom = b.Arts.LeapFrom,
                SanctUntil = b.Arts.SanctUntil, CritterUntil = b.Arts.CritterUntil, ArtHeldUntil = b.Arts.HeldUntil, LastMagUntil = b.Arts.LastMagUntil, LastMagRest = b.Arts.LastMagRest, Streak = b.Arts.Streak, StreakUntil = b.Arts.StreakUntil,
                PortalRest = b.Arts.PortalRest, NextLift = b.Arts.NextLift, Ward = b.Arts.Ward, Imbued = b.Arts.Imbued, Guard = b.Arts.Guard?.Id ?? 0, Grudge = b.Arts.Grudge?.Id ?? 0, GrudgeLeft = b.Arts.GrudgeLeft,
                Rhythm = b.Rhythm, Twist = b.Twist, Shape = b.Shape, Kind = b.Kind, Side = b.Side, Worth = b.Worth, Iron = b.Arts.Iron, Untouchable = b.Untouchable, WindingUp = b.WindingUp, Unpaid = b.Unpaid,
                SpotA = b.Spot.A, SpotB = b.Spot.B, SpotFacing = b.Spot.Facing, SpotRadius = b.Spot.Radius, SpotMinCos = b.Spot.MinCos, SpotScale = b.SpotScale, SpotLift = b.SpotLift, SpotId = b.Spot.Id,
            };
        }

        public void Read(Body b, in BodyFacts f)
        {
            (b.Place, b.Yaw, b.AirTop, b.Health, b.MaxHealth, b.LastHurt, b.Hurts, b.Landed, b.LandedTick) = (f.Place, f.Yaw, f.AirTop, f.Health, f.MaxHealth, f.LastHurt, f.Hurts, f.Landed, f.LandedTick);
            (b.NextBreak, b.NextWallStack, b.RevealedUntil, b.RevealParty, b.Party, b.AirSince, b.Level) = (f.NextBreak, f.NextWallStack, f.RevealedUntil, f.RevealParty, f.Party, f.AirSince, f.Level);
            if (b.Seat != null) b.Seat.HeldUntil = f.HeldUntil;
            b.Arts = new ArtState
            {
                SafeUntil = f.SafeUntil, FreeUntil = f.FreeUntil, ParryUntil = f.ParryUntil, GuardUntil = f.GuardUntil, LungeUntil = f.LungeUntil, WhirlUntil = f.WhirlUntil, LeapFrom = f.LeapFrom, SanctUntil = f.SanctUntil,
                CritterUntil = f.CritterUntil, HeldUntil = f.ArtHeldUntil, LastMagUntil = f.LastMagUntil, LastMagRest = f.LastMagRest, Streak = f.Streak, StreakUntil = f.StreakUntil, PortalRest = f.PortalRest, NextLift = f.NextLift,
                Ward = f.Ward, Imbued = (byte)f.Imbued, Iron = f.Iron, Guard = Find(f.Guard), Grudge = Find(f.Grudge), GrudgeLeft = f.GrudgeLeft,
            };
            (b.Rhythm, b.Twist, b.Shape, b.Kind, b.Worth, b.Untouchable, b.WindingUp, b.Unpaid) = (f.Rhythm, f.Twist, f.Shape, f.Kind, f.Worth, f.Untouchable, f.WindingUp, f.Unpaid);
            b.Spot = new() { Id = (byte)f.SpotId, A = f.SpotA, B = f.SpotB, Facing = f.SpotFacing, Radius = f.SpotRadius, MinCos = f.SpotMinCos };
            (b.SpotScale, b.SpotLift) = (f.SpotScale, f.SpotLift);
        }

        /// <summary>Where a copy stood at this tick, for whoever shoots at it later. After <see cref="Step"/>.</summary>
        public void Stood(Body b)
        {
            if (!b.Dead) { int air = b.AirSince; float top = b.AirTop; b.Stand(Tick); (b.AirSince, b.AirTop) = (air, top); }
            if (b.Id < _wasId.Length && _wasId[b.Id] == b) _trail[Tick % Trail][b.Id] = b.Feet;
        }

        /// <summary>What a player did in a tick that was run late, after <see cref="Step"/>.</summary>
        public void Late(Body b)
        {
            Carry(b, b.Seat);
            if (b.Seat.Events.Shot) Fire(b, b.Seat);
        }

        /// <summary>A thing that belongs to another server, as it is there now. Its shots and blasts are that server's; here it only stands.</summary>
        public void Mirror(int slot, in Placed as_, IAbroad of)
        {
            RoomFor(slot);
            SetKind(slot, as_.Kind);
            var p = _placed[slot];
            (p.Weapon, p.Skill, p.By, p.Start, p.End, p.A, p.B, p.Abroad) = (as_.Weapon, as_.Skill, as_.By, as_.Start, as_.End, as_.A, as_.B, of);
            _stale |= p.Kind is PlacedKind.Keg or PlacedKind.Cover;
            _ropesStale |= p.Kind == PlacedKind.Zipline;
            Tell(slot);
        }

        /// <summary>A shot of the other side met a thing of ours: a keg was lit, a cover worn down.</summary>
        public void Touched(int slot, int start, float lit, int end)
        {
            if (slot >= _placed.Length || _placed[slot] is not { Abroad: null } p || p.Start != start || !p.Stands(Tick)) return;
            if (p.Kind == PlacedKind.Keg && p.B.Y == 0f && lit > 0f) p.B.Y = lit;
            if (end < p.End) p.End = Math.Max(Tick, end);
            Tell(slot);
        }
    }
}
