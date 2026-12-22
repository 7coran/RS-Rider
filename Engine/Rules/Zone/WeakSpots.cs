using System;
using Sapien.Zone;
using Vec = System.Numerics.Vector3;

// Pure C#: nothing under Zone/Core may reference UnityEngine (Tests/CombatCore runs it without Unity).
namespace Sapien.Mobs
{
    /// <summary>
    /// Where a creature can be hurt most right now: a capsule in its own space (x right, y up from the feet,
    /// z forward, metres of the unscaled model) and the side it is open to.
    /// </summary>
    public struct WeakSpot
    {
        /// <summary>0 = none. Changes when the creature opens a different one.</summary>
        public byte Id;
        public string Name;
        public Vec A, B;
        public float Radius;
        /// <summary>The way the spot faces (unit length), or zero when it is open from every side.</summary>
        public Vec Facing;
        /// <summary>Shots count when the angle between <see cref="Facing"/> and the shooter is at most this (as a cosine).</summary>
        public float MinCos;

        public bool Exists => Id != 0;
    }

    /// <summary>
    /// Every creature has its own weak spot instead of a head, and the bigger ones open a second one while
    /// they commit to an attack: the moment they are most dangerous is the moment to shoot. Positions are
    /// measured on the models in Art/Models/CH_*.fbx.
    /// </summary>
    public static class WeakSpots
    {
        /// <param name="attack">The attack being wound up or carried out (ignored in other states).</param>
        public static WeakSpot For(MobKind kind, MobState state, AttackShape attack)
        {
            bool winding = state == MobState.Windup, committed = winding || state == MobState.Recover;
            switch (kind)
            {
                case MobKind.GloomRat:
                    return Spot(1, "Head", new Vec(0f, 0.49f, 0.44f), new Vec(0f, 0.47f, 0.66f), 0.23f, new Vec(0f, 0f, 1f), -0.3f);
                case MobKind.BurrowBeetle:
                    // Armoured all over. It rears up before a charge and shows its belly.
                    if (winding && attack == AttackShape.Charge)
                        return Spot(2, "Belly", new Vec(0f, 0.72f, -0.02f), new Vec(0f, 1.15f, 0.3f), 0.42f, new Vec(0f, 0f, 1f), 0.3f);
                    return Spot(1, "Eyes", new Vec(-0.2f, 0.87f, 1.22f), new Vec(0.2f, 0.87f, 1.22f), 0.17f, new Vec(0f, 0f, 1f), 0.1f);
                case MobKind.MireCrawler:
                    return Spot(1, "Eye stalks", new Vec(-0.34f, 1.42f, 0.65f), new Vec(0.34f, 1.42f, 0.65f), 0.19f, default, 0f);
                case MobKind.SporeSprite:
                    // The core swells while a bolt gathers in it.
                    return Spot(winding ? (byte)2 : (byte)1, "Core", new Vec(0f, 1.65f, 0f), new Vec(0f, 1.65f, 0f), winding ? 0.42f : 0.3f, default, 0f);
                case MobKind.DeepStalker:
                    // It keeps its spine turned away from you, and opens its mouth to pounce.
                    if (committed && attack == AttackShape.Leap)
                        return Spot(2, "Mouth", new Vec(0f, 1.12f, 1.1f), new Vec(0f, 1.1f, 1.45f), 0.27f, new Vec(0f, 0f, 1f), 0.25f);
                    return Spot(1, "Spine", new Vec(0f, 1.5f, -0.75f), new Vec(0f, 1.5f, 0.45f), 0.27f, Unit(0f, 0.55f, -0.83f), 0.15f);
                case MobKind.GloomMatriarch:
                    if (winding)
                        return Spot(2, "Mouth", new Vec(0f, 2.6f, 2.5f), new Vec(0f, 2.55f, 3.1f), 0.62f, new Vec(0f, 0f, 1f), 0.25f);
                    return Spot(1, "Abdomen", new Vec(0f, 3.4f, -1.6f), new Vec(0f, 3.4f, -3.9f), 1.15f, Unit(0f, 0.6f, -0.8f), -0.1f);
                case MobKind.Broodling:
                    return Spot(1, "Eyes", new Vec(-0.06f, 0.42f, 0.36f), new Vec(0.06f, 0.42f, 0.36f), 0.15f, new Vec(0f, 0f, 1f), 0f);
                // ---- the undercroft (sizes from Dungeon/Core/FoeCast.cs and the bodies the models are built on)
                case MobKind.SmugglerHand:
                    // The oil lamp on the belt: small, lit, and there from every side but the far hip.
                    return Spot(1, "Lamp", new Vec(-0.28f, 0.95f, 0.12f), new Vec(-0.28f, 0.95f, 0.12f), 0.16f, Unit(-0.8f, 0f, 0.6f), -0.6f);
                case MobKind.SmugglerLookout:
                    return Spot(1, "Face", new Vec(0f, 1.6f, 0.06f), new Vec(0f, 1.68f, 0.06f), 0.16f, new Vec(0f, 0f, 1f), 0.1f);
                case MobKind.SmugglerBruiser:
                    // Boiler plate in front, straps behind. Lifting the cudgel or lowering a shoulder bares his ribs.
                    if (committed)
                        return Spot(2, "Ribs", new Vec(0.26f, 1.1f, 0.08f), new Vec(0.26f, 1.36f, 0.08f), 0.2f, Unit(0.5f, 0f, 0.87f), 0.1f);
                    return Spot(1, "Back", new Vec(0f, 1.05f, -0.2f), new Vec(0f, 1.45f, -0.2f), 0.24f, new Vec(0f, 0f, -1f), 0.2f);
                case MobKind.Bonewalker:
                    return Spot(1, "Grave light", new Vec(0f, 1.2f, 0f), new Vec(0f, 1.2f, 0f), 0.17f, default, 0f);
                case MobKind.Drowned:
                    // It throws its head back to lunge.
                    return Spot(winding && attack == AttackShape.Leap ? (byte)2 : (byte)1, "Throat", new Vec(0f, 1.38f, 0.12f), new Vec(0f, 1.46f, 0.12f),
                        winding && attack == AttackShape.Leap ? 0.24f : 0.15f, new Vec(0f, 0f, 1f), 0.1f);
                case MobKind.Mourner:
                    return Spot(1, "Candle", new Vec(0f, 1.95f, 0f), new Vec(0f, 2.05f, 0f), 0.15f, default, 0f);
                case MobKind.BellWarden:
                    // The bell it carries on its back; its chest opens while it swings, drops or gathers for a run.
                    if (committed)
                        return Spot(2, "Chest", new Vec(0f, 1.75f, 0.35f), new Vec(0f, 1.75f, 0.35f), 0.38f, new Vec(0f, 0f, 1f), 0.2f);
                    return Spot(1, "Bell", new Vec(0f, 2f, -0.55f), new Vec(0f, 2.35f, -0.55f), 0.45f, new Vec(0f, 0f, -1f), 0f);
                default:
                    return default;
            }
        }

        static WeakSpot Spot(byte id, string name, Vec a, Vec b, float radius, Vec facing, float minCos) =>
            new WeakSpot { Id = id, Name = name, A = a, B = b, Radius = radius, Facing = facing, MinCos = minCos };

        static Vec Unit(float x, float y, float z) => Vec.Normalize(new Vec(x, y, z));
    }
}
