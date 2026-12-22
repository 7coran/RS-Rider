using System.Numerics;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Interface;

namespace Sapien.Game;

/// <summary>Torn notes and their riddles, as a player sees them: the note at one's feet, and what the last one said beside the picture. The server never says where the next one lies (<see cref="TrailNews"/>).</summary>
sealed class TrailScreen(string level)
{
    static readonly string[] Feels = ["", "Cold", "Cool", "Warm", "Hot"];
    readonly List<Trail> _trails = Trail.Of(level);
    int _shown = -1, _found;

    Trail? Of(int number) => number > 0 && number <= _trails.Count ? _trails[number - 1] : null;

    public void Draw(Boxes boxes, in TrailNews n, double shown, uint glow, uint pale, uint dark, uint wood)
    {
        if (n.Note == TrailNote.None) return;
        if (n.Note == TrailNote.Cache)
        {
            // a chest, half in the ground
            boxes.Put(Pose.Still with { At = n.At + Vector3.UnitY * 0.12f }, new(0.95f, 0.5f, 0.6f), wood);
            boxes.Put(Pose.Still with { At = n.At + Vector3.UnitY * 0.42f }, new(1.02f, 0.14f, 0.66f), dark);
            boxes.Put(Pose.Still with { At = n.At + new Vector3(0f, 0.32f, -0.33f) }, new(0.16f, 0.2f, 0.06f), glow);
            return;
        }
        // a sheet pinned to a stick, that moves a little
        float sway = 0.05f * MathF.Sin((float)(shown * 0.05 % 6.283));
        boxes.Stick(n.At - Vector3.UnitY * 0.2f, n.At + Vector3.UnitY * 0.75f, 0.06f, wood);
        boxes.Put(Pose.Turned(Quaternion.CreateFromYawPitchRoll(0.5f, sway, 0.12f), n.At + Vector3.UnitY * 0.68f), new(0.4f, 0.5f, 0.02f), n.Note == TrailNote.First ? pale : glow);
    }

    static bool At(in TrailNews n, Vector3 feet) => n.Note != TrailNote.None && Vector3.DistanceSquared(n.At, feet) < Trail.Reach * Trail.Reach;

    /// <summary>What E does here, or null.</summary>
    public string? Prompt(in TrailNews n, Vector3 feet) =>
        !At(in n, feet) ? null : n.Note switch { TrailNote.Cache => "Dig it up", TrailNote.Next => "Read the note", _ => n.Trail != 0 ? "Follow this note instead" : "Read the torn note" };

    /// <param name="over">Told once: what happened, and what the player got.</param>
    public void Interface(ZoneScreen zone, DoingsScreen on, WorldSigns.Place find, in TrailNews n, Vector3 feet, double tick, Action<string, string> over)
    {
        if (n.FoundTick != _found)
        {
            // what was there when one came in is no news
            if (_found != 0 || tick - n.FoundTick < 120)
            {
                if (n.Found == TrailNote.Cache) over("Dug up", $"{n.Done} OF {n.All} TRAILS");
                else if (Of(n.Trail) is { } t) over(n.Found == TrailNote.First ? "A torn note" : "Another note", t.Title.ToUpperInvariant());
            }
            _found = n.FoundTick;
        }
        int state = n.Trail << 16 | n.Step << 8 | (int)n.Feel;
        if (state != _shown)
        {
            _shown = state;
            zone.ClearQuests();
            if (Of(n.Trail) is { } t && n.Step < t.Stops.Count)
            {
                var quest = zone.AddQuest($"{t.Title}, {n.Step + 1} of {t.Stops.Count}", false);
                ZoneScreen.AddGoal(quest, t.Stops[n.Step].Riddle, 0, 1);
                Ui.Text(quest, "quest-note", Feels[(int)n.Feel]);
            }
        }
        // only a first note has a sign over it: the others are for those who look
        if (n.Note == TrailNote.First && !At(in n, feet) && find(n.At + Vector3.UnitY * 1.8f, out var p)) on.Point(p, "Torn note", DoingsScreen.Metres(Vector3.Distance(n.At, feet)));
    }

    public void Hide(ZoneScreen zone) { if (_shown != 0) zone.ClearQuests(); _shown = 0; }
}
