using System.Numerics;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Loot;

namespace Sapien.Game;

/// <summary>Rocks with ore: the rock, the flaw that runs over the nearest one, and how one's six strikes went.</summary>
sealed class OreScreen
{
    const float Near = 9f;
    static readonly string[] After = ["Nothing but dust and a common piece", "Nothing but dust and a common piece", "Nothing but dust and a common piece", "One fair piece", "Two fair pieces", "A rare piece", "Everything it had"];
    float _far;

    public static void Rock(Boxes boxes, in BodyNews o, uint pale, uint dark)
    {
        var at = o.Feet;
        boxes.Stick(at + new Vector3(-0.35f, 0.3f, -0.2f), at + new Vector3(0.35f, 0.5f, 0.15f), 0.75f, dark);
        boxes.Stick(at + new Vector3(0.1f, 0.6f, -0.3f), at + new Vector3(-0.1f, 1.05f, 0.25f), 0.6f, pale);
        boxes.Stick(at + new Vector3(0f, 1f, 0f), at + new Vector3(0.15f, 1.5f, 0f), 0.35f, dark);
    }

    public void Draw(Boxes boxes, in OreNews n, List<BodyNews> all, Vector3 feet, double shown, uint glow, uint pale)
    {
        _far = float.MaxValue;
        if (n.Body == 0) return;
        foreach (var o in all)
        {
            if (o.Id != n.Body) continue;
            _far = Vector3.Distance(o.Feet, feet);
            if (n.Done) return;
            Vector3 at = o.Feet + Ore.Flaw(n.Seed, n.Grade, shown), before = o.Feet + Ore.Flaw(n.Seed, n.Grade, shown - 8);
            boxes.Put(Pose.Still with { At = at }, new Vector3(0.34f), glow);
            // where it comes from, so that its way can be read
            boxes.Stick(before, at, 0.06f, pale);
            return;
        }
    }

    /// <summary>What the marks for the strikes show (<see cref="StrikeMeter"/>).</summary>
    public void Show(StrikeMeter on, in OreNews n, int tick, bool away)
    {
        bool shown = n.Body != 0 && _far <= Near && !away, fresh = n.Done && tick - n.LastTick < 360;
        if (!shown) { on.Set(false, "", "", 0, 0, false); return; }
        on.Set(true, fresh ? After[Math.Min((int)n.Good, Ore.Strikes)] : n.Done ? "You have worked this rock" : "Strike the bright flaw", n.Done ? "It has ore for you again in a few hours" : "The more strikes meet it, the better the ore", n.Good, n.Strikes, n.Done);
    }
}
