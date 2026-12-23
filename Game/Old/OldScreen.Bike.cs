using Rider.Bike;

namespace Rider.Game.Old;

/// <summary>What can be set about the bike: its devices and the rider's body on one half of the page, how riding feels on the other, which the page for trying things out shows as well.</summary>
sealed partial class OldScreen
{
    bool _feels;

    void BikeOptions(int x)
    {
        Pick(x, "The bike", "Your devices and your body, or how hills, ground and gears feel.", ["Devices", "How it feels"], _feels ? 1 : 0, 150, i => _feels = i == 1); if (_feels) { BikeFeel(x); return; }
        var b = P.Bike; var set = b.Settings; var it = b.Devices.OrderByDescending(d => d.Stage == DeviceStage.Ready).ThenByDescending(d => (d.Can & Parts.Slope) != 0).FirstOrDefault(d => (d.Can & (Parts.Slope | Parts.Power)) != 0 || d.Stage != DeviceStage.Ready); bool there = it.Name != null && it.Stage == DeviceStage.Ready; int more = b.Devices.Count(d => d.Address != it.Address);
        Go(x, "Your trainer", "What it says right now, and the one-minute check whether it does what the game asks.", P.Now.OnFoot ? "on foot" : it.Name == null ? "none yet" : there ? it.Name : it.Words, there ? Tint.Green : Tint.Yellow, "Open", () => ToTrainer(false));
        Go(x, "Other devices", "Heart straps, power meters, clickers and controllers: add them or forget them.", more == 0 ? "none" : $"{more} more", more == 0 ? Tint.Grey : Tint.Green, "Open", () => ToTrainer(true));
        Go(x, "Calibrate", "After ten minutes of riding, then every two weeks: pedal up, stop, and let it roll out.", set.Calibrated is { } on ? (DateTime.Now - on).Days switch { 0 => "today", 1 => "yesterday", var n => $"{n} days ago" } : "never", Tint.Grey, b.Calibration.Running ? "Running" : "Start", () => { ToTrainer(false); Calibrate(it.Name); }, there && Rides && !b.Calibration.Running);
        // two things that measure the watts seldom agree, and only the rider knows which one they trust
        var meters = b.Devices.Where(d => d.Stage == DeviceStage.Ready && (d.Can & Parts.Power) != 0).ToArray();
        if (meters.Length > 1) { int at = 1 + Array.FindIndex(meters, d => d.Address == set.PowerFrom); Go(x, "Watts come from", "Which of your devices the game believes. By itself it takes the trainer.", at == 0 ? "the trainer" : meters[at - 1].Name, Tint.Green, "Change", () => { set.PowerFrom = at == meters.Length ? "" : meters[at].Address; Changed?.Invoke(); }); }
        Set(x, "You weigh", "It decides how fast you climb.", $"{b.Rider.Kilograms:0} kg", d => b.Rider = b.Rider with { Kilograms = Math.Clamp(MathF.Round(b.Rider.Kilograms) + d, 30, 200) });
        Felt(x, "Your bike weighs", "It climbs with you. A road bike has 7 to 10 kg.", $"{set.BikeKilograms:0} kg", d => set.BikeKilograms = Math.Clamp(MathF.Round(set.BikeKilograms) + d, 5, 30));
        Set(x, "Watts for one hour", "The most you could hold for an hour. The whole game is measured against it.", $"{b.Rider.FtpInUse:0}", d => b.Rider = b.Rider with { Ftp = Math.Clamp(MathF.Round(b.Rider.FtpInUse / 5) * 5 + d * 5, 50, 500) });
        Felt(x, "Highest pulse", "Above it the pedals go light until your heart has calmed down. It needs a heart strap.", set.HeartLimit <= 0 ? "no limit" : $"{set.HeartLimit:0}", d => set.HeartLimit = set.HeartLimit <= 0 ? d > 0 ? 120 : 200 : set.HeartLimit + d * 5 is >= 120 and <= 200 and var to ? to : 0);
        Tick(x, "Gear levers choose in windows", "Harder gear is right, easier is left, so no hand leaves the bars.", set.LeversChoose, () => set.LeversChoose = !set.LeversChoose);
    }

    /// <summary>How riding feels, nine lines of it.</summary>
    void BikeFeel(int x)
    {
        var b = P.Bike; var set = b.Settings;
        Felt(x, "Hills you feel", "How much of a hill reaches your legs. Your speed always follows the whole hill.", $"{set.HillFeel * 100:0}%", d => set.HillFeel = Math.Clamp(MathF.Round(set.HillFeel * 10 + d) / 10, 0, 1));
        Felt(x, "Steepest hill", "The trainer never gets steeper than this, whatever the game asks for.", $"{set.SteepestFelt * 100:0}%", d => set.SteepestFelt = Math.Clamp(set.SteepestFelt + d * 0.01f, 0.03f, 0.20f));
        Among("Hills come up", "How quickly the pedals get heavy at the foot of a hill.", ["Slowly", "Normal", "Quickly"], [0.5f, 1, 2], set.HillPace, v => set.HillPace = v);
        Felt(x, "Rough ground you feel", "How much sand, mud and grass hold your wheels back in the pedals.", $"{set.GroundFeel * 100:0}%", d => set.GroundFeel = Math.Clamp(MathF.Round(set.GroundFeel * 10 + d) / 10, 0, 1));
        Among("Your effort counts", "At once shows every push. Evenly forgives a short pause. Your speed is the same.", ["At once", "Normal", "Evenly"], [0.5f, 1.2f, 2.5f], set.Evens, v => set.Evens = v);
        Tick(x, "Gears on the screen", "For a bike with a single gear: 24 gears, with + and - or the levers of a controller.", set.VirtualGears, () => { set.VirtualGears = !set.VirtualGears; b.Felt(); });
        Tick(x, "It holds the power at work", "You only turn the pedals, in any gear: good for a film. It pays a little less.", set.Holds, () => set.Holds = !set.Holds);
        Felt(x, "Most watts it holds", "The limit for when the trainer holds a power by itself.", $"{set.MostWatts:0}", d => set.MostWatts = Math.Clamp(set.MostWatts + d * 25, 100, 1000));
        Go(x, "As it was", "Puts the lines above back to how they were on the first day. Your limit in watts stays.", "", Tint.Grey, "Reset", () => { set.Plain(); b.Felt(); Changed?.Invoke(); });

        void Among(string name, string why, string[] names, float[] values, float now, Action<float> to) => Pick(x, name, why, names, Array.FindIndex(values, v => MathF.Abs(v - now) < 0.01f), 98, i => { to(values[i]); b.Felt(); });
    }
    /// <summary>A line whose change the pedals have to hear of.</summary>
    void Felt(int x, string name, string why, string value, Action<int> by) => Set(x, name, why, value, d => { by(d); P.Bike.Felt(); });
}
