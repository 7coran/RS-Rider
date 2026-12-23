using Rider.Bike.Signals;
using Rider.Bike.Tongues;

namespace Rider.Bike;

public enum DeviceStage : byte { Waiting, Connecting, Ready, Lost }

/// <summary>One line of the pairing screen.</summary>
public readonly record struct DeviceLine(string Address, string Name, DeviceStage Stage, Parts Can, string Words, int Battery, string Firmware);

/// <summary>
/// One trainer, sensor or controller: opens the connection, finds out what it can do, listens, and opens it again whenever it is lost, for as long as it is paired.
/// Everything happens in <see cref="Step"/>, on the one thread that calls it.
/// </summary>
sealed class Device(string address, string name, IRadio radio) : IDisposable
{
    public string Address => address;
    public string Name = name;
    public DeviceStage Stage { get; private set; }
    public Parts Can { get; private set; }
    public Reach Reach = new();
    public int Battery = -1;
    public string Firmware = "";
    /// <summary>The newest value of each kind and when it came.</summary>
    public Value Watts, Cadence, WheelSpeed, Heart;
    public readonly Buttons Buttons = new();
    /// <summary>Seconds between two messages, measured.</summary>
    public float Gap { get; private set; } = 1;
    public Calibration Calibration { get; private set; }

    public struct Value { public float Now; public double At; public readonly bool Fresh(double now, double within) => At > 0 && now - At <= within; }

    ILink? link;
    Task<ILink>? opening; Task<Setup>? preparing; Task? telling, following;
    CancellationTokenSource? stop;
    double since, retryAt, heardAt, toldAt, lostAt = -1, sameSince, gapAt;
    int tries, refusals; bool machine, wahoo, closed, everReady, toldCadence, control, askAgain;
    readonly Sensors sensors = new();
    Order told; bool toldAny;
    float suspect; bool suspected;
    (float, float, float) last; Tongue[] tongues = []; Tongue? own; double followedAt;

    readonly record struct Setup(bool Machine, bool Wahoo, Reach Reach, Parts Can, int Battery, string Firmware, Tongue[] Tongues);

    public string Words => Stage switch
    {
        DeviceStage.Ready when wahoo => "Connected. It follows the hills. Its firmware is an old one; the Wahoo app has a newer.",
        DeviceStage.Ready when tongues.Select(t => t.Words).FirstOrDefault(w => w != null) is { } special => special,
        DeviceStage.Ready when (Can & (Parts.Slope | Parts.FixedPower)) != 0 => "Connected. It follows the hills.",
        DeviceStage.Ready when machine || (Can & Parts.Power) != 0 => "Connected. It tells your power, but its resistance cannot be changed from here.",
        DeviceStage.Ready => "Connected.",
        DeviceStage.Lost => tries < 4 ? "Lost. Connecting again…" : "Lost. Is it switched on and near? Pedal a little to wake it.",
        _ when tries >= 3 => "Not answering. Pedal to wake it, and close other apps that may hold it, such as Zwift or the Wahoo app.",
        _ => "Connecting…",
    };
    public DeviceLine Line => new(address, Name, Stage, Can, Words, Battery, Firmware);
    public bool Trainer => (Can & (Parts.Slope | Parts.FixedPower)) != 0;

    // ---------- the connection ----------
    public void Step(double now, Action<Press> press)
    {
        if (closed) return;
        if (link == null && opening == null && now >= retryAt)
        {
            if (Stage == DeviceStage.Waiting) Stage = DeviceStage.Connecting;
            stop = new(); since = now;
            try { opening = radio.Open(address, stop.Token); } catch (Exception e) { opening = Task.FromException<ILink>(e); }
        }
        if (opening is { } o)
        {
            if (o.IsCompletedSuccessfully) { link = o.Result; opening = null; since = now; preparing = Prepare(link); }
            else if (o.IsCompleted || now - since > 20) { Fail(now); return; }
            else return;
        }
        if (preparing is { } p)
        {
            if (p.IsCompletedSuccessfully)
            {
                var s = p.Result; preparing = null;
                (machine, wahoo, Reach, Can, tongues) = (s.Machine, s.Wahoo, s.Reach, s.Can, s.Tongues); own = tongues.FirstOrDefault(t => t.Trainer); if (s.Battery >= 0) Battery = s.Battery; if (s.Firmware.Length > 0) Firmware = s.Firmware;
                control = Trainer; Stage = DeviceStage.Ready; everReady = true; tries = refusals = 0; heardAt = gapAt = now; toldAny = false; lostAt = -1; sensors.Forget(); last = default; toldCadence = false;
            }
            else if (p.IsCompleted || now - since > 20) { Fail(now); return; }
            else return;
        }
        if (link is not { } l || Stage != DeviceStage.Ready) return;
        while (l.Inbox.TryDequeue(out var h)) Take(h, now, press);
        // a trainer talks all the time, also when nobody rides; silence means the connection is dead though nobody said so
        if (!l.Up || Trainer && now - heardAt > 12) Fail(now);
    }

    async Task<Setup> Prepare(ILink l)
    {
        Parts can = 0; var reach = new Reach(); var battery = -1; bool fit = false, own = false;
        async Task<bool> Try(Guid what, Func<Task> f) { if (!l.Has(what)) return false; try { await f().ConfigureAwait(false); return true; } catch { return false; } }
        if (await Try(Ids.BikeData, () => l.Listen(Ids.BikeData)).ConfigureAwait(false)) can |= Parts.Power | Parts.Cadence | Parts.Speed;
        if (await Try(Ids.PowerData, () => l.Listen(Ids.PowerData)).ConfigureAwait(false)) can |= Parts.Power | Parts.Cadence;
        if (await Try(Ids.SpeedCadenceData, () => l.Listen(Ids.SpeedCadenceData)).ConfigureAwait(false)) can |= Parts.Speed | Parts.Cadence;
        if (await Try(Ids.HeartData, () => l.Listen(Ids.HeartData)).ConfigureAwait(false)) can |= Parts.Heart;
        if (await Try(Ids.OpenButtonState, () => l.Listen(Ids.OpenButtonState)).ConfigureAwait(false)) can |= Parts.Buttons | Parts.Steering;
        if (await Try(Ids.ClickerHeard, async () => { await l.Listen(Ids.ClickerHeard).ConfigureAwait(false); await l.Listen(Ids.ClickerAnswer).ConfigureAwait(false); await l.Tell(Ids.ClickerTold, Buttons.Hello).ConfigureAwait(false); }).ConfigureAwait(false)) can |= Parts.Buttons;
        if (await Try(Ids.MachineControl, async () =>
        {
            await l.Listen(Ids.MachineControl).ConfigureAwait(false);
            await l.Tell(Ids.MachineControl, [Machine.AskControl]).ConfigureAwait(false);
        }).ConfigureAwait(false))
        {
            fit = true;
            await Try(Ids.MachineStatus, () => l.Listen(Ids.MachineStatus)).ConfigureAwait(false);
            reach = new() { Slope = true, Power = true };
            await Try(Ids.MachineFeature, async () => reach = Machine.Features(await l.Read(Ids.MachineFeature).ConfigureAwait(false))).ConfigureAwait(false);
            await Try(Ids.PowerRange, async () => Machine.PowerLimits(await l.Read(Ids.PowerRange).ConfigureAwait(false), ref reach)).ConfigureAwait(false);
            if (reach.Level) await Try(Ids.ResistanceRange, async () => Machine.LevelLimits(await l.Read(Ids.ResistanceRange).ConfigureAwait(false), ref reach)).ConfigureAwait(false);
            await Try(Ids.MachineControl, () => l.Tell(Ids.MachineControl, [Machine.Start])).ConfigureAwait(false);
        }
        else if (await Try(Ids.WahooControl, async () =>
        {
            try { await l.Listen(Ids.WahooControl).ConfigureAwait(false); } catch { } // some only take orders
            await l.Tell(Ids.WahooControl, Wahoo.Unlock).ConfigureAwait(false);
            await l.Tell(Ids.WahooControl, Wahoo.Road(84)).ConfigureAwait(false);
        }).ConfigureAwait(false)) { own = true; reach = new() { Slope = true, Power = true }; }
        var spoken = new List<Tongue>();
        foreach (var t in AllTongues.For(l))
        {
            if (t.Trainer && (fit || own || spoken.Any(o => o.Trainer))) continue;
            await Try(t.Sign, async () => { var (more, far) = await t.Greet(l).ConfigureAwait(false); can |= more; if (t.Trainer) reach = far; spoken.Add(t); }).ConfigureAwait(false);
        }
        if (reach.Slope || reach.Level) can |= Parts.Slope;
        if (reach.Power) can |= Parts.FixedPower;
        if (reach.SpinDown) can |= Parts.Calibration;
        await Try(Ids.BatteryLevel, async () => { var b = await l.Read(Ids.BatteryLevel).ConfigureAwait(false); if (b.Length > 0 && b[0] <= 100) battery = b[0]; }).ConfigureAwait(false);
        var firmware = ""; await Try(Ids.Firmware, async () => firmware = System.Text.Encoding.UTF8.GetString(await l.Read(Ids.Firmware).ConfigureAwait(false)).Trim('\0', ' ')).ConfigureAwait(false);
        if (can == 0) throw new InvalidOperationException("nothing in it that we know");
        return new(fit, own, reach, can, battery, firmware, [.. spoken]);
    }

    void Fail(double now)
    {
        stop?.Cancel(); stop = null;
        // a connection that still arrives after we gave up on it must be closed, or the device stays taken
        if (opening is { } o) _ = o.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Dispose(); else _ = t.Exception; }, TaskScheduler.Default);
        if (preparing is { } p) _ = p.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
        if (telling is { } w) _ = w.ContinueWith(t => _ = t.Exception, TaskScheduler.Default); if (following is { } f) _ = f.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
        opening = null; preparing = null; telling = following = null; control = false;
        link?.Dispose(); link = null;
        if (lostAt < 0) lostAt = now;
        Stage = everReady ? DeviceStage.Lost : DeviceStage.Connecting;
        Watts = Cadence = WheelSpeed = Heart = default; Buttons.Release(); suspected = false;
        if (Calibration.Running) Calibration = new(CalibrationStage.Failed, 0, 0);
        tries++;
        retryAt = now + (now - lostAt > 600 ? 30 : Math.Min(8, .5 * Math.Pow(1.7, tries)));
    }

    // ---------- what it says ----------
    void Take(in Heard h, double now, Action<Press> press)
    {
        heardAt = now;
        var at = Math.Min(h.At, now); // never from the future
        Said s = new(); var pace = false; var ours = false;
        foreach (var t in tongues) if (t.Hear(h, at, ref s, Buttons, press)) { ours = true; break; }
        if (ours) { pace = !float.IsNaN(s.Watts) || !float.IsNaN(s.Cadence); if (s.Cadence > 0) toldCadence = true; }
        else if (h.From == Ids.BikeData) { if (!Sensors.BikeData(h.Data, out s)) return; pace = true; if (s.Cadence > 0) toldCadence = true; }
        else if (h.From == Ids.PowerData) { if (!sensors.PowerData(h.Data, at, out s)) return; pace = !machine; if ((machine || own != null) && !float.IsNaN(Watts.Now) && Watts.Fresh(now, 3)) s.Watts = float.NaN; if ((machine || own != null) && Cadence.Fresh(now, 3) && toldCadence) s.Cadence = float.NaN; }
        else if (h.From == Ids.SpeedCadenceData) { if (!sensors.SpeedCadence(h.Data, at, out s)) return; pace = true; }
        else if (h.From == Ids.HeartData) { if (!Sensors.HeartData(h.Data, out s)) return; }
        else if (h.From == Ids.OpenButtonState) { Buttons.Open(h.Data, press); return; }
        else if (h.From == Ids.ClickerHeard || h.From == Ids.ClickerAnswer) { Buttons.Clicker(h.Data, press); return; }
        else if (h.From == Ids.MachineControl) { Answer(h.Data, now); return; }
        else if (h.From == Ids.MachineStatus) { Status(h.Data, now); return; }
        else return;

        if (pace) { var g = (float)(at - gapAt); if (g is > .05f and < 3) Gap += (g - Gap) * .1f; gapAt = at; }
        if (s.Heart is >= 30 and <= 230) { Heart.Now = s.Heart; Heart.At = at; }
        if (s.WheelSpeed is >= 0 and <= 35) { WheelSpeed.Now = s.WheelSpeed; WheelSpeed.At = at; }
        if (s.Cadence is >= 0 and <= 220) { Cadence.Now = s.Cadence; Cadence.At = at; }
        if (float.IsNaN(s.Watts) || s.Watts > 2500) return;
        s.Watts = Math.Max(0, s.Watts);
        // one reading far above the last is held back until the next one agrees: a real sprint lasts longer than one message
        if (Watts.At > 0 && s.Watts > 400 && s.Watts > Watts.Now * 3 + 200 && !(suspected && s.Watts > suspect * .5f)) { suspected = true; suspect = s.Watts; return; }
        suspected = false;
        // legs are never this even: the same numbers to the last digit for 25 seconds are a sensor that got stuck.
        // while it holds a power the watts stand still as they should, so only legs and wheel tell and it gets longer
        var all = (s.Watts, Cadence.Now, WheelSpeed.Now);
        if (all != last) { last = all; sameSince = at; }
        Watts.Now = s.Watts > 0 && at - sameSince > (toldAny && told.Fixed ? 90 : 25) && WheelSpeed.At > 0 ? 0 : s.Watts; Watts.At = at;
    }

    // ---------- what it is told ----------
    /// <summary>Tells the trainer, at most twice a second, one message at a time, and only what is new.</summary>
    public void Tell(in Order order, double now, bool hurry = false)
    {
        if (!control || link is not { } l || Stage != DeviceStage.Ready) return;
        if (telling is { } t)
        {
            if (!t.IsCompleted) { if (now - toldAt > 4) Fail(now); return; }
            telling = null;
            if (t.IsFaulted) { _ = t.Exception; toldAny = false; if (++refusals >= 4) { Fail(now); return; } }
            else if (!machine) refusals = 0;
        }
        if (Calibration.Running) { if (now - Calibration.At > 90) Calibration = new(CalibrationStage.Failed, 0, now); return; }
        if (askAgain) { askAgain = false; Write(l, [Machine.AskControl], now); toldAny = false; return; }
        if (now - toldAt < (hurry ? .2 : .5)) return;
        var o = order with { Slope = MathF.Round(order.Slope, 3), Watts = MathF.Round(order.Watts) };
        if (toldAny && o == told && own?.Unsaid != true) return;
        told = o; toldAny = true;
        if (own != null) { if (own.Say(o with { Slope = Math.Clamp(o.Slope, Reach.LeastSlope, Reach.MostSlope) }, Reach) is { } letter) Write(l, letter.To, letter.Data, now); return; }
        Write(l, wahoo ? o.Fixed ? Wahoo.Watts(o.Watts) : Wahoo.Slope(o.Slope)
            : o.Fixed ? Machine.Watts(o.Watts)
            : Reach.Slope ? Machine.Slope(Math.Clamp(o.Slope, Reach.LeastSlope, Reach.MostSlope))
            // only has steps of braking: flat is a fifth of them, 10% up is all of them
            : Machine.Strength(Reach.LeastLevel + (Reach.MostLevel - Reach.LeastLevel) * Math.Clamp(.2f + o.Slope * 8, 0, 1)), now);
    }
    public Order Told => toldAny ? told : Order.Flat;

    void Write(ILink l, byte[] data, double now) => Write(l, wahoo ? Ids.WahooControl : Ids.MachineControl, data, now);
    void Write(ILink l, Guid to, byte[] data, double now)
    {
        toldAt = now;
        try { telling = l.Tell(to, data); } catch (Exception e) { telling = Task.FromException(e); }
    }

    /// <summary>What goes to fans, climb units and whatever wants a sign of life, at most twice a second. A letter that fails is forgotten: none of these ever holds anybody back.</summary>
    public void Follow(in Around around, double now)
    {
        if (tongues.Length == 0 || link is not { } l || Stage != DeviceStage.Ready || now - followedAt < .5) return;
        if (following is { } f) { if (!f.IsCompleted) { if (now - followedAt > 6) Fail(now); return; } _ = f.Exception; following = null; }
        followedAt = now;
        foreach (var t in tongues) if (t.Follow(around, now) is { } letter) { try { following = l.Tell(letter.To, letter.Data); } catch { } return; }
    }

    void Answer(ReadOnlySpan<byte> d, double now)
    {
        if (d.Length < 3 || d[0] != Machine.Answer) return;
        if (d[1] == Machine.SpinDown)
        {
            var r = new Reading(d[3..]); float lo = r.U16() / 360f, hi = r.U16() / 360f;
            Calibration = d[2] == Machine.Done ? new(CalibrationStage.SpeedUp, r.Good && hi > 3 ? hi : 10, now) : new(CalibrationStage.Failed, 0, now);
            return;
        }
        if (d[2] == Machine.Done) { refusals = 0; return; }
        toldAny = false;
        if (d[2] == Machine.NotAllowed) { askAgain = true; if (++refusals >= 6) Fail(now); }
        else if (d[2] == Machine.NotKnown)
        {
            if (d[1] == Machine.Road) Reach.Slope = false; else if (d[1] == Machine.Power) Reach.Power = false; else return;
            if (!Reach.Slope && !Reach.Level) Can &= ~Parts.Slope;
            if (!Reach.Power) Can &= ~Parts.FixedPower;
            control = Trainer;
        }
    }

    void Status(ReadOnlySpan<byte> d, double now)
    {
        if (d.Length == 0) return;
        if (d[0] == 0xFF) { askAgain = true; toldAny = false; } // another app took over or the trainer was reset
        if (d[0] == 0x14 && d.Length > 1 && Calibration.Running)
            Calibration = d[1] switch { 2 => new(CalibrationStage.Done, 0, now), 3 => new(CalibrationStage.Failed, 0, now), 4 => new(CalibrationStage.StopPedalling, 0, now), _ => Calibration };
    }

    public bool Calibrate(double now)
    {
        if (!Reach.SpinDown || !machine || link is not { } l || Stage != DeviceStage.Ready || Calibration.Running || telling is { IsCompleted: false }) return false;
        Calibration = new(CalibrationStage.Asked, 0, now); toldAny = false;
        Write(l, [Machine.SpinDown, 1], now);
        return true;
    }

    /// <summary>Leaves the trainer flat and lets it go.</summary>
    public async Task Close()
    {
        if (closed) return;
        closed = true; stop?.Cancel();
        if (opening is { } o) _ = o.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Dispose(); else _ = t.Exception; }, TaskScheduler.Default);
        if (link is { } l)
        {
            if (control && l.Up)
                try
                {
                    if (telling is { } t) await t.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                }
                catch { }
            foreach (var t in tongues) if (l.Up && t.Leave(Reach) is { } last) try { await l.Tell(last.To, last.Data).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
            if (control && own == null && l.Up)
                try { await l.Tell(wahoo ? Ids.WahooControl : Ids.MachineControl, wahoo ? Wahoo.Slope(0) : Reach.Slope ? Machine.Slope(0) : Reach.Level ? Machine.Strength(Reach.LeastLevel) : [Machine.Reset]).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
            l.Dispose();
        }
        link = null; Stage = DeviceStage.Waiting; Watts = Cadence = WheelSpeed = Heart = default;
    }
    public void Dispose() => Close().Wait(3000);
}

public enum CalibrationStage : byte { None, Asked, SpeedUp, StopPedalling, Done, Failed }

/// <summary>Setting the trainer's zero: ride up to a speed, then let the wheel run out.</summary>
/// <param name="Target">Metres a second to reach.</param>
public readonly record struct Calibration(CalibrationStage Stage, float Target, double At)
{
    public bool Running => Stage is CalibrationStage.Asked or CalibrationStage.SpeedUp or CalibrationStage.StopPedalling;
    public string Words => Stage switch
    {
        CalibrationStage.Asked => "Starting…",
        CalibrationStage.SpeedUp => $"Pedal up to {MathF.Ceiling(Target * 3.6f)} km/h.",
        CalibrationStage.StopPedalling => "Stop pedalling and let the wheel run out.",
        CalibrationStage.Done => "Done.",
        CalibrationStage.Failed => "That did not work. Warm the trainer up for ten minutes, then try again.",
        _ => "",
    };
}
