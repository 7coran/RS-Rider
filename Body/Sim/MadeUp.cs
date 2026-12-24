using System.Numerics;

namespace Rider.Body.Sim;

/// <summary>A made-up person in front of a made-up camera, for tests and for trying the game without one. The same settings always give the same movement.</summary>
public sealed class MadeUp(int seed = 1)
{
    public enum Arms { Swing, Down, Wave, OneUp, BothUp, Jacks, LeftOut, RightOut, Drink }
    /// <summary>Steps a minute; 0 stands. Bounce and Sway in metres: up with every step, over and back with every second.</summary>
    public float Rate; public float Lift = .35f, Bounce = .08f, Sway = .015f;
    /// <summary>Metres to the player's right, and leaning over to the right in radians.</summary>
    public float Aside, Over; public Arms Hands = Arms.Swing; public float Squat;
    /// <summary>What the tracker wavers by, in metres; how sure it is of the legs.</summary>
    public float Waver = .008f, Feet = .8f, Knees = .8f, Hips = .8f;
    public float PixelsAMetre = 170; public Vector2 Middle = new(320, 250);
    /// <summary>Steps really taken.</summary>
    public int Taken { get; private set; }
    static Joint Side(Joint left, bool l) => l ? left : (Joint)((int)left + 1);
    readonly Random chance = new(seed); double phase, wave;

    public Skeleton Step(double time, float dt)
    {
        var before = (int)Math.Floor(phase); phase += Rate / 60 * dt; wave += dt * 3.1; if ((int)Math.Floor(phase) > before) Taken++;
        var on = Rate > 0; var part = (float)(phase - Math.Floor(phase)); var left = (int)Math.Floor(phase) % 2 == 0;
        var up = on ? MathF.Sin(part * MathF.PI) : 0; var hop = on ? Bounce * .5f * (up - .5f) : 0;
        // the weight goes over to the foot that stands
        var sway = on ? Sway * MathF.Sin((float)(phase % 2) * MathF.PI) : 0; var hip = .95f + hop - Squat * .4f; var s = new Skeleton { Time = time };
        void Put(Joint j, float x, float y, float sure = .8f)
        {
            // leaning turns the body above the hips
            if (y > hip) x += (y - hip) * MathF.Sin(Over);
            x += Aside + sway; float N() => (float)((chance.NextDouble() + chance.NextDouble() + chance.NextDouble() - 1.5) * 1.15) * Waver;
            s[j] = new(Middle.X - (x + N()) * PixelsAMetre, Middle.Y - (y - .95f + N()) * PixelsAMetre, sure);
        }
        for (var side = 0; side < 2; side++)
        {
            var l = side == 0; var k = l ? -1 : 1; var lifted = l == left ? up : 0;
            Put(Side(Joint.HipL, l), k * .11f, hip, Hips); Put(Side(Joint.ShoulderL, l), k * .19f, hip + .5f); Put(Side(Joint.EyeL, l), k * .03f, hip + .74f); Put(Side(Joint.EarL, l), k * .07f, hip + .72f);
            var spread = Hands == Arms.Jacks ? .3f * (1 + MathF.Sin((float)wave * 4)) / 2 : 0;
            Put(Side(Joint.KneeL, l), k * (.11f + spread / 2), .5f + hop * .5f - Squat * .05f + lifted * Lift * .4f, Knees); Put(Side(Joint.AnkleL, l), k * (.11f + spread), .08f + lifted * Lift * .55f, Feet);
            var swing = on ? MathF.Sin(part * MathF.PI) * (l == left ? -1 : 1) * .08f : 0; var w = MathF.Sin((float)wave * 5 + side);
            var high = Hands == Arms.BothUp || Hands == Arms.OneUp && !l;
            var far = Hands == Arms.LeftOut && l || Hands == Arms.RightOut && !l; var drinks = Hands == Arms.Drink && !l;
            var (elbow, hand) = far ? (new Vector2(.44f, .58f), new Vector2(.7f, .72f)) : drinks ? (new Vector2(.36f, .42f), new Vector2(.06f, .66f)) : high ? (new Vector2(.24f, .74f), new Vector2(.22f, 1.02f)) : Hands switch
            {
                Arms.Wave => (new Vector2(.36f, .52f + .1f * w), new Vector2(.45f + .1f * w, .75f + .35f * w)), Arms.Jacks => (new Vector2(.4f, .5f + .2f * MathF.Sin((float)wave * 4)), new Vector2(.4f, .5f + .55f * MathF.Sin((float)wave * 4))),
                Arms.Down => (new Vector2(.24f, .2f), new Vector2(.26f, -.05f)), _ => (new Vector2(.25f, .22f + swing * .3f), new Vector2(.2f, .3f + swing)),
            };
            Put(Side(Joint.ElbowL, l), k * elbow.X, hip + elbow.Y); Put(Side(Joint.WristL, l), k * hand.X, hip + hand.Y);
        }
        Put(Joint.Nose, 0, hip + .7f); return s;
    }
}
