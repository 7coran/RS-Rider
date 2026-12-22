using System.Numerics;
using Sapien.Engine;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Progression;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// What this player owns, as the server last said, the requests to change it, and the marks in the world. The inventory (Interface/Screens/Loot) reads
/// <see cref="Goods"/> and calls <see cref="Ask"/>.
/// </summary>
sealed class OwnItems(PlainPlaces? places, uint[] rarities, uint sack)
{
    public Goods Goods;
    readonly ItemRequests _line = new();
    /// <summary>A request was answered. Also said when it went well.</summary>
    public Action<LootOp, LootResult>? Answered;
    public int Waiting => _line.Count;

    static readonly float[] Rises = [0f, 0.7f, 1.1f, 1.7f, 2.4f];
    static readonly Vector3[] Glows = [new(0.7f, 0.68f, 0.62f), new(0.16f, 0.72f, 0.12f), new(0.10f, 0.36f, 0.95f), new(0.52f, 0.16f, 0.95f), new(1f, 0.42f, 0.06f)];

    /// <summary>Asks the server for a change; requests run in order. False when too many wait already.</summary>
    public bool Ask(LootOp op, int a = 0, int b = 0) => _line.Ask(LootEdit.Index(op), a, b);

    /// <summary>Once for every input: the oldest request rides along until it is answered.</summary>
    public void Send(ref PlayerInput input)
    {
        if (_line.Count == 0) return;
        byte done = _line.Answered(Goods.Ack);
        if (done != 0) Answered?.Invoke(LootEdit.Op(done), Goods.Result);
        _line.Send(Goods.Ack, ref input.EditIndex, ref input.EditValue);
    }

    public bool AtBench(Vector3 feet, float reach = 1.25f) => (places as ILootPlaces)?.Bench(feet, reach) == true;
    public bool AtBank(Vector3 feet) => (places as ILootPlaces)?.Bank(feet, 0f) == true;
    public bool AtAuctions(Vector3 feet) => (places as ILootPlaces)?.AuctionHall(feet, 0f) == true;
    /// <summary>E would mean the bench here, and nothing else.</summary>
    public bool BenchOnly(Vector3 feet) => AtBench(feet) && !InReach(feet);
    public bool InReach(Vector3 feet) => Goods.OpenPile != 0 || Goods.Nearest(feet, out float far) >= 0 && far <= Belongings.PileReach || Chest(feet);
    bool Chest(Vector3 feet) => places?.Chest(feet, 1.25f, out _, out _) is >= 0 and var c && (Goods.Emptied >> c & 1) == 0;

    /// <summary>Where the nearest thing to take lies, for a script.</summary>
    public Vector3? Goal(Vector3 feet)
    {
        int near = Goods.Nearest(feet, out float far);
        Vector3? goal = near >= 0 ? Goods.Piles[near].At : null;
        for (int i = 0; i < (places?.Chests.Length ?? 0); i++)
            if ((Goods.Emptied >> i & 1) == 0 && Belongings.Distance(feet, places!.Chests[i]) is var d && d < far) (goal, far) = (places.Chests[i], d);
        return goal;
    }

    /// <summary>Damage or health of a creature in the numbers this player sees; home 0 = somebody else.</summary>
    public int Shown(int home, int points) => home <= 0 ? points : LootFight.Shown(WorldScaling.ExactLevel(Goods.Xp), home, points);

    /// <summary>A thing in the bag that is better than what is worn, and where it goes.</summary>
    public bool Better(int set, out int at, out GearSlot slot)
    {
        for (at = 0; at < BagSlots.Size; at++)
        {
            var it = Goods.Bag.Get(at);
            slot = GearSlot.Count;
            if (it.IsEmpty || !ItemCatalog.Get(it).IsGear || it.BaseLevel > Goods.Level + GearRules.LevelsAhead) continue;
            slot = GearRules.BestSlot(in it, in Goods.Gear, set);
            if (slot < GearSlot.Count && GearRules.ItemLevel(it) > GearRules.ItemLevel(Goods.Gear.Get((int)slot))) return true;
        }
        slot = GearSlot.Count;
        return false;
    }

    // ---------------------------------------------------------------- drawing

    float _time;

    /// <summary>A sack for every pile, in the soft light of the best thing inside: the rarer, the brighter and the higher it rises.</summary>
    /// <param name="quiet">The plain looks: nothing rises from it; what is rare lies in a faint warm light, as from a lantern.</param>
    public void Draw(Boxes boxes, Bundles? bundles, List<StreetCrowd.Spark>? sparks, List<Lamp>? lamps, float dt, bool quiet = false)
    {
        _time += dt;
        if (places != null)
        {
            for (int i = 0; i < places.Chests.Length; i++)
            {
                bool open = (Goods.Emptied >> i & 1) != 0;
                // its lock looks at whoever arrives; the lid leans back once it is empty
                var chest = Pose.Yaw(places.Yaw + 180f, places.Chests[i]);
                boxes.Put(Movable.Chest, in chest, new(0, 0.21f, 0), new(1f, 0.42f, 0.6f), sack);
                var (sin, cos) = MathF.SinCos(open ? 1.9f : 0f);
                boxes.Put(Movable.ChestLid, chest.Then(new(Vector3.UnitX, new(0, cos, -sin), new(0, sin, cos), new(0, 0.42f, -0.28f))), new(0, 0.1f, 0.28f), new(1f, 0.2f, 0.6f), sack);
            }
            if (places.Chests.Length > 0) boxes.Put(Movable.Workbench, Pose.Yaw(places.Yaw + 180f, places.Bench), new(0, 0.45f, 0), new(1.6f, 0.9f, 0.7f), rarities[0]);
        }
        for (int i = 0; i < PileMarks.Size; i++)
        {
            var p = Goods.Piles[i];
            if (p.Id == 0) continue;
            if (bundles != null) bundles.Put(p.At, p.Id * 77f, false);
            else boxes.Put(Movable.LootSack, Pose.Yaw(p.Id * 77f, p.At), new(0, 0.16f, 0), new(0.42f, 0.32f, 0.36f), sack);
            float breath = 0.85f + 0.15f * MathF.Sin(_time * 2.2f + p.Id), rise = Rises[(int)p.Best];
            bool rare = p.Best >= Rarity.Epic;
            var glow = (quiet && rare ? new(1f, 0.55f, 0.2f) : Glows[(int)p.Best]) * breath;
            void Shine(float high, float tall, float size, float strong) => sparks?.Add(new() { X = p.At.X, Y = p.At.Y + high, Z = p.At.Z, DY = tall, Size = size, Soft = 1f, R = glow.X * strong, G = glow.Y * strong, B = glow.Z * strong });
            Shine(0.28f, 0f, 0.55f, quiet ? 0.12f : 0.35f);
            if (quiet && rare) lamps?.Add(new() { At = p.At + Vector3.UnitY * 1.25f, Range = 5f, Colour = new Vector3(1f, 0.55f, 0.22f) * (1.7f * breath), Closest = 0.2f });
            if (rise > 0f && !quiet) { Shine(0.3f, rise, 0.10f, 0.5f); Shine(0.3f, rise * 0.7f, 0.03f, 1.6f); }
        }
    }

    /// <summary>What E would do here, or null.</summary>
    public string? Prompt(Vector3 feet)
    {
        if (Goods.OpenPile != 0) return null;
        return Goods.Nearest(feet, out float far) >= 0 && far <= Belongings.PileReach ? "Look through" : Chest(feet) ? "Open the chest" : AtBench(feet) ? "Work at the bench" : AtBank(feet) ? "Open your bank" : AtAuctions(feet) ? "Look round the auction hall" : null;
    }
}

/// <summary>Chests and a bench at given places, until levels bring their own.</summary>
sealed class PlainPlaces(Vector3[] chests, float yaw, Vector3 bench) : ILootPlaces
{
    public readonly Vector3[] Chests = chests;
    public readonly Vector3 Bench = bench;
    public readonly float Yaw = yaw;
    const float Wide = 0.9f;
    readonly List<(string kind, Vector3 at, float radius)> _halls = [];

    /// <summary>The level's houses that serve everybody who comes in: the bank, the auction hall and the smiths.</summary>
    public PlainPlaces Open(Level level)
    {
        foreach (var p in level.Head.Places) if (p.Service is BankKind or HallKind or SmithKind) _halls.Add((p.Service, p.At, MathF.Min(p.Radius, Counter)));
        return this;
    }
    const string BankKind = "Bank and lockers", HallKind = "Auctions", SmithKind = "Upgrades and repairs";
    /// <summary>Only at the counter: E is a skill for whoever runs past the house.</summary>
    const float Counter = 5f;
    bool In(string kind, Vector3 from, float reach) => _halls.Exists(h => h.kind == kind && Belongings.Distance(from, h.at) <= h.radius + reach);
    public Vector3? Bank => _halls.Find(h => h.kind == BankKind) is { radius: > 0 } h ? h.at : null;

    public int Chest(Vector3 from, float reach, out float far, out Vector3 front)
    {
        int best = -1;
        (far, front) = (reach + Wide, default);
        for (int i = 0; i < Chests.Length; i++)
        {
            float d = Belongings.Distance(from, Chests[i]);
            if (d < far) (best, far, front) = (i, d, Chests[i] - Maths.Turn(Yaw, Vector3.UnitZ) * 0.9f);
        }
        return best;
    }

    bool ILootPlaces.Bench(Vector3 from, float reach) => Belongings.Distance(from, Bench) <= reach + Wide || In(SmithKind, from, reach);
    bool ILootPlaces.Bank(Vector3 from, float reach) => In(BankKind, from, reach);
    bool ILootPlaces.AuctionHall(Vector3 from, float reach) => In(HallKind, from, reach);
}
