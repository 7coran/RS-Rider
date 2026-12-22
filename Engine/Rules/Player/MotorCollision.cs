using System;
using System.Numerics;

namespace Sapien.Player
{
    /// <summary>
    /// Source-engine style hull movement for a kinematic capsule against static world geometry:
    /// a port of <c>TryPlayerMove</c> (PM_FlyMove), <c>StepMove</c>, <c>StayOnGround</c> and
    /// <c>ClipVelocity</c> on top of <see cref="ISolids.Cast"/>.
    ///
    /// Pure functions of (position, velocity, settings, world), no allocations and no Rigidbody, so
    /// the server and a predicting client produce the same result, and Netcode can replay a tick.
    /// The capsule's bottom touches <c>position</c> (the feet); the hull keeps
    /// <see cref="MotorSettings.skinWidth"/> away from surfaces so casts never start inside them.
    /// </summary>
    public static class MotorCollision
    {
        const int MaxBumps = 4;
        const int MaxPlanes = 5;
        const int MaxOverlaps = 16;
        const float StopEpsilon = 1e-4f;

        /// <summary>Flags from a move.</summary>
        [Flags]
        public enum Blocked
        {
            None = 0,
            Floor = 1,
            Wall = 2,
            Ceiling = 4,
        }

        // ------------------------------------------------------------------
        // Primitives
        // ------------------------------------------------------------------

        static void Ends(in Vector3 position, in MotorSettings s, out Vector3 bottom, out Vector3 top)
        {
            bottom = position + new Vector3(0f, s.radius, 0f);
            top = position + new Vector3(0f, MathF.Max(s.radius, s.height - s.radius), 0f);
        }

        /// <summary>
        /// Sweep the hull from <paramref name="position"/> along <paramref name="direction"/> (unit) for
        /// <paramref name="distance"/>. Returns the distance it can travel keeping the skin gap, and
        /// the hit (if any).
        /// </summary>
        public static bool Cast(in Vector3 position, in Vector3 direction, float distance, in MotorSettings s, ISolids world,
            out float allowed, out Touch hit)
        {
            Ends(position, s, out var bottom, out var top);
            if (world.Cast(bottom, top, s.radius, direction, distance + s.skinWidth, out hit))
            {
                allowed = MathF.Max(0f, hit.Far - s.skinWidth);
                return true;
            }
            allowed = distance;
            return false;
        }

        /// <summary>
        /// Source <c>ClipVelocity</c>: remove the part of <paramref name="velocity"/> going into the
        /// plane (overbounce 1 = slide), then make sure nothing still points into it.
        /// </summary>
        public static Vector3 ClipVelocity(in Vector3 velocity, in Vector3 normal, float overbounce = 1f)
        {
            float backoff = Vector3.Dot(velocity, normal) * overbounce;
            Vector3 clipped = velocity - normal * backoff;
            float adjust = Vector3.Dot(clipped, normal);
            if (adjust < 0f) clipped -= normal * adjust;
            return clipped;
        }

        // ------------------------------------------------------------------
        // TryPlayerMove (PM_FlyMove)
        // ------------------------------------------------------------------

        /// <summary>
        /// Move for <paramref name="dt"/> seconds, sliding along up to <see cref="MaxBumps"/> surfaces.
        /// Velocity is clipped against every plane hit (wall slide, ceiling bonk, landing).
        /// When two planes form a crease the velocity follows the crease; three or more stop it.
        /// </summary>
        public static Blocked TryPlayerMove(ref Vector3 position, ref Vector3 velocity, float dt, in MotorSettings s, ISolids world)
        {
            Span<Vector3> planes = stackalloc Vector3[MaxPlanes];
            int numPlanes = 0;
            Vector3 primal = velocity;
            Vector3 original = velocity;
            float timeLeft = dt;
            float minWalk = s.MinWalkNormalY;
            Blocked blocked = Blocked.None;
            MotorSettings hull = s;

            for (int bump = 0; bump < MaxBumps; bump++)
            {
                float speed = velocity.Length();
                if (speed < StopEpsilon) break;

                Vector3 dir = velocity / speed;
                float want = speed * timeLeft;
                if (!Cast(position, dir, want, hull, world, out float allowed, out Touch hit))
                {
                    position += dir * want;
                    break;
                }

                if (allowed > 0f)
                {
                    position += dir * allowed;
                    numPlanes = 0;
                    original = velocity;
                }

                float fraction = want > 0f ? allowed / want : 0f;
                timeLeft -= timeLeft * fraction;

                Vector3 n = hit.Normal;
                if (n.Y >= minWalk) blocked |= Blocked.Floor;
                else if (n.Y <= -0.7f) blocked |= Blocked.Ceiling;
                else blocked |= Blocked.Wall;

                // The same surface again without having moved: a glancing hit has used up the skin gap, and every
                // cast along the wall now starts touching it. Without this the body hangs on a plain wall.
                if (allowed <= 0f && Touches(planes, numPlanes, n))
                {
                    float off = s.skinWidth * 0.5f;
                    if (Cast(position, n, off, s, world, out float room, out var other) && Vector3.Dot(other.Normal, n) < 0f)
                    {
                        // a gap just as wide as the body: go on a hair slimmer instead
                        if (room < off * 0.5f) hull.radius = s.radius - off;
                        off = room;
                    }
                    position += n * off;
                    continue;
                }

                if (numPlanes >= MaxPlanes)
                {
                    velocity = Vector3.Zero;
                    break;
                }
                planes[numPlanes++] = n;

                // Find a velocity that slides along every plane touched so far.
                int i;
                for (i = 0; i < numPlanes; i++)
                {
                    velocity = ClipVelocity(original, planes[i]);
                    int j;
                    for (j = 0; j < numPlanes; j++)
                        if (j != i && Vector3.Dot(velocity, planes[j]) < 0f) break;
                    if (j == numPlanes) break; // slides along all planes
                }

                if (i == numPlanes)
                {
                    // In a crease between two planes: follow it. Three or more: stop.
                    if (numPlanes != 2)
                    {
                        velocity = Vector3.Zero;
                        break;
                    }
                    Vector3 crease = Vector3.Cross(planes[0], planes[1]);
                    float len = crease.Length();
                    if (len < 1e-5f)
                    {
                        velocity = Vector3.Zero;
                        break;
                    }
                    crease /= len;
                    velocity = crease * Vector3.Dot(crease, velocity);
                }

                // Never bounce back against where we started (prevents jitter in tight corners).
                if (Vector3.Dot(velocity, primal) <= 0f)
                {
                    velocity = Vector3.Zero;
                    break;
                }
            }
            return blocked;
        }

        static bool Touches(in Span<Vector3> planes, int count, in Vector3 normal)
        {
            for (int i = 0; i < count; i++)
                if (Vector3.Dot(planes[i], normal) > 0.999f) return true;
            return false;
        }

        // ------------------------------------------------------------------
        // Ground movement: WalkMove + StepMove + StayOnGround
        // ------------------------------------------------------------------

        /// <summary>
        /// Source <c>WalkMove</c> for a grounded player: try the straight move, otherwise
        /// <see cref="StepMove"/> (slide as is, or step up by <see cref="MotorSettings.stepHeight"/>,
        /// slide, step down; keep whichever got further). Then <see cref="StayOnGround"/>.
        /// <paramref name="velocity"/> is planar on entry; its y on exit is the step's vertical speed
        /// (ignored by callers that keep grounded vertical speed at 0).
        /// </summary>
        public static Blocked WalkMove(ref Vector3 position, ref Vector3 velocity, float dt, in MotorSettings s, ISolids world)
        {
            velocity.Y = 0f;
            Blocked blocked = Blocked.None;
            float speed = velocity.Length();
            if (speed > StopEpsilon)
            {
                Vector3 dir = velocity / speed;
                float want = speed * dt;
                if (!Cast(position, dir, want, s, world, out _, out _))
                    position += dir * want;
                else
                    blocked = StepMove(ref position, ref velocity, dt, s, world);
            }
            StayOnGround(ref position, s, world);
            return blocked;
        }

        /// <summary>Source <c>StepMove</c>.</summary>
        public static Blocked StepMove(ref Vector3 position, ref Vector3 velocity, float dt, in MotorSettings s, ISolids world)
        {
            Vector3 startPos = position;
            Vector3 startVel = velocity;

            // 1) slide as is
            Blocked downBlocked = TryPlayerMove(ref position, ref velocity, dt, s, world);
            Vector3 downPos = position;
            Vector3 downVel = velocity;

            // 2) step up, slide, step down
            position = startPos;
            velocity = startVel;
            Cast(position, Vector3.UnitY, s.stepHeight, s, world, out float up, out _);
            position += Vector3.UnitY * up;
            Blocked upBlocked = TryPlayerMove(ref position, ref velocity, dt, s, world);
            bool landed = Cast(position, -Vector3.UnitY, up, s, world, out float down, out Touch downHit);
            position -= Vector3.UnitY * down;

            // Stepped onto nothing walkable, or onto an edge higher than a step (a capsule's round
            // bottom can rest on a corner above its feet): use the plain slide.
            if (!landed || downHit.Point.Y - startPos.Y > s.stepHeight || !IsWalkable(position, downHit, s, world, out _))
            {
                position = downPos;
                velocity = downVel;
                return downBlocked;
            }

            float downDist = Sq(downPos.X - startPos.X) + Sq(downPos.Z - startPos.Z);
            float upDist = Sq(position.X - startPos.X) + Sq(position.Z - startPos.Z);
            if (downDist > upDist)
            {
                position = downPos;
                velocity = downVel;
                return downBlocked;
            }
            velocity.Y = downVel.Y;
            return upBlocked;
        }

        /// <summary>
        /// Source <c>StayOnGround</c>: pull a grounded player down onto walkable ground within
        /// <see cref="MotorSettings.groundSnapDistance"/>, so walking down slopes and stairs never
        /// launches you into the air.
        /// </summary>
        public static bool StayOnGround(ref Vector3 position, in MotorSettings s, ISolids world)
        {
            // Start a little higher (if there is head room) so a hull resting exactly on the skin
            // still finds the ground.
            const float lift = 0.05f;
            Cast(position, Vector3.UnitY, lift, s, world, out float up, out _);
            Vector3 start = position + Vector3.UnitY * up;
            float dist = up + s.groundSnapDistance;
            if (!Cast(start, -Vector3.UnitY, dist, s, world, out float allowed, out Touch hit)) return false;
            if (!IsWalkable(start - Vector3.UnitY * allowed, hit, s, world, out _))
            {
                // Pushed against a steep slope the round hull rides up its foot, while the floor is just below: slide back down it.
                const float above = 0.05f;
                if (!world.Ray(position + Vector3.UnitY * above, -Vector3.UnitY, dist + above, out Touch floor) || floor.Normal.Y < s.MinWalkNormalY) return false;
                float fall = position.Y - floor.Point.Y - s.skinWidth;
                if (fall <= s.skinWidth) return false;
                Vector3 down = -Vector3.UnitY * fall;
                TryPlayerMove(ref position, ref down, 1f, s, world);
                return true;
            }
            position = start - Vector3.UnitY * allowed;
            return true;
        }

        /// <summary>
        /// Ground check (Source <c>CategorizePosition</c>): is there walkable ground within
        /// <paramref name="distance"/> below the feet?
        /// </summary>
        public static bool ProbeGround(in Vector3 position, float distance, in MotorSettings s, ISolids world, out Vector3 normal)
        {
            if (Cast(position, -Vector3.UnitY, distance, s, world, out float allowed, out Touch hit)
                && IsWalkable(position - Vector3.UnitY * allowed, hit, s, world, out normal))
                return true;
            // At the foot of a steep slope the hull touches the slope first, while the feet stand on level ground.
            const float above = 0.05f;
            if (world.Ray(position + Vector3.UnitY * above, -Vector3.UnitY, above + s.skinWidth + distance, out Touch under) && under.Normal.Y >= s.MinWalkNormalY)
            {
                normal = under.Normal;
                return true;
            }
            normal = Vector3.UnitY;
            return s.valleyFooting && Cast(position, -Vector3.UnitY, distance, s, world, out _, out _) && Wedged(position, distance, s, world);
        }

        /// <summary>
        /// Is the hull held up by slopes that are each too steep to stand on, as in the valley between two roofs? It can
        /// neither slide on nor fall, so it has to count as standing, or the player could never walk or jump again.
        /// Found by letting it slide: in a valley shallower than about 30 degrees it hardly sinks.
        /// </summary>
        static bool Wedged(Vector3 position, float distance, in MotorSettings s, ISolids world)
        {
            Vector3 down = -Vector3.UnitY * distance;
            // twice: the first slide may only close the gap to the second slope
            TryPlayerMove(ref position, ref down, 1f, s, world);
            float from = position.Y;
            down = -Vector3.UnitY * distance;
            TryPlayerMove(ref position, ref down, 1f, s, world);
            return from - position.Y < distance * 0.25f;
        }

        /// <summary>
        /// Can the hull stand on what a downward cast hit? A capsule resting on the edge of a ledge
        /// touches it with its rounded bottom, so the contact normal leans outward even though the
        /// face is flat (a box hull, as in Source, never sees this). Without this check a slow walk
        /// could not climb a step: the step-up lands only a few cm past the edge, where the contact
        /// normal is steeper than <see cref="MotorSettings.slopeLimit"/>. When the contact normal is
        /// too steep, look straight down just past the contact point, on the far side from the
        /// capsule's axis, and judge the face itself. <paramref name="surfaceNormal"/> is the normal judged.
        /// </summary>
        static bool IsWalkable(in Vector3 hullPosition, in Touch hit, in MotorSettings s, ISolids world, out Vector3 surfaceNormal)
        {
            float minWalk = s.MinWalkNormalY;
            surfaceNormal = hit.Normal;
            if (hit.Normal.Y >= minWalk) return true;
            if (hit.Normal.Y <= 0f) return false;
            Vector3 outward = hit.Point - hullPosition;
            outward.Y = 0f;
            float len = outward.Length();
            if (len < 1e-4f) return false;
            const float inset = 0.01f, above = 0.05f;
            Vector3 origin = hit.Point + outward * (inset / len) + Vector3.UnitY * above;
            if (!world.Ray(origin, -Vector3.UnitY, above * 2f, out Touch face))
                return false;
            surfaceNormal = face.Normal;
            return face.Normal.Y >= minWalk;
        }

        // ------------------------------------------------------------------
        // Depenetration
        // ------------------------------------------------------------------

        /// <summary>
        /// Push the hull out of any geometry it overlaps (spawned inside a prop, a door closed on
        /// it, a correction placed it in a wall). Returns true if moved.
        /// </summary>
        public static bool Depenetrate(ref Vector3 position, in MotorSettings s, ISolids world)
        {
            Span<Push> pushes = stackalloc Push[MaxOverlaps];
            bool moved = false;
            for (int iteration = 0; iteration < 3; iteration++)
            {
                Ends(position, s, out var bottom, out var top);
                int count = world.Overlap(bottom, top, s.radius, pushes);
                if (count == 0) break;
                Vector3 push = Vector3.Zero;
                for (int i = 0; i < count; i++)
                    if (pushes[i].Depth > 0f) push += pushes[i].Way * (pushes[i].Depth + s.skinWidth * 0.5f);
                if (push.LengthSquared() < 1e-10f) break;
                position += push;
                moved = true;
            }
            if (moved && s.freesWedged && Inside(position, s, world)) moved |= Free(ref position, s, world);
            return moved;
        }

        const float Caught = 0.1f;

        static bool Inside(in Vector3 position, in MotorSettings s, ISolids world)
        {
            Span<Push> pushes = stackalloc Push[MaxOverlaps];
            Ends(position, s, out var bottom, out var top);
            int count = world.Overlap(bottom, top, s.radius, pushes);
            for (int i = 0; i < count; i++) if (pushes[i].Depth > Caught) return true;
            return false;
        }

        /// <summary>
        /// Between a beam and the vault each pushes the hull into the other for ever. Looks round for the nearest place with
        /// room, lower ones first, that some part of the body can see: nobody comes out on the far side of a wall.
        /// </summary>
        static bool Free(ref Vector3 position, in MotorSettings s, ISolids world)
        {
            for (int ring = 1; ring <= 6; ring++)
                for (int level = 0; level < 4; level++)
                    for (int turn = 0; turn < 8; turn++)
                    {
                        var (sin, cos) = MathF.SinCos(turn * (MathF.PI / 4f));
                        float far = ring * s.radius * 0.8f;
                        var at = position + new Vector3(sin * far, level * -0.4f, cos * far);
                        if (Inside(at, s, world) || !Sees(position, at, s, world)) continue;
                        position = at;
                        return true;
                    }
            return false;
        }

        static bool Sees(in Vector3 from, in Vector3 to, in MotorSettings s, ISolids world)
        {
            var way = to - from;
            float far = way.Length();
            way /= far;
            for (int part = 0; part < 4; part++)
            {
                var up = Vector3.UnitY * (s.height * (0.08f + 0.28f * part));
                // both ways: a line that starts inside something does not meet it
                if (!world.Ray(from + up, way, far, out _) && !world.Ray(to + up, -way, far, out _)) return true;
            }
            return false;
        }

        static float Sq(float v) => v * v;
    }
}
