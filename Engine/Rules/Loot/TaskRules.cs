using System;

namespace Sapien.Loot
{
    public enum TaskStatus : byte { Open, Active, Done }

    /// <summary>One player's tasks in 80 bytes: two bits of status each, four bits for every line, and what is still carried.</summary>
    public struct TaskLog
    {
        /// <summary>Two bits for each task.</summary>
        public ulong Status;
        /// <summary>Four bits for each line of each task, four tasks to a number.</summary>
        public ulong P0, P1, P2, P3, P4, P5, P6, P7;
        /// <summary>One bit for each line: found in this run and lost with it (tasks 0 to 15, 16 to 31).</summary>
        public ulong Held0, Held1;

        public readonly TaskStatus Get(int task) => (TaskStatus)((Status >> (task * 2)) & 3);
        public void Set(int task, TaskStatus s) => Status = (Status & ~(3UL << (task * 2))) | ((ulong)s << (task * 2));

        readonly ulong Row(int i) => i switch { 0 => P0, 1 => P1, 2 => P2, 3 => P3, 4 => P4, 5 => P5, 6 => P6, _ => P7 };

        void Row(int i, ulong v)
        {
            switch (i)
            {
                case 0: P0 = v; break;
                case 1: P1 = v; break;
                case 2: P2 = v; break;
                case 3: P3 = v; break;
                case 4: P4 = v; break;
                case 5: P5 = v; break;
                case 6: P6 = v; break;
                default: P7 = v; break;
            }
        }

        static int Shift(int task, int goal) => (task % 4 * TaskCatalog.MostGoals + goal) * 4;

        /// <summary>How far a line is, for good.</summary>
        public readonly int Progress(int task, int goal) => (int)((Row(task / 4) >> Shift(task, goal)) & 15);

        public void SetProgress(int task, int goal, int n)
        {
            int s = Shift(task, goal);
            Row(task / 4, (Row(task / 4) & ~(15UL << s)) | ((ulong)Math.Min(Math.Max(n, 0), 15) << s));
        }

        /// <summary>The thing of a Find line is in this player's hands and not yet out.</summary>
        public readonly bool Held(int task, int goal) => (((task < 16 ? Held0 : Held1) >> (task % 16 * TaskCatalog.MostGoals + goal)) & 1) != 0;

        public void Hold(int task, int goal)
        {
            ulong bit = 1UL << (task % 16 * TaskCatalog.MostGoals + goal);
            if (task < 16) Held0 |= bit;
            else Held1 |= bit;
        }

        public void Clear(int task)
        {
            for (int g = 0; g < TaskCatalog.MostGoals; g++) SetProgress(task, g, 0);
            ulong four = 15UL << (task % 16 * TaskCatalog.MostGoals);
            if (task < 16) Held0 &= ~four;
            else Held1 &= ~four;
        }
    }

    /// <summary>How a run went, for the lines that are settled at its end.</summary>
    public struct RunFacts
    {
        public bool GotOut;
        /// <summary>Long or rich enough to count (<see cref="TaskRules.RealRun"/>).</summary>
        public bool Real;
        /// <summary>Name of the exit used.</summary>
        public string Exit;
        /// <summary>Relics carried out, by rarity.</summary>
        public int Common, Uncommon, Rare, Epic, Legendary;
        /// <summary>For a wager on a door: it never opened in this run.</summary>
        public bool DoorShut;
        /// <summary>For wagers: how long it took, what the relics are worth, what was killed.</summary>
        public float Seconds;
        public int Worth, Kills;
        public bool Guardian;

        public void Count(in Item it)
        {
            ref readonly var d = ref ItemCatalog.Get(in it);
            if (d.Type != ItemType.Relic) return;
            Worth += d.Worth;
            switch (d.Rarity)
            {
                case Rarity.Common: Common++; break;
                case Rarity.Uncommon: Uncommon++; break;
                case Rarity.Rare: Rare++; break;
                case Rarity.Epic: Epic++; break;
                default: Legendary++; break;
            }
        }

        public readonly int AtLeast(Rarity r) => (r <= Rarity.Common ? Common : 0) + (r <= Rarity.Uncommon ? Uncommon : 0)
            + (r <= Rarity.Rare ? Rare : 0) + (r <= Rarity.Epic ? Epic : 0) + Legendary;
    }

    /// <summary>What happens to a <see cref="TaskLog"/>. Engine-free; the server alone runs it.</summary>
    public static class TaskRules
    {
        /// <summary>A run counts as one after this many seconds, or this many points, treasure carried out among them: walking in and out again does not.</summary>
        public const float RealSeconds = 240f;
        public const int RealPoints = 60;
        public static bool RealRun(float seconds, int points) => seconds >= RealSeconds || points >= RealPoints;

        /// <summary>Tasks done for a giver. It opens their tasks and their goods.</summary>
        public static int Standing(in TaskLog log, Giver giver)
        {
            int n = 0;
            foreach (var t in TaskCatalog.All) if (t.Giver == giver && log.Get(t.Id) == TaskStatus.Done) n++;
            return n;
        }

        /// <summary>
        /// Done by one, counted for everybody of the party close by. What is picked up or carried out is each
        /// player's own, and everybody walks into a room on their own feet.
        /// </summary>
        public static bool Shared(TaskKind kind) => kind is TaskKind.Place or TaskKind.Search or TaskKind.Kill or TaskKind.KillGuardian or TaskKind.StartWinch;

        public static bool Offered(in TaskLog log, TaskDef t)
        {
            if (t == null || log.Get(t.Id) != TaskStatus.Open) return false;
            if (!t.Last) return Standing(in log, t.Giver) >= t.Standing;
            foreach (var o in TaskCatalog.All) if (!o.Last && log.Get(o.Id) != TaskStatus.Done) return false;
            return true;
        }

        public static bool Met(in TaskLog log, TaskDef t, int goal) => log.Progress(t.Id, goal) >= t.Goals[goal].Count;

        public static bool Ready(in TaskLog log, TaskDef t)
        {
            if (t == null || log.Get(t.Id) != TaskStatus.Active) return false;
            for (int g = 0; g < t.Goals.Length; g++) if (!Met(in log, t, g)) return false;
            return true;
        }

        public static bool ReadyId(in TaskLog log, int task)
        {
            foreach (TaskDef t in TaskCatalog.All) if (t.Id == task) return Ready(in log, t);
            return false;
        }

        /// <summary>This line still wants something done down there.</summary>
        public static bool Wants(in TaskLog log, TaskDef t, int goal) =>
            t != null && goal < t.Goals.Length && log.Get(t.Id) == TaskStatus.Active && !Met(in log, t, goal) && !log.Held(t.Id, goal);

        public static bool Accept(ref TaskLog log, TaskDef t)
        {
            if (!Offered(in log, t)) return false;
            log.Clear(t.Id);
            log.Set(t.Id, TaskStatus.Active);
            return true;
        }

        public static bool Abandon(ref TaskLog log, TaskDef t)
        {
            if (t == null || log.Get(t.Id) != TaskStatus.Active) return false;
            log.Clear(t.Id);
            log.Set(t.Id, TaskStatus.Open);
            return true;
        }

        /// <summary>Closes a finished task. The caller pays.</summary>
        public static bool HandIn(ref TaskLog log, TaskDef t)
        {
            if (!Ready(in log, t)) return false;
            log.Clear(t.Id);
            log.Set(t.Id, TaskStatus.Done);
            return true;
        }

        /// <summary>E at the spot of a line. A find is carried from now on; the rest is done.</summary>
        public static bool UseSpot(ref TaskLog log, int spot)
        {
            if (!TaskCatalog.FromSpot(spot, out var t, out int g) || !t.Goals[g].HasSpot || !Wants(in log, t, g)) return false;
            if (t.Goals[g].Kind == TaskKind.Find) log.Hold(t.Id, g);
            else log.SetProgress(t.Id, g, 1);
            return true;
        }

        /// <summary>Something happened in a room (null = between rooms). True when a line moved.</summary>
        public static bool Report(ref TaskLog log, TaskKind what, string room)
        {
            bool moved = false;
            foreach (var t in TaskCatalog.All)
            {
                if (log.Get(t.Id) != TaskStatus.Active) continue;
                for (int g = 0; g < t.Goals.Length; g++)
                {
                    var goal = t.Goals[g];
                    // The guardian is a creature as well.
                    if (goal.Kind != what && !(what == TaskKind.KillGuardian && goal.Kind == TaskKind.Kill)) continue;
                    if (goal.HasSpot || goal.AtExit || Met(in log, t, g)) continue;
                    if (goal.Where != null && !string.Equals(goal.Where, room, StringComparison.Ordinal)) continue;
                    log.SetProgress(t.Id, g, log.Progress(t.Id, g) + 1);
                    moved = true;
                }
            }
            return moved;
        }

        /// <summary>Whether a task under way still asks to leave by this exit.</summary>
        public static bool WantsExit(in TaskLog log, string exit)
        {
            foreach (var t in TaskCatalog.All)
            {
                if (log.Get(t.Id) != TaskStatus.Active) continue;
                for (int g = 0; g < t.Goals.Length; g++)
                    if (t.Goals[g].Kind == TaskKind.Survive && string.Equals(t.Goals[g].Where, exit, StringComparison.Ordinal) && !Met(in log, t, g)) return true;
            }
            return false;
        }

        /// <summary>
        /// The run is over. What was carried counts if its owner got out and is back in its place if not. A task
        /// for a single run that is not finished by now starts over.
        /// </summary>
        public static void EndRun(ref TaskLog log, in RunFacts run)
        {
            foreach (var t in TaskCatalog.All)
            {
                if (log.Get(t.Id) != TaskStatus.Active || Ready(in log, t)) continue; // finished in an earlier run
                if (run.GotOut)
                    for (int g = 0; g < t.Goals.Length; g++)
                    {
                        var goal = t.Goals[g];
                        if (!goal.AtExit || Met(in log, t, g)) continue;
                        int add = goal.Kind switch
                        {
                            TaskKind.Find => log.Held(t.Id, g) ? 1 : 0,
                            TaskKind.BringOut => run.AtLeast(goal.Least),
                            _ => run.Real && (goal.Where == null || string.Equals(goal.Where, run.Exit, StringComparison.Ordinal)) ? 1 : 0,
                        };
                        log.SetProgress(t.Id, g, Math.Min(goal.Count, log.Progress(t.Id, g) + add));
                    }
                if (t.OneRun && !Ready(in log, t)) log.Clear(t.Id);
            }
            log.Held0 = log.Held1 = 0;
        }
    }
}
