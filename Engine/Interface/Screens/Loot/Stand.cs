using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Player;
using Sapien.Progression;
using Sapien.Skills;

namespace Sapien.Interface;

/// <summary>
/// One player on an empty floor with full bags, a bench, a Locker and a small dungeon, all run by the game's own rules: what the inventory is
/// tested and photographed with, without a game around it.
/// </summary>
public sealed class Stand : IFightWatcher
{
    sealed class Floor : ISolids
    {
        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Sapien.Touch hit) => Ray(a - Vector3.UnitY * radius, way, far, out hit);
        public bool Ray(Vector3 from, Vector3 way, float far, out Sapien.Touch hit)
        {
            float t = way.Y < -1e-5f ? Math.Max(0f, -from.Y / way.Y) : float.PositiveInfinity;
            hit = new() { Far = t, Point = from + way * Math.Min(t, far), Normal = Vector3.UnitY, Surface = Surface.Stone };
            return t <= far;
        }
        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
        {
            float deep = radius - a.Y;
            if (deep <= 0f || into.Length == 0) return 0;
            into[0] = new() { Way = Vector3.UnitY, Depth = deep };
            return 1;
        }
        public bool Ready(Vector3 at, float around) => true;
    }

    sealed class Places : ILootPlaces
    {
        public int Chest(Vector3 from, float reach, out float far, out Vector3 front) { far = Vector3.Distance(from, new(0, 0, 40)); front = new(0, 0, 41); return far <= reach + 1f ? 0 : -1; }
        public bool Bench(Vector3 from, float reach) => from.Length() <= reach + 1f;
        public bool Bank(Vector3 from, float reach) => Vector3.Distance(from, Counter) <= reach + 1f;
    }

    static readonly Vector3 Gate = new(-10f, 0f, 0f), Box = new(5f, 0f, 0f), Locker = new(-15f, 0f, 0f), Counter = new(-30f, 0f, 30f);
    static RaidLayout Dungeon() => new()
    {
        Name = "Stand", Low = new(2.5f, -3f, -29f), High = new(29f, 10f, 29f), Seconds = 1500f, MostPlayers = 3,
        Rooms = [new() { Name = "Charnel", Boxes = [(new(2.5f, -1f, -29f), new(29f, 5f, 29f))], Spot = new(20f, 0f, -20f, 0f) }],
        Containers = [new() { Poses = [new(Box, 0f)], Spot = new RaidSpot(RaidSource.Chest, RaidPlace.Crypts, 3, false, 1f, 0) }],
        WaysIn = [(new(3f, 0f, 0f), 0f, RaidSide.Any)], Exits = [new() { Name = "Out", At = new(25f, 0f, 0f) }], Gate = Gate, Locker = Locker, Outside = new(-12f, 0f, 0f), OutsideYaw = 270f,
        Givers = [new(-20f, 0f, 10f), new(-20f, 0f, 12f), new(-20f, 0f, -10f), new(-20f, 0f, -12f)],
    };

    readonly Floor _floor = new();
    readonly Fight _fight;
    readonly LootFight _loot;
    readonly RaidZone _zone;
    readonly ItemRequests _line = new(), _raidLine = new(), _bankLine = new();
    public readonly Body Player;
    public readonly LootView Gear;
    public readonly RaidView Raid;
    public readonly BankView Bank;
    public int Tick { get; private set; } = 1000;

    /// <param name="full">Bags, Locker and pack with many things in them.</param>
    public Stand(bool full = true)
    {
        _fight = new(_floor, this);
        _loot = new(_fight);
        _zone = new(Dungeon(), _fight, 5, false) { SaintsHandLies = false };
        _zone.SetExits(-1);
        Player = _fight.AddPlayer(Locker, 0f, StartingKit.Of(SkillClass.Archer));
        Player.Goods = new(Player, new Places(), 7, 24);
        Player.Goods.Raid = new(Player, _zone, 107);
        Player.Goods.Raid.Mine.RankPoints = 6200;
        var bank = new Bank { Cores = 120 };
        for (int i = 0; full && i < 19; i++) bank.Things[i + i / 6 * 2] = Item.Gear(ItemCatalog.ArmourId((ArmourSet)(i % 5), (GearSlot)(i % ItemCatalog.ArmourSlots)), 12 + i, (Rarity)(i * 3 % 5));
        Player.Goods.Bank = new(Player.Goods, bank);
        if (full) { Player.Goods.Goods.Wallet.AddCores(43); Fill(); }
        (Gear, Raid, Bank) = (new OwnGear(this), new OwnRaid(this), new OwnBank(this));
        Step();
    }

    void Fill()
    {
        var goods = Player.Goods;
        WeaponKind[] arms = [WeaponKind.Longbow, WeaponKind.Sword, WeaponKind.Dagger, WeaponKind.Rifle, WeaponKind.Pistol];
        for (int i = 0; i < 22; i++)
        {
            var rarity = (Rarity)(i * 7 % 5);
            var trait = rarity >= Rarity.Rare ? (Trait)(1 + i % 4) : Trait.None;
            ushort def = i % 3 == 0 ? ItemCatalog.WeaponId(arms[i / 3 % arms.Length]) : ItemCatalog.ArmourId((ArmourSet)(i % 3), (GearSlot)(i % ItemCatalog.ArmourSlots));
            goods.Give(Item.Gear(def, 18 + i % 8, rarity, trait));
        }
        var mine = goods.Raid;
        mine.Mine.Kit.Set((int)GearSlot.Bag, RaidRules.NewKit(ItemCatalog.FieldPack, Rarity.Uncommon));
        mine.Mine.Kit.Set((int)GearSlot.MainA, RaidRules.NewKit(ItemCatalog.WeaponId(WeaponKind.Rifle), Rarity.Rare));
        for (int i = 0; i < 5; i++) mine.Give(Item.Stack(ItemCatalog.RelicId(i * 2), 1));
        var grid = mine.Mine.LockerCells;
        for (int i = 0; i < 26; i++)
            RaidPack.Add(ref mine.Mine.Locker, grid, i % 3 == 0 ? Item.Stack(ItemCatalog.RelicId(i % 14), 1) : RaidRules.NewKit(i % 3 == 1 ? ItemCatalog.WeaponId(arms[i % arms.Length]) : ItemCatalog.ArmourId((ArmourSet)(i % 3), i % 2 == 0 ? GearSlot.Head : GearSlot.Chest), (Rarity)(i % 5)));
    }

    /// <summary>A sixtieth of a second: the oldest requests are run and answered.</summary>
    public void Step()
    {
        Tick++;
        ref var input = ref Player.Seat.Input;
        input.EditIndex = 0;
        if (_line.Count > 0 && _line.Answered(Player.Goods.Goods.Ack) is var a and not 0) Gear.Answered?.Invoke(LootEdit.Op(a), Player.Goods.Goods.Result);
        if (_raidLine.Count > 0 && _raidLine.Answered(Player.Goods.Raid.Mine.Ack) is var r and not 0) Raid.Answered?.Invoke(RaidDesk.Op(r), Player.Goods.Raid.Mine.Result);
        if (_bankLine.Count > 0 && _bankLine.Answered(Player.Goods.Bank.Mine.Ack) is var b and not 0) Bank.Answered?.Invoke(BankEdit.Op(b), Player.Goods.Bank.Mine.Result);
        _line.Send(Player.Goods.Goods.Ack, ref input.EditIndex, ref input.EditValue);
        _raidLine.Send(Player.Goods.Raid.Mine.Ack, ref input.EditIndex, ref input.EditValue);
        _bankLine.Send(Player.Goods.Bank.Mine.Ack, ref input.EditIndex, ref input.EditValue);
        Player.Seat.Step(Tick, _floor);
        _fight.Step(Tick);
        _loot.Step(Tick);
        _zone.Step(Tick);
        input.Interact = default;
    }
    public void Run(int ticks) { for (int i = 0; i < ticks; i++) Step(); }
    public void Go(Vector3 to) { Player.Seat.State.Position = to + Vector3.UnitY * 0.02f; Player.Seat.State.Motor.Velocity = default; Step(); }
    public void Use() { Player.Seat.Input.Interact.Set(); Step(); }

    public void ToBench() => Go(Vector3.Zero);
    public void ToLocker() => Go(Locker);
    public void ToBank() { Go(Counter); Run(40); }
    /// <summary>Through the gate and up to a chest, which is open and looked through.</summary>
    public void IntoTheDungeon()
    {
        Go(Gate + Vector3.UnitZ * 2f); Use(); Run(110);
        Go(Box + Vector3.UnitZ); Use(); Run(100);
    }
    /// <summary>With a plain rifle in hand, standing where these things lie.</summary>
    public void AtFind(params Item[] things)
    {
        Go(new(-30f, 0f, 0f));
        Player.Goods.Goods.Gear.Set((int)GearSlot.MainA, Item.Gear(ItemCatalog.WeaponId(WeaponKind.Rifle), 22, Rarity.Uncommon));
        Player.Goods.Goods.Gear.Set((int)GearSlot.OffA, default);
        Player.Goods.Goods.Gear.Set((int)GearSlot.Chest, Item.Gear(ItemCatalog.ArmourId((ArmourSet)1, GearSlot.Chest), 21, Rarity.Rare, Trait.Feathered));
        Player.Goods.Lay(things, Player.Feet);
        Run(8);
    }
    /// <summary>Beside a pile with a boss's loot in it, opened.</summary>
    public void AtLoot() { Go(new(-30f, 0f, 0f)); Player.Goods.Drop(LootSource.Boss, 24f, Player.Feet); Use(); }

    sealed class OwnBank(Stand s) : BankView
    {
        public override bool Here => Vector3.Distance(s.Player.Feet, Counter) <= 1f;
        public override bool Known => s.Player.Goods.Bank.Version > 0;
        public override ref readonly BankNews Ledger => ref s.Player.Goods.Bank.Mine;
        public override int Waiting => s._bankLine.Count;
        public override void Ask(BankOp op, int a = 0, int b = 0) => s._bankLine.Ask(BankEdit.Index(op), a, b);
    }

    sealed class OwnGear(Stand s) : LootView
    {
        public override ref readonly Goods Ledger => ref s.Player.Goods.Goods;
        public override int ActiveSet => s.Player.Seat.State.Skills.DrawnSet == 1 ? 1 : 0;
        public override GearStats Stats => s.Player.Goods.Stats;
        public override int Pending => s._line.Count;
        public override int RaidRank => s.Player.Goods.Raid.Mine.Rank;
        public override bool InRaid => s.Player.Goods.InRaid;
        public override bool Dead => s.Player.Dead;
        public override bool CanLoot => false;
        public override bool AtBench => s.Player.Feet.Length() < 3f;
        public override void Ask(LootOp op, int a = 0, int b = 0) => s._line.Ask(LootEdit.Index(op), a, b);
    }

    sealed class OwnRaid(Stand s) : RaidView
    {
        public override ref readonly RaidGoods Ledger => ref s.Player.Goods.Raid.Mine;
        public override int Tick => s.Tick;
        public override int Pending => s._raidLine.Count;
        public override bool AtLocker => Vector3.Distance(s.Player.Feet, Stand.Locker) < 3f;
        public override HomeNews Home => new() { Laid = 5200, ThisWeek = 300, PerkTier = 1 };
        public override float TimeLeft => 1234f;
        public override float Exposure => 0.5f;
        public override void Ask(RaidOp op, int a = 0, int b = 0) => s._raidLine.Ask(RaidDesk.Index(op), a, b);
    }

    void IFightWatcher.ShotLeft(int number, in ShotLaunch shot, int tick) { }
    void IFightWatcher.ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick) { }
    void IFightWatcher.Round(Body by, Vector3 to, Body hit, int tick) { }
    void IFightWatcher.Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick) { }
    void IFightWatcher.Healed(Body by, Body who, int amount, int tick) { }
    void IFightWatcher.Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick) { }
    void IFightWatcher.Placed(int slot, in Placed thing, int tick) { }
    void IFightWatcher.Noise(Body by, Vector3 at, float carries) { }
    void IFightWatcher.Summon(Body by, string kind, int count, float seconds, Vector3 at) { }
    void IFightWatcher.Command(Body by, Vector3 to) { }
    void IFightWatcher.Sense(Body by, ushort skill, Vector3 at, Vector3 way) { }
}
