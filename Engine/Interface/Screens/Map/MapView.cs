namespace Sapien.Interface;

/// <summary>
/// Where the map is looking and how close: panning, and zooming towards the pointer, eased the same at any
/// frame rate. Engine-free. Screen positions are panel units from the view's top left, y down; north is up.
/// </summary>
public sealed class MapView
{
    /// <summary>One notch of the wheel.</summary>
    public const float Notch = 1.28f;
    /// <summary>Closest: units a metre.</summary>
    public const float Closest = 34f;
    const float Haste = 16f;

    public float Wide = 1920f, High = 1080f;
    /// <summary>Middle of the view (metres) and units a metre, now and where they are going.</summary>
    public float X, Z, Scale = 4f;
    public float ToX, ToZ, ToScale = 4f;
    /// <summary>The closest zoom of this map.</summary>
    public float Near = Closest;
    float _least = 1f, _most = Closest, _x0, _z0, _x1, _z1;
    // The place that stays under the pointer while the zoom eases.
    bool _held;
    float _px, _py, _hx, _hz;

    /// <summary>The land there is to look at. The furthest zoom shows all of it.</summary>
    public void Bound(float x0, float z0, float x1, float z1, float wide, float high)
    {
        _x0 = x0; _z0 = z0; _x1 = x1; _z1 = z1; Wide = wide; High = high;
        _least = Math.Min(wide / Math.Max(1f, x1 - x0), high / Math.Max(1f, z1 - z0)) * 0.92f;
        _most = Math.Max(_least, Near);
        Clamp();
    }

    public void ShowAll() { ToX = (_x0 + _x1) * 0.5f; ToZ = (_z0 + _z1) * 0.5f; ToScale = _least; _held = false; }
    public void LookAt(float x, float z, float scale) { ToX = x; ToZ = z; ToScale = scale; _held = false; Clamp(); }
    public void Arrive() { Scale = ToScale; X = ToX; Z = ToZ; _held = false; }

    public void Zoom(float notches, float px, float py)
    {
        if (notches == 0f) return;
        _hx = GroundX(px); _hz = GroundZ(py); _px = px; _py = py; _held = true;
        ToScale = Limit(ToScale * (float)Math.Pow(Notch, notches), _least, _most);
    }

    /// <summary>Drag the paper: it follows the hand exactly.</summary>
    public void Drag(float dx, float dy)
    {
        _held = false;
        X -= dx / Scale; Z += dy / Scale;
        ToX = X; ToZ = Z; ToScale = Scale;
        Clamp();
        X = ToX; Z = ToZ;
    }

    /// <summary>True while anything still moves.</summary>
    public bool Step(float seconds)
    {
        float k = 1f - (float)Math.Exp(-Haste * Math.Max(0f, seconds));
        float was = Scale, wx = X, wz = Z;
        // In steps of the same factor: an even speed at every zoom.
        Scale = (float)(Scale * Math.Pow(ToScale / Scale, k));
        if (Math.Abs(ToScale / Scale - 1f) < 0.0015f) Scale = ToScale;
        if (_held)
        {
            X = _hx - (_px - Wide * 0.5f) / Scale;
            Z = _hz + (_py - High * 0.5f) / Scale;
            ToX = X; ToZ = Z;
            Clamp();
            X = ToX; Z = ToZ;
            if (Scale == ToScale) _held = false;
        }
        else
        {
            X += (ToX - X) * k; Z += (ToZ - Z) * k;
            if (Math.Abs(ToX - X) + Math.Abs(ToZ - Z) < 0.2f / Scale) { X = ToX; Z = ToZ; }
        }
        return Scale != was || X != wx || Z != wz;
    }

    public float ScreenX(float x) => (x - X) * Scale + Wide * 0.5f;
    public float ScreenY(float z) => (Z - z) * Scale + High * 0.5f;
    public float GroundX(float px) => (px - Wide * 0.5f) / Scale + X;
    public float GroundZ(float py) => Z - (py - High * 0.5f) / Scale;

    /// <summary>How far in: 0 = all of it, 1 = closest.</summary>
    public float Depth => _most <= _least ? 1f : (float)(Math.Log(Scale / _least) / Math.Log(_most / _least));

    void Clamp()
    {
        ToScale = Limit(ToScale, _least, _most);
        ToX = Limit(ToX, _x0, _x1);
        ToZ = Limit(ToZ, _z0, _z1);
    }

    static float Limit(float v, float a, float b) => v < a ? a : v > b ? b : v;
}
