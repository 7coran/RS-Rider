using System;
using System.Numerics;


namespace NetLab
{
    /// <summary>
    /// How somebody far away is drawn when the news about them is late: as a body that runs or flies after the place it should
    /// be at, never as a picture that slides there. It speeds up, turns and brakes like a player, does not pass through walls,
    /// and fades out and in again when no believable run would catch up (a respawn, a long teleport, the wrong side of a wall).
    /// </summary>
    struct FarBody
    {
        /// <summary>Ticks a fade takes, one way.</summary>
        public const int FadeTicks = 12;
        public static float AirPull = 120f, GroundPull = 60f; const float Dt = 1f / 60f, Chest = 0.9f, Skin = 0.35f;
        public Vector3 Pos, Vel; Vector3 _aim; public bool On; bool _leaving; int _fade, _stuck; public int Fades;
        /// <summary>0 = not to be seen, 1 = all there.</summary>
        public readonly float Visible => _fade / (float)FadeTicks;

        /// <summary>Start where it was last drawn, moving as it moved.</summary>
        public void Begin(Vector3 at, Vector3 vel, bool seen) { Pos = at; Vel = vel; _aim = at; On = true; _leaving = false; _fade = seen ? FadeTicks : 0; _stuck = 0; }

        /// <summary>One tick after the place it should be at. Returns true once it has caught up.</summary>
        public bool Step(Vector3 aim, bool flies, bool grounded)
        {
            Vector3 pace = (aim - _aim) / Dt; if (pace.LengthSquared() > 85f * 85f) pace = Vel; _aim = aim;
            if (_leaving)
            {
                if (--_fade > 0) { Move(Vel, flies); return false; }
                Pos = aim; Vel = pace; _leaving = false; _stuck = 0; Fades++; return false;
            }
            if (_fade < FadeTicks) _fade++;
            if (_fade == FadeTicks && (aim - Pos).LengthSquared() < 0.0025f && pace.LengthSquared() < 0.01f && Vel.LengthSquared() < 0.05f) { Vel = default; return true; } // standing still where it should
            Vector3 gap = aim - Pos; float rise = gap.Y; if (!flies) { gap.Y = 0f; pace.Y = 0f; }
            float behind = gap.Length(), run = pace.Length(), most = flies ? Math.Clamp(run * 1.25f, 35f, 75f) : Math.Clamp(run * 1.25f, 9.5f, 26f), pull = flies ? AirPull : GroundPull;
            if (behind > (flies ? 45f : 14f) || _stuck > 40 || !flies && Math.Abs(rise) > 7f) { _leaving = true; return false; }
            // As fast as it can still brake from, on top of what the other one is doing
            float close = Math.Min(behind * 4f, MathF.Sqrt(pull * behind)); Vector3 want = pace + (behind > 1e-4f ? gap / behind * close : default); float w = want.Length(); if (w > most) want *= most / w;
            Vector3 have = Vel; if (!flies) have.Y = 0f; Vector3 d = want - have; float l = d.Length(); have = l > pull * Dt ? have + d / l * (pull * Dt) : want;
            if (flies) { Vel = have; }
            else
            {
                // Feet: on the floor it stands on, or on the way up or down to where the news says
                float floor = Solid.Hit(Pos + Vector3.UnitY * 1.1f, -Vector3.UnitY, out var f, 6f) ? f.Point.Y : Pos.Y - 5f, to = grounded && Math.Abs(aim.Y - floor) < 0.7f ? floor : Math.Max(floor, aim.Y), up = to - Pos.Y;
                float vy = Math.Abs(up) < 0.45f && grounded ? up * 20f : Math.Clamp(up * 8f, Math.Clamp(Vel.Y - 22f * Dt, -22f, 7f), 7.5f); have.Y = vy; Vel = have;
            }
            Vector3 was = Pos; Move(Vel, flies); float went = Vector3.Dot(Pos - was, gap) / Math.Max(behind, 1e-3f);
            _stuck = behind > 1f && went < 0.02f && run < 3f || behind > 4f && went < 0.02f ? _stuck + 1 : Math.Max(0, _stuck - 2);
            return behind < 0.12f && Math.Abs(rise) < 0.2f && _fade == FadeTicks;
        }

        void Move(Vector3 v, bool flies)
        {
            for (int again = 0; again < 2; again++)
            {
                Vector3 flat = v; if (!flies) flat.Y = 0f; float l = flat.Length(); if (l < 0.05f) break;
                if (!Solid.Hit(Pos + Vector3.UnitY * Chest, flat / l, out var hit, l * Dt + Skin)) break;
                float into = Vector3.Dot(v, hit.Normal); if (into >= 0f) break; if (again == 1) { v = new Vector3(0f, flies ? 0f : v.Y, 0f); break; }
                v -= hit.Normal * into;
            }
            Pos += v * Dt; Vel = v;
        }
    }
}
