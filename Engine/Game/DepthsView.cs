using System.Numerics;
using Sapien.Engine;
using Sapien.Guild;

namespace Sapien.Game;

/// <summary>A guild's expedition as somebody on it sees it, in plain boxes until it is built: stone, doors, what stands in the chambers, and how the three crews are doing.</summary>
sealed class DepthsView(uint stone, uint thing, uint shut, uint open)
{
    static readonly Vector4 White = new(1, 1, 1, 0.95f), Faint = new(1, 1, 1, 0.55f), Gold = new(1f, 0.87f, 0.55f, 1f), Shade = new(0.03f, 0.03f, 0.04f, 0.7f);
    static readonly string[] Names = ["Clear it", "Carry crates", "Hold the middle", "Carry them up", "What sleeps here", "The giant"];
    static readonly string[] Crews = ["LEFT WAY", "MIDDLE WAY", "RIGHT WAY"];
    readonly Depths.Box[] _stone = [.. Depths.Stone()];
    readonly Dictionary<int, Depths.Box[]> _things = [];

    public void Draw(Boxes boxes, in DepthsNews n, Vector3 feet)
    {
        if (!n.Under || !Depths.Within(feet)) return;
        foreach (ref readonly var b in _stone.AsSpan()) Put(boxes, in b, stone);
        for (int c = 0; c < Expedition.Crews; c++)
            for (int d = 0; d < Expedition.Depth; d++)
            {
                for (int back = 0; back < 2; back++)
                {
                    bool way = back == 0 ? n.In(c, d) : n.Out(c, d);
                    var door = Depths.Door(c, d, back == 1);
                    // an open one is drawn up into the wall, its foot still showing
                    if (way) door = new(door.Low with { Y = Depths.DoorHigh - 0.5f }, door.High);
                    Put(boxes, in door, way ? open : shut);
                }
                int i = c * Expedition.Depth + d, key = i * 16 + n.Asks[i];
                if (!_things.TryGetValue(key, out var all)) _things[key] = all = [.. Depths.Things(c, d, (Chamber)n.Asks[i])];
                foreach (ref readonly var b in all.AsSpan()) Put(boxes, in b, thing);
            }
    }

    static void Put(Boxes boxes, in Depths.Box b, uint colour) => boxes.Put(Pose.Still with { At = Depths.Origin + (b.Low + b.High) / 2f }, b.High - b.Low, colour);

    public void Interface(Hud hud, in DepthsNews n, int tick)
    {
        if (!n.Under) return;
        float x = Renderer.Width / 2f - 330, y = 96;
        hud.Box(x - 12, y - 8, 684, 92, Shade);
        int left = Math.Max(0, (n.Ends - tick) / 60);
        string head = n.State switch
        {
            Expedition.Stand.Back => $"The expedition is through. Home in {left} seconds",
            Expedition.Stand.TurnedBack => $"Too many have fallen. Home in {left} seconds",
            _ => $"{n.FallsLeft} falls left    {left / 60}:{left % 60:00}",
        };
        hud.Text(head, x + 330, y - 2, 18, White, 0.5f);
        for (int c = 0; c < Expedition.Crews; c++)
        {
            float at = x + c * 224;
            bool mine = c == n.Mine;
            hud.Text($"{Crews[c]}, {n.Crew[c]}", at, y + 24, 14, mine ? Gold : Faint);
            int done = n.Done[c];
            string now = done >= Expedition.Depth ? "Through" : n.In(c, done) ? Names[n.Asks[c * Expedition.Depth + done]] : $"Waits for the {Crews[(c + 1) % Expedition.Crews].ToLowerInvariant()}";
            hud.Text(now, at, y + 42, 15, mine ? White : Faint);
            for (int d = 0; d < Expedition.Depth; d++) hud.Box(at + d * 50, y + 66, 44, 7, d < done ? Gold : new(1, 1, 1, 0.2f));
        }
    }
}
