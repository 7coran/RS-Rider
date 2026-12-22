using System.IO;
using System.Linq;
using System.Numerics;
using Sapien.Accounts;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Online;

namespace Sapien.Game;

// The game's part of a world on several servers (Server/Net/README.md, "Several servers, one world"): what a player owns goes over the border with them.
// A party stays whole wherever its people stand (Rules/Social/Crowd.Abroad.cs). A race goes on (Rules/Courses/RaceGround.Abroad.cs).
sealed partial class Realm
{
    /// <summary>Whether a place is this server's to look after. One place, one server: its events, its targets, its dungeon.</summary>
    public readonly Func<Vector3, bool> Ours = _ => true;
    /// <summary>What went over and is not known to have arrived.</summary>
    readonly Dictionary<Body, byte[]> _over = [];

    /// <summary>This server's plot of a place that is cut by borders side by side, or in two directions.</summary>
    /// <param name="Sides">The servers whose land touches it, be it in one point: one or two in a row, up to eight in a net.</param>
    public sealed record Land(int Which, int Of, Plot Plot, Side[] Sides, DungeonPlace? Under = null)
    {
        public bool Ours(Vector3 p) => Off(p) <= 0f;
        /// <summary>Metres from a place to this land; 0 on it. A dungeon belongs whole to the server that has its gate.</summary>
        public float Off(Vector3 p)
        {
            if (Guild.Depths.Within(p)) return 0f;       // an expedition stays with the server that runs it
            if (Under != null && p.Y < DungeonPlace.Ceiling) return Plot.Off(Under.Layout.Gate) > 0f ? 1e4f : 0f;
            return Plot.Off(p);
        }
        /// <summary>For <see cref="Host.Beside"/>.</summary>
        public float Beyond(Side side, Vector3 p)
        {
            if (Guild.Depths.Within(p)) return -1e4f;
            if (Under != null && p.Y < DungeonPlace.Ceiling) return side.Plot.Off(Under.Layout.Gate) > 0f ? -1e4f : 1e4f;
            return Online.Plot.Beyond(Plot, side.Plot, p);
        }

        /// <summary>
        /// The land of one server. Each border is X,Z,X,Z, the line from one point to another, from left to right; <paramref name="across"/> has points X,Z through which the borders in the other direction go, square to the
        /// first ones, in the order in which one meets them walking from a border's second point to its first. Servers are counted along the first row, then the next.
        /// </summary>
        /// <param name="line">Opens the way to the neighbour: how many-th it is, and whether this server is the one that listens.</param>
        public static Land Cut(float[][] borders, float[][] across, int which, Func<int, bool, IBetween> line, Func<int, System.Net.IPEndPoint> door, DungeonPlace? under)
        {
            Vector2 a = new(borders[0][0], borders[0][1]), d = Vector2.Normalize(new Vector2(borders[0][2], borders[0][3]) - a), along = new(-d.Y, d.X);
            float[] cuts = [.. borders.Select(b => along.X * b[0] + along.Y * b[1])], rows = [.. across.Select(c => -d.X * c[0] - d.Y * c[1])];
            if (borders.Any(b => Math.Abs(Vector2.Dot(new Vector2(b[2] - b[0], b[3] - b[1]), along)) > 0.5f)) throw new ArgumentException("borders must run side by side");
            foreach (var row in new[] { cuts, rows }) for (int i = 1; i < row.Length; i++) if (row[i] <= row[i - 1]) throw new ArgumentException("borders are not in order");
            int wide = cuts.Length + 1, of = wide * (rows.Length + 1), x = which % wide, y = which / wide;
            if (which < 0 || which >= of) throw new ArgumentException($"there is no land {which} of {of}");
            var sides = new List<Side>();
            for (int k = 0; k < of; k++)
                if (k != which && Math.Abs(k % wide - x) <= 1 && Math.Abs(k / wide - y) <= 1)
                    sides.Add(new(Plot.Of(along, cuts, rows, k % wide, k / wide), line(sides.Count, which < k), door(sides.Count)));
            return new(which, of, Plot.Of(along, cuts, rows, x, y), [.. sides], under);
        }
    }

    /// <summary>A server next door and its land.</summary>
    /// <param name="Door">Where players knock at it.</param>
    public sealed record Side(Plot Plot, IBetween Line, System.Net.IPEndPoint Door);

    /// <summary>Has the host tell this realm of its borders. <paramref name="host"/> must be the one whose fight this is.</summary>
    public void Beside(Host host, Land land)
    {
        Crowd.Beside(land.Which, land.Of, host.Spread);
        Crowd.Where = id => Fight.Find(id)?.Feet;
        Races.Beside(land.Which, land.Of, host.Spread, land.Off);
        Races.Abroad = b =>
        {
            Body? next = null; float near = float.MaxValue;
            foreach (var o in Fight.Bodies) if (o.Abroad != null && o.Seat != null && !o.Dead && Vector3.DistanceSquared(o.Feet, b.Feet) is var d && d < near) (next, near) = (o, d);
            return next;
        };
        host.Learned = (from, what) => { if (what.Length > 0 && what[0] >= Courses.RaceGround.FirstWord) Races.Learn(from, what); else Crowd.Learn(from, what); };
        host.Introduction = BitConverter.GetBytes(Roster?.Server ?? 0);
        host.MayGo = MayGo;
        host.Packs = Pack;
        host.Unpacks = (b, packed) => Arrive(b, packed, back: false);
        host.CameBack = b => Arrive(b, _over[b], back: true);
        host.Sure = b => { _over.Remove(b); Roster?.Sure(b); };
        host.GaveUp = b => Depart(b, crossing: true);
        host.Went = (b, name) => { _over.Remove(b); Roster?.Went(b, BitConverter.ToInt32(name)); };
        host.PaidAbroad = _loot.Pay;
        host.Showing = (Body b, ref int version) =>
        {
            if (b.Goods == null || b.Goods.Version == version) return null;
            version = b.Goods.Version;
            return b.Goods.Weight();
        };
        host.Shown = (b, weight) => b.Goods = Belongings.OfCopy(b, weight);
    }

    bool MayGo(Body b) => !b.Dead && b.Goods is { Frozen: false, InRaid: false } goods && goods.Raid is not { Riding: true } && !_over.ContainsKey(b) && !Guild.Depths.Within(b.Feet) && (Roster == null || Roster.MayGo(b));

    byte[] Pack(Body b)
    {
        using var to = new MemoryStream();
        using var w = new BinaryWriter(to);
        // before their account is written down
        Crowd.Guilds.Settle(b);
        w.Write(Crowd.Find(b)?.Name ?? "");
        w.Write(_who[b]);
        Roster?.Pack(b, w);
        b.Goods.Pack(w);
        Races.Pack(b, w);
        b.Goods.Raid?.Moves();
        Depart(b, crossing: true);
        return _over[b] = to.ToArray();
    }

    /// <param name="back">They were ours a moment ago, and the line broke before the neighbour had them.</param>
    void Arrive(Body b, byte[] packed, bool back)
    {
        using var r = new BinaryReader(new MemoryStream(packed));
        // they play on exactly as they were in the fight: what is made anew below must not touch it
        var (state, kit, health, most) = (b.Seat.State, b.Seat.Kit, b.Health, b.MaxHealth);
        string name = r.ReadString();
        long id = r.ReadInt64();
        var who = Roster?.Read(r);
        if (Roster != null && who == null) { _given.Add(b); return; }
        Stand(b, id, name);
        if (who != null)
        {
            if (back) Roster!.Back(b, who);
            else if (!Roster!.Arrive(who, b)) _given.Add(b);
        }
        Meet(b, who, id, name, crossed: true);
        b.Goods.Unpack(r);
        Races.Unpack(b, r);
        (b.Seat.State, b.Seat.Kit, b.Health, b.MaxHealth) = (state, kit, health, most);
    }
}
