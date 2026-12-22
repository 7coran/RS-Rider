using System.Numerics;
using Sapien.City;
using Sapien.Engine;
using Sapien.Motion;

namespace Sapien.Game;

/// <summary>What the city's people do with their hands at a spot, and the plain tools they do it with.</summary>
sealed class TownWork(TownCrowd crowd, Boxes boxes, uint wood, uint iron, uint pale)
{
    /// <summary>Nobody sees a hammer farther off than this, metres.</summary>
    const float Reach = 25f;

    /// <summary>From what the city's plan calls it (Blender/city/life.py, SPOTS); what it has no word for goes by the kind of place.</summary>
    public static Work Of(in Folk f, CityData city)
    {
        if (f.Spot < 0) return Work.None;
        ref readonly var s = ref city.Spots[f.Spot];
        // somebody else's workplace: a visitor looks on
        if (s.People > 0 && !f.Working) return s.Kind switch { SpotKind.Stall => Work.Browse, SpotKind.Perform or SpotKind.Preach => Work.Cheer, _ => Work.None };
        return s.Name switch
        {
            "sit" => Work.Sit,
            "smith" or "carve" or "chop" or "train" => Work.Hammer,
            "sell" or "serve" => Work.Sell,
            "browse" or "buy bread" or "buy" or "store" => Work.Browse,
            "draw water" or "fill bucket" or "work the crane" or "turn the spit" or "work the bellows" or "grind" or "steer" => Work.Crank,
            "dye" or "mind the mill" or "brew" or "cook" => Work.Stir,
            "shovel" or "feed" => Work.Dig,
            "hang cloth" or "hang fish" => Work.Hang,
            "gut fish" or "mend pots" or "wash" or "weigh" or "bake" or "sharpen" or "clean" or "groom" or "mend shoes" or "sew" or "weave" or "spin" or "paint" => Work.Table,
            "drink" or "smoke" => Work.Drink,
            "push" or "push the tub" => Work.Push,
            "carry" or "unload" => Work.Load,
            "act" or "puppets" or "cast" or "call the lots" => Work.Act,
            "watch" or "jeer" or "throw darts" => Work.Cheer,
            "warm up" => Work.Warm,
            "sup" => Work.Sup,
            "book" => Work.Read,
            "study" => Work.Study,
            "sleep" => Work.Sleep,
            _ => s.Kind switch { SpotKind.Stall => Work.Sell, SpotKind.Preach => Work.Act, SpotKind.Beg => Work.Beg, SpotKind.Perform => Work.Music, _ => Work.None },
        };
    }

    /// <summary>Puts the tools into the hands of whoever is near. After the people have moved: hands are where the last picture had them.</summary>
    public void Frame()
    {
        for (int i = 0; i < crowd.All.Length; i++)
        {
            ref readonly var d = ref crowd.All[i];
            if (d.Person < 0 || d.Far > Reach || d.Door >= 0 || d.Work is not (Work.Hammer or Work.Stir or Work.Dig or Work.Drink or Work.Sup or Work.Read or Work.Study or Work.Load or Work.Music)) continue;
            if (crowd.Hands(i) is not { } hands) continue;
            var (left, right, elbow) = hands;
            var ahead = Maths.Turn(d.Yaw, Vector3.UnitZ);
            switch (d.Work)
            {
                case Work.Hammer:
                {
                    var arm = Vector3.Normalize(right - elbow);
                    // the handle stands across the forearm, up and ahead
                    var way = Vector3.Normalize(Vector3.Cross(Vector3.Cross(arm, ahead - arm * 0.01f + Vector3.UnitY * 0.02f), arm));
                    if (Vector3.Dot(way, ahead + Vector3.UnitY * 0.3f) < 0f) way = -way;
                    bool blade = crowd.Life.Data.Spots[d.Next.Spot].Name == "train";
                    // the head lies across the handle, in line with the arm
                    boxes.Put(blade ? Movable.Sword : Movable.Hammer, new(arm, Vector3.Cross(way, arm), way, right), new(0, 0, blade ? 0.38f : 0.15f), new(0.05f, 0.05f, blade ? 0.95f : 0.46f), blade ? iron : wood);
                    break;
                }
                case Work.Stir or Work.Dig:
                {
                    // from the ground ahead up through the hands
                    var end = d.At + ahead * 0.95f + Vector3.UnitY * (d.Work == Work.Dig ? MathF.Max(0.08f, left.Y - d.At.Y - 0.6f) : 0.35f);
                    var way = Vector3.Normalize((left + right) / 2f - end);
                    boxes.Put(d.Work == Work.Dig ? Movable.Shovel : Movable.Ladle, Boxes.Along(-way, end + way * 0.74f), new(0, 0, -0.2f), new(0.04f, 0.04f, 1.8f), wood);
                    break;
                }
                case Work.Drink or Work.Sup: boxes.Put(Movable.Mug, Pose.Yaw(d.Yaw, right + Vector3.UnitY * 0.05f + ahead * 0.05f), default, new(0.09f, 0.13f, 0.09f), wood); break;
                case Work.Read or Work.Study: boxes.Put(Movable.Book, new Pose(Maths.Turn(d.Yaw, Vector3.UnitX), Maths.Turn(d.Yaw, new(0f, 0.8f, -0.6f)), Maths.Turn(d.Yaw, new(0f, 0.6f, 0.8f)), (left + right) / 2f + ahead * 0.06f), default, new(0.34f, 0.04f, 0.24f), pale); break;
                case Work.Load: boxes.Put(Movable.Crate, Pose.Yaw(d.Yaw, (left + right) / 2f + ahead * 0.12f), default, new(0.45f, 0.28f, 0.32f), pale); break;
                case Work.Music:
                {
                    var way = Vector3.Normalize(left - right);
                    // the strings look away from the player's chest
                    var side = Vector3.Normalize(Vector3.Cross(ahead, way));
                    boxes.Put(Movable.Lute, new(side, Vector3.Cross(way, side), way, right), new(0, 0, 0.3f), new(0.1f, 0.05f, 1f), wood);
                    break;
                }
            }
        }
    }
}
