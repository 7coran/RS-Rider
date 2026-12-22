using SDL;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// Which key each place on the bar listens to. The left button is always the first place; the others can be given any key that does not already
/// mean something else, or a side button of the mouse. Two places never share one: whoever had it gets the other's.
/// </summary>
sealed class Keys
{
    public const int Places = Abilities.AbilityLoadout.SlotCount;
    static readonly SDL_Scancode[] First =
    [
        SDL_SCANCODE_UNKNOWN, SDL_SCANCODE_Q, SDL_SCANCODE_E, SDL_SCANCODE_R, SDL_SCANCODE_F, SDL_SCANCODE_1, SDL_SCANCODE_2, SDL_SCANCODE_3, SDL_SCANCODE_4, SDL_SCANCODE_5, SDL_SCANCODE_6,
        SDL_SCANCODE_Z, SDL_SCANCODE_C, SDL_SCANCODE_V, SDL_SCANCODE_G, SDL_SCANCODE_T, SDL_SCANCODE_7, SDL_SCANCODE_8, SDL_SCANCODE_9, SDL_SCANCODE_0,
        SDL_SCANCODE_UNKNOWN, SDL_SCANCODE_UNKNOWN, SDL_SCANCODE_UNKNOWN, SDL_SCANCODE_UNKNOWN,
    ];
    static readonly SDL_Scancode[] Taken =
    [
        SDL_SCANCODE_W, SDL_SCANCODE_A, SDL_SCANCODE_S, SDL_SCANCODE_D, SDL_SCANCODE_SPACE, SDL_SCANCODE_LSHIFT, SDL_SCANCODE_LCTRL, SDL_SCANCODE_TAB, SDL_SCANCODE_X, SDL_SCANCODE_Y, SDL_SCANCODE_H,
        SDL_SCANCODE_I, SDL_SCANCODE_B, SDL_SCANCODE_K, SDL_SCANCODE_M, SDL_SCANCODE_N, SDL_SCANCODE_L, SDL_SCANCODE_J, SDL_SCANCODE_O, SDL_SCANCODE_RETURN, SDL_SCANCODE_KP_ENTER, SDL_SCANCODE_BACKSPACE, SDL_SCANCODE_ESCAPE, SDL_SCANCODE_F1, SDL_SCANCODE_F2, SDL_SCANCODE_F3, SDL_SCANCODE_F4, SDL_SCANCODE_F5, SDL_SCANCODE_F6, SDL_SCANCODE_F7, SDL_SCANCODE_F8,
    ];
    /// <summary>The side buttons of the mouse travel among the keys under numbers no key has (Play/Window.cs).</summary>
    public const SDL_Scancode Side1 = (SDL_Scancode)600, Side2 = (SDL_Scancode)601;

    readonly SDL_Scancode[] _keys = (SDL_Scancode[])First.Clone();
    readonly string[] _names = new string[Places];
    /// <summary>Changes with every change, so that whoever shows the names knows.</summary>
    public int Version { get; private set; }

    public Keys() => Name();

    public SDL_Scancode this[int place] => _keys[place];
    public IReadOnlyList<string> Names => _names;
    /// <summary>The places that E and R reach, as bits: E uses what is near first, R loads a gun first.</summary>
    public uint Use { get; private set; }
    public uint Load { get; private set; }

    /// <summary>False when the key already means something else everywhere, or the place keeps its own.</summary>
    public bool Set(int place, SDL_Scancode key)
    {
        if (place <= 0 || place >= Places || key == SDL_SCANCODE_UNKNOWN || Array.IndexOf(Taken, key) >= 0) return false;
        int had = Array.IndexOf(_keys, key);
        if (had >= 0) _keys[had] = _keys[place];
        _keys[place] = key;
        Name();
        return true;
    }

    public void Reset() { First.CopyTo(_keys, 0); Name(); }

    /// <summary>Only what differs from how the game comes.</summary>
    public void Keep(IDictionary<int, int> into)
    {
        into.Clear();
        for (int i = 1; i < Places; i++) if (_keys[i] != First[i]) into[i] = (int)_keys[i];
    }

    public void Take(IReadOnlyDictionary<int, int> from)
    {
        First.CopyTo(_keys, 0);
        foreach (var (place, key) in from) if (place is > 0 and < Places && key is >= 0 and < 700 && Array.IndexOf(Taken, (SDL_Scancode)key) < 0) _keys[place] = (SDL_Scancode)key;
        // a file changed by hand may name one key twice
        for (int i = 1; i < Places; i++) for (int k = i + 1; k < Places; k++) if (_keys[k] == _keys[i]) _keys[k] = SDL_SCANCODE_UNKNOWN;
        Name();
    }

    void Name()
    {
        (Use, Load) = (0, 0);
        for (int i = 0; i < Places; i++)
        {
            _names[i] = i == 0 ? "LMB" : Of(_keys[i]);
            if (_keys[i] == SDL_SCANCODE_E) Use = 1u << i;
            if (_keys[i] == SDL_SCANCODE_R) Load = 1u << i;
        }
        Version++;
    }

    static string Of(SDL_Scancode k)
    {
        if (k == SDL_SCANCODE_UNKNOWN) return "";
        if (k == Side1) return "M4";
        if (k == Side2) return "M5";
        string s = k.ToString()["SDL_SCANCODE_".Length..];
        return s switch
        {
            "GRAVE" => "`", "MINUS" => "-", "EQUALS" => "=", "LEFTBRACKET" => "[", "RIGHTBRACKET" => "]", "SEMICOLON" => ";", "APOSTROPHE" => "'", "COMMA" => ",", "PERIOD" => ".", "SLASH" => "/",
            "BACKSLASH" or "NONUSBACKSLASH" => "\\", "NONUSHASH" => "#", "CAPSLOCK" => "Caps", "LALT" => "Alt", "RALT" => "AltGr", "RSHIFT" => "Shift R", "RCTRL" => "Ctrl R", "RETURN" => "Enter", "BACKSPACE" => "Back", "DELETE" => "Del", "INSERT" => "Ins",
            "PAGEUP" => "PgUp", "PAGEDOWN" => "PgDn", "UP" => "Up", "DOWN" => "Down", "LEFT" => "Left", "RIGHT" => "Right",
            _ => s.StartsWith("KP_") ? "Num " + s[3..].ToLowerInvariant() : s.Length > 3 ? s[0] + s[1..].ToLowerInvariant() : s,
        };
    }
}
