using System.Numerics;

namespace Rider.Body.Sim;

/// <summary>A made-up rider on a bike that stands on a trainer, seen by a made-up camera anywhere in the room. Metres: x to the rider's right, y up, z ahead; the saddle is above the origin.</summary>
public sealed class MadeUpRider(int seed, Vector3 camera, float sees = 1.05f)
{
    public enum Does { Rides, Stands, Bottle, SitsUp, LooksAside, WipesFace }
    /// <summary>Turns of the pedals a minute, and by how many radians the body rocks with them.</summary>
    public float Cadence = 80, Sway = .05f;
    /// <summary>Radians over to the right; how much of it is the back alone, with the hips staying.</summary>
    public float Over; public Does Doing; public bool OtherHand;
    /// <summary>What the tracker wavers by, in metres.</summary>
    public float Waver = .008f; public float Pitch = .75f;
    /// <summary>How often a joint is lost for a picture, 0 to 1. Metres by which somebody has knocked the camera.</summary>
    public float Drops; public Vector3 Knocked;
    /// <summary>Things in front of the rider: joints lower than this are not seen, as with a laptop low behind the bars.</summary>
    public float HiddenBelow = -1;
    readonly Random chance = new(seed); readonly Vector3[] wander = new Vector3[Skeleton.Count]; double phase; float over, stand, bottle, up, look, wipe, driftX, driftZ, lazy, bend = .75f; 
    public const int Wide = 640, High = 480;
    float N() => (float)((chance.NextDouble() + chance.NextDouble() + chance.NextDouble() - 1.5) * 1.15);

    public Skeleton Step(double time, float dt)
    {
        phase += Cadence / 60 * Math.Tau * dt; float To(float v, bool on, float t) => v + ((on ? 1 : 0) - v) * (1 - MathF.Exp(-dt / t));
        over += (Over - over) * (1 - MathF.Exp(-dt / .18f)); stand = To(stand, Doing == Does.Stands, .25f); bottle = To(bottle, Doing == Does.Bottle, .3f); up = To(up, Doing == Does.SitsUp, .3f); look = To(look, Doing == Does.LooksAside, .15f); wipe = To(wipe, Doing == Does.WipesFace, .2f);
        // how somebody sits wanders by a few centimetres over minutes; the rocking comes and goes
        var root = MathF.Sqrt(dt); driftX += N() * .006f * root - driftX * dt / 90; driftZ += N() * .008f * root - driftZ * dt / 90; lazy += N() * .25f * root - lazy * dt / 12;
        float beat = MathF.Sin((float)phase), rock = (Sway * Math.Clamp(1 + lazy, .3f, 1.8f) + stand * .13f) * (Cadence > 0 ? 1 : 0), way = OtherHand ? -1 : 1;
        var roll = over + rock * beat + bottle * .16f * way; var pitch = (bend += (Pitch - bend) * (1 - MathF.Exp(-dt / .4f))) - up * .5f + bottle * .12f - stand * .1f;
        var hip = new Vector3(driftX + rock * .25f * beat + over * .05f, 1.0f + stand * .16f + rock * .15f * MathF.Cos((float)phase * 2), driftZ + stand * .22f);
        Vector3 Back(float x, float along, float raise = 0) { var p = new Vector3(x, along * MathF.Cos(pitch) + raise, along * MathF.Sin(pitch)); float c = MathF.Cos(roll), s = MathF.Sin(roll); return hip + new Vector3(p.X * c + p.Y * s, p.Y * c - p.X * s, p.Z); }
        var result = new Skeleton { Time = time }; var body = Back(0, .3f); var ahead = Vector3.Normalize(new Vector3(0, 1.1f, .35f) - camera); var at = camera + Knocked;
        void Put(Joint j, Vector3 p, float sure = .85f)
        {
            // the tracker's error is partly slow: a joint sits a little wrong for a while
            ref var w = ref wander[(int)j]; w += new Vector3(N(), N(), N()) * (Waver * 1.4f * root) - w * dt / .8f;
            var side = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)); var top = Vector3.Cross(side, ahead);
            var hidden = Vector3.Dot(p - body, ahead) > .1f; var much = hidden ? 2.5f : 1; p += w * much + new Vector3(N(), N(), N()) * Waver * much; var d = p - at; var far = Vector3.Dot(d, ahead); if (far < .1f) return;
            var k = High / 2 / MathF.Tan(sees / 2) / far; Vector2 q = new(Wide / 2 + Vector3.Dot(d, side) * k, High / 2 - Vector3.Dot(d, top) * k);
            if (p.Y < HiddenBelow || q.X < 0 || q.Y < 0 || q.X > Wide || q.Y > High) sure = .1f; else if (hidden) sure *= .55f; if (Drops > 0 && chance.NextDouble() < Drops) sure = .2f; result[j] = new(q.X, q.Y, sure);
        }
        for (var side = 0; side < 2; side++)
        {
            float k = side == 0 ? -1 : 1; Joint J(Joint l) => (Joint)((int)l + side); var mine = k == way;
            Put(J(Joint.HipL), Back(k * .13f, 0)); var shoulder = Back(k * .19f, .5f) - new Vector3(0, mine ? bottle * .1f : 0, 0); Put(J(Joint.ShoulderL), shoulder);
            Vector3 bar = new(k * .21f, 1.05f, .72f), hand = bar; if (mine) hand = Vector3.Lerp(Vector3.Lerp(bar, new(k * .08f, .62f, .4f), bottle), Back(.03f * k, .68f), wipe); hand = Vector3.Lerp(hand, new(k * .25f, .85f, .1f), up);
            Put(J(Joint.WristL), hand); Put(J(Joint.ElbowL), (shoulder + hand) / 2 + new Vector3(k * .05f, -.05f, -.03f));
            var turn = look * .9f; var skull = Back(0, .72f, .05f); Vector3 Head(float x, float y, float z) => skull + new Vector3(x * MathF.Cos(turn) + z * MathF.Sin(turn), y - .07f * wipe, z * MathF.Cos(turn) - x * MathF.Sin(turn));
            Put(J(Joint.EarL), Head(k * .075f, 0, 0)); Put(J(Joint.EyeL), Head(k * .032f, .03f, .09f)); if (side == 0) Put(Joint.Nose, Head(0, 0, .11f));
            var a = (float)phase + (side == 0 ? 0 : MathF.PI); var foot = new Vector3(k * .1f, .3f + .17f * MathF.Cos(a), .22f + .17f * MathF.Sin(a)); Put(J(Joint.AnkleL), foot); Put(J(Joint.KneeL), new(k * .11f, .75f + .1f * MathF.Cos(a), .3f + .08f * MathF.Sin(a)));
        }
        return result;
    }
}
