using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sapien.Interface;

/// <summary>
/// The still part of a zone's map: shapes, strokes and room names, floor by floor, in metres on the
/// ground, z to the north. Written from the level's own plan by Blender/mapkit/chart.py, never by hand. What can move
/// or be used (exits, doors, chests, people) is not in here: the map reads those from the running game.
///
/// Field names are the file's.
/// </summary>
public sealed class MapChart
{
    public string name;
    /// <summary>What there is to see, with a margin.</summary>
    public float x0, z0, x1, z1;
    public Floor[] floors = Array.Empty<Floor>();
    public sealed class Floor
    {
        public string name;
        /// <summary>Height of the ground, and the heights this floor owns.</summary>
        public float y, low, high;
        /// <summary>Heights to cut the level open at for its photograph, lowest first: a little over head height in each
        /// storey of this floor. Empty = no roof, seen from the sky.</summary>
        public float[] cuts = Array.Empty<float>();
        public Fill[] fills = Array.Empty<Fill>();
        public Line[] lines = Array.Empty<Line>();
        public Room[] rooms = Array.Empty<Room>();
        public Place[] places = Array.Empty<Place>();
    }

    /// <summary>Something people look for: an inn, a bank, a way into a dungeon.</summary>
    public sealed class Place
    {
        /// <summary>What it is, the house it is in, and the name of its MapIcon.</summary>
        public string name, say, icon;
        public float x, z;
        [JsonIgnore] public MapIcon Icon;
        /// <summary>What it says while nobody serves there.</summary>
        [JsonIgnore] public string Closed;
    }

    static readonly JsonSerializerOptions Fields = new() { IncludeFields = true };
    /// <summary>Look/Maps/NAME.json, or null when a level has none.</summary>
    public static MapChart Read(string look, string level)
    {
        string file = Path.Combine(look, "Maps", level + ".json");
        if (!File.Exists(file)) return null;
        using var text = File.OpenRead(file);
        return JsonSerializer.Deserialize<MapChart>(text, Fields).Ready();
    }

    /// <summary>After reading: icons by name. A chart from a newer script may name one this game does not have.</summary>
    public MapChart Ready()
    {
        foreach (Floor f in floors)
            foreach (Place p in f.places) p.Icon = Enum.TryParse(p.icon, out MapIcon i) ? i : MapIcon.Dot;
        return this;
    }
    public sealed class Fill
    {
        public string style;
        /// <summary>Corners x, z, x, z..., and triangles into them.</summary>
        public float[] v = Array.Empty<float>();
        public int[] t = Array.Empty<int>();
    }
    public sealed class Line
    {
        public string style;
        /// <summary>Points x, z, x, z... of all strokes, and how many each stroke has.</summary>
        public float[] p = Array.Empty<float>();
        public int[] n = Array.Empty<int>();
    }
    public sealed class Room
    {
        public string name, say, kind;
        public float x, z;
        /// <summary>Metres across: the larger, the sooner it is named when zooming in.</summary>
        public float size;
        /// <summary>Its boxes x0, z0, x1, z1..., for finding which room a place is in. May be empty.</summary>
        public float[] b = Array.Empty<float>();
    }

    /// <summary>The floor a height belongs to.</summary>
    public int FloorAt(float y)
    {
        int best = 0;
        float off = float.MaxValue;
        for (int i = 0; i < floors.Length; i++)
        {
            if (y >= floors[i].low && y < floors[i].high) return i;
            float d = Math.Abs(y - floors[i].y);
            if (d < off) { off = d; best = i; }
        }
        return best;
    }

    /// <summary>The room a place is in, or null. The smallest one where several overlap.</summary>
    public Room RoomAt(int floor, float x, float z)
    {
        if ((uint)floor >= (uint)floors.Length) return null;
        Room best = null;
        float area = float.MaxValue;
        foreach (var r in floors[floor].rooms)
            for (int i = 0; i + 3 < r.b.Length; i += 4)
            {
                if (x < r.b[i] || z < r.b[i + 1] || x > r.b[i + 2] || z > r.b[i + 3]) continue;
                float a = (r.b[i + 2] - r.b[i]) * (r.b[i + 3] - r.b[i + 1]);
                if (a < area) { area = a; best = r; }
            }
        return best;
    }
}
