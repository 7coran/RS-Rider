using Rider.Bike;

namespace Rider.Game.Old;

/// <summary>What a fan in front of the bike does: Wahoo's HEADWIND and Elite's Aria.</summary>
sealed partial class OldScreen
{
    [Section("Bike", 30, "Fan")]
    void BikeFan(int x)
    {
        var b = P.Bike; var set = b.Settings; var fan = b.Devices.Where(d => (d.Can & Parts.Fan) != 0).OrderByDescending(d => d.Stage == DeviceStage.Ready).FirstOrDefault(); bool there = fan.Name != null && fan.Stage == DeviceStage.Ready;
        Go(x, "Your fan", "A Wahoo HEADWIND or an Elite Aria. It is still whenever you stop.", fan.Name == null ? "none yet" : there ? fan.Name : fan.Words, there ? Tint.Green : Tint.Yellow, fan.Name == null ? "Add" : "Devices", () => ToTrainer(true));
        Pick(x, "It follows", "Speed blows like the wind of the ride. Effort and pulse cool you when you need it.", ["Nothing", "Speed", "Effort", "Pulse"], (int)set.Fan, 90, i => set.Fan = (FanMode)i);
        Set(x, "At its strongest", "How hard it may blow at most.", $"{set.FanMost * 100:0}%", d => set.FanMost = Math.Clamp(MathF.Round(set.FanMost * 10 + d) / 10, 0.1f, 1));
    }
}
