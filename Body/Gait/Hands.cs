using Rider.Bike;

namespace Rider.Body.Gait;

/// <summary>Buttons in the air: one hand held up for half a second is Ok, both are Back. Swinging arms, jumping jacks and waving at somebody never hold still up there for that long.</summary>
public sealed class Hands
{
    const float Hold = .5f;
    double since = double.NaN; int up; bool done; float x, y; double last = double.NaN;
    /// <summary>How far the hold has come, 0 to 1, to be drawn as a filling ring.</summary>
    public float Filling { get; private set; }
    public Press See(in Skeleton s, float trunk)
    {
        if (trunk < 8 || s.Time - last > .4) { since = double.NaN; done = false; }
        last = s.Time;
        bool l = Up(s, Joint.WristL, Joint.ElbowL, Joint.ShoulderL, trunk), r = Up(s, Joint.WristR, Joint.ElbowR, Joint.ShoulderR, trunk);
        var n = l && r ? 2 : l || r ? 1 : 0;
        if (n == 0) { since = double.NaN; up = 0; done = false; Filling = 0; return Press.None; }
        var w = s[l ? Joint.WristL : Joint.WristR];
        // the hand has to rest: slower than its own trunk length a second, less the way the whole body bounces
        var moved = MathF.Max(MathF.Abs(w.X - x), MathF.Abs(w.Y - y)) > trunk * .42f;
        if (double.IsNaN(since) || n != up || moved && !done) { if (n < up && done) return Press.None; (x, y) = (w.X, w.Y); since = s.Time; if (n > up) done = false; up = n; }
        Filling = done ? 0 : Math.Clamp((float)(s.Time - since) / Hold, 0, 1);
        if (done || Filling < 1) return Press.None;
        done = true; Filling = 0; return n == 2 ? Press.Back : Press.Ok;
    }
    // clearly above the head, with the arm stretched up: a hand scratching the head is not
    static bool Up(in Skeleton s, Joint wrist, Joint elbow, Joint shoulder, float trunk)
    {
        if (!s.Has(wrist, elbow) || !s.Has(shoulder) || s[Joint.Nose].Z < .3f) return false;
        return s[wrist].Y < s[Joint.Nose].Y - trunk * .32f && s[elbow].Y < s[shoulder].Y && s[wrist].Y < s[elbow].Y - trunk * .15f;
    }
}
