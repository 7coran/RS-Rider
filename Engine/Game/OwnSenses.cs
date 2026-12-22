using System.Numerics;
using Sapien.Abilities;
using Sapien.Interface;
using Sapien.Net;
using Sapien.Senses;

namespace Sapien.Game;

/// <summary>
/// What this player's tracking skills and their party's have found, as the server last said: marks in the world, on the compass and on the
/// map, one line of news, and the pins they set for the party.
/// </summary>
sealed class OwnSenses(GameView view)
{
    /// <summary>Added to a pin's floor when it is on the dungeon's map and not the city's above it.</summary>
    const int Below = 16;

    SenseSlots _news;
    int _version;
    readonly Dictionary<int, string> _says = [];
    // those called out glide between the places the server sends
    readonly Dictionary<int, (Vector3 at, int seen)> _glide = [];
    readonly List<int> _lost = [];
    int _frame;

    uint _pin;
    byte _pinOp;
    int _pinTries;
    bool _flip;

    public ref readonly SenseSlots News => ref _news;

    /// <summary>Before this player's own tick.</summary>
    public void Hear(ILink link) { if (link.Sensed(ref _news)) _version++; }

    // ------------------------------------------------------------------ pins

    /// <summary>Shift and a click on the map: a pin for everybody in the party; near one there is, the own one goes.</summary>
    public void Pin(float x, float z, int floor, bool below, float near)
    {
        for (int i = 0; i < SenseSlots.Size; i++)
        {
            var m = _news.Get(i);
            if (!IsPin(in m, below) || (m.Level & Below - 1) != floor || MathF.Abs(m.Px - x) > near || MathF.Abs(m.Pz - z) > near) continue;
            Ask(PinEdit.Clear, 0f, 0f, 0);
            return;
        }
        Ask(PinEdit.Set, x, z, floor + (below ? Below : 0));
    }

    void Ask(byte op, float x, float z, int floor)
    {
        _flip = !_flip;
        (_pin, _pinOp, _pinTries) = (PinEdit.Pack(x, z, floor, _flip), op, 0);
    }

    /// <summary>Once for every input: repeated until the server has it.</summary>
    public void Send(ref PlayerInput input)
    {
        if (_pinOp == 0) return;
        if (_news.PinAck == _pin || ++_pinTries > 300) { _pinOp = 0; return; }
        if (input.EditIndex == 0) (input.EditIndex, input.EditValue) = (_pinOp, _pin);
    }

    bool IsPin(in SenseMark m, bool below) => m.What == SenseKind.Pin && m.Alive(view.Me.Tick) && (m.Level & Below) != 0 == below;

    // ------------------------------------------------------------------ how it looks

    static bool Look(in SenseMark m, int tick, out MapIcon icon, out uint tint, out float size, out string name)
    {
        (icon, tint, size, name) = m.What switch
        {
            SenseKind.Step => (MapIcon.Step, MapLooks.White, 36f, "Footsteps"),
            SenseKind.Shot => (MapIcon.Shot, MapLooks.Amber, 34f, "A shot"),
            SenseKind.Called => (MapIcon.Called, MapLooks.Red, 32f, "Enemy in sight"),
            SenseKind.LastSeen => (MapIcon.LastSeen, MapLooks.Red, 32f, "Enemy last seen here"),
            SenseKind.Scent => (MapIcon.Scent, MapLooks.Amber, 18f + 3f * m.Level, m.Level >= 3 ? "Fresh trail" : m.Level == 0 ? "Trail, nearly gone" : "Trail"),
            SenseKind.Loot => (MapIcon.Lamp, MapLooks.Of(m.Level), 34f, "Something lies here"),
            SenseKind.Snare => (MapIcon.Snare, MapLooks.Red, 28f, "Trap"),
            SenseKind.Eye => (MapIcon.Eye, MapLooks.Red, 28f, "Watching Eye"),
            SenseKind.Pin => (MapIcon.PartyPin, MapLooks.Blue, 34f, "Party pin"),
            SenseKind.Key => (MapIcon.Key, MapLooks.Gold, 28f, ""),
            _ => (MapIcon.Dot, 0u, 0f, ""),
        };
        if (size == 0f || !m.Alive(tick)) return false;
        // the last half second fades
        tint = tint & 0xFFFFFF00u | (uint)(255f * Maths.Clamp01((m.End - tick) / 30f));
        return true;
    }

    /// <summary>How high over the ground a sign stands.</summary>
    static float Height(SenseKind k) => k switch { SenseKind.Called or SenseKind.LastSeen => 2.35f, SenseKind.Loot => 1f, SenseKind.Scent => 0.2f, SenseKind.Step => 0.3f, _ => 0.6f };

    /// <summary>Out in the world, through every wall. Each frame.</summary>
    public void Signs(SenseSigns signs, WorldSigns.Place find, float dt)
    {
        signs.Begin();
        _frame++;
        for (int i = 0; _version > 0 && i < SenseSlots.Size; i++)
        {
            var m = _news.Get(i);
            if (m.IsBearing || m.What == SenseKind.Pin || !Look(in m, view.Me.Tick, out var icon, out uint tint, out float size, out _)) continue;
            var at = new Vector3(m.Px, m.Py + Height(m.What), m.Pz);
            if (m.What == SenseKind.Called)
            {
                if (_glide.TryGetValue(m.About, out var was) && Vector3.DistanceSquared(was.at, at) < 64f) at = Vector3.Lerp(was.at, at, 1f - MathF.Exp(-14f * dt));
                _glide[m.About] = (at, _frame);
            }
            if (!find(at, out var on)) continue;
            float far = Vector3.Distance(at, view.Camera.At);
            signs.Put(on, size / 26f * Math.Clamp(14f / far, m.What switch { SenseKind.Scent => 0.45f, SenseKind.Called or SenseKind.LastSeen => 1f, _ => 0.75f }, 1.4f), icon, tint);
        }
        foreach (var (who, g) in _glide) if (g.seen != _frame) _lost.Add(who);
        foreach (int who in _lost) _glide.Remove(who);
        _lost.Clear();
        signs.End();
    }

    /// <summary>On the map that shows the city or, <paramref name="below"/>, the dungeon.</summary>
    public void OnMap(List<MapMark> to, MapChart chart, Vector3 origin, bool below, int about)
    {
        for (int i = 0; _version > 0 && i < SenseSlots.Size; i++)
        {
            var m = _news.Get(i);
            if (m.IsBearing || !Look(in m, view.Me.Tick, out var icon, out uint tint, out float size, out string name)) continue;
            bool pin = m.What == SenseKind.Pin;
            if (pin && !IsPin(in m, below)) continue;
            to.Add(new() { X = m.Px - (pin ? 0f : origin.X), Z = m.Pz - (pin ? 0f : origin.Z), Size = size, Tint = tint, Icon = icon, Floor = (byte)(pin ? m.Level & Below - 1 : chart.FloorAt(m.Py - origin.Y + 0.5f)), About = about, Name = name });
        }
    }

    static readonly string[] Ways =
    [
        "north", "north by east", "north-east", "east by north", "east", "east by south", "south-east", "south by east",
        "south", "south by west", "south-west", "west by south", "west", "west by north", "north-west", "north by west",
    ];

    /// <summary>On the compass. Returns the line to say below it, or "".</summary>
    public string OnCompass(List<CompassMark> to, Vector3 origin, bool below, out bool warning)
    {
        int tick = view.Me.Tick;
        var feet = view.Me.Feet;
        string say = "";
        warning = false;
        if (_version == 0) return say;
        for (int i = 0; i < SenseSlots.Size; i++)
        {
            var m = _news.Get(i);
            if (!Look(in m, tick, out var icon, out uint tint, out _, out _)) continue;
            float way;
            if (m.What == SenseKind.Key) { way = SenseRules.Degrees(m.X); say = KeySay(in m); }
            else if (m.What is SenseKind.Called or SenseKind.LastSeen or SenseKind.Step or SenseKind.Shot || IsPin(in m, below))
            {
                var o = m.What == SenseKind.Pin ? origin : default;
                way = MathF.Atan2(m.Px + o.X - feet.X, m.Pz + o.Z - feet.Z) * Maths.ToDegrees;
            }
            else continue;
            to.Add(new() { Way = way, Tint = tint, Icon = icon });
        }
        if (tick < _news.WarnUntil && _news.Warning != SenseWarning.None)
        {
            warning = true;
            return _news.Warning switch { SenseWarning.Marked => "You have been called out", SenseWarning.Hunted => "Something is on your trail", _ => "The key you carry hums" };
        }
        if (say.Length == 0 && _news.SkillTick != 0 && tick - _news.SkillTick < 120)
            say = _news.Result switch
            {
                SenseResult.NoTarget => "Nobody in sight to call out",
                SenseResult.NothingThere => _news.Skill switch { SkillIds.Bloodhound => "No trail here", SkillIds.Dowse => "No key within reach", _ => "Nothing here holds anything" },
                _ => "",
            };
        return say.Length != 0 ? say : tick < _news.VeilUntil ? "Veiled" : tick < _news.SkillUntil && _news.Skill == SkillIds.Hark ? "Listening" : "";
    }

    string KeySay(in SenseMark m)
    {
        int k = m.X & 15 | m.Level << 4 | m.Y + 1 << 8;
        if (_says.TryGetValue(k, out string? s)) return s;
        string how = (DowseBand)m.Level switch { DowseBand.Near => "Near", DowseBand.Warm => "Warm", _ => "Far" };
        return _says[k] = how + ": a key lies " + Ways[m.X & 15] + (m.Y > 0 ? ", above you" : m.Y < 0 ? ", below you" : "");
    }
}
