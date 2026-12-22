using System.Numerics;

namespace Sapien.Engine;

/// <summary>Flat shapes and words in pixels of a 1920 by 1080 picture (tools/bake_font.py makes the letters).</summary>
sealed class Hud
{
    readonly struct Letter(BinaryReader r) { public readonly float L = r.ReadSingle(), T = r.ReadSingle(), R = r.ReadSingle(), B = r.ReadSingle(), X = r.ReadSingle(), Y = r.ReadSingle(), Step = r.ReadSingle(); }

    readonly Letter[] _letters = new Letter[95];
    readonly float _size;
    public readonly (byte[] pixels, uint width, uint height) Sheet;
    public List<Quad> Into = [];

    public Hud(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file));
        if (new string(r.ReadChars(4)) != "SFNT") throw new InvalidDataException("Not letters: " + file);
        int w = r.ReadInt32(), h = r.ReadInt32();
        _size = r.ReadInt32(); r.ReadInt32();
        for (int i = 0; i < _letters.Length; i++) _letters[i] = new(r);
        Sheet = (r.ReadBytes(w * h), (uint)w, (uint)h);
    }

    public void Box(float x, float y, float w, float h, Vector4 c) => Into.Add(new() { Box = new(x, y, x + w, y + h), Uv = new(-1, 0, -1, 0), Colour = c });
    public void Glow(Vector2 at, float r, Vector4 c) => Into.Add(new() { Box = new(at.X - r, at.Y - r, at.X + r, at.Y + r), Uv = new(3, 0, 4, 1), Colour = c });
    public void Line(Vector2 a, Vector2 b, float wideA, float wideB, Vector4 c) => Into.Add(new() { Box = new(a, b.X, b.Y), Uv = new(-2, wideA, wideB, 0), Colour = c });

    public float Width(string s, float size) { float w = 0; foreach (char c in s) w += _letters[Math.Clamp(c - 32, 0, 94)].Step; return w * size / _size; }

    /// <param name="align">0: starts at x, 0.5: centred, 1: ends there.</param>
    public void Text(string s, float x, float y, float size, Vector4 c, float align = 0)
    {
        x -= Width(s, size) * align;
        float k = size / _size;
        foreach (char ch in s)
        {
            var l = _letters[Math.Clamp(ch - 32, 0, 94)];
            if (ch != ' ')
                foreach (var (dx, colour) in new ReadOnlySpan<(float, Vector4)>([(1.5f, new(0, 0, 0, c.W * 0.6f)), (0, c)]))
                    Into.Add(new() { Box = new(x + l.X * k + dx, y + l.Y * k + dx, x + (l.X + l.R - l.L) * k + dx, y + (l.Y + l.B - l.T) * k + dx), Uv = new(l.L / Sheet.width, l.T / Sheet.height, l.R / Sheet.width, l.B / Sheet.height), Colour = colour });
            x += l.Step * k;
        }
    }

    /// <summary>Where a place in the world is on the picture; false behind the eye.</summary>
    public static bool Find(in Eye e, Vector3 at, out Vector2 p, out float far)
    {
        var d = at - e.At;
        far = Vector3.Dot(d, e.Ahead);
        p = default;
        if (far < 0.05f) return false;
        p = new((Vector3.Dot(d, e.Right) * e.Fx / far * 0.5f + 0.5f) * Renderer.Width, (0.5f - Vector3.Dot(d, e.Up) * e.Fy / far * 0.5f) * Renderer.Height);
        return true;
    }

    /// <summary>A streak through the world, thicker where it is near.</summary>
    public void Streak(in Eye e, Vector3 a, Vector3 b, float metres, Vector4 c)
    {
        float da = Vector3.Dot(a - e.At, e.Ahead), db = Vector3.Dot(b - e.At, e.Ahead);
        const float Near = 0.12f;
        if (da < Near && db < Near) return;
        if (da < Near) a = Vector3.Lerp(a, b, (Near - da) / (db - da));
        if (db < Near) b = Vector3.Lerp(b, a, (Near - db) / (da - db));
        if (!Find(e, a, out var pa, out da) || !Find(e, b, out var pb, out db)) return;
        float k = metres * e.Fy * Renderer.Height / 2;
        Line(pa, pb, Math.Clamp(k / da, 1.5f, 24), Math.Clamp(k / db, 1.5f, 24), c);
    }
}
