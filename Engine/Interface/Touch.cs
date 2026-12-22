using System.Numerics;

namespace Sapien.Interface;

/// <summary>What mouse and keyboard did since the last frame, in panel units. The window fills it, screens read it.</summary>
public struct Hands
{
    public Vector2 At;
    public bool Down, Up, Right, Middle, Shift, Ctrl, Alt;
    /// <summary>Notches of the wheel, up positive.</summary>
    public float Wheel;
    /// <summary>Keys that mean something in a window, true in the frame they go down (Back repeats): Q, E, F, R, Esc, Enter, Backspace.</summary>
    public bool Before, Use, Keep, Turn, Escape, Enter, Back;
    /// <summary>Letters typed, or null.</summary>
    public string? Typed;
}

/// <summary>Sounds the interface makes; the game plays them.</summary>
public enum HudSound : byte { Open, Close, Pick, Place, Wear, Break, Upgrade, Refused, Found, Rare, Tick }

/// <summary>What a screen lets the mouse press, and drag from one place to another. Later ones lie on top.</summary>
public sealed class Touch
{
    public sealed class Spot
    {
        public Element Box = null!;
        /// <summary>What cuts it off (a list that scrolls), or null.</summary>
        public Element? Clip;
        /// <summary>Left click, right click.</summary>
        public Action? Press, Clear;
        /// <summary>What a drag that starts here carries, or null for nothing.</summary>
        public Func<object?>? Carry;
        /// <summary>Called every frame while the button that went down here is held: how far along the box the mouse is, 0 to 1.</summary>
        public Action<float>? Slide;
        /// <summary>Something was let go here.</summary>
        public Action<object>? Drop;
    }

    readonly List<Spot> _all = [];
    Spot? _down, _was;
    Vector2 _downAt;
    const float DragFrom = 7;

    /// <summary>What the mouse is over, or null.</summary>
    public Spot? Over { get; private set; }
    /// <summary>What is being dragged, or null.</summary>
    public object? Carried { get; private set; }
    public Vector2 At { get; private set; }
    public float Wheel { get; private set; }
    public static Action<HudSound> Sound = _ => { };
    /// <summary>For a controller: some open screen has its pointer over something, and where everything lies that can be pressed (only while <see cref="Asked"/>).</summary>
    public static bool Hot, Asked;
    public static readonly List<Vector2> Spots = [];

    public Spot Add(Element e, Action? press, Action? clear = null)
    {
        var s = new Spot { Box = e, Press = press, Clear = clear };
        _all.Add(s);
        return s;
    }

    public void Clear() { _all.Clear(); Over = _down = _was = null; Carried = null; }

    /// <summary>Forget a press or drag that is under way (the screen closes).</summary>
    public void Release() { _down = null; Carried = null; }

    /// <summary>Once a frame while the screen is open.</summary>
    public void Update(in Hands hands)
    {
        (Wheel, At) = (hands.Wheel, hands.At);
        Spot? over = null;
        for (int i = _all.Count - 1; i >= 0 && over == null; i--)
        {
            var s = _all[i];
            if (s.Box.World.Holds(At) && s.Box.There && (s.Clip == null || s.Clip.World.Holds(At)) && !s.Box.Has("off")) over = s;
        }
        Over = over;
        Hot |= over != null;
        if (Asked) foreach (var s in _all) if (s.Box.There && !s.Box.Has("off") && s.Box.World is { W: > 0 } w && (s.Clip == null || s.Clip.World.Holds(w.Middle))) Spots.Add(w.Middle);
        if (hands.Down) { _down = over; _downAt = At; }
        if (_down?.Carry != null && Carried == null && Vector2.DistanceSquared(At, _downAt) > DragFrom * DragFrom)
        {
            Carried = _down.Carry();
            if (Carried != null) Sound(HudSound.Pick);
        }
        if (_was != over) { _was?.Box.Set("hover", false); _was?.Box.Set("down", false); over?.Box.Set("hover", true); _was = over; }
        over?.Box.Set("down", over == _down && Carried == null);
        if (_down?.Slide != null) { var w = _down.Box.World; _down.Slide(Math.Clamp((At.X - w.X) / MathF.Max(1, w.W), 0f, 1f)); }
        // last: what follows may take the screen apart
        if (hands.Up)
        {
            object? carried = Carried;
            var pressed = _down == over ? over : null;
            Release();
            if (carried != null)
            {
                if (over?.Drop != null) { Sound(HudSound.Place); over.Drop(carried); }
            }
            else if (pressed?.Press != null) { Sound(HudSound.Tick); pressed.Press(); }
        }
        else if (hands.Right && Carried == null) over?.Clear?.Invoke();
    }
}
