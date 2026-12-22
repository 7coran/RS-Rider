using System;
using System.Numerics;

namespace Sapien.Loot
{
    // Dealing with strangers inside (Truces, LeadTags): holding out a hand, breaking one's word, leaving together, the tags of the fallen.
    public sealed partial class Raider
    {
        const float OfferEvery = 2f;
        int _offerFrom, _leaveFrom, _helpedAt = -1;
        bool _brokeWord, _shared;

        /// <summary>
        /// Holds out a hand to whoever is near. The one who offers is never told whether anybody saw it: that would be a way to look
        /// for people in the dark. Those who are near are told, so offering gives oneself away.
        /// </summary>
        LootResult OfferTruce(Vector3 at, bool able)
        {
            if (!able || !Mine.Inside) return LootResult.NotNow;
            if (_tick < _offerFrom) return LootResult.Ok;
            _offerFrom = _tick + Ticks(OfferEvery);
            var all = Zone.Inside;
            Span<int> near = stackalloc int[all.Count], made = stackalloc int[all.Count];
            int n = 0;
            foreach (var p in all) if (IsStrangerNear(p, at, Truces.Within)) near[n++] = p.Party;
            int truces = Zone.Truces.Offer(Party, near.Slice(0, n), _tick, Ticks(Truces.OfferSeconds), made);
            Tell(truces > 0 ? RaidNote.Truce : RaidNote.Offered);
            foreach (var p in all)
            {
                if (p == this) continue;
                bool sworn = made.Slice(0, truces).IndexOf(p.Party) >= 0 || truces > 0 && p.Party == Party;
                if (sworn) p.Tell(RaidNote.Truce);
                else if (IsStrangerNear(p, at, Truces.Within) && !Zone.Truces.Sworn(Party, p.Party)) p.Tell(Mine.Oathbreaker ? RaidNote.SeesOathbreaker : RaidNote.SeesOffer);
            }
            return LootResult.Ok;
        }

        bool IsStrangerNear(Raider p, Vector3 at, float within)
        {
            if (p == this || p.Party == Party || p.Body.Dead) return false;
            var d = p.Body.Feet - at;
            return MathF.Abs(d.Y) < 6f && d.LengthSquared() < within * within;
        }

        /// <summary>Another player's hit landed on this one.</summary>
        void HitByPlayer(Raider by, int dealt, bool killed)
        {
            if (by == this || !by.Mine.Inside) return;
            if (killed) by._kills++;
            StruckBy(by, killed);
            if (by.Party == Party || !Zone.Truces.Harm(by.Party, Party, dealt, killed)) return;
            by._brokeWord = true;
            by.Mine.OathDebt = Truces.Runs;
            Zone.ForParty(by, float.MaxValue, p => p.Tell(RaidNote.YouBroke));
            Zone.ForParty(this, float.MaxValue, p => p.Tell(RaidNote.TheyBroke));
        }

        // ---------------------------------------------------------------- one exit, two parties

        /// <summary>A sworn stranger who stands by at an exit that takes two, or null.</summary>
        Raider Helper(int exit)
        {
            var e = Zone.Layout.Exits[exit];
            if (e.TogetherSeconds <= 0f) return null;
            foreach (var p in Zone.Inside) if (IsStrangerNear(p, e.At, Truces.HelpWithin) && Zone.Truces.Sworn(Party, p.Party)) return p;
            return null;
        }

        /// <summary>Seconds this exit takes the player now, and whether it rings.</summary>
        float SecondsAt(int exit, out bool rings)
        {
            var e = Zone.Layout.Exits[exit];
            float seconds = e.Seconds;
            rings = e.HeardWithin > 0f;
            if (_helpedAt == exit || Helper(exit) != null) (_helpedAt, seconds, rings) = (exit, MathF.Min(seconds, e.TogetherSeconds), false);
            return Mine.HasKey(ItemCatalog.SaintsHand) ? MathF.Max(seconds, SaintsHand.ExitSeconds) : seconds;
        }

        void StartLeaving(int exit)
        {
            (_exit, _leaveFrom) = (exit, _tick);
            Mine.LeaveTick = _tick + Ticks(SecondsAt(exit, out bool rings));
            Changed();
            if (rings) { Zone.Ring(exit, _tick); Heard(Zone.Layout.Exits[exit].HeardWithin); }
            if (Mine.HasKey(ItemCatalog.SaintsHand)) Zone.HandAt(exit, false);
        }

        /// <summary>Somebody who comes to help while one is already leaving makes the rest go quicker.</summary>
        void SpeedUp()
        {
            if (_helpedAt == _exit || Helper(_exit) == null) return;
            Mine.LeaveTick = Math.Min(Mine.LeaveTick, _leaveFrom + Ticks(SecondsAt(_exit, out _)));
            Changed();
        }

        /// <summary>Both sides are paid when the first of them is out, once a run each.</summary>
        void PayTogether()
        {
            if (_helpedAt != _exit) return;
            var other = Helper(_exit);
            PayShare();
            other?.PayShare();
        }

        void PayShare()
        {
            if (_shared || !IsRealWayOut()) return;
            _shared = true;
            Mine.Marks += Truces.SharedMarks;
            Counted(OrderKind.Together);
            Goods.Did?.Invoke(Guild.Deed.TruceKept);
            Tell(RaidNote.LeftTogether, Truces.SharedMarks);
        }

        // ---------------------------------------------------------------- tags

        /// <summary>Takes every tag out of what was carried, whatever becomes of them. Returns the sexton's marks.</summary>
        int TakeTags<T>(ref T slots) where T : struct, IItemSlots
        {
            int marks = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                var it = slots.Get(i);
                if (it.Def != ItemCatalog.LeadTag) continue;
                slots.Set(i, default);
                if (!Zone.Tags.HandIn(in it, out var tag)) continue;
                marks += LeadTags.Pay(in tag) + Collect(in tag);
                if (tag.Party != Party || tag.Owner is not Raider mate || mate == this || tag.PointsLost <= 0) continue;
                mate.Mine.RankPoints += tag.PointsLost;
                mate.Tell(RaidNote.TagHome, tag.PointsLost);
            }
            return marks;
        }
    }
}
