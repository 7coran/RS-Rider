using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Twists;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// Two rails to ride near where players arrive, and what else of a level the movement rules want to know. Worked out from the level alone, so the
/// game and its server come to the same ones without a word between them.
/// </summary>
static class PracticeGround
{
    /// <summary>To the right, ahead and up from where players arrive: onto the first from a hop, then a jump to the second.</summary>
    static readonly Vector3[][] Shape =
    [
        [new(0f, 0.7f, 3f), new(0f, 1.4f, 12f), new(0f, 2.6f, 22f), new(-1.5f, 2.9f, 28f)],
        [new(-3.5f, 2.9f, 35f), new(-6f, 2.6f, 42f), new(-12f, 1.6f, 48f), new(-22f, 0.8f, 50f)],
    ];

    /// <summary>Where the rails, the first race and the opponents to practise on are, if not where players arrive: chosen once, before anything asks.</summary>
    static (Vector3 at, float yaw)? s_yard;
    /// <summary>In a city with a place for duels they are there, so that nobody fights in the market. With `-at`, and in a scripted run by itself, they stay close by.
    /// A server and whoever joins it must come to the same answer.</summary>
    public static void Choose(Level level, ISolids solids, string[] args, bool alone)
    {
        if (!alone && !args.Contains("-at") && level.Head.Places.FirstOrDefault(p => p.Service == "Duels") is { } arena) s_yard = GameRun.Arrival(level, solids, arena.Name);
    }
    public static (Vector3 at, float yaw) Yard(Vector3 at, float yaw) => s_yard ?? (at, yaw);

    /// <summary>The level's water, as the movement rules ask for it.</summary>
    sealed class Waters(Rivers rivers) : IWaters { public bool Top(float x, float z, out float top) => rivers.Top(x, z, out top); }

    static readonly ConditionalWeakTable<Level, City.Vehicles> s_vehicles = [];
    /// <summary>The solid carts and boats of the level's people, or null where nobody lives. One for a level: whoever plays, serves and draws asks the same.</summary>
    public static City.Vehicles? Vehicles(ISolids solids)
    {
        if ((solids is TwoGrounds both ? both.Above : solids) is not LevelSolids { Level: var level } still) return null;
        string lives = Path.ChangeExtension(level.Path, ".life.bytes");
        lock (s_vehicles) return s_vehicles.TryGetValue(level, out var made) ? made : !File.Exists(lives) ? null : s_vehicles.GetValue(level, _ => new(City.CityData.Read(lives), still, level.Head.Water ?? -1000f));
    }

    public static MoveScene Scene(ISolids solids, Vector3 at, float yaw) => Scene(solids, Rails(solids, at, yaw));
    /// <summary>These rails, then the level's own, its water and what travels by itself.</summary>
    public static MoveScene Scene(ISolids solids, List<Vector3[]> rails)
    {
        if ((solids is TwoGrounds both ? both.Above : solids) is not LevelSolids { Level: var level }) return new(rails);
        return new([.. rails, .. level.Head.Rails.Select(r => r.Points)], level.Rivers is { } rivers ? new Waters(rivers) : null) { Movers = Vehicles(solids) };
    }

    /// <summary>A first race for everybody: out over the rails and back past the start.</summary>
    public static Course? Race(ISolids solids, Vector3 at, float yaw, Twist rules)
    {
        if (IsSlice(solids)) return null;
        (at, yaw) = Yard(at, yaw);
        var feet = new List<Vector3> { Realm.On(solids, at, yaw, 0f, 5f) };
        foreach (var line in Rails(solids, at, yaw)) { feet.Add(Under(line[0])); feet.Add(Under(line[^1])); }
        // on the ground below: one may take the rail or run beside it
        Vector3 Under(Vector3 p) => solids.Ray(p, -Vector3.UnitY, 6f, out var hit) ? hit.Point : p;
        feet.Add(Realm.On(solids, at, yaw, 0f, 26f));
        feet.Add(Realm.On(solids, at, yaw, -3f, 1f));
        var gates = new Gate[feet.Count];
        for (int i = 0; i < gates.Length; i++)
        {
            Vector3 way = i == 0 ? feet[1] - feet[0] : i == gates.Length - 1 ? feet[i] - feet[i - 1] : Vector3.Normalize(feet[i] - feet[i - 1]) + Vector3.Normalize(feet[i + 1] - feet[i]);
            gates[i] = new() { Foot = feet[i], Yaw = MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, HalfWidth = 2.5f, Height = 4.5f };
        }
        var c = new Course { Name = "First run", Gates = gates, Rules = rules & Course.MoveRules };
        return c.Check() == CourseFault.None ? c : null;
    }

    /// <summary>A time to beat that anybody manages who keeps running, in thousandths of a second.</summary>
    public static int Par(Course c)
    {
        float far = 0f;
        for (int i = 1; i < c.Gates.Length; i++) far += Vector3.Distance(c.Gates[i].Foot, c.Gates[i - 1].Foot);
        return (int)(far / 6.5f * 1000f);
    }

    /// <summary>The first side on which nothing is in the way; none if the place is too tight.</summary>
    public static List<Vector3[]> Rails(ISolids solids, Vector3 at, float yaw)
    {
        if (IsSlice(solids)) return [];
        (at, yaw) = Yard(at, yaw);
        foreach (float side in new[] { 9f, -9f, 6f, -6f, 13f, -13f })
        {
            var found = new List<Vector3[]>();
            foreach (var shape in Shape)
            {
                var line = shape.Select(p => Realm.On(solids, at, yaw, MathF.CopySign(MathF.Abs(side) + p.X, side), p.Z) with { Y = at.Y } + Vector3.UnitY * p.Y).ToArray();
                if (!Free(solids, line)) break;
                found.Add(line);
            }
            if (found.Count > 0) return found;
        }
        return [];
    }

    /// <summary>The slice is a fight in a street: nothing to practise on stands about.</summary>
    public static bool IsSlice(ISolids solids) => solids is LevelSolids { Level.Head.Name: HighStreet.Name };

    static bool Free(ISolids solids, Vector3[] line)
    {
        for (int i = 1; i < line.Length; i++)
        {
            var step = line[i] - line[i - 1];
            float far = step.Length();
            // a body's room over it, both ways, because walls stop from their front only
            var low = Vector3.UnitY * 0.5f; var high = Vector3.UnitY * 1.5f;
            if (solids.Cast(line[i - 1] + low, line[i - 1] + high, 0.45f, step / far, far, out _) || solids.Cast(line[i] + low, line[i] + high, 0.45f, -step / far, far, out _)) return false;
        }
        return true;
    }

    public static void Draw(Boxes boxes, List<Vector3[]> rails, uint rail, uint post)
    {
        foreach (var line in rails)
            for (int i = 0; i < line.Length; i++)
            {
                boxes.Stick(line[i], line[i] - Vector3.UnitY * 3.2f, 0.08f, post);
                if (i > 0) boxes.Stick(line[i - 1], line[i], 0.12f, rail);
            }
    }
}
