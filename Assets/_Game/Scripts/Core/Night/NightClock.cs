using System;

namespace GraveyardShift.Core.Night
{
    public enum NightPhase
    {
        Idle = 0,
        /// <summary>Down in the workshop: the shop is open. Climbing the stairs starts the night.</summary>
        Day = 1,
        Generate = 2,
        /// <summary>The timer is running and the graves are out.</summary>
        Running = 3,
        /// <summary>The timer ran out: the graves are gone, but loose loot can still be hauled to the portal.</summary>
        Overtime = 4,
        /// <summary>Back down the stairs: the shift report is up.</summary>
        Report = 5,
    }

    /// <summary>
    /// Pure night state machine: Day → Generate → Running → Overtime → Report → Day.
    /// <see cref="EndNight"/> may also be called straight from Running (the player went home early).
    /// Illegal transitions throw so bugs surface immediately. Driven by NightController.
    /// </summary>
    public sealed class NightClock
    {
        public NightPhase Phase { get; private set; } = NightPhase.Idle;
        public int NightIndex { get; private set; }
        public float Duration { get; private set; }
        public float Remaining { get; private set; }
        public float Normalized => Duration <= 0f ? 1f : 1f - Remaining / Duration;
        /// <summary>Seconds since the timer ran out (0 before Overtime; it keeps counting until the night ends).</summary>
        public float OvertimeElapsed { get; private set; }

        /// <summary>
        /// Minions work while the timer runs and for <paramref name="graceSeconds"/> (the MinionOvertime stat) after it
        /// (overtime redesign, 2026-11-21); then they go off duty until the player clocks off.
        /// </summary>
        public bool MinionsOnDuty(float graceSeconds) =>
            Phase == NightPhase.Running || (Phase == NightPhase.Overtime && OvertimeElapsed < graceSeconds);
        /// <summary>True from the moment the night starts until the player is back underground.</summary>
        public bool IsNight => Phase == NightPhase.Generate || Phase == NightPhase.Running || Phase == NightPhase.Overtime;
        /// <summary>Running or Overtime: the scene's objects exist and can be worked. Not the Generate (nightfall setup) phase, when graves, nodes and loot are still being laid out.</summary>
        public bool IsWorkingNight => Phase == NightPhase.Running || Phase == NightPhase.Overtime;

        /// <summary>(from, to)</summary>
        public event Action<NightPhase, NightPhase> PhaseChanged;

        /// <summary>Loads a saved run: <paramref name="completedNights"/> nights are done, so the next BeginNight runs night completed+1. Only while Idle.</summary>
        public void RestoreNightIndex(int completedNights)
        {
            Require(NightPhase.Idle);
            NightIndex = Math.Max(0, completedNights);
        }

        public void EnterDay()
        {
            Require(NightPhase.Idle, NightPhase.Report);
            Set(NightPhase.Day);
        }

        public void BeginNight(float duration)
        {
            Require(NightPhase.Day);
            NightIndex++;
            Duration = Math.Max(1f, duration);
            Remaining = Duration;
            OvertimeElapsed = 0f;
            Set(NightPhase.Generate);
        }

        public void StartRunning()
        {
            Require(NightPhase.Generate);
            Set(NightPhase.Running);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (Phase == NightPhase.Overtime) { OvertimeElapsed += deltaTime; return; }
            if (Phase != NightPhase.Running) return;
            Remaining -= deltaTime;
            if (Remaining <= 0f)
            {
                // The minions' grace counts from here (a big skip to overtime, as tests and F2 do, starts it at 0).
                OvertimeElapsed = 0f;
                Remaining = 0f;
                Set(NightPhase.Overtime);
            }
        }

        public void EndNight()
        {
            Require(NightPhase.Running, NightPhase.Overtime);
            Set(NightPhase.Report);
        }

        void Require(params NightPhase[] allowed)
        {
            foreach (var p in allowed) if (Phase == p) return;
            throw new InvalidOperationException($"NightClock: illegal transition from {Phase}");
        }

        void Set(NightPhase next)
        {
            var prev = Phase;
            Phase = next;
            PhaseChanged?.Invoke(prev, next);
        }
    }
}
