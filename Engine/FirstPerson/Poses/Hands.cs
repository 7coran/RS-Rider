using System;
using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>How the fingers of one hand are bent. Degrees; positive curls towards the palm.</summary>
    public struct FingerPose
    {
        /// <summary>First joint, second and third for index, middle, ring and little finger.</summary>
        public Vector3 Index, Middle, Ring, Little;
        /// <summary>Sideways turn of the first joints (index, middle, ring, little); positive spreads towards the thumb.</summary>
        public Vector4 Spread;
        /// <summary>Thumb: x closes it across the palm, y swings it towards the fingers, z turns it about itself, w bends its two joints.</summary>
        public Vector4 Thumb;

        public static FingerPose Lerp(in FingerPose a, in FingerPose b, float t) => new FingerPose
        {
            Index = Vector3.Lerp(a.Index, b.Index, t), Middle = Vector3.Lerp(a.Middle, b.Middle, t),
            Ring = Vector3.Lerp(a.Ring, b.Ring, t), Little = Vector3.Lerp(a.Little, b.Little, t),
            Spread = Vector4.Lerp(a.Spread, b.Spread, t), Thumb = Vector4.Lerp(a.Thumb, b.Thumb, t),
        };
    }

    /// <summary>
    /// The skeleton of a gauntlet (Blender/viewmodel/arms.py): forearm, hand, and three joints for each finger. At
    /// rest the wrist is at the origin, fingers along +z, the back of the hand up; the right thumb is at -x and the
    /// left hand is the mirror image.
    /// </summary>
    public static class Hands
    {
        /// <summary>Forearm, Hand, then Index1..3, Middle1..3, Ring1..3, Little1..3, Thumb1..3 (the order in the model).</summary>
        public const int Bones = 17;
        public const int Forearm = 0, Hand = 1, Index = 2, Thumb = 14;

        /// <summary>
        /// Bone poses from where the hand is and where the elbow should be. <paramref name="rest"/> are the bone
        /// heads of the model at rest. The forearm points from the elbow to the wrist and turns with the hand.
        /// </summary>
        public static void Pose(Vector3[] rest, bool right, in Rigid hand, Vector3 elbow, in FingerPose f, Rigid[] into)
        {
            float s = right ? 1f : -1f;
            Vector3 along = hand.P - elbow;
            Vector3 up = hand.Direction(Vector3.UnitY);
            into[Forearm] = new Rigid(hand.P, Rigid.Look(along, up));
            into[Hand] = hand;
            Finger(rest, hand, Index, f.Index, f.Spread.X * -s, into);
            Finger(rest, hand, Index + 3, f.Middle, f.Spread.Y * -s, into);
            Finger(rest, hand, Index + 6, f.Ring, f.Spread.Z * -s, into);
            Finger(rest, hand, Index + 9, f.Little, f.Spread.W * -s, into);

            Vector3 axis = Vector3.Normalize(rest[Thumb + 1] - rest[Thumb]);
            Vector3 nail = new Vector3(-0.45f * s, 0.9f, 0.05f);
            nail = Vector3.Normalize(nail - axis * Vector3.Dot(nail, axis));
            Vector3 hinge = Vector3.Cross(nail, axis); // bending about this brings the tip towards the pad
            Quaternion q = Rigid.Axis(Vector3.UnitZ, f.Thumb.X * s) * Rigid.Axis(Vector3.UnitY, f.Thumb.Y * s) * Rigid.Axis(axis, f.Thumb.Z * s);
            Rigid at = hand * new Rigid(rest[Thumb] - rest[Hand], q);
            into[Thumb] = at;
            for (int j = 1; j < 3; j++)
            {
                at *= new Rigid(rest[Thumb + j] - rest[Thumb + j - 1], Rigid.Axis(hinge, f.Thumb.W));
                into[Thumb + j] = at;
            }
        }

        static void Finger(Vector3[] rest, in Rigid hand, int first, Vector3 bend, float spread, Rigid[] into)
        {
            Rigid at = hand * new Rigid(rest[first] - rest[Hand], Rigid.Axis(Vector3.UnitY, spread) * Rigid.Axis(Vector3.UnitX, bend.X));
            into[first] = at;
            at *= new Rigid(rest[first + 1] - rest[first], Rigid.Axis(Vector3.UnitX, bend.Y));
            into[first + 1] = at;
            at *= new Rigid(rest[first + 2] - rest[first + 1], Rigid.Axis(Vector3.UnitX, bend.Z));
            into[first + 2] = at;
        }
    }
}
