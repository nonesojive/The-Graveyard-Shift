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

        /// <summary>
        /// While true, <see cref="Tick"/> in Running does not reduce <see cref="Remaining"/> (Night 0, the untimed tutorial night).
        /// <see cref="StartCountdown"/> clears it.
        /// </summary>
        public bool TimerHeld { get; set; }

        /// <summary>
        /// <paramref name="counts"/> false runs an uncounted night (Night 0): <see cref="NightIndex"/> stays where it is.
        /// </summary>
        public void BeginNight(float duration, bool counts = true)
        {
            Require(NightPhase.Day);
            if (counts) NightIndex++;
            Duration = Math.Max(1f, duration);
            Remaining = Duration;
            OvertimeElapsed = 0f;
            OrientRemaining = 0f;
            TimerHeld = false;
            Set(NightPhase.Generate);
        }

        /// <summary>Running only: sets the timer to <paramref name="seconds"/> (at least 1) and releases the hold.</summary>
        public void StartCountdown(float seconds)
        {
            Require(NightPhase.Running);
            Duration = Math.Max(1f, seconds);
            Remaining = Duration;
            TimerHeld = false;
        }

        /// <summary>
        /// The orientation hold left (owner's playtest, 2026-11-27: "a short timer when you come up the stairs before the
        /// night starts so you can orient yourself"): the night is Running (nightfall is over, the graves are out) but
        /// the whole night waits, the timer, the minions, the smelter and the player's work, until it reaches 0.
        /// </summary>
        public float OrientRemaining { get; private set; }

        /// <summary>Running with the orientation hold still counting down (see <see cref="OrientRemaining"/>).</summary>
        public bool Orienting => Phase == NightPhase.Running && OrientRemaining > 0f;

        /// <summary>The night timer is counting down: Running, past the orientation, not held (Night 0).</summary>
        public bool IsTimerRunning => Phase == NightPhase.Running && !Orienting && !TimerHeld;

        /// <summary>
        /// Nightfall is over. <paramref name="orientSeconds"/> &gt; 0 holds the whole night that long first
        /// (<see cref="Orienting"/>); <see cref="Advance"/> counts it down before the timer.
        /// </summary>
        public void StartRunning(float orientSeconds = 0f)
        {
            Require(NightPhase.Generate);
            OrientRemaining = Math.Max(0f, orientSeconds);
            Set(NightPhase.Running);
        }

        /// <summary>Ends the orientation hold at once (tests, tools); the timer runs from the next <see cref="Advance"/>.</summary>
        public void EndOrientation() => OrientRemaining = 0f;

        /// <summary>
        /// One frame of the night (what <c>NightController</c> calls): the orientation hold first, and whatever of
        /// <paramref name="deltaTime"/> is left over goes to <see cref="Tick"/>. <see cref="Tick"/> itself is the raw
        /// timer (a skip to overtime, <c>Tick(Remaining + 1)</c>, still lands in overtime during the hold).
        /// </summary>
        public void Advance(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (Orienting)
            {
                if (deltaTime < OrientRemaining)
                {
                    OrientRemaining -= deltaTime;
                    return;
                }
                deltaTime -= OrientRemaining;
                OrientRemaining = 0f;
            }
            Tick(deltaTime);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (Phase == NightPhase.Overtime) { OvertimeElapsed += deltaTime; return; }
            if (Phase != NightPhase.Running) return;
            if (TimerHeld) return;
            Remaining -= deltaTime;
            if (Remaining <= 0f)
            {
                // The minions' grace counts from here (a big skip to overtime, as tests and F2 do, starts it at 0).
                OvertimeElapsed = 0f;
                Remaining = 0f;
                OrientRemaining = 0f;
                Set(NightPhase.Overtime);
            }
        }

        public void EndNight()
        {
            Require(NightPhase.Running, NightPhase.Overtime);
            OrientRemaining = 0f;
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
