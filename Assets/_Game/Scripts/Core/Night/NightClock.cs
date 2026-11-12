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
        /// <summary>True from the moment the night starts until the player is back underground.</summary>
        public bool IsNight => Phase == NightPhase.Generate || Phase == NightPhase.Running || Phase == NightPhase.Overtime;

        /// <summary>(from, to)</summary>
        public event Action<NightPhase, NightPhase> PhaseChanged;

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
            Set(NightPhase.Generate);
        }

        public void StartRunning()
        {
            Require(NightPhase.Generate);
            Set(NightPhase.Running);
        }

        public void Tick(float deltaTime)
        {
            if (Phase != NightPhase.Running || deltaTime <= 0f) return;
            Remaining -= deltaTime;
            if (Remaining <= 0f)
            {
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
