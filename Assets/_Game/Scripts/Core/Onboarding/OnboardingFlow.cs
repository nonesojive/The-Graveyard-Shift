using System;

namespace GraveyardShift.Core.Onboarding
{
    /// <summary>
    /// The Night 0 steps, in order. Done is terminal (always last; nothing stores a step's number). After Meet Gary
    /// (owner, 2026-11-22, "Your Apprenticeship"): talk to Gary (open the shop), buy Your Apprenticeship and close the
    /// shop, then Linda's farewell; Done is the official end of the onboarding (tutorialDone).
    /// </summary>
    /// <remarks>
    /// GraspCoin (owner's playtest, 2026-11-27: "Start with the F pull ability and work it into the tutorial"): after the
    /// bone is in, Linda has the player hold F to pull the coin out of the pit with the Necromancer's Grasp. Done early
    /// (any Grasp catch, or the coin already taken with E) it is skipped.
    /// </remarks>
    public enum OnboardingStep
    {
        Arrival, Terms, WalkOver, Dig, PickUpBone, DepositBone, GraspCoin, DepositCoin,
        BreakCross, BreakTree, DepositWood, Dawn, CleanUp, ClockOff, MeetGary,
        TalkToGary, BuyApprenticeship, Farewell, Done
    }

    /// <summary>
    /// The Night 0 step machine (plain C#). Completing the current step moves to the next step not already
    /// done; the loot and wood steps may complete early and are skipped when reached; the rest only complete
    /// when current.
    /// </summary>
    public sealed class OnboardingFlow
    {
        readonly bool[] _done = new bool[(int)OnboardingStep.Done + 1];

        public OnboardingStep Current { get; private set; } = OnboardingStep.Arrival;

        /// <summary>(from, to), raised whenever <see cref="Current"/> changes.</summary>
        public event Action<OnboardingStep, OnboardingStep> StepChanged;

        public bool IsDone(OnboardingStep step) => _done[(int)step];

        public void Complete(OnboardingStep step)
        {
            if (step == OnboardingStep.Done || step < Current || _done[(int)step]) return;
            if (step > Current)
            {
                if (CanCompleteEarly(step)) _done[(int)step] = true;
                return;
            }

            _done[(int)step] = true;
            var next = step + 1;
            while (next < OnboardingStep.Done && _done[(int)next]) next++;
            var from = Current;
            Current = next;
            if (next == OnboardingStep.Done) _done[(int)OnboardingStep.Done] = true;
            StepChanged?.Invoke(from, next);
        }

        static bool CanCompleteEarly(OnboardingStep step)
        {
            switch (step)
            {
                case OnboardingStep.PickUpBone:
                case OnboardingStep.DepositBone:
                case OnboardingStep.GraspCoin:
                case OnboardingStep.DepositCoin:
                case OnboardingStep.BreakCross:
                case OnboardingStep.BreakTree:
                case OnboardingStep.DepositWood:
                    return true;
                default:
                    return false;
            }
        }
    }
}
