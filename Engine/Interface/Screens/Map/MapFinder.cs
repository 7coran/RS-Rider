namespace Sapien.Interface;

/// <summary>The list beside the map of a town: the nearest inn, bank, trainer... from where one stands, nearest first.</summary>
public sealed class MapFinder
{
    const int Most = 12;
    /// <summary>Names of the places where somebody serves by now. Only these are in the list; the others are on the map and say that they are shut. Null = all are open.</summary>
    public IReadOnlySet<string>? Open;
    const string Shut = "Not open yet";

    readonly List<(float far, int floor, MapChart.Place place)> _near = new();
    readonly MapExit[] _list = new MapExit[Most];
    readonly (MapChart.Place place, int metres)[] _said = new (MapChart.Place, int)[Most];
    static readonly Comparison<(float far, int floor, MapChart.Place place)> ByWay = (a, b) => a.far.CompareTo(b.far);

    public MapExit[] List => _list;

    /// <summary>Marks for all places; returns how many lines the list has.</summary>
    public int Gather(MapChart chart, List<MapMark> marks, float x, float z, int about)
    {
        _near.Clear();
        for (int f = 0; f < chart.floors.Length; f++)
            foreach (MapChart.Place p in chart.floors[f].places)
            {
                bool deep = p.Icon == MapIcon.Gate;
                bool open = Open == null || Open.Contains(p.name);
                marks.Add(new MapMark { X = p.x, Z = p.z, Size = 32f, Tint = deep ? MapLooks.Gold : MapLooks.White, Icon = p.Icon, Group = MapGroup.Places, Floor = (byte)f, About = about, Name = p.name, Say = open ? p.say : p.Closed ??= p.say + ". " + Shut, From = deep ? 0f : 1.1f }); // a market full of them would hide the town
                if (!open) continue;
                float far = MathF.Sqrt((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z));
                int had = -1;
                for (int i = 0; i < _near.Count && had < 0; i++) if (_near[i].place.name == p.name) had = i;
                if (had < 0) _near.Add((far, f, p));
                else if (far < _near[had].far) _near[had] = (far, f, p);
            }
        _near.Sort(ByWay);
        int n = Math.Min(_near.Count, Most);
        for (int i = 0; i < n; i++)
        {
            (float far, int floor, MapChart.Place p) = _near[i];
            int metres = MapLooks.Metres(far);
            // words only when they are others than before
            if (_said[i] == (p, metres)) continue;
            _said[i] = (p, metres);
            _list[i] = new MapExit { Name = p.name, State = metres + " m, " + p.say, Shut = -1, X = p.x, Z = p.z, Floor = floor, Icon = p.Icon };
        }
        return n;
    }
}
