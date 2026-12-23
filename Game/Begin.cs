using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>What is known of the rider's own body and devices: weight, strength and paired devices. Kept beside the save, since it belongs to the person and not to the character.</summary>
public sealed record Person
{
    public float Kilograms { get; init; } = 75; public float Ftp { get; init; } public Mode Mode { get; init; } public BikeSettings Bike { get; init; } = new(); public Old.Wants Wants { get; init; } = new();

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
    public DeviceLine[] Paired => [.. bike.Devices.OrderByDescending(d => (d.Can & Parts.Slope) != 0).ThenByDescending(d => (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0)];
    public bool HasBike => bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0);
    public float Kilograms => bike.Rider.Kilograms;
    public string? Trouble => bike.Trouble;
    public BikeNow Now => bike.Now;

    public void Show() { Open = true; Waiting = false; bike.Pretend = null; bike.Look(At == Mode.Bike); }

    public void Choose(Mode mode) { if (mode == At) return; At = mode; Waiting = false; bike.Look(At == Mode.Bike); }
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
        if (At != Mode.Bike) foot?.StopLean();
        if (At == Mode.Foot && foot is { On: false }) foot.Toggle(); else if (At != Mode.Foot && foot is { On: true }) foot.Leave();
    }
}
