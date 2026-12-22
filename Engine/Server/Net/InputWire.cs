using System.Numerics;
using Sapien.Net;

namespace Sapien.Online;

/// <summary>One tick of input on the wire, as a difference from the tick after it (or from nothing).</summary>
public static class InputWire
{
    public static void Write(ref BitWriter w, in PlayerInput i, in PlayerInput b, int tick, Mm eye)
    {
        bool move = i.MoveX != b.MoveX || i.MoveY != b.MoveY;
        w.B(move); if (move) { w.U((byte)i.MoveX, 8); w.U((byte)i.MoveY, 8); }
        w.Diff((short)(i.YawPacked - b.YawPacked)); w.Diff(i.PitchPacked - b.PitchPacked);
        w.Diff(i.AimXMm - eye.X); w.Diff(i.AimYMm - eye.Y); w.Diff(i.AimZMm - eye.Z);
        w.B(i.Held != b.Held); if (i.Held != b.Held) w.U(i.Held, 16);
        w.B(i.Hotbar != b.Hotbar); if (i.Hotbar != b.Hotbar) w.U(i.Hotbar, 24);
        w.B(i.Jump.IsSet); w.B(i.Dash.IsSet); w.B(i.Fire.IsSet); w.B(i.Interact.IsSet);
        w.B(i.QuestOpEvent.IsSet); if (i.QuestOpEvent.IsSet) { w.U(i.QuestOp, 8); w.U(i.QuestId, 8); }
        w.B(i.Target != b.Target); if (i.Target != b.Target) w.U(i.Target, 16); w.B(i.EditIndex != 0); if (i.EditIndex != 0) { w.U(i.EditIndex, 8); w.U(i.EditValue, 32); }
        w.U((uint)Math.Clamp(tick - (int)i.InterpolationTick, 0, 63), 6); w.U((uint)(i.InterpolationFractionPacked >> 8), 8);
    }

    public static PlayerInput Read(ref BitReader r, in PlayerInput b, int tick, ref Mm eye)
    {
        var i = b; i.Jump = i.Dash = i.Fire = i.Interact = default; i.EditIndex = 0; i.EditValue = 0;
        if (r.B()) { i.MoveX = (sbyte)r.U(8); i.MoveY = (sbyte)r.U(8); }
        i.YawPacked = (ushort)(b.YawPacked + r.Diff()); i.PitchPacked = (short)(b.PitchPacked + r.Diff());
        eye.X += r.Diff(); eye.Y += r.Diff(); eye.Z += r.Diff();
        (i.AimXMm, i.AimYMm, i.AimZMm) = (eye.X, eye.Y, eye.Z);
        if (r.B()) i.Held = r.U(16);
        if (r.B()) i.Hotbar = r.U(24);
        if (r.B()) i.Jump.Set(); if (r.B()) i.Dash.Set(); if (r.B()) i.Fire.Set(); if (r.B()) i.Interact.Set();
        (i.QuestOpEvent, i.QuestOp, i.QuestId) = (default, 0, 0); if (r.B()) { i.QuestOpEvent.Set(); i.QuestOp = (byte)r.U(8); i.QuestId = (byte)r.U(8); }
        if (r.B()) i.Target = (ushort)r.U(16); if (r.B()) { i.EditIndex = (byte)r.U(8); i.EditValue = r.U(32); }
        i.InterpolationTick = (uint)(tick - (int)r.U(6)); i.InterpolationFractionPacked = (ushort)(r.U(8) * 257);
        return i;
    }
}

/// <summary>Where the camera stands, from the feet, in millimetres: on the wire it hardly changes from tick to tick.</summary>
public struct Mm { public int X, Y, Z; }
public static class InputEye
{
    public static Mm EyeMm(this in PlayerInput i) => new Mm { X = i.AimXMm, Y = i.AimYMm, Z = i.AimZMm };
    public static void FromFeet(this ref PlayerInput i, Vector3 feet) { i.AimXMm -= (int)MathF.Round(feet.X * 1000f); i.AimYMm -= (int)MathF.Round(feet.Y * 1000f); i.AimZMm -= (int)MathF.Round(feet.Z * 1000f); }
}
