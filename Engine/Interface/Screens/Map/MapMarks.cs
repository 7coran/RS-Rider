namespace Sapien.Interface;

/// <summary>Pictures on the icon sheet (Art/UI/Resources/Kit/Art/MapIcons.png), left to right, top to bottom. Drawn by Blender/mapkit/icons.py in this order.</summary>
public enum MapIcon : byte
{
    You, Ally, Dot, Exit, Boat, Lift, Lock, Key,
    Winch, StairsUp, StairsDown, WayIn, Crate, Chest, Reliquary, Coffin,
    Desk, Rack, Barrel, Tools, Pile, Fallen, Guardian, Quest,
    QuestReady, Person, Bench, Locker, Gate, Pin, PartyPin, Step,
    Shot, Called, LastSeen, Scent, Eye, Snare, Lamp, Open,
    Inn, Bank, Auction, Book, Portal, Wing, Banner, Duel,
    Count
}

/// <summary>What the player can switch on and off. Always is never hidden.</summary>
public enum MapGroup : byte { Always, Loot, Exits, Locks, Quests, Places, Count }

/// <summary>One thing drawn over the map.</summary>
public struct MapMark
{
    public const int Sheet = 8;

    public float X, Z;
    /// <summary>Panel units across.</summary>
    public float Size;
    /// <summary>Shown between these pixels a metre (0 = no limit).</summary>
    public float From, Until;
    /// <summary>Degrees clockwise from north.</summary>
    public float Turn;
    public uint Tint;
    public MapIcon Icon;
    public MapGroup Group;
    public byte Floor;
    /// <summary>For the owner of the list: what it is about (a container, an exit...). -1 = nothing to say.</summary>
    public int About;
    public string Name, Say;

    public readonly bool ShownAt(float scale) => scale >= From && (Until <= 0f || scale < Until);
}

/// <summary>What to do with marks that does not need a screen.</summary>
public static class MapMarks
{
    /// <summary>The mark under a point of the screen, nearest first, or -1. All in panel units.</summary>
    public static int At(List<MapMark> marks, MapView view, int floor, uint hidden, float px, float py)
    {
        int best = -1;
        float bestSq = float.MaxValue;
        for (int i = 0; i < marks.Count; i++)
        {
            MapMark m = marks[i];
            if (m.About < 0 || m.Floor != floor || (hidden & (1u << (int)m.Group)) != 0 || !m.ShownAt(view.Scale)) continue;
            float dx = view.ScreenX(m.X) - px, dy = view.ScreenY(m.Z) - py, r = Math.Max(13f, m.Size * 0.6f), sq = dx * dx + dy * dy;
            if (sq > r * r || sq >= bestSq) continue;
            bestSq = sq;
            best = i;
        }
        return best;
    }
}

/// <summary>
/// Which names of a floor are written at this zoom, and where: wider places first, none over another, more of
/// them the closer one looks. Keeps no memory between calls and allocates nothing after the first.
/// </summary>
public sealed class MapNames
{
    public struct Placed
    {
        public int Room;
        /// <summary>Middle, in panel units.</summary>
        public float X, Y;
        public bool Big, Told;
    }

    public readonly List<Placed> Shown = new();
    /// <summary>Boxes on the screen where no name goes: the panels.</summary>
    public readonly List<(float x0, float y0, float x1, float y1)> Keep = new();
    /// <summary>Boxes a name steps aside for if it can: the player, pins, tasks.</summary>
    public readonly List<(float x0, float y0, float x1, float y1)> Busy = new();
    static readonly float[] Aside = { 0f, -1f, 1f };
    readonly List<(float x0, float y0, float x1, float y1)> _taken = new();
    int[] _order = Array.Empty<int>();
    MapChart.Floor _for;

    static int Rank(string kind) => kind switch { "ward" => 0, "landmark" => 1, "raid" => 1, "bridge" => 2, "gate" => 2, "square" => 2, "street" => 4, "house" => 5, _ => 3 };
    public static bool IsBig(string kind) => kind == "ward";

    /// <summary><paramref name="wide"/> gives a name's width.</summary>
    public void Lay(MapChart.Floor floor, MapView view, int most, Func<string, bool, float> wide)
    {
        Shown.Clear();
        _taken.Clear();
        _taken.AddRange(Keep);
        if (floor == null) return;
        if (_for != floor)
        {
            _for = floor;
            _order = new int[floor.rooms.Length];
            for (int i = 0; i < _order.Length; i++) _order[i] = i;
            Array.Sort(_order, (a, b) =>
            {
                var ra = floor.rooms[a]; var rb = floor.rooms[b];
                int k = Rank(ra.kind).CompareTo(Rank(rb.kind));
                return k != 0 ? k : ra.size != rb.size ? rb.size.CompareTo(ra.size) : a.CompareTo(b);
            });
        }
        foreach (int i in _order)
        {
            var r = floor.rooms[i];
            if (r.kind is "stair" or "in") continue; // those are marks
            bool big = IsBig(r.kind);
            float across = r.size * view.Scale;
            if (big ? across > 900f : r.kind == "house" && across < 120f) continue;
            float x = view.ScreenX(r.x), y = view.ScreenY(r.z);
            if (x < -80f || y < -40f || x > view.Wide + 80f || y > view.High + 40f) continue;
            float w = wide(r.name, big);
            if (across < w * (Rank(r.kind) <= 2 ? 0.55f : 0.92f)) continue; // wider than the place it names
            bool told = !big && !string.IsNullOrEmpty(r.say) && across > 330f;
            float up = big ? 17f : 12f;
            // Above or below the middle when something important stands there.
            float line = up * 2.7f;
            foreach (float s in Aside)
            {
                float at = y + s * line, half = w * 0.5f;
                bool hit = false;
                foreach (var b in Busy) if (x - half < b.x1 && x + half > b.x0 && at - up < b.y1 && at + up > b.y0) { hit = true; break; }
                if (hit) continue;
                y = at;
                break;
            }
            bool Fits(float half, float down)
            {
                foreach (var t in _taken) if (x - half < t.x1 && x + half > t.x0 && y - up < t.y1 && y + down > t.y0) return false;
                _taken.Add((x - half, y - up, x + half, y + down));
                return true;
            }
            if (told && !Fits(Math.Max(w, r.say.Length * 7.6f) * 0.5f + 5f, 30f)) told = false;
            else if (told) { Shown.Add(new Placed { Room = i, X = x, Y = y, Told = true }); if (Shown.Count >= most) return; continue; }
            if (!Fits(w * 0.5f + 5f, up)) continue;
            Shown.Add(new Placed { Room = i, X = x, Y = y, Big = big, Told = told });
            if (Shown.Count >= most) return;
        }
    }
}
