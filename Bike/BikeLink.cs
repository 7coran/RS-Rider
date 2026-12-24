using System.Diagnostics;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Tongues;
using Rider.Bike.Training;

namespace Rider.Bike;

/// <summary>A device the rider said is theirs. Found and connected by itself from then on.</summary>
public sealed record Paired(string Address, string Name);

public enum FanMode : byte { Off, Speed, Effort, Heart }

/// <summary>What is remembered between rides, on this computer.</summary>
public sealed record BikeSettings
{
    public List<Paired> Devices { get; init; } = [];
    /// <summary>For a bike with a single gear.</summary>
    public bool VirtualGears { get; set; }
    /// <summary>Take this value from this device whatever else is there; empty lets the game choose.</summary>
    public string PowerFrom { get; set; } = "";
    public string CadenceFrom { get; set; } = "";
    public string HeartFrom { get; set; } = "";
    public float WheelMetres { get; set; } = 2.105f;
    /// <summary>At work the trainer holds the power and the rider only turns the legs.</summary>
    public bool Holds { get; set; }
    /// <summary>The gear levers answer questions and choose roads: harder is right, easier is left.</summary>
    public bool LeversChoose { get; set; }
    /// <summary>The one-minute check was ridden to its end once, so it is not offered by itself again.</summary>
    public bool Checked { get; set; }
    /// <summary>When the trainer's zero was last set from here.</summary>
    public DateTime? Calibrated { get; set; }
    /// <summary>Found a trainer that is somebody else's once, so from now on every one is asked about.</summary>
    public bool Asks { get; set; }
    public float MostWatts { get; set; } = 600;
    /// <summary>The pulse at which the pedals go light. 0: no limit.</summary>
    public float HeartLimit { get; set; }
    public float BikeKilograms { get; set; } = 9;
    /// <summary>What a fan follows, and how strong it may get, 0 to 1.</summary>
    public FanMode Fan { get; set; } = FanMode.Speed;
    public float FanMost { get; set; } = 1;

    // ---------- how it feels, all of which <see cref="Plain"/> puts back
    public float HillFeel { get; set; } = .5f;
    public float SteepestFelt { get; set; } = .10f;
    /// <summary>How much of sand, mud and grass reaches the pedals.</summary>
    public float GroundFeel { get; set; } = 1;
    /// <summary>How quickly a hill comes up in the pedals, 1 as built.</summary>
    public float HillPace { get; set; } = 1;
    /// <summary>Seconds over which the game evens out the effort it counts with. Speed always follows the watts as they come.</summary>
    public float Evens { get; set; } = 1.2f;
    /// <summary>Everything about the feel as it was on the first day. Devices, limits and the rider's body stay.</summary>
    public void Plain() { var d = new BikeSettings(); (HillFeel, SteepestFelt, GroundFeel, HillPace, Evens, VirtualGears, Holds) = (d.HillFeel, d.SteepestFelt, d.GroundFeel, d.HillPace, d.Evens, d.VirtualGears, d.Holds); }
}

/// <summary>
/// The whole bike in one object. The game reads <see cref="Now"/>, writes <see cref="Ask"/>, and takes presses. Devices are found, connected, lost and found again behind it.
/// <see cref="Start"/> gives it a thread of its own, so a long frame never holds up the trainer; tests call <see cref="Pump"/> with their own clock instead.
/// </summary>
public sealed class BikeLink : IAsyncDisposable
{
    readonly IRadio[] radios;
    readonly List<(Device device, IRadio radio)> devices = [];
    readonly Dictionary<string, (Found found, IRadio radio, double at)> seen = [];
    readonly Lock gate = new(); // held for a few microseconds, by the pump and by whoever reads
    readonly Queue<Press> presses = new();
    readonly Guard guard = new(); readonly Match match = new(); readonly Levers levers = new(); float warm;
    public Gears Gears { get; } = new();
    public FtpLearner Learner { get; }
    public BikeSettings Settings { get; }

    RiderProfile rider; BikeAsk ask; double askedAt = -1e9, clock, lastPump = double.NaN, pedalledAt = -1e9;
    bool afoot, stopped, scanning, closing, lookedFor; double lookUntil; float keySteer, keyBrake, smooth, turning; BikeNow now; DeviceLine[] lines = []; Found[] found = [];
    IPedals? pretend; IBody? body, lean; Thread? thread; volatile bool run; Calibration calibration; string? trouble, fault;

    public BikeLink(RiderProfile rider, BikeSettings settings, params IRadio[] radios)
    {
        this.rider = rider; Settings = settings; this.radios = radios; Learner = new(rider); Gears.On = settings.VirtualGears;
        foreach (var d in settings.Devices) Add(d.Address, d.Name);
    }

    // ---------- for the game ----------
    public BikeNow Now { get { lock (gate) return now; } }
    public void Ask(in BikeAsk wish) { lock (gate) { ask = wish; askedAt = clock; } }
    public bool TryPress(out Press press) { lock (gate) return presses.TryDequeue(out press); }
    /// <summary>A key, a clicker that acts as a keyboard, or a gamepad: whatever the game hears itself goes in here, so that all presses come out in one place.</summary>
    public void Press(Press press) { lock (gate) Pressed(press); }
    /// <summary>The same for steering and braking by keys or a stick.</summary>
    public void Steer(float steer, float brake = 0) { lock (gate) { keySteer = RideModel.Clean(steer, -1, 1); keyBrake = RideModel.Clean(brake, 0, 1); } }
    RiderProfile Limits(RiderProfile r) => r with { HillFeel = RideModel.Clean(Settings.HillFeel, 0, 1), SteepestFelt = RideModel.Clean(Settings.SteepestFelt, 0, .2f), GroundFeel = RideModel.Clean(Settings.GroundFeel, 0, 1), HillPace = Math.Clamp(RideModel.Clean(Settings.HillPace, 0, 2), .3f, 2),
        HeartLimit = RideModel.Clean(Settings.HeartLimit, 0, 230), BikeKilograms = Math.Clamp(RideModel.Clean(Settings.BikeKilograms, 0, 40), 4, 40), MostWatts = Math.Clamp(RideModel.Clean(Settings.MostWatts, 0, 1500), 80, 1500) };
    /// <summary>The rider changed how it feels, or their limits.</summary>
    public void Felt() { lock (gate) { rider = Limits(rider); Gears.On = Settings.VirtualGears; } }
    /// <summary>The trainer is warm and hasn't been set to zero for two weeks, which a KICKR of 2018 to 2020 wants now and then.</summary>
    public bool WantsCalibration { get { lock (gate) return warm > 600 && Boss()?.Reach.SpinDown == true && !calibration.Running && !(Settings.Calibrated is { } on && DateTime.Now - on < TimeSpan.FromDays(14)); } }
    public RiderProfile Rider { get { lock (gate) return rider; } set { lock (gate) { rider = value; Learner.Set(value); } } }
    /// <summary>The rider's own stop: the pedals stay light until <see cref="Resume"/>, whatever the game asks.</summary>
    public void Stop() { lock (gate) stopped = true; }
    public void Resume() { lock (gate) stopped = false; }
    /// <summary>Rides without a bike: a script or the keyboard pedals. Null gives the real one back.</summary>
    public IPedals? Pretend { get { lock (gate) return pretend; } set { lock (gate) pretend = value; } }

    /// <summary>Whoever pretends does it for somebody on foot: the game goes on seeing a runner while the keys move them.</summary>
    public bool Afoot { get { lock (gate) return afoot; } set { lock (gate) afoot = value; } }

    /// <summary>How fast the pedals of the real bike turn, whoever else gives the watts just now: that is how the game notices that somebody has sat down on it. 80 where only the watts are known, 0 without a bike.</summary>
    public float Turning { get { lock (gate) return turning; } }

    /// <summary>Somebody on their feet in place of the bike. Null gives the bike back.</summary>
    public IBody? Body { get { lock (gate) return body; } set { lock (gate) { body = value; } } }

    /// <summary>Watches which way the rider of the bike leans. Only its <see cref="BodyNow.Steer"/> counts; watts and cadence stay the bike's, and nothing here ever waits for it.</summary>
    public IBody? Lean { get { lock (gate) return lean; } set { lock (gate) lean = value; } }

    /// <summary>A line for the diary beside what the devices say, where one is kept.</summary>
    public void Note(string line) { if (radios.Length > 0) radios[0].Note(line); }

    // ---------- for the pairing screen ----------
    public DeviceLine[] Devices { get { lock (gate) return lines; } }
    /// <summary>The device whose cadence is taken just now, by its address, or nothing.</summary>
    public string CadenceBy { get; private set; } = "";
    /// <summary>What is around and not paired yet, trainers first, nearest first.</summary>
    public Found[] Around { get { lock (gate) return found; } }
    /// <summary>What is wrong with the radio itself, in words, or null.</summary>
    public string? Trouble { get { lock (gate) return trouble; } }
    public Calibration Calibration { get { lock (gate) return calibration; } }
    /// <summary>For a window that shows what is around: call it every time it is drawn, and the looking ends by itself two seconds after the last.</summary>
    public void Looking() { lock (gate) { if (!scanning) { Look(true); lookedFor = true; } lookUntil = clock + 2; } }
    public void Look(bool on) { lock (gate) { lookedFor = false; if (scanning == on) return; scanning = on; if (on) { seen.Clear(); found = []; } foreach (var r in radios) r.Scan(on); } }
    /// <summary>The one device worth offering with a single question: the only trainer around, or the clearly nearest one.</summary>
    public Found? Suggestion
    {
        get
        {
            lock (gate)
            {
                if (devices.Any(d => d.device.Trainer)) return null;
                Found? best = null; var second = -999;
                foreach (var f in found.Where(IsTrainer)) if (best == null) best = f; else second = Math.Max(second, f.Signal);
                return best != null && best.Signal - second >= 10 ? best : null;
            }
        }
    }
    public void Pair(Found f) { lock (gate) { if (Settings.Devices.Any(d => d.Address == f.Address)) return; Settings.Devices.Add(new(f.Address, f.Name)); Add(f.Address, f.Name); List(); } }
    public void Forget(string address)
    {
        lock (gate)
        {
            Settings.Devices.RemoveAll(d => d.Address == address);
            var i = devices.FindIndex(d => d.device.Address == address); if (i < 0) return;
            _ = devices[i].device.Close(); devices.RemoveAt(i); List();
        }
    }
    public bool Calibrate() { lock (gate) return Boss()?.Calibrate(clock) ?? false; }

    static bool IsTrainer(Found f) => f.Services.Contains(Ids.FitnessMachine) || AllTongues.Brakes(f) || f.Services.Contains(Ids.CyclingPower) && Brands.Any(b => f.Name.Contains(b, StringComparison.OrdinalIgnoreCase));
    /// <summary>Trainers whose older firmware does not say it is a fitness machine.</summary>
    static readonly string[] Brands = ["KICKR", "Wahoo", "Tacx", "Elite", "Saris", "Hammer", "JetBlack", "Zwift Hub"];

    void Add(string address, string name)
    {
        // an address starts with the kind of radio it belongs to, when there is more than one
        var radio = radios.FirstOrDefault(r => seen.TryGetValue(address, out var s) && s.radio == r) ?? radios.FirstOrDefault(r => address.StartsWith(r.Prefix)) ?? radios.FirstOrDefault();
        if (radio != null) devices.Add((new(address, name, radio), radio));
    }

    // ---------- the work ----------
    public void Start()
    {
        if (thread != null) return;
        run = true;
        thread = new(() => { while (run) { try { Pump(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency); } catch (Exception e) { lock (gate) { var raw = "trouble\t" + e; if (raw != fault) Note(fault = raw); trouble = "The connection to the bike stumbled. It tries again by itself."; } } Thread.Sleep(15); } }) { IsBackground = true, Name = "bike", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    /// <summary>One round: listen, decide, tell. About fifty times a second.</summary>
    public void Pump(double time)
    {
        lock (gate)
        {
            if (closing) return;
            clock = time;
            var dt = double.IsNaN(lastPump) ? 0 : (float)Math.Clamp(time - lastPump, 0, .5); lastPump = time;
            if (lookedFor && time > lookUntil) Look(false);
            if (scanning) Search(time);
            trouble = radios.Select(r => r.Trouble).FirstOrDefault(t => t != null);
            foreach (var (d, _) in devices) { from = d; d.Step(time, Handed); }

            var boss = Boss();
            var power = Best(time, 3.2, Settings.PowerFrom, d => d.Watts, d => d.Trainer ? 2 : 1);
            var cadence = Best(time, 3.2, Settings.CadenceFrom, d => d.Cadence, d => d.Trainer ? 1 : (d.Can & Parts.Power) != 0 ? 2 : 3);
            CadenceBy = cadence?.Address ?? "";
            var wheel = Best(time, 3.2, "", d => d.WheelSpeed, d => d.Trainer ? 2 : 1);
            var heart = Best(time, 8, Settings.HeartFrom, d => d.Heart, d => (d.Can & Parts.Power) == 0 ? 2 : 1);

            float w = 0, c = cadence?.Cadence.Now ?? 0, h = heart?.Heart.Now ?? 0; var estimated = false; var signal = true; var gap = 1f;
            turning = cadence != null ? c : power is { Watts.Now: > 25 } ? 80 : 0;
            Parts live = 0; BodyNow feet = default;
            if (body != null)
            {
                feet = body.Step(dt); signal = feet.Seen; estimated = true; gap = RideModel.Clean(feet.Delay, 0, 5); c = 0;
                if (signal) { w = RideModel.Clean(feet.Effort, 0, 3) * rider.FtpInUse; c = RideModel.Clean(feet.Cadence, 0, 200); }
                live |= signal ? Parts.Cadence | Parts.Steering : 0;
            }
            else if (pretend != null)
            {
                pretend.Step(dt, rider.FtpInUse, out w, out c, out var beat); if (beat > 0) h = beat; gap = 0;
                if (Gears.On) Gears.Measure(c, c / 60 * 2.6f * Settings.WheelMetres, Settings.WheelMetres); // a chain in the middle, so that the gears can be tried without a bike
                live |= Parts.Power | Parts.Cadence | (beat > 0 ? Parts.Heart : 0);
            }
            else
            {
                if (power != null) { w = power.Watts.Now; gap = power.Gap; live |= Parts.Power; }
                else if (wheel != null) { w = Guess.FromWheel(wheel.WheelSpeed.Now); estimated = true; gap = wheel.Gap; }
                else if (cadence != null) { w = Guess.FromCadence(c, Gears.Ratio, Settings.WheelMetres); estimated = true; gap = cadence.Gap; }
                else signal = false;
                if (cadence != null) live |= Parts.Cadence; else if (w > 10) c = 80; // nothing counts the turns: assume an ordinary cadence
                if (wheel != null) live |= Parts.Speed;
                if (cadence is { Cadence.Now: 0 } && !cadence.Trainer) w = estimated ? 0 : w;
            }
            if (h > 0) live |= Parts.Heart;
            if (body == null && wheel != null && cadence != null) Gears.Measure(cadence.Cadence.Now, wheel.WheelSpeed.Now, Settings.WheelMetres);

            var pedalling = signal && (w > 8 && c is 0 or > 12 || c > 25);
            if (pedalling) pedalledAt = time;
            Learner.Step(dt, estimated || pretend != null ? 0 : w, signal); // what a key pushes says nothing about anybody's legs
            if (Learner.Ftp > 0 && !estimated && Learner.Ftp != rider.Ftp && pretend == null) rider = rider with { Ftp = Learner.Ftp };
            var ftp = rider.FtpInUse;
            smooth += (w / ftp - smooth) * (1 - MathF.Exp(-dt / Math.Clamp(RideModel.Clean(Settings.Evens, 0, 5), .3f, 5))); // as built it settles within three seconds
            if (!signal) smooth = 0;

            var legs = new Legs { Signal = signal, Watts = w, Cadence = c, Heart = h, Still = (float)Math.Min(time - pedalledAt, 1e6) };
            var away = body != null || pretend != null && boss != null; var wish = away ? ask with { Ease = true } : ask; // nobody is on the trainer
            float rolls = body == null && pretend == null && wheel != null ? wheel.WheelSpeed.Now : 0, real = rolls > 0 && cadence != null ? Gears.Real : 0;
            if (pedalling && !away) warm += dt;
            if (boss != null && !boss.Told.Fixed) match.Learn(dt, estimated || away ? 0 : w, cadence != null ? c : 0, rolls, boss.Told.Slope, rider.Mass);
            if (wish.Aim > 0 && wish.FixedEffort <= 0 && real > 0 && boss != null && boss.Reach.Slope) wish = wish with { Slope = match.Slope(wish.Aim * ftp, wish.AimCadence, real, Settings.WheelMetres, rider.Mass, rider.SteepestFelt), ExtraSlope = 0, Surface = Surface.Paved, Exact = true };
            else match.Rest();
            var lever = levers.Step(dt, real, c > 45 && w > 20); if (lever != 0 && !Gears.On) Pressed(lever > 0 ? Bike.Press.ShiftUp : Bike.Press.ShiftDown);
            var reach = boss?.Reach ?? new Reach { Power = pretend != null, Slope = pretend != null };
            var order = guard.Step(time, wish, askedAt, stopped, legs, rider, reach);
            if (!order.Fixed && !wish.Exact && Gears.On && guard.Easing == Easing.None) order = order with { Slope = Gears.Slope(order.Slope, c, rider.Mass, Settings.WheelMetres, reach) };
            boss?.Tell(order, time, hurry: guard.Easing != Easing.None);
            var silent = time - askedAt > Guard.SilentAfter; float going = pedalling && !silent ? smooth : 0, goes = silent || stopped ? 0 : RideModel.Clean(ask.Speed ?? (pedalling ? 3 + 7 * smooth : 0), 0, 25);
            var around = new Around(order.Slope, silent ? 0 : RideModel.Clean(ask.Slope + ask.ExtraSlope, -.35f, .35f), goes, going, h, Blow(goes, going, h));
            foreach (var (d, _) in devices) d.Follow(around, time);
            if (calibration.Stage != CalibrationStage.Done && boss?.Calibration.Stage == CalibrationStage.Done) Settings.Calibrated = DateTime.Now;
            calibration = boss?.Calibration ?? default;
            if (boss != null) live |= boss.Can & (Parts.Slope | Parts.FixedPower | Parts.Calibration);

            float steer = keySteer, brake = keyBrake; var turn = feet.Seen ? RideModel.Clean(feet.Steer, -1, 1) : 0; if (MathF.Abs(turn) > MathF.Abs(steer)) steer = turn;
            if (body == null && lean?.Step(dt) is { Seen: true } over) { live |= Parts.Steering; turn = RideModel.Clean(over.Steer, -1, 1); if (MathF.Abs(turn) > MathF.Abs(steer)) steer = turn; }
            foreach (var (d, _) in devices)
            {
                if (d.Stage != DeviceStage.Ready) continue;
                live |= d.Can & (Parts.Steering | Parts.Buttons | Parts.Fan | Parts.Tilt);
                if (MathF.Abs(d.Buttons.Steer) > MathF.Abs(steer)) steer = d.Buttons.Steer;
                brake = Math.Max(brake, d.Buttons.Brake);
            }
            now = new()
            {
                Connected = signal, Live = live, PowerEstimated = estimated, Watts = w, Cadence = c, Heart = h, Effort = smooth < .005f ? 0 : smooth, Push = w / ftp, Ftp = ftp,
                Zone = pedalling ? Zones.Of(smooth) : 0, Reserve = guard.Reserve, Steer = steer, Brake = brake, Gear = Gears.On ? Gears.Gear : 0, Pedalling = pedalling, Delay = gap,
                RealGear = real, WheelSpeed = rolls, Shift = match.Shift, FeltSlope = order.Slope, FixedWatts = order.Fixed ? order.Watts : 0, Easing = calibration.Running ? Easing.Calibrating : away && guard.Easing == Easing.GameAsked ? Easing.None : guard.Easing,
                OnFoot = body != null || afoot && pretend != null, Walks = body != null && feet.Walks, Knees = feet.Seen ? RideModel.Clean(feet.Knees, 0, 1) : body == null && afoot && c is > 0 and <= 76 ? .75f : 0, // slow and heavy legs are high knees
            };
            List();
        }
    }

    /// <summary>How hard a fan blows, 0 to 1. Still whenever the rider stands or stopped everything.</summary>
    float Blow(float speed, float effort, float beat)
    {
        if (stopped || speed <= 0 && effort <= 0) return 0;
        var most = RideModel.Clean(Settings.FanMost, 0, 1);
        return most * Settings.Fan switch
        {
            FanMode.Speed => Math.Clamp(speed / 12.5f, 0, 1), // all of it at 45 km/h
            FanMode.Effort => Math.Clamp((effort - .3f) / .8f, 0, 1),
            FanMode.Heart => beat <= 0 ? Math.Clamp((effort - .3f) / .8f, 0, 1) : Math.Clamp((beat - 90) / 80, 0, 1),
            _ => 0,
        };
    }

    /// <summary>The one trainer that is told things: the first paired one that is there.</summary>
    Device? Boss() { foreach (var (d, _) in devices) if (d.Trainer && d.Stage == DeviceStage.Ready) return d; return null; }

    Device? Best(double time, double within, string wanted, Func<Device, Device.Value> what, Func<Device, int> rank)
    {
        Device? best = null; var top = 0;
        foreach (var (d, _) in devices)
        {
            if (!what(d).Fresh(time, within)) continue;
            var r = d.Address == wanted ? 99 : rank(d);
            if (r > top) { top = r; best = d; }
        }
        return best;
    }

    // two halves of one controller may both tell the same press: the one that hears of it through the other is a moment later
    Device? from, first; Press twin; double twinAt;
    void Handed(Press p) { if (p == twin && from != first && clock - twinAt < .25) return; (twin, first, twinAt) = (p, from, clock); Pressed(p); }
    void Pressed(Press p)
    {
        if (p == Bike.Press.None) return;
        if (Gears.On && p is Bike.Press.ShiftUp or Bike.Press.ShiftDown && Gears.On) Gears.Shift(p == Bike.Press.ShiftUp ? 1 : -1);
        if (presses.Count < 32) presses.Enqueue(p);
    }

    void Search(double time)
    {
        var news = false;
        foreach (var r in radios) while (r.TryFound(out var f)) { news = true; seen[f.Address] = (seen.TryGetValue(f.Address, out var old) ? Merge(old.found, f) : f, r, time); }
        foreach (var gone in seen.Where(s => time - s.Value.at > 20).Select(s => s.Key).ToArray()) { seen.Remove(gone); news = true; }
        if (news) found = [.. seen.Values.Select(s => s.found).Where(f => !Settings.Devices.Any(d => d.Address == f.Address)).OrderByDescending(IsTrainer).ThenByDescending(f => f.Signal)];
    }
    // the name and the services often come in two different messages
    static Found Merge(Found a, Found b) => new(b.Address, b.Name.Length > 0 ? b.Name : a.Name, b.Services.Count == 0 ? a.Services : [.. a.Services.Union(b.Services)], b.Signal);

    void List() { if (lines.Length != devices.Count) lines = new DeviceLine[devices.Count]; else if (devices.Select(d => d.device.Line).SequenceEqual(lines)) return; lines = [.. devices.Select(d => d.device.Line)]; }

    /// <summary>Lets the trainer go flat, then closes everything.</summary>
    public async ValueTask DisposeAsync()
    {
        run = false; thread?.Join(500);
        Task[] all; lock (gate) { if (closing) return; closing = true; all = [.. devices.Select(d => d.device.Close())]; }
        await Task.WhenAll(all).ConfigureAwait(false);
        foreach (var r in radios) r.Dispose();
    }
}
