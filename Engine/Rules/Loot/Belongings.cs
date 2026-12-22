using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Progression;

namespace Sapien.Loot
{
    /// <summary>What a character's gear and level amount to right now.</summary>
    public struct GearStats
    {
        public int Level;
        /// <summary>Item level behind damage and healing, and behind health.</summary>
        public float Attack, Armour;
        public TraitSet Traits;
        public int MaxHealth;
    }

    /// <summary>A pile as its owner sees it from afar. Id 0 = none.</summary>
    public struct PileMark
    {
        public Vector3 At;
        public byte Id;
        /// <summary>The best thing in it, so that its name can stand over it.</summary>
        public Item Thing;
        public readonly Rarity Best => Thing.Rarity;
    }

    [InlineArray(Size)] public struct PileMarks { public const int Size = 8; PileMark _first; }

    /// <summary>Everything a player owns, as one block: the owner is sent it, everybody else only <see cref="Gear"/> and <see cref="Looks"/>.</summary>
    public struct Goods
    {
        public GearSlots Gear;
        public BagSlots Bag;
        /// <summary>What lies in the pile that is open.</summary>
        public PileSlots Open;
        public Wallet Wallet;
        public LookSet Looks;
        public int Xp;
        public PileMarks Piles;
        /// <summary>Containers this player has emptied, a bit each, until they fill again.</summary>
        public ulong Emptied;
        /// <summary>The last request the server ran, and how it went.</summary>
        public byte Ack; public LootResult Result;
        /// <summary>The pile that is open, 0 = none.</summary>
        public byte OpenPile;
        /// <summary>Counts the times E could not take everything.</summary>
        public byte Refused;

        public readonly int Level => XpCurve.LevelForXp(Xp);

        /// <summary>The nearest pile, by the distance that counts for reaching it. -1 = none.</summary>
        public readonly int Nearest(Vector3 from, out float far)
        {
            int best = -1;
            far = float.PositiveInfinity;
            for (int i = 0; i < PileMarks.Size; i++)
            {
                if (Piles[i].Id == 0) continue;
                float d = Belongings.Distance(from, Piles[i].At);
                if (d < far) (far, best) = (d, i);
            }
            return best;
        }
    }

    /// <summary>What stands in the world for loot: chests to open and benches to work at.</summary>
    public interface ILootPlaces
    {
        /// <summary>The chest in reach that is nearest (0 to 63), or -1; loot falls in front of it.</summary>
        int Chest(Vector3 from, float reach, out float far, out Vector3 front);
        bool Bench(Vector3 from, float reach);
        bool Bank(Vector3 from, float reach) => false;
        bool AuctionHall(Vector3 from, float reach) => false;
    }

    /// <summary>
    /// A player's items on the server: worn gear, bag, materials, and the loot lying around for them. The owner asks for changes
    /// through the input stream (<see cref="LootEdit"/>), one request at a time, repeated until the answer comes back. Every rule
    /// lives in <see cref="LootDesk"/>; this says who stands where and keeps the result.
    /// Loot is personal: a kill or chest rolls for each player and leaves a pile only they can see. E opens the nearest pile, E again
    /// takes everything.
    /// </summary>
    public sealed partial class Belongings
    {
        /// <summary>How close a pile must be to open it, and to stay open.</summary>
        public const float PileReach = 2.6f, KeepOpenReach = 4.5f;
        /// <summary>New loot joins one of the player's piles this close, so a pack leaves one pile.</summary>
        public const float MergeRadius = 4f;
        public const float PileSeconds = 300f, ChestSeconds = 900f;
        const float ReachSlack = 1.25f, BenchSlack = 3f;
        /// <summary>Health comes back when nobody was fought for this long, so much of it a second.</summary>
        const float RestAfter = 6f, RestPerSecond = 0.06f;

        static int Ticks(float seconds) => (int)MathF.Ceiling(seconds * 60f);

        public readonly Body Body;
        public Goods Goods;
        /// <summary>Goes up whenever <see cref="Goods"/> changes, so that it is sent only then.</summary>
        public int Version { get; private set; } = 1;
        /// <summary>The raid side: kit, Locker, the run they are on. Null where there are no extraction dungeons.</summary>
        public Raider Raid;
        /// <summary>On a run in an extraction dungeon: main gear is stowed and raid kit counts instead.</summary>
        public bool InRaid => Raid != null && Raid.Mine.Inside;
        readonly ILootPlaces _places;
        LootRng _rng;
        int _tick;

        /// <param name="kit">The character's level and the weapons it starts with; every slot gets a Common of its level.</param>
        public Belongings(Body body, ILootPlaces places, ulong seed, int level = 1)
        {
            (Body, _places, _rng) = (body, places, new LootRng(seed));
            Goods.Xp = XpCurve.TotalForLevel(level);
            Goods.Gear = Starting(in body.Seat.Kit.Loadout, level);
            Refresh(true);
        }

        static GearSlots Starting(in AbilityLoadout l, int level)
        {
            var g = new GearSlots();
            void Put(GearSlot slot, ushort def)
            {
                var it = Item.Gear(def, level);
                it.Bound = true;
                g.Set((int)slot, it);
            }
            void Arm(GearSlot slot, WeaponKind kind) { if (kind != WeaponKind.Unarmed) Put(slot, ItemCatalog.WeaponId(kind)); }
            for (int i = 0; i < ItemCatalog.ArmourSlots; i++) Put((GearSlot)i, ItemCatalog.ArmourId(ArmourSet.Bone, (GearSlot)i));
            Put(GearSlot.TrinketA, ItemCatalog.TrinketId(0));
            Put(GearSlot.TrinketB, ItemCatalog.TrinketId(1));
            Put(GearSlot.Bag, ItemCatalog.Satchel);
            Arm(GearSlot.MainA, l.MainWeapon(0)); Arm(GearSlot.OffA, l.OffWeapon(0));
            Arm(GearSlot.MainB, l.MainWeapon(1)); Arm(GearSlot.OffB, l.OffWeapon(1));
            return g;
        }

        // ---------------------------------------------------------------- what it is worth

        GearStats _stats;
        int _statsVersion, _statsSet;

        ref GearSlots Worn => ref InRaid ? ref Raid.Mine.Kit : ref Goods.Gear;

        /// <summary>Totals of what is worn, and level. Worked out only when something changed. In a raid only traits and health mean anything.</summary>
        public ref readonly GearStats Stats
        {
            get
            {
                int set = Body.Seat.State.Skills.DrawnSet == 1 ? 1 : 0;
                if (_statsVersion == Version && _statsSet == set) return ref _stats;
                (_statsVersion, _statsSet) = (Version, set);
                int level = Goods.Level;
                ref var worn = ref Worn;
                float armour = GearRules.ArmourLevel(in worn);
                _stats = new GearStats
                {
                    Level = level, Attack = GearRules.AttackLevel(in worn, set), Armour = armour, Traits = GearRules.Traits(in worn, set),
                    MaxHealth = InRaid ? Raid.MostHealth : WorldScaling.MaxHealth(level, armour),
                };
                return ref _stats;
            }
        }

        public float ExactLevel => WorldScaling.ExactLevel(Goods.Xp);
        /// <summary>The level this player meets an enemy of <paramref name="home"/> level at. In a raid everything is an even match.</summary>
        public float EnemyLevel(int home) => InRaid ? ExactLevel : WorldScaling.EnemyLevel(ExactLevel, home);

        /// <summary>Health and the weapons in hand follow what is worn.</summary>
        public void Refresh(bool refill)
        {
            Version++;
            int max = Stats.MaxHealth, old = Math.Max(1, Body.MaxHealth);
            Body.MaxHealth = max;
            if (refill && !Body.Dead) Body.Health = max;
            else if (max != old && Body.Health > 0) Body.Health = Math.Clamp((int)MathF.Round(Body.Health * (max / (float)old)), 1, max);

            WeaponKind Kind(GearSlot s) => GearRules.Weapon(Worn.Get((int)s));
            ref var l = ref Body.Seat.Kit.Loadout;
            WeaponKind a = Kind(GearSlot.MainA), b = Kind(GearSlot.OffA), c = Kind(GearSlot.MainB), d = Kind(GearSlot.OffB);
            if (l.MainWeapon(0) == a && l.OffWeapon(0) == b && l.MainWeapon(1) == c && l.OffWeapon(1) == d) return;
            l.SetWeapons(0, a, b);
            l.SetWeapons(1, c, d);
            Body.Seat.State.Skills.BufferedSlot = AbilityState.NoSlot;
        }

        /// <summary>Levels gained.</summary>
        public int AddXp(int amount)
        {
            if (amount <= 0) return 0;
            int before = Goods.Level;
            Goods.Xp += amount;
            int gained = Goods.Level - before;
            Refresh(gained > 0);
            return gained;
        }

        /// <summary>Straight into the purse of materials (rewards).</summary>
        public void GiveShards(Rarity r, int n) { Goods.Wallet.AddShards(r, n); Version++; }

        /// <summary>Told of what this player did in the world that a guild counts.</summary>
        public Action<Guild.Deed> Did;
        /// <summary>Lamps on the city's roofs they have lit, a bit each (<see cref="Events.Lamps"/>).</summary>
        public ulong Lamps;
        /// <summary>Trails followed to their end, a bit each; the one they are on, from 1, and how many notes of it they have found (<see cref="Events.Trail"/>).</summary>
        public uint TrailsDone;
        /// <summary>The best medal of every shooting run, two bits each (<see cref="Events.Gallery.Has"/>).</summary>
        public uint Galleries;
        public byte Trail, TrailStep;

        /// <summary>Straight into the bag (rewards). False when it is full.</summary>
        public bool Give(Item item)
        {
            if (Inventory.Add(ref Goods.Bag, ref Goods.Wallet, Inventory.Space(in Goods.Gear), item) != LootResult.Ok) return false;
            Version++;
            return true;
        }

        // ---------------------------------------------------------------- piles

        sealed class Pile { public byte Id; public Vector3 At; public int Expires; public PileSlots Items; }
        readonly Pile[] _piles = new Pile[PileMarks.Size];
        readonly int[] _refill = new int[64];
        byte _lastPile;

        /// <summary>Distance to a pile, generous up and down.</summary>
        public static float Distance(Vector3 a, Vector3 b) { var d = a - b; d.Y *= 0.5f; return d.Length(); }

        /// <summary>Which thing in a pile matters most: the rarest, of those what can be worn, of those the highest level. -1 = it is empty.</summary>
        public static int Best(in PileSlots s)
        {
            int best = -1, most = -1;
            for (int i = 0; i < PileSlots.Size; i++)
            {
                var it = s.Get(i);
                if (it.IsEmpty) continue;
                int worth = (int)it.Rarity * 4096 + (ItemCatalog.Get(it).IsWorn ? 2048 : 0) + Math.Min(2047, GearRules.ItemLevel(it));
                if (worth > most) (best, most) = (i, worth);
            }
            return best;
        }

        static int Free(in PileSlots s) { int n = 0; for (int i = 0; i < PileSlots.Size; i++) if (s.Get(i).IsEmpty) n++; return n; }
        int Find(byte id) => id == 0 ? -1 : Array.FindIndex(_piles, p => p != null && p.Id == id);

        /// <summary>Rolls personal loot and leaves it at a place. Gives the pile's id, 0 = there was nothing.</summary>
        public byte Drop(LootSource source, float enemyLevel, Vector3 at, bool merge = true)
        {
            Span<Item> loot = stackalloc Item[LootRoller.MaxItems + 1];
            int n = LootRoller.Roll(ref _rng, source, Goods.Level, enemyLevel, in Goods.Gear, loot);
            if (Treasure.FromEnemy(ref _rng, source, Known, out var pattern)) loot[n++] = pattern;
            return n == 0 ? (byte)0 : Lay(loot[..n], at, merge);
        }

        /// <summary>Leaves these things at a place for this player alone. Gives the pile's id.</summary>
        public byte Lay(ReadOnlySpan<Item> loot, Vector3 at, bool merge = true)
        {
            int n = loot.Length, slot = -1;
            if (merge)
                for (int i = 0; i < _piles.Length && slot < 0; i++)
                    if (_piles[i] != null && _piles[i].Id != Goods.OpenPile && Distance(_piles[i].At, at) <= MergeRadius && Free(in _piles[i].Items) >= n) slot = i;
            if (slot < 0)
            {
                slot = PlaceForPile();
                _lastPile = (byte)(_lastPile == 255 ? 1 : _lastPile + 1);
                _piles[slot] = new Pile { Id = _lastPile, At = at };
            }
            var p = _piles[slot];
            p.Expires = _tick + Ticks(PileSeconds);
            for (int i = 0, k = 0; i < PileSlots.Size && k < n; i++) if (p.Items.Get(i).IsEmpty) p.Items.Set(i, loot[k++]);
            Mark(slot);
            return p.Id;
        }

        /// <summary>An empty place, or that of the least valuable (then oldest) pile.</summary>
        int PlaceForPile()
        {
            int worst = -1;
            var least = Rarity.Count;
            for (int i = 0; i < _piles.Length; i++)
            {
                if (_piles[i] == null) return i;
                if (_piles[i].Id == Goods.OpenPile) continue;
                var b = Goods.Piles[i].Best;
                if (worst >= 0 && (b > least || b == least && _piles[i].Expires >= _piles[worst].Expires)) continue;
                (worst, least) = (i, b);
            }
            return worst;
        }

        /// <summary>Shows the owner what became of a pile; an empty one is gone.</summary>
        void Mark(int slot)
        {
            var p = _piles[slot];
            Version++;
            int best = Best(in p.Items);
            if (best >= 0)
            {
                Goods.Piles[slot] = new PileMark { At = p.At, Id = p.Id, Thing = p.Items.Get(best) };
                if (Goods.OpenPile == p.Id) Goods.Open = p.Items;
                return;
            }
            if (Goods.OpenPile == p.Id) Close();
            Goods.Piles[slot] = default;
            _piles[slot] = null;
        }

        /// <summary>The pile that was shut because not everything in it fitted: it stays shut until its owner has walked away from it.</summary>
        byte _shut;

        /// <summary>Standing at a pile is enough to see what is in it.</summary>
        void Look(Vector3 at)
        {
            int near = Goods.Nearest(at, out float far);
            if (_shut != 0 && (near < 0 || Goods.Piles[near].Id != _shut || far > KeepOpenReach)) _shut = 0;
            if (Goods.OpenPile == 0 && near >= 0 && far <= PileReach && Goods.Piles[near].Id != _shut) Open(near);
        }

        void Open(int slot) { Goods.OpenPile = _piles[slot].Id; Goods.Open = _piles[slot].Items; Version++; }
        void Close() { if (Goods.OpenPile == 0) return; Goods.OpenPile = 0; Goods.Open = default; Version++; }

        // ---------------------------------------------------------------- a tick

        /// <summary>Traits whose pattern is known, and looks that may be worn, a bit each.</summary>
        public ulong Known => Treasure.Patterns(in Goods.Wallet, Raid?.Mine.Rank ?? 0);
        public ulong OwnedLooks => Treasure.Looks(in Goods.Wallet, Raid?.Mine.Rank ?? 0);

        /// <summary>After the fight's step of the same tick.</summary>
        public void Step(int tick)
        {
            _tick = tick;
            if (Frozen) return;
            ref var input = ref Body.Seat.Input;
            var at = Body.Feet;
            LoadoutEdit.Obey(ref Body.Seat.Kit.Loadout, ref Body.Seat.State.Skills, input.EditIndex, input.EditValue);
            if (LootEdit.IsLoot(input.EditIndex))
            {
                byte sequence = LootEdit.Sequence(input.EditValue);
                if (sequence != Goods.Ack)      // a repeat of the last request does nothing
                {
                    Goods.Result = Run(LootEdit.Op(input.EditIndex), LootEdit.A(input.EditValue), LootEdit.B(input.EditValue), at);
                    Goods.Ack = sequence;
                    Version++;
                }
            }
            if (!Unsettled) { Bank?.Step(tick, _places, at); Market?.Step(tick, _places, at); }
            bool used = Raid != null && Raid.Step(tick);
            if (!used && !Body.Dead && input.Interact.IsSet) Interact(at);
            if (tick % 15 == 0) Tidy(at);
            if (tick % 6 == 0 && !Body.Dead && !InRaid) Look(at);
            if (tick % 30 == 0 && !Body.Dead && Body.Health < Body.MaxHealth && !InFight && !InRaid) Body.Health = Math.Min(Body.MaxHealth, Body.Health + Math.Max(1, (int)MathF.Round(Body.MaxHealth * RestPerSecond * 0.5f)));
        }

        LootResult Run(LootOp op, int a, int b, Vector3 at)
        {
            if (op == LootOp.Wear) return Goods.Looks.Wear(a, b, OwnedLooks);
            if (op == LootOp.CloseLoot) { Close(); return LootResult.Ok; }
            if (InRaid && op is not (LootOp.Move or LootOp.Sort or LootOp.ToggleKeep)) return LootResult.Stowed;
            int slot = Find(Goods.OpenPile);
            var c = new LootContext
            {
                Level = Goods.Level, AtPile = !Body.Dead && slot >= 0 && Distance(at, _piles[slot].At) <= KeepOpenReach + 1f, AtBench = !Body.Dead && _places?.Bench(at, BenchSlack) == true,
                CanChangeGear = !Body.Dead, Seed = _rng.Next(), Patterns = Known,
            };
            var worn = Goods.Gear;
            var none = default(PileSlots);
            var r = LootDesk.Run(op, a, b, in c, ref Goods.Bag, ref Goods.Gear, ref Goods.Wallet, ref slot >= 0 ? ref _piles[slot].Items : ref none);
            if (slot >= 0 && op is LootOp.Take or LootOp.TakeAll) Mark(slot);
            if (!Slots.Same(in worn, in Goods.Gear)) Refresh(false);
            return r;
        }

        void Interact(Vector3 at)
        {
            if (Find(Goods.OpenPile) >= 0)
            {
                // what did not fit stays where it is, and E is free for other things again
                if (Run(LootOp.TakeAll, 0, 0, at) != LootResult.Ok) { _shut = Goods.OpenPile; Close(); Goods.Refused++; }
                return;
            }
            float chestFar = float.PositiveInfinity;
            var front = Vector3.Zero;
            int chest = _places?.Chest(at, ReachSlack, out chestFar, out front) ?? -1;
            if (chest >= 0 && (Goods.Emptied >> chest & 1) != 0) (chest, chestFar) = (-1, float.PositiveInfinity);
            int near = Goods.Nearest(at, out float far);
            if (near >= 0 && far <= PileReach && far <= chestFar) { Open(near); return; }
            if (chest < 0) return;
            Goods.Emptied |= 1UL << chest;
            _refill[chest] = _tick + Ticks(ChestSeconds);
            Did?.Invoke(Guild.Deed.Chest);
            Version++;
            int slot = Find(Drop(LootSource.Chest, ExactLevel, front, false));
            if (slot >= 0) Open(slot);
        }

        /// <summary>Closes piles walked away from, drops old ones, fills chests again.</summary>
        void Tidy(Vector3 at)
        {
            int open = Find(Goods.OpenPile);
            if (Goods.OpenPile != 0 && (Body.Dead || InRaid || open < 0 || Distance(at, _piles[open].At) > KeepOpenReach)) Close();
            for (int i = 0; i < _piles.Length; i++)
                if (_piles[i] != null && _tick >= _piles[i].Expires && _piles[i].Id != Goods.OpenPile) (_piles[i], Goods.Piles[i], Version) = (null, default, Version + 1);
            for (int i = 0; Goods.Emptied >> i != 0 && i < 64; i++)
                if ((Goods.Emptied >> i & 1) != 0 && _tick >= _refill[i]) { Goods.Emptied &= ~(1UL << i); Version++; }
        }

        // ---------------------------------------------------------------- what traits need to know (LootFight)

        int _killUntil, _hurtUntil, _undyingAt, _fought = int.MinValue / 2;
        ushort _lastSkill;

        public bool InFight => _tick - _fought < Ticks(RestAfter);
        internal void Fought() => _fought = _tick;

        /// <summary>What this player is doing as they land a hit. Uses up "next hit" bonuses.</summary>
        internal void Attacks(ref HitMoment m)
        {
            ref var motor = ref Body.Seat.State.Motor;
            float fast = Body.Seat.Kit.Motor.sprintSpeed * 1.08f;
            m.AttackerAirborne = !motor.Grounded;
            m.AttackerFast = motor.Velocity.X * motor.Velocity.X + motor.Velocity.Z * motor.Velocity.Z > fast * fast;
            m.AttackerRecentKill = _tick < _killUntil;
            m.AttackerRecentlyHurt = _tick < _hurtUntil;
            _killUntil = _hurtUntil = 0;
        }

        internal void Suffers(ref HitMoment m)
        {
            m.VictimAirborne = !Body.Seat.State.Motor.Grounded;
            m.VictimLow = Body.Health * 3 < Body.MaxHealth;
            m.VictimFirstHit = !InFight;
        }

        internal void WasHurt() { Fought(); _hurtUntil = _tick + Ticks(3f); }

        public void Landed(bool head, ushort skill)
        {
            Fought();
            ref readonly var t = ref Stats.Traits;
            if (head && t.Has(Trait.Deadeye)) Mana(t.Value(Trait.Deadeye));
            if (skill == 0 || skill == _lastSkill) return;
            if (_lastSkill != 0 && t.Has(Trait.Weaving)) Mana(t.Value(Trait.Weaving));
            _lastSkill = skill;
        }

        void Mana(float fraction) => AbilitySimulation.AddMana(ref Body.Seat.State.Skills, in Body.Seat.Kit.Loadout, (int)(Body.Seat.Kit.Loadout.ManaMax * fraction));

        /// <summary>This player helped to kill something.</summary>
        internal void Killed(LootSource source, int home, Vector3 at)
        {
            Did?.Invoke(source == LootSource.Boss ? InRaid ? Guild.Deed.RaidGuardian : Guild.Deed.Boss : source == LootSource.Elite ? Guild.Deed.StrongKill : Guild.Deed.Kill);
            AddXp(XpCurve.KillXp((int)MathF.Floor(EnemyLevel(home))));
            if (InRaid) Raid.CountKill(source, at);     // what it leaves is shared, see RaidZone
            else Drop(source, EnemyLevel(home), at);
            _killUntil = _tick + Ticks(4f);
            ref readonly var t = ref Stats.Traits;
            if (!Body.Dead && t.Has(Trait.Reaping)) Body.Health = Math.Min(Body.MaxHealth, Body.Health + (int)MathF.Ceiling(Body.MaxHealth * t.Value(Trait.Reaping)));
            if (t.Has(Trait.Quickening)) Mana(t.Value(Trait.Quickening));
        }

        /// <summary>Undying: a killing blow is survived this time, with so much health.</summary>
        internal bool Survives(out int health)
        {
            health = 0;
            ref readonly var t = ref Stats.Traits;
            if (!t.Has(Trait.Undying) || _tick < _undyingAt) return false;
            _undyingAt = _tick + Ticks(180f);
            health = Math.Max(1, (int)MathF.Round(Body.MaxHealth * t.Value(Trait.Undying)));
            return true;
        }
    }
}
