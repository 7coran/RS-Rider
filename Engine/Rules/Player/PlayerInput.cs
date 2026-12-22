using System;
using System.Numerics;

namespace Sapien.Net
{
    /// <summary>A press that must reach exactly one tick: counted, so two within one tick are not lost.</summary>
    public struct InputEvent
    {
        public uint Count;
        public readonly bool IsSet => Count > 0;
        public void Set() => Count++;
    }

    /// <summary>
    /// One tick of player input, gathered on the owning client in
    /// <c>PlayerMotor.PredictionGatherInput</c> and replayed by Netcode on the server and during
    /// client rollback. Netcode sends the last few ticks redundantly, so a lost packet never drops
    /// an input; <see cref="InputEvent"/> fields count presses so a one-frame key press reaches
    /// exactly one tick (hotbar presses: see <see cref="HotbarPressed"/>).
    ///
    /// Wire format: Netcode writes the newest command raw and the redundant ones as deltas, and it
    /// sends floats as 32 raw bits whenever they change. So the analog values are stored as small
    /// integers (stick 1/127, yaw 1/182 degree, pitch 1/100 degree, aim origin 1 mm, fraction
    /// 1/65535) behind float properties: deltas of a few units pack into a few bits. That halves
    /// the upstream (measured 9-11 KB/s with floats, budget 8). The client predicts from the same
    /// stored integers the server receives, so the quantization never causes a misprediction.
    ///
    /// Nothing here is trusted: <see cref="Sanitize"/> runs on the server and on the predicting
    /// client (same code path, so prediction matches) before any gameplay reads the input.
    /// </summary>
    public struct PlayerInput
    {
        const float MoveScale = 127f;
        const float YawScale = 65536f / 360f;
        const float PitchScale = 100f;
        const float AimScale = 1000f;
        const float AimLimit = 1_000_000f;

        // ---------------- wire fields (use the properties) ----------------
        public sbyte MoveX, MoveY;
        public ushort YawPacked;
        public short PitchPacked;
        public int AimXMm, AimYMm, AimZMm;
        public ushort InterpolationFractionPacked;

        /// <summary>Held buttons, see <see cref="Buttons"/>.</summary>
        public uint Held;

        /// <summary>Held hotbar keys: bit i = slot i (up to <see cref="Buttons.HotbarSlots"/>).</summary>
        public uint Hotbar;

        /// <summary>
        /// Loadout change request, one field per tick (0 = none, else index + 1; see
        /// <c>Sapien.Abilities.LoadoutEdits</c>). The client keeps sending the fields where its wanted
        /// loadout differs from the replicated one until the server has applied them, so a lost
        /// packet only delays a change. The server validates every request.
        /// </summary>
        public byte EditIndex;
        public uint EditValue;

        /// <summary>The locked enemy's <c>HitboxRig.TargetId</c>, 0 = no lock. Only a wish: the server checks reach,
        /// sight and friend or foe each time a skill uses it.</summary>
        public ushort Target;

        public InputEvent Jump;
        public InputEvent Dash;
        public InputEvent Fire;
        /// <summary>E pressed on a world object (lantern post, glowcap, lift, gate) or to release when dead.
        /// NPC dialogue is client-side UI; its choices arrive as <see cref="QuestOp"/>.</summary>
        public InputEvent Interact;
        /// <summary>A dialogue choice: <see cref="QuestOps"/> code and quest id, valid on the tick <see cref="QuestOpEvent"/> is set.
        /// The server checks the NPC is in reach before acting on it.</summary>
        public InputEvent QuestOpEvent;
        public byte QuestOp;
        public byte QuestId;
        // Hotbar presses are not InputEvents: each one costs a raw 32-bit counter in every input
        // packet (8 slots = 32 bytes, a quarter of the packet). A press is the tick its held bit
        // turns on (see HotbarPressed); the gatherer latches presses until a tick captures them,
        // so even a tap shorter than a tick is seen.

        /// <summary>The interpolation tick the client rendered remote entities at when it gathered
        /// this input (<c>NetworkTime.InterpolationTick</c>), used by lag compensation. 0 = none.</summary>
        public uint InterpolationTick;

        // ---------------- values (decoded from the wire fields; setters quantize) ----------------

        /// <summary>Move stick / WASD, x = strafe, y = forward, each in [-1, 1] at 1/127 resolution.</summary>
        public Vector2 Move => new Vector2(MoveX, MoveY) * (1f / MoveScale);

        public void SetMove(Vector2 value)
        {
            Vector2 v = float.IsFinite(value.X) && float.IsFinite(value.Y) ? Vector2.Clamp(value, -Vector2.One, Vector2.One) : Vector2.Zero;
            MoveX = (sbyte)MathF.Round(v.X * MoveScale);
            MoveY = (sbyte)MathF.Round(v.Y * MoveScale);
        }

        /// <summary>Camera yaw in degrees [0, 360) at capture time.</summary>
        public float Yaw => YawPacked * (1f / YawScale);

        public void SetYaw(float value)
        {
            float v = float.IsFinite(value) ? value : 0f;
            v -= 360f * MathF.Floor(v / 360f);
            YawPacked = (ushort)((uint)MathF.Round(v * YawScale) & 0xFFFF);
        }

        /// <summary>Camera pitch in degrees, positive looks down (camera convention).</summary>
        public float Pitch => PitchPacked * (1f / PitchScale);

        public void SetPitch(float value) =>
            PitchPacked = (short)MathF.Round(Maths.Clamp(float.IsFinite(value) ? value : 0f, -300f, 300f) * PitchScale);

        /// <summary>World position of the camera the shot is aimed from (third person: the ray
        /// starts at the camera, not the muzzle), 1 mm resolution. Checked against the player's
        /// head by the weapon code.</summary>
        public Vector3 AimOrigin => new Vector3(AimXMm, AimYMm, AimZMm) * (1f / AimScale);

        public void SetAimOrigin(Vector3 value)
        {
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z)) value = Vector3.Zero;
            static int Mm(float v) => (int)MathF.Round(Maths.Clamp(v, -AimLimit, AimLimit) * AimScale);
            (AimXMm, AimYMm, AimZMm) = (Mm(value.X), Mm(value.Y), Mm(value.Z));
        }

        /// <summary><c>NetworkTime.InterpolationTickFraction</c> for <see cref="InterpolationTick"/>, in [0, 1].</summary>
        public float InterpolationFraction => InterpolationFractionPacked * (1f / ushort.MaxValue);

        public void SetInterpolationFraction(float value) =>
            InterpolationFractionPacked = (ushort)MathF.Round(Maths.Clamp01(float.IsFinite(value) ? value : 1f) * ushort.MaxValue);

        public bool IsHeld(uint button) => (Held & button) != 0;

        public bool HotbarHeld(int slot) => slot >= 0 && slot < Buttons.HotbarSlots && (Hotbar & (1u << slot)) != 0;

        /// <summary>
        /// Hotbar slot 0..23 was pressed on this tick: held now, not held on
        /// <paramref name="previousTick"/> (the input of the tick before, e.g.
        /// <c>PlayerMotor.PreviousInput</c>). True on exactly one tick per press.
        /// </summary>
        public bool HotbarPressed(int slot, in PlayerInput previousTick) => HotbarHeld(slot) && !previousTick.HotbarHeld(slot);

        /// <summary>Clamp every value to its legal range. Deterministic integer work on the wire
        /// fields, so the predicting client and the server sanitize identically. (Every value the
        /// wire fields can hold decodes to a finite number.)</summary>
        public void Sanitize(float minPitch, float maxPitch)
        {
            // Stick: limit to the unit circle (the corners of the square are reachable on the wire).
            int x = MoveX, y = MoveY, max = (int)MoveScale;
            int lenSq = x * x + y * y;
            if (lenSq > max * max)
            {
                float k = max / MathF.Sqrt(lenSq);
                MoveX = (sbyte)(int)(x * k); // truncates toward zero: never longer than 1
                MoveY = (sbyte)(int)(y * k);
            }
            short lo = (short)MathF.Ceiling(minPitch * PitchScale), hi = (short)MathF.Floor(maxPitch * PitchScale);
            if (PitchPacked < lo) PitchPacked = lo;
            else if (PitchPacked > hi) PitchPacked = hi;
        }
    }

    /// <summary>Bits of <see cref="PlayerInput.Held"/>.</summary>
    public static class Buttons
    {
        public const uint Sprint = 1u << 0;
        public const uint Aim = 1u << 1;
        public const uint Fire = 1u << 2;
        public const uint Jump = 1u << 3;
        /// <summary>The player's autohop toggle (client preference, sent every tick so the server simulates the same).</summary>
        public const uint AutoHop = 1u << 4;
        /// <summary>Swap weapon sets (instant).</summary>
        public const uint Swap = 1u << 5;
        /// <summary>Hotbar keys carried in <see cref="PlayerInput.Hotbar"/> (matches AbilityLoadout.SlotCount).</summary>
        public const int HotbarSlots = 24;
        /// <summary>Interact (E) held: lantern posts need it held for a moment.</summary>
        public const uint Interact = 1u << 6;
        /// <summary>The player is in the shooter style (first person): the lock moves nothing, the body faces the view.</summary>
        public const uint Shooter = 1u << 7;
        /// <summary>Reload the held gun.</summary>
        public const uint Reload = 1u << 8;
    }

    /// <summary>Codes for <see cref="PlayerInput.QuestOp"/>.</summary>
    public static class QuestOps
    {
        public const byte None = 0;
        public const byte Accept = 1;
        public const byte TurnIn = 2;
        public const byte Abandon = 3;
    }
}
