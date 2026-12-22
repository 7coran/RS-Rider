using System.Numerics;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Interface;

namespace Sapien.Game;

/// <summary>Shooting runs as a player sees them: the start, the targets that are up, the clock and what a hit was worth. The places come from the level's own file, the rest is what the server said.</summary>
sealed class GalleryScreen(string level)
{
    readonly List<Gallery> _runs = Gallery.Of(level);
    readonly string?[] _name = new string?[Gallery.Most], _what = new string?[Gallery.Most];
    int _whatOf = -1, _noteOf = -1, _end; string _note = "", _ended = "", _endNote = "";

    /// <summary>The clock is this run's.</summary>
    public bool Busy { get; private set; }

    public Gallery? Of(in GalleryNews n) => n.Run > 0 && n.Run <= _runs.Count ? _runs[n.Run - 1] : null;

    public void Draw(Boxes boxes, in GalleryNews n, Vector3 feet, double shown, uint glow, uint pale, uint dark, uint wood)
    {
        if (Of(in n) is not { } g) return;
        if (!n.On)
        {
            // a ring to stand in, and one of its targets over it
            for (int i = 0; i < 10; i++) { var p = g.Start + Maths.Turn(i * 36f, new Vector3(0f, 0f, Gallery.Reach - 0.4f)); boxes.Stick(p, p + Vector3.UnitY * 0.35f, 0.12f, glow); }
            var over = g.Start + Vector3.UnitY * 3.6f; var to = feet - over;
            Board(boxes, over, Vector3.Normalize(to with { Y = 0f } + new Vector3(0.01f, 0f, 0f)), 0.6f, glow, dark);
            return;
        }
        for (int i = 0; i < 12; i++) { var p = g.End + Maths.Turn(i * 30f, new Vector3(0f, 0f, Gallery.Arrive)); boxes.Stick(p - Vector3.UnitY * 0.5f, p + Vector3.UnitY * 0.9f, 0.14f, glow); }
        for (int i = 0; i < g.Targets.Count; i++)
        {
            var at = g.Targets[i];
            float far = Vector3.Distance(at, feet);
            if ((n.Hit >> i & 1) != 0 || far > Gallery.Up) continue;
            // it comes up as one gets near, and always faces the runner
            float up = Math.Clamp((Gallery.Up - far) / 4f, 0.05f, 1f);
            var way = Vector3.Normalize(feet + Vector3.UnitY * 1.6f - at);
            if (Gallery.Saint(i)) Saint(boxes, at, way, up, pale, wood); else Board(boxes, at, way, Gallery.Size * up, glow, dark);
        }
    }

    /// <summary>A round board with a bright middle, told from a saint by its shape alone.</summary>
    static void Board(Boxes boxes, Vector3 at, Vector3 way, float size, uint bright, uint ground)
    {
        Side(way, out var right, out var up);
        for (int i = 0; i < 4; i++) { float a = i * MathF.PI / 4f; var d = (right * MathF.Cos(a) + up * MathF.Sin(a)) * size * 0.9f; boxes.Stick(at - d, at + d, size * 0.7f, ground); }
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.PI / 4f, b = a + MathF.PI / 4f;
            boxes.Stick(at + way * 0.2f + (right * MathF.Cos(a) + up * MathF.Sin(a)) * size, at + way * 0.2f + (right * MathF.Cos(b) + up * MathF.Sin(b)) * size, 0.07f, bright);
        }
        boxes.Stick(at + way * 0.2f, at + way * 0.36f, Gallery.Middle * 2f * size / Gallery.Size, bright);
    }

    /// <summary>Somebody with folded hands under a little roof.</summary>
    static void Saint(Boxes boxes, Vector3 at, Vector3 way, float size, uint pale, uint wood)
    {
        Side(way, out var right, out var up);
        boxes.Stick(at - up * 0.5f * size, at + up * 0.12f * size, 0.36f * size, pale);
        boxes.Stick(at + up * 0.2f * size, at + up * 0.44f * size, 0.22f * size, pale);
        boxes.Stick(at - right * 0.42f * size + up * 0.5f * size, at + up * 0.85f * size, 0.09f, wood);
        boxes.Stick(at + right * 0.42f * size + up * 0.5f * size, at + up * 0.85f * size, 0.09f, wood);
    }

    static void Side(Vector3 way, out Vector3 right, out Vector3 up)
    {
        right = MathF.Abs(way.Y) > 0.98f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
        up = Vector3.Cross(way, right);
    }

    public string? Prompt(in GalleryNews n, Vector3 feet) => Of(in n) is { } g && Vector3.DistanceSquared(g.Start, feet) < Gallery.Reach * Gallery.Reach ? n.On ? "Start again" : "Start the shooting run" : null;

    /// <param name="now">The player's own time in ticks.</param>
    public void Interface(DoingsScreen on, WorldSigns.Place find, in GalleryNews n, Vector3 feet, double now)
    {
        Busy = n.On;
        if (n.EndedTick != _end)
        {
            // what was there when one came in is no news
            if (_end != 0 || now - n.EndedTick < 120)
                (_ended, _endNote) = (n.Got switch { Medal.Gold => "Gold", Medal.Silver => "Silver", Medal.Bronze => "Bronze", _ => "No medal" }, $"{Time(n.Counted)} with what your aim was worth{(n.Better ? ", your best yet" : "")}");
            _end = n.EndedTick;
        }
        if (Of(in n) is { } g)
        {
            int i = n.Run - 1;
            _name[i] ??= $"To {g.To}";
            if (n.On)
            {
                int counted = (int)MathF.Max(0f, (float)(now - n.Began) / 6f) - n.Middles * (int)(Gallery.Bull * 10f) + n.Saints * (int)(Gallery.Wrong * 10f);
                bool fresh = now - n.LastTick < 70 && n.LastTick >= n.Began && n.Last != GalleryHit.None;
                int state = fresh ? -(int)n.Last - 1 : n.Hits * 100 + g.Good;
                if (state != _noteOf) (_noteOf, _note) = (state, fresh ? n.Last switch { GalleryHit.Middle => "In the middle, 1 s off", GalleryHit.Saint => "A saint, 5 s more", _ => "Hit" } : $"{n.Hits} of {g.Good} targets");
                on.SetRace(Math.Max(0, counted), _note, fresh ? n.Last switch { GalleryHit.Middle => DoingsScreen.Tone.Great, GalleryHit.Saint => DoingsScreen.Tone.Bad, _ => DoingsScreen.Tone.Good } : DoingsScreen.Tone.Plain);
                if (find(g.End + Vector3.UnitY * 3f, out var p)) on.Point(p, g.To, DoingsScreen.Metres(Vector3.Distance(g.End, feet)));
                return;
            }
            if (Vector3.DistanceSquared(g.Start, feet) < 25f * 25f && find(g.Start + Vector3.UnitY * 4.6f, out var s))
            {
                int state = i * 1000000 + n.MyBest * 4 + (int)n.Mine;
                if (state != _whatOf) (_whatOf, _what[i]) = (state, n.MyBest > 0 ? $"Shooting run, {g.Metres:0} m. Your best {Time(n.MyBest)}, gold {Time((int)(g.Seconds(Medal.Gold) * 10f))}" : $"Shooting run, {g.Metres:0} m. Gold {Time((int)(g.Seconds(Medal.Gold) * 10f))}");
                on.Point(s, _name[i]!, _what[i]!, false);
            }
        }
        if (_ended != "" && now - _end < 300 && now >= _end) { on.SetRaceOver(_ended, _endNote, n.Got == Medal.Gold); Busy = true; }
    }

    static string Time(int tenths) => $"{tenths / 600}:{tenths / 10 % 60:00}.{tenths % 10}";
}
