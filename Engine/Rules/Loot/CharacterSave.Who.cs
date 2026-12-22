using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Sapien.Abilities;
using Sapien.Player;
using Sapien.Quests;

namespace Sapien.Loot
{
    // Who the character is, where it stands, the city's quests, and whether it was on a run when this was written.
    public sealed partial class CharacterSave
    {
        public const int MostName = 24;

        public string Name = "";
        public SkillClass Class;
        public Figure Figure;

        /// <summary>The level it stands in ("" = nowhere yet), feet, facing, and health in thousandths of the most (0 = died).</summary>
        public string Level = "";
        public Vector3 At;
        public float Yaw;
        public int Health = 1000;

        /// <summary>Written while the character was on a run (whoever leaves by themselves is not any more): only a server that went down leaves this.</summary>
        public bool OnRun, WithCrew;
        public int RunPoints;

        public QuestLogState Quests;

        void WriteWho(byte[] to, ref int at)
        {
            int p = Open(to, ref at, Part.Person);
            to[at++] = (byte)Class;
            Figure.Write(to.AsSpan(at));
            at += Figure.Size;
            at += Encoding.UTF8.GetBytes(Name, to.AsSpan(at, MostName * 4));
            Shut(to, at, p);
            p = Open(to, ref at, Part.Place);
            foreach (float f in stackalloc float[] { At.X, At.Y, At.Z, Yaw }) { BinaryPrimitives.WriteSingleLittleEndian(to.AsSpan(at), f); at += 4; }
            U16(to, ref at, (ushort)Health);
            at += Encoding.UTF8.GetBytes(Level, to.AsSpan(at, 200));
            Shut(to, at, p);
            if (OnRun)
            {
                p = Open(to, ref at, Part.Run);
                to[at++] = (byte)(WithCrew ? 1 : 0);
                I32(to, ref at, RunPoints);
                Shut(to, at, p);
            }
            p = Open(to, ref at, Part.Quests);
            foreach (ulong v in stackalloc ulong[] { Quests.Status, Quests.Progress0, Quests.Progress1, Quests.UseMasks, Quests.Items }) { BinaryPrimitives.WriteUInt64LittleEndian(to.AsSpan(at), v); at += 8; }
            Shut(to, at, p);
        }

        bool ReadWho(Part part, ReadOnlySpan<byte> data)
        {
            switch (part)
            {
                case Part.Person:
                case Part.OldPerson:
                    int size = part == Part.Person ? Figure.Size : Figure.OldSize;
                    if (data.Length < 1 + size) return false;
                    Class = (SkillClass)data[0];
                    Figure = Figure.Read(data.Slice(1, size));
                    Name = Encoding.UTF8.GetString(data.Slice(1 + size));
                    return true;
                case Part.Place:
                    if (data.Length < 18) return false;
                    At = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data), BinaryPrimitives.ReadSingleLittleEndian(data.Slice(4)), BinaryPrimitives.ReadSingleLittleEndian(data.Slice(8)));
                    Yaw = BinaryPrimitives.ReadSingleLittleEndian(data.Slice(12));
                    Health = Math.Min(1000, (int)U16(data, 16));
                    Level = Encoding.UTF8.GetString(data.Slice(18));
                    return float.IsFinite(At.X + At.Y + At.Z + Yaw);
                case Part.Run:
                    if (data.Length < 5) return false;
                    (OnRun, WithCrew, RunPoints) = (true, data[0] != 0, Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(data.Slice(1))));
                    return true;
                default:
                    if (data.Length < 40) return false;
                    Quests = new QuestLogState
                    {
                        Status = (uint)BinaryPrimitives.ReadUInt64LittleEndian(data), Progress0 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(8)),
                        Progress1 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(16)), UseMasks = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(24)), Items = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(32)),
                    };
                    return true;
            }
        }
    }
}
