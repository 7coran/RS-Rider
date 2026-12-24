namespace Rider.Bike;

/// <summary>A button on the handlebar, a clicker, a keyboard or a gamepad, by what it means.</summary>
public enum Press : byte { None, Left, Right, Up, Down, Ok, Back, UTurn, ShiftUp, ShiftDown, Map, Action1, Action2, Action3, Action4 }

/// <summary>What is there right now. Anything may be missing, and may come and go during a ride.</summary>
[Flags]
public enum Parts { None = 0, Power = 1, Cadence = 2, Speed = 4, Heart = 8, Slope = 16, FixedPower = 32, Steering = 64, Buttons = 128, Calibration = 256, Fan = 512, Tilt = 1024 }

/// <summary>Why the pedals are lighter than the game asked for.</summary>
public enum Easing : byte { None, NotRiding, GameSilent, GameAsked, RiderStopped, NoSignal, HeartHigh, LegsBogged, LegsEmpty, Calibrating }

public enum Surface : byte { Paved, Cobbles, Wood, Dirt, Grass, Gravel, Sand, Mud, Snow }

/// <summary>What the game reads, once a frame and once a rules tick. A copy: nothing in it changes while it is looked at.</summary>
public readonly record struct BikeNow
{
    /// <summary>Something that says whether the rider pedals is connected and sending.</summary>
    public bool Connected { get; init; }
    public Parts Live { get; init; }
    /// <summary>Power is worked out from wheel speed or cadence, not measured.</summary>
    public bool PowerEstimated { get; init; }
    public float Watts { get; init; }
    public float Cadence { get; init; }
    /// <summary>Beats a minute, 0 without a heart sensor.</summary>
    public float Heart { get; init; }
    /// <summary>Watts over the last three seconds as a share of what this rider can hold for an hour: 1 is equally hard for everybody.</summary>
    public float Effort { get; init; }
    /// <summary>The same without smoothing, for the moment a sprint starts.</summary>
    public float Push { get; init; }
    public float Ftp { get; init; }
    /// <summary>1 (easy) to 7 (sprint), 0 when not pedalling.</summary>
    public int Zone { get; init; }
    /// <summary>What is left of the strength above one-hour power: 1 fresh, 0 empty.</summary>
    public float Reserve { get; init; }
    public float Steer { get; init; }
    public float Brake { get; init; }
    public int Gear { get; init; }
    public bool Pedalling { get; init; }
    /// <summary>Turns of the wheel for one of the cranks, as measured: the gear the chain is really in. 0: not known.</summary>
    public float RealGear { get; init; }
    /// <summary>Metres a second of the trainer's own wheel, 0 when it doesn't tell.</summary>
    public float WheelSpeed { get; init; }
    /// <summary>-1: what the game asks for needs an easier gear, 1: a harder one.</summary>
    public int Shift { get; init; }
    /// <summary>The slope the trainer was last told, as rise over run, after hill feel, limits and gears.</summary>
    public float FeltSlope { get; init; }
    /// <summary>The fixed power the trainer was last told, 0 when it follows the road.</summary>
    public float FixedWatts { get; init; }
    public Easing Easing { get; init; }
    /// <summary>Seconds between two signals from the bike, measured: what the legs do is known about this much later.</summary>
    public float Delay { get; init; }
    /// <summary>The numbers come from somebody on their feet, see <see cref="IBody"/>: the figure runs, and cadence counts strides.</summary>
    public bool OnFoot { get; init; }
    /// <summary>On foot, and walking: as good as a jog at everything but getting there.</summary>
    public bool Walks { get; init; }
    /// <summary>How high the knees come up, 0 to 1. Only on foot.</summary>
    public float Knees { get; init; }
}

/// <summary>What the game wishes, given again at least twice a second. The pedals go light when it stops coming.</summary>
public readonly record struct BikeAsk
{
    /// <summary>Slope under the wheel as rise over run: 0.05 is five percent up.</summary>
    public float Slope { get; init; }
    /// <summary>Added to it for effects: a load on the bike, mud, a boss holding on.</summary>
    public float ExtraSlope { get; init; }
    public Surface Surface { get; init; }
    /// <summary>0 alone in the wind, 1 right behind somebody.</summary>
    public float Draft { get; init; }
    /// <summary>Above 0: the trainer holds this share of the rider's one-hour power whatever the cadence, and the road is not felt.</summary>
    public float FixedEffort { get; init; }
    /// <summary>Above 0: make the hill one on which this effort comes by itself, in whatever gear the chain is. <see cref="Slope"/> is for trainers that don't tell their wheel's speed.</summary>
    public float Aim { get; init; }
    /// <summary>The legs that belong to it, in turns a minute; 0: the rider's usual ones.</summary>
    public float AimCadence { get; init; }
    /// <summary>The slope as it is, not softened by the rider's hill feel. Their limits hold all the same.</summary>
    public bool Exact { get; init; }
    /// <summary>A fitness test: the rider decides when it is over, so tired legs do not end it early. Heart and cadence still do.</summary>
    public bool Test { get; init; }
    /// <summary>Metres a second in the game, for fans. NaN or left out by a game that doesn't say: they follow the legs then.</summary>
    public float? Speed { get; init; }
    /// <summary>Let go now.</summary>
    public bool Ease { get; init; }

    public static BikeAsk Road(float slope, Surface surface = Surface.Paved, float draft = 0, float extra = 0) => new() { Slope = slope, Surface = surface, Draft = draft, ExtraSlope = extra };
    public static BikeAsk Exactly(float slope) => new() { Slope = slope, Exact = true };
    public static BikeAsk Work(float effort, float cadence, float otherwise) => new() { Aim = effort, AimCadence = cadence, Slope = otherwise };
    public static BikeAsk Fixed(float effort) => new() { FixedEffort = effort };
}

/// <summary>The rider's body and what they allow. Kept by the game with the character.</summary>
public sealed record RiderProfile
{
    public float Kilograms { get; init; } = 75;
    public float BikeKilograms { get; init; } = 9;
    /// <summary>What the rider can hold for an hour. 0: not known yet, so a gentle guess is used until riding shows more.</summary>
    public float Ftp { get; init; }
    /// <summary>The pulse the rider never wants to pass. 0: no limit is kept.</summary>
    public float HeartLimit { get; init; }
    /// <summary>The most fixed power, as a share of one-hour power, that may ever be asked for.</summary>
    public float MostEffort { get; init; } = 1.5f;
    /// <summary>The same in watts, whatever the share says.</summary>
    public float MostWatts { get; init; } = 600;
    /// <summary>The steepest slope the pedals may feel like, after hill feel.</summary>
    public float SteepestFelt { get; init; } = .10f;
    /// <summary>How much of a hill reaches the pedals. Speed always follows the whole hill.</summary>
    public float HillFeel { get; init; } = .5f;
    /// <summary>The same for sand, mud and grass, and how quickly a hill comes up, 1 as built.</summary>
    public float GroundFeel { get; init; } = 1; public float HillPace { get; init; } = 1;

    public float Mass => Safe(Kilograms, 30, 250, 75) + Safe(BikeKilograms, 4, 40, 9);
    /// <summary>One-hour power in use. The guess is meant to be too low for most: riding raises it, see <see cref="Training.FtpLearner"/>.</summary>
    public float FtpInUse => Ftp > 0 && float.IsFinite(Ftp) ? Math.Clamp(Ftp, 40, 550) : Safe(Kilograms, 30, 250, 75) * 1.5f;
    /// <summary>Joules above one-hour power before the legs are empty: about 20 kJ for a grown rider.</summary>
    public float ReserveJoules => Safe(Kilograms, 30, 250, 75) * 270;

    internal static float Safe(float v, float lo, float hi, float otherwise) => float.IsFinite(v) && v > 0 ? Math.Clamp(v, lo, hi) : otherwise;
}
