namespace Rider.Bike.Pack;

/// <summary>What a road is at one place, before anybody rides on it.</summary>
/// <param name="Bend">How sharply it turns to the right, one over the metres of its radius, as the picture shows it.</param>
/// <param name="Left">Metres of room to the left of the middle.</param><param name="Turn">Which way it leads, radians clockwise from north.</param>
public readonly record struct Place(float Slope, float Bend, float Left, float Right, Surface Surface, float Turn);
/// <param name="From">Radians clockwise from north, where it comes from.</param><param name="Wet">0 to 1.</param>
public readonly record struct Air2(float Wind, float From, float Wet);

/// <summary>
/// A road as a bunch needs it: looked at once a couple of metres before the start, with the speed at which every bend can be taken. The software brakes, because nobody on a trainer can:
/// no metre is ever ridden faster than the bend that follows allows, however steep it is before.
/// </summary>
public sealed class Lane
{
    public const float Every = 2;
    readonly Place[] _at; readonly Under[] _under; readonly float[] _most, _line, _left, _brakes; public readonly float Length;
    /// <summary>A quicker or slower world than the wheels: metres shown for one metre ridden. Bends are taken as they look.</summary>
    readonly float _shown;

    /// <param name="wider">How many times wider than drawn bends count for the brakes: a town of narrow lanes on a small map has a corner every sixty metres, and taken as drawn they would eat two fifths of an ordinary rider's work.</param>
    /// <param name="look">What the road is so many metres on.</param><param name="air">Wind and rain there.</param>
    public Lane(float length, Func<float, Place> look, Func<float, Air2>? air = null, float shown = 1, float wider = 1)
    {
        Length = length; _shown = shown; int n = (int)MathF.Ceiling(length / Every) + 1; (_at, _under, _most, _line, _left, _brakes) = (new Place[n], new Under[n], new float[n], new float[n], new float[n], new float[n]);
        for (int i = 0; i < n; i++)
        {
            float m = MathF.Min(i * Every, length); var p = _at[i] = look(m); var a = air?.Invoke(m) ?? default; float off = a.From - p.Turn;
            _under[i] = new(p.Slope, Physics.Rolling(p.Surface, a.Wet), a.Wind * MathF.Cos(off), -a.Wind * MathF.Sin(off)); float grip = Physics.Grip(p.Surface, a.Wet); _most[i] = Physics.Corners * grip; _brakes[i] = Physics.Brakes * grip;
        }
        // a narrow place is seen coming: the room closes and opens over some metres, so nobody has to jump aside where two roads meet
        const float Closes = .12f * Every; for (int i = 1; i < n; i++) Narrows(i, i - 1); for (int i = n - 2; i >= 0; i--) Narrows(i, i + 1);
        void Narrows(int i, int by) => _at[i] = _at[i] with { Left = MathF.Min(_at[i].Left, _at[by].Left + Closes), Right = MathF.Min(_at[i].Right, _at[by].Right + Closes) };
        Draw(n);
        for (int i = 0; i < n; i++) { float bend = MathF.Abs(Eased(i)) / wider; _most[i] = bend < 1e-4f ? RideModel.Fastest : MathF.Min(RideModel.Fastest, MathF.Sqrt(_most[i] / bend) / shown); }
        for (int i = n - 2; i >= 0; i--) _most[i] = MathF.Min(_most[i], MathF.Sqrt(_most[i + 1] * _most[i + 1] + 2 * MathF.Max(.3f, _brakes[i] + RideModel.Gravity * MathF.Min(0, _under[i].Slope)) * Every));
    }
    /// <summary>The line of least bending within the road's width: from the outside to the inside of a bend and out again, and right through where two bends undo each other.</summary>
    void Draw(int n)
    {
        const int Sweeps = 80; float h = Every * _shown, hh = h * h; var bend = new float[n]; for (int i = 0; i < n; i++) bend[i] = _at[i].Bend; var x = _line;
        for (int sweep = 0; sweep < Sweeps; sweep++) for (int k = 2; k < n - 2; k++)
        {
            int i = sweep % 2 == 0 ? k : n - 1 - k; float to = (4 * (x[i - 1] + x[i + 1]) - x[i - 2] - x[i + 2] - hh * (bend[i - 1] - 2 * bend[i] + bend[i + 1])) / 6;
            x[i] = Math.Clamp(to, -_at[i].Left, _at[i].Right);
        }
        // what bend is left on it
        for (int i = 1; i < n - 1; i++) _left[i] = bend[i] / MathF.Max(.4f, 1 - x[i] * bend[i]) + (x[i - 1] - 2 * x[i] + x[i + 1]) / hh;
    }
    /// <summary>The same over some metres: a sharp point is ridden round, never at once.</summary>
    float Eased(int i) { float sum = 0, all = 0; for (int k = -2; k <= 2; k++) { int j = Math.Clamp(i + k, 0, _at.Length - 1); float w = 3 - Math.Abs(k); sum += _left[j] * w; all += w; } return sum / all; }

    int Near(double metres, out float part) { float x = (float)(Math.Clamp(metres, 0, Length) / Every); int i = Math.Min((int)x, _at.Length - 2); part = x - i; return i; }
    static float Mix(float a, float b, float t) => a + (b - a) * t;
    public Under Under(double metres) { int i = Near(metres, out float t); var (a, b) = (_under[i], _under[i + 1]); return new(Mix(a.Slope, b.Slope, t), Mix(a.Rolling, b.Rolling, t), Mix(a.Head, b.Head, t), Mix(a.Side, b.Side, t)); }
    public (float Left, float Right) Room(double metres) { int i = Near(metres, out float t); return (Mix(_at[i].Left, _at[i + 1].Left, t), Mix(_at[i].Right, _at[i + 1].Right, t)); }
    /// <summary>The fastest one may be here and still get round everything ahead.</summary>
    public float Most(double metres) { int i = Near(metres, out float t); return Mix(_most[i], _most[i + 1], t); }
    public float Brakes(double metres) => _brakes[Near(metres, out _)];
    public float Line(double metres) { int i = Near(metres, out float t); return Mix(_line[i], _line[i + 1], t); }
    public float Bend(double metres) { int i = Near(metres, out float t); return Mix(_at[i].Bend, _at[i + 1].Bend, t); }
    /// <summary>The mean slope of the next metres: legs answer a hill, not a stone.</summary>
    public float Slope(double metres, float over = 40) { float sum = 0; int n = 0; for (float m = 0; m <= over; m += 8, n++) sum += Under(metres + m).Slope; return sum / n; }
}
