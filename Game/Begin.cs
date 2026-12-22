using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>What is known of the rider's own body and devices: weight, strength and paired devices. Kept beside the save, since it belongs to the person and not to the character.</summary>
public sealed record Person
{
    public float Kilograms { get; init; } = 75; public float Ftp { get; init; } public Mode Mode { get; init; } public BikeSettings Bike { get; init; } = new();

    public static Person Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Person>(File.ReadAllText(file)) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException) { return new(); }      // a broken file costs a pairing, never the game
    }
    public void Save(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file + ".new", JsonSerializer.Serialize(this)); File.Move(file + ".new", file, true); }
}

public enum Mode : byte { Bike, Foot, Keys }

/// <summary>
/// The first page: how somebody wants to ride today, whether their bike is there, and what they weigh. The city is loaded behind it. The rider doesn't move
/// before a choice was made here, and Esc comes back to it.
/// </summary>
public sealed class Begin(BikeLink bike, OnFoot? foot, IPedals legs, Mode mode)
{
    /// <summary>The finished level was not found, so plain shapes are shown: said out loud, or it looks like the game.</summary>
    public bool Grey;
    public Mode At { get; private set; } = mode;
    public bool Open { get; private set; } = true;
    /// <summary>The city stands. <see cref="Waiting"/>: a choice was made before it did.</summary>
    public bool Ready; public bool Waiting { get; private set; } public bool Began { get; private set; }
    int _trainer;

    public Found[] Around => [.. bike.Around.Where(f => bike.Devices.All(d => d.Address != f.Address)).OrderByDescending(f => f.Signal)];
    public Found? Offered => bike.Suggestion ?? (Around is { Length: > 0 } all && !bike.Devices.Any(d => d.Stage == DeviceStage.Ready) ? all[_trainer % all.Length] : null);
    public DeviceLine[] Paired => bike.Devices;
    public bool HasBike => bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0);
    public float Kilograms => bike.Rider.Kilograms;
    public string? Trouble => bike.Trouble;
    public BikeNow Now => bike.Now;

    public void Show() { Open = true; Waiting = false; bike.Pretend = null; bike.Look(At == Mode.Bike); }

    public void Press(Press press)
    {
        switch (press)
        {
            case Bike.Press.Left or Bike.Press.Right: At = (Mode)(((int)At + (press == Bike.Press.Left ? 2 : 1)) % 3); Waiting = false; bike.Look(At == Mode.Bike); break;
            case Bike.Press.Up: bike.Rider = bike.Rider with { Kilograms = MathF.Min(200, MathF.Round(Kilograms) + 1) }; break;
            case Bike.Press.Down or Bike.Press.UTurn: bike.Rider = bike.Rider with { Kilograms = MathF.Max(30, MathF.Round(Kilograms) - 1) }; break;
            case Bike.Press.Map: _trainer++; break;
            case Bike.Press.Ok:
                if (At == Mode.Bike && !HasBike) { if (Offered is { } f) { bike.Pair(f); _trainer = 0; } break; }
                Waiting = true; break;
        }
    }

    public void Step()
    {
        // whoever sits on the bike already need not get off to press a key
        if (Open && At == Mode.Bike && HasBike && Ready && bike.Now.Cadence > 40) Waiting = true;
        if (!Open || !Waiting || !Ready) return;
        (Open, Waiting, Began) = (false, false, true); bike.Look(false);
        bike.Pretend = At == Mode.Keys ? legs : null;
        if (At == Mode.Foot && foot is { On: false }) foot.Toggle(); else if (At != Mode.Foot && foot is { On: true }) foot.Leave();
    }
}

/// <summary>The first page on the screen.</summary>
sealed class BeginScreen
{
    readonly Begin _begin; readonly Screen _on; readonly Element _dark; readonly (Element Box, Label Text)[] _cards = new (Element, Label)[3]; readonly Label _weight, _state; readonly Element _key; float _seen = 1, _time;

    public BeginScreen(Stage stage, Begin begin)
    {
        _begin = begin; _on = stage.Screen(28, "Hud", "Rider"); _dark = Ui.Box(_on, "begin-dark"); var all = Ui.Box(_on, "begin");
        Ui.Text(all, "begin-title", "RS Rider"); Ui.Text(all, "begin-under", "Varrock only exists while you pedal. Its people have started to notice.");
        var row = Ui.Box(all, "begin-cards");
        for (int i = 0; i < 3; i++)
        {
            var c = Ui.Box(row, "begin-card"); Ui.Text(c, "begin-name", new[] { "On the bike", "On your feet", "On the keyboard" }[i]);
            Ui.Text(c, "begin-what", new[] { "A smart trainer over Bluetooth, the network or an ANT+ stick.", "Run on the spot in front of a camera. Its picture stays on this computer and is never stored.", "To look around. W is more, S less, Space a sprint, A and D steer." }[i]);
            _cards[i] = (c, Ui.Text(c, "begin-state"));
        }
        var foot = Ui.Box(all, "begin-foot"); _weight = Ui.Text(foot, "begin-weight"); Ui.Text(foot, "begin-hint", "Up and down change it. It decides how hills feel.");
        var line = Ui.Box(all, "begin-line"); _key = Ui.Key(line, "Enter"); _state = Ui.Text(line, "begin-go");
    }

    public void Frame(float dt)
    {
        _on.Shown = _begin.Open; if (!_begin.Open) return;
        _time += dt; _seen += ((_begin.Ready ? 0.62f : 1) - _seen) * MathF.Min(1, dt * 1.5f); _dark.Fade = _seen;
        for (int i = 0; i < 3; i++) Ui.On(_cards[i].Box, "on", i == (int)_begin.At);
        var there = _begin.Paired.FirstOrDefault(); var offered = _begin.Offered; int more = _begin.Around.Length - 1;
        _cards[0].Text.Text = _begin.HasBike ? $"{there.Name} is ready" + (_begin.Now.Watts > 0 ? $", {_begin.Now.Watts:0} watts" : ". Pedal and we go")
            : there.Name != null ? $"{there.Name}: {there.Words}" : offered != null ? $"{offered.Name}. Is this yours?" + (more > 0 ? $" Tab: {more} more" : "") : _begin.Trouble ?? "Looking for it. Turn the pedals once to wake it.";
        _cards[1].Text.Text = "Asks before the camera goes on. Two minutes to learn your steps."; _cards[2].Text.Text = "Nothing to set up";
        _weight.Text = $"You weigh {_begin.Kilograms:0} kg" + (_begin.Grey ? "     The real Varrock is not on this computer, grey shapes stand in for it" : "");
        bool pair = _begin.At == Mode.Bike && !_begin.HasBike;
        Ui.On(_key, "gone", _begin.Waiting || pair && offered == null);
        _state.Text = _begin.Waiting || pair && offered == null && !_begin.Ready ? "Putting Varrock back where it was" + new string('.', (int)(_time * 2) % 4) : pair ? offered == null ? "Left and right: another way to ride" : "Yes, that's my bike" : "Ride";
    }
}
