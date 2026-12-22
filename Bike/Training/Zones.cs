namespace Rider.Bike.Training;

/// <summary>Seven zones as shares of one-hour power, the way cycling coaches count them.</summary>
public static class Zones
{
    static readonly float[] Tops = [.55f, .75f, .90f, 1.05f, 1.20f, 1.50f];
    public static readonly string[] Names = ["", "Easy", "Endurance", "Tempo", "Threshold", "Hard", "Very hard", "Sprint"];
    public static int Of(float effort) { var z = 1; foreach (var t in Tops) if (effort > t) z++; return z; }
    public static (float low, float high) Range(int zone) => (zone <= 1 ? 0 : Tops[zone - 2], zone >= 7 ? 9 : Tops[Math.Max(0, zone - 1)]);
}
