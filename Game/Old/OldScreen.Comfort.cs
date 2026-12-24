namespace Rider.Game.Old;

/// <summary>Which colours a rider tells apart badly: none, red from green (most who have it), or blue from yellow.</summary>
public enum Sight : byte { Usual, RedGreen, BlueYellow }

public sealed partial class Wants
{
    /// <summary>For whoever tells some colours apart badly, for whoever sees faint letters badly, and a push bar for eyes that are two metres away.</summary>
    public Sight Sight { get; set; } public bool Contrast { get; set; } public bool LargePush { get; set; }
    /// <summary>How much the riding coach says, and whether their words are written as well.</summary>
    public Talks Coach { get; set; } public bool CoachWrites { get; set; }
}

/// <summary>What makes the game readable and hearable for whoever has a harder time with it. The game looks and sounds as ever until somebody changes something here.</summary>
sealed partial class OldScreen
{
    [Section("Comfort", 10, "Comfort")]
    void ComfortOptions(int x)
    {
        Pick(x, "Colours", "", ["As ever", "Red-green", "Blue-yellow"], (int)_wants.Sight, 140, i => _wants.Sight = (Sight)i, i => i switch { 0 => "As RuneScape paints them.", 1 => "For eyes that mix up red and green: good is blue, bad is pink.", _ => "For eyes that mix up blue and yellow, or blue and green." }); if (_why == "") _why = "Good and bad in colours that you can tell apart.";
        Tick(x, "High contrast", "Darker windows that nothing shows through, brighter letters with a rim all round.", _wants.Contrast, () => _wants.Contrast = !_wants.Contrast);
        Tick(x, "Large push bar", "How hard you push and how hard you need to, twice as large.", _wants.LargePush, () => _wants.LargePush = !_wants.LargePush);
        Pick(x, "Camera sway", "How much the view leans and pulls with your riding. Off is calmest for the stomach.", ["Off", "A little", "Full"], (int)MathF.Round(_wants.Sway * 2), 112, i => _wants.Sway = i / 2f);
        Pick(x, "The coach says", "", ["Nothing", "The basics", "All"], (int)_wants.Coach, 140, i => _wants.Coach = (Talks)i, i => i switch { 0 => "Nobody talks into your ride.", 1 => "When to push, when to rest and when to dodge.", _ => "The same, with your watts, the time left and more praise." }); if (_why == "") _why = "A voice for when you ride too hard to read.";
        Tick(x, "The coach's words on screen", "What the coach says stands under the push bar too, for whoever hears badly.", _wants.CoachWrites, () => _wants.CoachWrites = !_wants.CoachWrites);
    }

    /// <summary>Whoever tells the legs what to do, when there is one.</summary>
    public Coach? Coach;
    /// <summary>The coach's words, in a box of their own under the push bar; what cannot wait is larger. Says where it ends.</summary>
    int CoachSays(int mid, int y)
    {
        if (!_wants.CoachWrites && Coach?.Voiceless != true || Coach?.Shown is not var (says, urgent) || P.Menu.Shown) return y; int big = urgent ? 2 : 1, w = D.Bold.Wide(says) * big + 24, h = urgent ? 36 : 22;
        Box(mid - w / 2, y + 4, w, h); D.Middle(D.Bold, says, mid - w / 2, y + 9, w, urgent ? Tint.Yellow : Tint.White, true, big); return y + h + 4;
    }
}
