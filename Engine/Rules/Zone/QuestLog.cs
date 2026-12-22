using Sapien.Zone;

namespace Sapien.Quests
{
    public enum QuestStatus : byte
    {
        NotStarted = 0,
        Active = 1,
        Completed = 2,
    }

    /// <summary>
    /// One player's quests, bags and per-player world state, as plain integers so it can be a GhostField
    /// (server-written, replicated to the owner). Read and change it only through <see cref="QuestLog"/>.
    /// </summary>
    public struct QuestLogState
    {
        /// <summary>2 bits per quest id (bit 2*id): <see cref="QuestStatus"/>.</summary>
        public uint Status;
        /// <summary>Objective progress, one byte per catalog slot (slots 0-7, 8-15).</summary>
        public ulong Progress0, Progress1;
        /// <summary>16 bits per Use objective: which world objects (by index) this player has used.</summary>
        public ulong UseMasks;
        /// <summary>Bag: one byte count per <see cref="ItemId"/> (0-7).</summary>
        public ulong Items;
    }

    /// <summary>
    /// Server-authoritative quest rules (engine-free, unit tested). The server calls these from gameplay
    /// events (kills, loot, interactions, dialogue); clients only read the replicated state.
    /// </summary>
    public static class QuestLog
    {
        // ------------------------------------------------------------------ raw fields
        public static QuestStatus GetStatus(in QuestLogState s, int id) =>
            id <= 0 || id > QuestCatalog.MaxQuests ? QuestStatus.NotStarted : (QuestStatus)((s.Status >> (2 * id)) & 3u);

        static void SetStatus(ref QuestLogState s, int id, QuestStatus st)
        {
            int shift = 2 * id;
            s.Status = (s.Status & ~(3u << shift)) | ((uint)st << shift);
        }

        static int GetByte(ulong lo, ulong hi, int index) =>
            (int)(((index < 8 ? lo : hi) >> (8 * (index & 7))) & 0xFF);

        static void SetByte(ref ulong lo, ref ulong hi, int index, int value)
        {
            if (value < 0) value = 0;
            if (value > 255) value = 255;
            int shift = 8 * (index & 7);
            if (index < 8) lo = (lo & ~(0xFFUL << shift)) | ((ulong)value << shift);
            else hi = (hi & ~(0xFFUL << shift)) | ((ulong)value << shift);
        }

        public static int ItemCount(in QuestLogState s, ItemId item)
        {
            int i = (int)item;
            return i <= 0 || i >= 8 ? 0 : (int)((s.Items >> (8 * i)) & 0xFF);
        }

        public static void AddItem(ref QuestLogState s, ItemId item, int count)
        {
            int i = (int)item;
            if (i <= 0 || i >= 8) return;
            int n = ItemCount(s, item) + count;
            if (n < 0) n = 0;
            if (n > 255) n = 255;
            int shift = 8 * i;
            s.Items = (s.Items & ~(0xFFUL << shift)) | ((ulong)n << shift);
        }

        static int MaskIndex(QuestObjective o)
        {
            // Use objectives get a mask by their order among Use objectives in the catalog (max 4).
            int n = 0;
            foreach (var q in QuestCatalog.All)
                foreach (var x in q.Objectives)
                {
                    if (x.Kind != ObjectiveKind.Use) continue;
                    if (x == o) return n < 4 ? n : -1;
                    n++;
                }
            return -1;
        }

        static ushort GetMask(in QuestLogState s, int maskIndex) =>
            maskIndex < 0 ? (ushort)0 : (ushort)((s.UseMasks >> (16 * maskIndex)) & 0xFFFF);

        static void SetMask(ref QuestLogState s, int maskIndex, ushort mask)
        {
            if (maskIndex < 0) return;
            int shift = 16 * maskIndex;
            s.UseMasks = (s.UseMasks & ~(0xFFFFUL << shift)) | ((ulong)mask << shift);
        }

        static int PopCount(ushort m)
        {
            int n = 0;
            while (m != 0) { n += m & 1; m >>= 1; }
            return n;
        }

        // ------------------------------------------------------------------ queries
        /// <summary>Current count for one objective (capped at its target).</summary>
        public static int ObjectiveProgress(in QuestLogState s, QuestDef q, int objective)
        {
            var o = q.Objectives[objective];
            int n = o.Kind == ObjectiveKind.Collect ? ItemCount(s, (ItemId)o.Target) : GetByte(s.Progress0, s.Progress1, o.Slot);
            if (GetStatus(s, q.Id) == QuestStatus.Completed) n = o.Count;
            return n > o.Count ? o.Count : n;
        }

        public static bool IsObjectiveDone(in QuestLogState s, QuestDef q, int objective) =>
            ObjectiveProgress(s, q, objective) >= q.Objectives[objective].Count;

        /// <summary>Active and every objective met: the turn-in NPC will accept it.</summary>
        public static bool IsReady(in QuestLogState s, QuestDef q)
        {
            if (q == null || GetStatus(s, q.Id) != QuestStatus.Active) return false;
            for (int i = 0; i < q.Objectives.Length; i++)
                if (!IsObjectiveDone(s, q, i)) return false;
            return true;
        }

        /// <summary>The giver may offer it: not started, prerequisite handed in, level high enough.</summary>
        public static bool IsAvailable(in QuestLogState s, QuestDef q, int level)
        {
            if (q == null || GetStatus(s, q.Id) != QuestStatus.NotStarted) return false;
            if (q.Prerequisite != 0 && GetStatus(s, q.Prerequisite) != QuestStatus.Completed) return false;
            return level >= q.MinLevel;
        }

        /// <summary>Available except for the level requirement (the NPC shows a grey "!").</summary>
        public static bool IsAvailableIgnoringLevel(in QuestLogState s, QuestDef q) => IsAvailable(s, q, int.MaxValue);

        public static bool IsCompleted(in QuestLogState s, int id) => GetStatus(s, id) == QuestStatus.Completed;

        /// <summary>The lantern post / glowcap at <paramref name="index"/> was used for an active or finished quest.</summary>
        public static bool HasUsed(in QuestLogState s, InteractKind kind, int index)
        {
            if (index < 0 || index >= 16) return false;
            foreach (var q in QuestCatalog.All)
                foreach (var o in q.Objectives)
                    if (o.Kind == ObjectiveKind.Use && o.Target == (byte)kind && (GetMask(s, MaskIndex(o)) & (1 << index)) != 0)
                        return true;
            return false;
        }

        /// <summary>Some active quest still needs this item (so it may drop).</summary>
        public static bool NeedsItem(in QuestLogState s, ItemId item)
        {
            foreach (var q in QuestCatalog.All)
            {
                if (GetStatus(s, q.Id) != QuestStatus.Active) continue;
                foreach (var o in q.Objectives)
                    if (o.Kind == ObjectiveKind.Collect && o.Target == (byte)item && ItemCount(s, item) < o.Count) return true;
            }
            return false;
        }

        /// <summary>Some active quest still needs this kind of object used (and this object not yet).</summary>
        public static bool NeedsUse(in QuestLogState s, InteractKind kind, int index)
        {
            foreach (var q in QuestCatalog.All)
            {
                if (GetStatus(s, q.Id) != QuestStatus.Active) continue;
                for (int i = 0; i < q.Objectives.Length; i++)
                {
                    var o = q.Objectives[i];
                    if (o.Kind != ObjectiveKind.Use || o.Target != (byte)kind || IsObjectiveDone(s, q, i)) continue;
                    if (index < 0 || index >= 16 || (GetMask(s, MaskIndex(o)) & (1 << index)) == 0) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ changes (server)
        public static bool Accept(ref QuestLogState s, int id, int level)
        {
            var q = QuestCatalog.Get(id);
            if (!IsAvailable(s, q, level)) return false;
            SetStatus(ref s, id, QuestStatus.Active);
            foreach (var o in q.Objectives)
            {
                if (o.Kind != ObjectiveKind.Collect) SetByte(ref s.Progress0, ref s.Progress1, o.Slot, 0);
                if (o.Kind == ObjectiveKind.Use) SetMask(ref s, MaskIndex(o), 0);
            }
            return true;
        }

        /// <summary>Hand in a ready quest: removes its collected items and returns the XP reward (0 = not ready).</summary>
        public static int TurnIn(ref QuestLogState s, int id)
        {
            var q = QuestCatalog.Get(id);
            if (!IsReady(s, q)) return 0;
            foreach (var o in q.Objectives)
                if (o.Kind == ObjectiveKind.Collect) AddItem(ref s, (ItemId)o.Target, -o.Count);
            SetStatus(ref s, id, QuestStatus.Completed);
            return q.Xp;
        }

        /// <summary>Mark a quest done without playing it (test and autopilot set-up only).</summary>
        public static void ForceComplete(ref QuestLogState s, int id) => SetStatus(ref s, id, QuestStatus.Completed);

        /// <summary>Abandon an active quest (progress is lost; items stay in the bag).</summary>
        public static bool Abandon(ref QuestLogState s, int id)
        {
            if (GetStatus(s, id) != QuestStatus.Active) return false;
            SetStatus(ref s, id, QuestStatus.NotStarted);
            return true;
        }

        /// <summary>A mob this player helped kill died. Returns true if any objective advanced.</summary>
        public static bool RecordKill(ref QuestLogState s, MobKind mob)
        {
            bool changed = false;
            foreach (var q in QuestCatalog.All)
            {
                if (GetStatus(s, q.Id) != QuestStatus.Active) continue;
                foreach (var o in q.Objectives)
                {
                    if (o.Kind != ObjectiveKind.Kill || o.Target != (byte)mob) continue;
                    int n = GetByte(s.Progress0, s.Progress1, o.Slot);
                    if (n >= o.Count) continue;
                    SetByte(ref s.Progress0, ref s.Progress1, o.Slot, n + 1);
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>The player used world object <paramref name="index"/> of <paramref name="kind"/>. Each object counts once per quest.</summary>
        public static bool RecordUse(ref QuestLogState s, InteractKind kind, int index)
        {
            bool changed = false;
            foreach (var q in QuestCatalog.All)
            {
                if (GetStatus(s, q.Id) != QuestStatus.Active) continue;
                foreach (var o in q.Objectives)
                {
                    if (o.Kind != ObjectiveKind.Use || o.Target != (byte)kind) continue;
                    int n = GetByte(s.Progress0, s.Progress1, o.Slot);
                    if (n >= o.Count) continue;
                    int mi = MaskIndex(o);
                    ushort mask = GetMask(s, mi);
                    if (index >= 0 && index < 16)
                    {
                        if ((mask & (1 << index)) != 0) continue;
                        mask |= (ushort)(1 << index);
                        SetMask(ref s, mi, mask);
                    }
                    SetByte(ref s.Progress0, ref s.Progress1, o.Slot, n + 1);
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>Number of quests currently active.</summary>
        public static int ActiveCount(in QuestLogState s)
        {
            int n = 0;
            foreach (var q in QuestCatalog.All) if (GetStatus(s, q.Id) == QuestStatus.Active) n++;
            return n;
        }

        // ------------------------------------------------------------------ NPC markers
        public enum Marker : byte { None, AvailableLow, Available, InProgress, Ready }

        /// <summary>What to show over an NPC for this player: "!" (available), "?" (ready to hand in), grey ones otherwise.</summary>
        public static Marker MarkerFor(in QuestLogState s, NpcId npc, int level)
        {
            bool available = false, low = false, inProgress = false;
            foreach (var q in QuestCatalog.All)
            {
                if (q.TurnIn == npc && IsReady(s, q)) return Marker.Ready;
                if (q.Giver == npc && IsAvailable(s, q, level)) available = true;
                else if (q.Giver == npc && IsAvailableIgnoringLevel(s, q)) low = true;
                if (q.TurnIn == npc && GetStatus(s, q.Id) == QuestStatus.Active) inProgress = true;
            }
            return available ? Marker.Available : inProgress ? Marker.InProgress : low ? Marker.AvailableLow : Marker.None;
        }
    }
}
