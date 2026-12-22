using System;
using System.Text;
using Sapien.Abilities;
using Sapien.Loot;
using Sapien.Player;

namespace Sapien.Accounts
{
    /// <summary>Somebody new: what the player chose for a character that does not exist yet.</summary>
    public struct Newborn
    {
        public string Name;
        public SkillClass Class;
        public Figure Figure;
        public readonly bool IsValid => Names.Check(Name) == Verdict.Ok && Figure.IsValid && Class < SkillClass.Tracking;
    }

    /// <summary>
    /// What a player's game says when it knocks at a server: proof of who they are (the open part of a ticket from the sign-in service, or a guest's code),
    /// which of their characters they want, and who it shall be if there is none in that place yet.
    /// </summary>
    public struct Knock
    {
        const byte Form = 2, AtDesk = 0xDE;
        /// <summary>Most characters an account has.</summary>
        public const int Places = 16;

        public byte[] Proof;
        /// <summary>0 to <see cref="Places"/> - 1.</summary>
        public byte Place;
        /// <summary>They want to the <see cref="Desk"/>, to choose or make a character, and not into the world yet.</summary>
        public bool ToDesk;
        /// <summary>Only counts when that place is empty.</summary>
        public Newborn? New;

        public readonly byte[] Write()
        {
            byte[] name = New is { } n ? Encoding.UTF8.GetBytes(n.Name) : Array.Empty<byte>();
            var to = new byte[3 + Proof.Length + (New.HasValue ? 1 + Figure.Size + name.Length : 0)];
            (to[0], to[1], to[2]) = (Form, ToDesk ? AtDesk : Place, (byte)Proof.Length);
            Proof.CopyTo(to, 3);
            if (New is not { } who) return to;
            var rest = to.AsSpan(3 + Proof.Length);
            rest[0] = (byte)who.Class;
            who.Figure.Write(rest.Slice(1));
            name.CopyTo(rest.Slice(1 + Figure.Size));
            return to;
        }

        public static bool Read(ReadOnlySpan<byte> from, out Knock k)
        {
            k = default;
            if (from.Length < 3 || from[0] != Form || from[1] >= Places && from[1] != AtDesk || from.Length < 3 + from[2]) return false;
            k.Proof = from.Slice(3, from[2]).ToArray();
            if (from[1] == AtDesk) k.ToDesk = true; else k.Place = from[1];
            var rest = from.Slice(3 + from[2]);
            if (rest.Length == 0) return true;
            if (rest.Length < 1 + Figure.Size) return false;
            var who = new Newborn { Class = (SkillClass)rest[0], Figure = Figure.Read(rest.Slice(1)), Name = Encoding.UTF8.GetString(rest.Slice(1 + Figure.Size)) };
            if (!who.IsValid) return false;
            k.New = who;
            return true;
        }
    }
}
