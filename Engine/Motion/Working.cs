using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>What somebody does on the spot who neither walks nor fights: the city's daily work and rest.</summary>
public enum Work : byte
{
    None,
    /// <summary>On a bench: <see cref="State.At"/> is the ground under the middle of the seat.</summary>
    Sit,
    /// <summary>A hammer, axe or pick, one hand.</summary>
    Hammer,
    /// <summary>A long pole in both hands: stirring, sweeping.</summary>
    Stir,
    /// <summary>Behind a stall, showing and offering.</summary>
    Sell,
    /// <summary>Before a stall, bent over what lies there.</summary>
    Browse,
    /// <summary>A crank turned with both hands.</summary>
    Crank,
    Dig,
    /// <summary>Arms up to a line or rack.</summary>
    Hang,
    /// <summary>Both hands busy on something at the height of a table.</summary>
    Table,
    Drink,
    /// <summary>Leaning into something heavy.</summary>
    Push,
    /// <summary>Takes something up from the ground and sets it down again.</summary>
    Load,
    /// <summary>Speaking to a crowd with big arms.</summary>
    Act,
    /// <summary>On one knee, a hand held out.</summary>
    Beg,
    /// <summary>Watching a show, clapping now and then.</summary>
    Cheer,
    /// <summary>Hands held out to a fire.</summary>
    Warm,
    /// <summary>A lute across the body.</summary>
    Music,
    /// <summary>On a bench or chair, a mug in the right hand.</summary>
    Sup,
    /// <summary>Standing, a book in both hands.</summary>
    Read,
    /// <summary>The same on a chair.</summary>
    Study,
    /// <summary>On the back in a bed: <see cref="State.At"/> is the ground under the middle of the mattress, the feet point the way he faces.</summary>
    Sleep,
    Count,
}

public static class Works
{
    /// <summary>On a seat, which the feet of somebody small don't reach the ground from.</summary>
    public static bool Seated(this Work w) => w is Work.Sit or Work.Sup or Work.Study;
}

/// <summary>The poses of <see cref="Work"/>: loops made from angles, the same for people near and far.</summary>
static partial class ByCode
{
    /// <summary>The height of a seat, metres.</summary>
    public const float Seat = 0.51f;
    /// <summary>The height of a mattress, metres.</summary>
    public const float Bed = 0.58f;

    /// <summary>How long the loop of a work takes.</summary>
    public static float Seconds(Work w) => w switch
    {
        Work.Sit => 9f, Work.Hammer => 1.5f, Work.Stir => 2.4f, Work.Sell => 6f, Work.Browse => 7f, Work.Crank => 1.7f, Work.Dig => 2.6f, Work.Hang => 4.5f, Work.Table => 1.8f,
        Work.Drink => 6.5f, Work.Push => 2.2f, Work.Load => 5f, Work.Act => 5.5f, Work.Beg => 6f, Work.Cheer => 6f, Work.Warm => 5f, Work.Music => 1.6f, Work.Sup => 8f, Work.Read or Work.Study => 9f, Work.Sleep => 7f, _ => 1f,
    };

    /// <summary>From 0 to 1 and back between two moments of the loop, soft at both ends.</summary>
    static float Between(float t, float from, float to, float soft = 0.08f) => Smooth(Clamp01((t - from) / soft)) * (1f - Smooth(Clamp01((t - to + soft) / soft)));

    /// <summary>Legs from the ground up, with the soles flat unless a foot is given a turn.</summary>
    static void Step(Span<Quaternion> turns, Quaternion flat, (float Ahead, float Out, float Knee, float Foot) l, (float Ahead, float Out, float Knee, float Foot) r)
    {
        for (int i = 0; i < 2; i++) { int leg = Bone.Leg(i); for (int k = 0; k < 4; k++) turns[leg + k] = flat; }
        Legs(turns, l, r);
        for (int i = 0; i < 2; i++) if ((i == 0 ? l : r).Foot == 0f) { int foot = Bone.Leg(i) + 2; turns[foot] = turns[foot + 1] = flat; }
    }
    /// <summary>On both feet, the left one a little ahead.</summary>
    static void Stands(Span<Quaternion> turns, Quaternion flat, float knees, float apart = 7f, float ahead = 4f) =>
        Step(turns, flat, (knees * 0.5f + ahead, apart, knees, 0f), (knees * 0.5f - ahead * 0.6f, apart, knees, 0f));
    static void Twist(Span<Quaternion> turns, float hips, float chest) { Rot(turns, Bone.Hips, Y(hips)); Rot(turns, Bone.Chest, Y(chest)); }

    /// <summary>Legs, trunk and arms at <paramref name="t"/> (0 to 1) of the loop, over the stance with hanging arms.</summary>
    static void Working(Work work, float t, Span<Quaternion> turns, Span<Arm> arms)
    {
        float round = t * Tau, a = MathF.Sin(round), b = MathF.Cos(round), twice = MathF.Sin(round * 2f), breath = MathF.Sin(round * MathF.Max(1f, MathF.Round(Seconds(work) / 3.4f)));
        // the legs stand by themselves, however the hips lean over them
        var flat = turns[Bone.Hips];
        switch (work)
        {
            case Work.Sit:
            {
                float look = 34f * (Between(t, 0.15f, 0.45f, 0.1f) - Between(t, 0.6f, 0.85f, 0.1f));
                Bend(turns, -4f, 8f + breath * 1.2f, 6f, 2f);
                Rot(turns, Bone.Neck, Y(look));
                Step(turns, flat, (86f, 7f, 80f, 0f), (84f, 9f, 88f, 0f));
                arms[0] = new(16f, 7f, 40f, 0f); arms[1] = new(13f, 7f, 44f, 0f);
                return;
            }
            case Work.Hammer:
            {
                // up slowly, down hard, a small bounce
                float up = t < 0.5f ? Smooth(t / 0.5f) : t < 0.68f ? 1f - Smooth((t - 0.5f) / 0.18f) : 0.14f * MathF.Sin((t - 0.68f) / 0.32f * MathF.PI);
                Bend(turns, 6f, 12f - 8f * up, 10f - 12f * up, 10f);
                Twist(turns, 0f, 14f * up - 4f);
                Stands(turns, flat, 16f, 10f, 14f);
                arms[1] = new(Lerp(44f, 138f, up), Lerp(4f, 22f, up), Lerp(38f, 88f, up), 0f); arms[0] = new(42f, 4f, 52f, 0f);
                return;
            }
            case Work.Stir:
                Bend(turns, 8f, 12f + 4f * b, 8f, 10f);
                Twist(turns, 6f * a, 10f * a);
                Stands(turns, flat, 14f, 11f, 12f);
                arms[1] = new(66f + 12f * b, 4f + 8f * a, 40f - 14f * b, 0f); arms[0] = new(40f + 12f * b, -6f - 8f * a, 58f - 14f * b, 0f);
                return;
            case Work.Sell:
            {
                // one hand shows the goods, then both open towards the customer
                float show = Between(t, 0.08f, 0.42f), offer = Between(t, 0.55f, 0.88f);
                Bend(turns, 2f, 4f + 6f * show + breath, 3f, 4f * show - 4f * offer);
                Twist(turns, 0f, -16f * show);
                Rot(turns, Bone.Neck, X(-3f * offer * MathF.Sin(round * 4f)));
                Stands(turns, flat, 6f);
                arms[1] = new(18f + 34f * show + 24f * offer, 8f + 26f * show + 14f * offer, 34f + 8f * show + 44f * offer, -30f * offer);
                arms[0] = new(18f + 24f * offer, 8f + 14f * offer, 34f + 44f * offer, -30f * offer);
                return;
            }
            case Work.Browse:
            {
                float reach = Between(t, 0.2f, 0.55f), up = Between(t, 0.68f, 0.95f);
                Bend(turns, 5f + 6f * reach, 8f + 8f * reach - 6f * up, 6f, 16f - 18f * up);
                Rot(turns, Bone.Neck, Y(16f * a));
                Stands(turns, flat, 8f);
                arms[1] = new(14f + 44f * reach, 6f, 26f + 4f * reach, 0f); arms[0] = new(16f + 12f * up, 2f, 40f + 72f * up, 0f);
                return;
            }
            case Work.Crank:
                Bend(turns, 8f + 4f * b, 12f + 6f * b, 8f, 4f);
                Twist(turns, 0f, 5f * a);
                Stands(turns, flat, 16f + 6f * a, 9f, 14f);
                arms[1] = new(56f + 24f * a, -2f, 44f - 26f * b, 0f); arms[0] = new(52f + 24f * a, 0f, 48f - 26f * b, 0f);
                return;
            case Work.Dig:
            {
                float down = Between(t, 0f, 0.5f, 0.2f), toss = Between(t, 0.55f, 0.85f, 0.12f);
                Bend(turns, 12f + 14f * down, 14f + 14f * down, 10f + 4f * down, 4f);
                Twist(turns, 0f, 30f * toss);
                Stands(turns, flat, 20f + 16f * down, 11f, 16f);
                arms[1] = new(34f + 14f * toss, 6f, 44f - 14f * down + 20f * toss, 0f); arms[0] = new(52f + 16f * toss, -4f, 14f + 20f * toss, 0f);
                return;
            }
            case Work.Hang:
            {
                float up = Between(t, 0.2f, 0.9f, 0.18f), pat = twice * 5f;
                Bend(turns, 0f, Lerp(18f, -4f, up), Lerp(14f, -4f, up), Lerp(10f, -20f, up));
                Stands(turns, flat, Lerp(24f, 4f, up));
                arms[1] = new(Lerp(48f, 146f, up) + pat * up, 12f, Lerp(24f, 26f, up), 0f); arms[0] = new(Lerp(48f, 146f, up) - pat * up, 12f, Lerp(24f, 26f, up), 0f);
                return;
            }
            case Work.Table:
                Bend(turns, 8f, 14f + 2f * b, 10f, 14f);
                Stands(turns, flat, 10f);
                arms[1] = new(38f + 12f * a, -4f, 58f - 18f * a, 0f); arms[0] = new(38f - 6f * a, -2f, 60f + 8f * a, 0f);
                return;
            case Work.Drink:
            {
                float sip = Between(t, 0.3f, 0.6f, 0.12f);
                Bend(turns, 0f, 2f - 3f * sip + breath, 2f - 3f * sip, 2f - 14f * sip);
                Rot(turns, Bone.Neck, Y(18f * a * (1f - sip)));
                Stands(turns, flat, 5f);
                arms[1] = new(Lerp(26f, 58f, sip), Lerp(4f, -20f, sip), Lerp(78f, 128f, sip), 0f); arms[0] = new(6f, 9f, 18f, 0f);
                return;
            }
            case Work.Push:
                Bend(turns, 26f, 14f, 6f, -26f);
                Step(turns, flat, (40f + 6f * a, 6f, 34f + 8f * a, 0f), (-20f - 5f * a, 6f, 14f - 6f * a, 24f));
                arms[1] = new(84f, 4f, 22f + 8f * a, 0f); arms[0] = new(84f, 4f, 22f + 8f * a, 0f);
                return;
            case Work.Load:
            {
                // down with straight arms, up with it to the chest, a look round, and down again
                float down = 1f - Between(t, 0.18f, 0.94f, 0.2f);
                Bend(turns, 24f * down, 26f * down - 5f, 14f * down - 3f, -10f * down);
                Rot(turns, Bone.Neck, Y(24f * Between(t, 0.45f, 0.75f, 0.12f)));
                Stands(turns, flat, 8f + 68f * down, 12f, 6f);
                arms[1] = new(Lerp(34f, 66f, down), 2f, Lerp(74f, 8f, down), 0f); arms[0] = arms[1];
                return;
            }
            case Work.Act:
            {
                float right = Between(t, 0.05f, 0.45f, 0.1f), both = Between(t, 0.55f, 0.95f, 0.12f);
                Bend(turns, 0f, 4f * right - 6f * both, 2f - 6f * both, -8f * both);
                Twist(turns, 6f * a, 14f * right);
                Stands(turns, flat, 8f, 10f, 12f);
                arms[1] = new(14f + 82f * right + 118f * both, 10f + 12f * right + 28f * both, 26f - 4f * right, 0f);
                arms[0] = new(8f + 26f * right + 124f * both, 10f + 28f * both, 40f * (1f - both) + 14f, 0f);
                return;
            }
            case Work.Beg:
                Bend(turns, 6f, 16f + breath * 1.5f, 12f, -10f + 12f * a);
                Step(turns, flat, (88f, 8f, 88f, 0f), (4f, 6f, 94f, 40f));
                arms[1] = new(62f + 5f * a, 6f, 34f, -40f); arms[0] = new(50f, 4f, 56f, 0f);
                return;
            case Work.Cheer:
            {
                float clap = Between(t, 0.5f, 0.92f), beat = MathF.Sin(round * 14f) * clap;
                Bend(turns, 0f, 2f + breath, 0f, -4f);
                Rot(turns, Bone.Neck, Y(10f * a * (1f - clap)));
                Stands(turns, flat, 5f);
                arms[1] = new(8f + 46f * clap, 7f - 11f * clap + 8f * beat, 16f + 60f * clap, 0f); arms[0] = arms[1];
                return;
            }
            case Work.Warm:
                Bend(turns, 4f, 10f + breath, 8f, 8f);
                Stands(turns, flat, 12f);
                arms[1] = new(46f + 3f * twice, 2f + 3f * a, 34f, 0f); arms[0] = new(46f - 3f * twice, 2f - 3f * a, 34f, 0f);
                return;
            case Work.Music:
                Bend(turns, 0f, 4f, 4f + 2f * a, 8f + 3f * twice);
                Twist(turns, 3f * a, -8f);
                Stands(turns, flat, 8f + 4f * b, 8f, 10f);
                arms[1] = new(30f + 5f * twice, -6f, 86f + 12f * twice, 0f); arms[0] = new(46f, 26f + 3f * a, 88f, 0f);
                return;
            case Work.Sup:
            {
                // the mug rests on the thigh between two sips
                float sip = Between(t, 0.3f, 0.52f, 0.1f);
                Bend(turns, -3f, 9f - 6f * sip + breath, 6f - 4f * sip, 4f - 14f * sip);
                Rot(turns, Bone.Neck, Y(24f * Between(t, 0.6f, 0.95f, 0.12f)));
                Step(turns, flat, (86f, 7f, 82f, 0f), (84f, 9f, 86f, 0f));
                arms[1] = new(Lerp(30f, 58f, sip), Lerp(4f, -20f, sip), Lerp(62f, 128f, sip), 0f); arms[0] = new(16f, 7f, 42f, 0f);
                return;
            }
            case Work.Read or Work.Study:
            {
                // a page is turned once a loop
                float page = Between(t, 0.72f, 0.86f, 0.06f), line = MathF.Sin(round * 4f);
                Bend(turns, work == Work.Study ? -2f : 2f, 8f + breath, 8f, 20f);
                Rot(turns, Bone.Neck, Y(4f * line));
                if (work == Work.Study) Step(turns, flat, (86f, 7f, 80f, 0f), (84f, 9f, 88f, 0f)); else Stands(turns, flat, 6f);
                arms[0] = new(34f, -4f, 78f, 0f); arms[1] = new(34f, -4f - 16f * page, 78f + 10f * page, 0f);
                return;
            }
            case Work.Sleep:
                // straight here; the animator lays him down
                Bend(turns, 0f, breath * 0.8f, 0f, 10f);
                Rot(turns, Bone.Neck, Y(16f));
                Step(turns, flat, (3f, 5f, 6f, 0f), (3f, 6f, 4f, 0f));
                arms[0] = new(2f, 6f, 8f, 0f); arms[1] = new(4f + breath, 8f, 12f, 0f);
                return;
        }
    }
}
