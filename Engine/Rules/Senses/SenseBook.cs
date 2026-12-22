using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Combat;

namespace Sapien.Senses
{
    /// <summary>How the last tracking skill went.</summary>
    public enum SenseResult : byte { None, Working, NothingThere, NoTarget }

    /// <summary>
    /// Everything one player has learned through their senses and their party's: marks, what they are told about being sensed, and what of
    /// their own runs. Plain numbers, sent to that player alone and already as rough as the skill that found it allows.
    /// </summary>
    public struct SenseSlots : ISenseSlots
    {
        public const int Size = 24;
        [InlineArray(Size * 2)] struct Words { ulong _first; }
        Words _words;
        public int WarnUntil, SkillTick, SkillUntil, VeilUntil;
        /// <summary>What was used last (a skill id).</summary>
        public ushort Skill;
        public SenseResult Result;
        public SenseWarning Warning;
        /// <summary>The last pin request the server ran.</summary>
        public uint PinAck;
        uint _spare;

        public readonly int Capacity => Size;
        public readonly SenseMark Get(int i) => SenseMark.Unpack(_words[i * 2], _words[i * 2 + 1]);
        public void Set(int i, in SenseMark mark)
        {
            mark.Pack(out ulong a, out ulong b);
            (_words[i * 2], _words[i * 2 + 1]) = (a, b);
        }

        public static bool Same(in SenseSlots a, in SenseSlots b) =>
            MemoryMarshal.AsBytes(new ReadOnlySpan<SenseSlots>(in a)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<SenseSlots>(in b)));
    }

    /// <summary>A player's senses on the server.</summary>
    public sealed class SenseBook
    {
        /// <summary>As told to the player; <see cref="Version"/> goes up whenever it changed.</summary>
        public SenseSlots Mine;
        public int Version;

        internal SenseSlots Board;
        internal readonly ScentTrail Trail = new();
        internal int HarkUntil, HoundUntil, DowseUntil;
        internal Body Hounded;
        internal float Speed, Walked;
        internal Vector3 WasAt;

        public bool Veiled(int tick) => tick < Board.VeilUntil;
        internal void Warn(SenseWarning what, int tick) => (Board.Warning, Board.WarnUntil) = (what, tick + SenseRules.Ticks(SenseRules.WarnSeconds));
    }
}
