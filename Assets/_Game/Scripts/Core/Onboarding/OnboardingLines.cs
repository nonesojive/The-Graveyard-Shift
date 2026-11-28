using System.Collections.Generic;

namespace GraveyardShift.Core.Onboarding
{
    /// <summary>One line of Linda's dialogue. The id lets recorded voice be attached later.</summary>
    public readonly struct DialogueLine
    {
        public readonly string Id;
        public readonly string Text;
        public readonly bool WaitsForE;

        public DialogueLine(string id, string text, bool waitsForE = false)
        {
            Id = id;
            Text = text;
            WaitsForE = waitsForE;
        }
    }

    /// <summary>Linda's lines, the objective prompts and the {name} placeholder. ASCII only (static font atlases).</summary>
    public static class OnboardingLines
    {
        /// <summary>The name sticker appears after this line.</summary>
        public const string NameStickerAfter = "linda.arrival.01";

        public static readonly DialogueLine NotYet = new DialogueLine("linda.stairs.notyet", "Not yet, hon.");
        public static readonly DialogueLine Keen = new DialogueLine("linda.wood.keen", "Oh, keen. I'll drop one myself.");

        static readonly DialogueLine[] None = new DialogueLine[0];

        static readonly Dictionary<OnboardingStep, DialogueLine[]> Lines = new Dictionary<OnboardingStep, DialogueLine[]>
        {
            [OnboardingStep.Arrival] = new[]
            {
                new DialogueLine("linda.arrival.01", "Welcome to Afterlife Necromancer Industries! What should be put on your nametag?", true),
            },
            [OnboardingStep.Terms] = new[]
            {
                new DialogueLine("linda.terms.01", "OK, {name}, now let's see here... which terms did you agree to...", true),
                new DialogueLine("linda.terms.02", "Aaah, the World Takeover Apprenticeship! Good choice. Let's begin your onboarding.", true),
                new DialogueLine("linda.terms.03", "I'm Linda, Onboarding Coordinator. Hon, I've done this four thousand times, so just follow the glowing arrow.", true),
            },
            [OnboardingStep.WalkOver] = new[]
            {
                new DialogueLine("linda.walkover.01", "Come on over here, hon. WASD to walk, Shift if you're in a hurry. Nobody here is in a hurry."),
            },
            [OnboardingStep.Dig] = new[]
            {
                new DialogueLine("linda.dig.01", "This is a grave. Hold the left mouse button to dig it up. Bare hands for now; tools are a perk."),
            },
            [OnboardingStep.PickUpBone] = new[]
            {
                new DialogueLine("linda.pickupbone.01", "A bone! Press E to pick it up, then set it on the portal's base over there. The portal takes everything."),
            },
            // The Grasp (owner's playtest, 2026-11-27): owned from the start, taught on the coin still in the pit.
            [OnboardingStep.GraspCoin] = new[]
            {
                new DialogueLine("linda.graspcoin.01", "The coin's still down in that grave. Hold F, hon: the Necromancer's Grasp brings loot to you. No bending."),
            },
            [OnboardingStep.DepositCoin] = new[]
            {
                new DialogueLine("linda.depositcoin.01", "And the coin. Metal's for tools. The portal takes that too. The portal takes everything."),
            },
            [OnboardingStep.BreakCross] = new[]
            {
                new DialogueLine("linda.breakcross.01", "That grave marker is wood, hon. Punch it."),
            },
            [OnboardingStep.BreakTree] = new[]
            {
                new DialogueLine("linda.breaktree.01", "See that dead tree? Also wood. Also punchable. It won't grow back, so no pressure."),
            },
            [OnboardingStep.DepositWood] = new[]
            {
                new DialogueLine("linda.depositwood.01", "Wood goes in the portal too. Leave that last branch where it is, I'm making a point."),
            },
            [OnboardingStep.Dawn] = new[]
            {
                new DialogueLine("linda.dawn.01", "Now watch this."),
                new DialogueLine("linda.dawn.02", "When the night ends, the graves go back where they came from. Every night, the dead get a fresh start."),
            },
            [OnboardingStep.CleanUp] = new[]
            {
                new DialogueLine("linda.cleanup.01", "But anything you dug up is still lying around. You can stay to clean up after yourself. Go on, that branch."),
            },
            [OnboardingStep.ClockOff] = new[]
            {
                new DialogueLine("linda.clockoff.01", "Lovely. Head down the stairs to end your shift. Anything you're still holding when you go down is lost, so don't."),
            },
            [OnboardingStep.MeetGary] = new[]
            {
                new DialogueLine("linda.meetgary.01", "That over there is Gary. He'll help you grow your abilities. Go back up the stairs when you're ready for your next shift.", true),
            },
            // Your Apprenticeship (owner, 2026-11-22): she stays while you buy it, and says this once the shop has closed.
            // The id is the old third Meet Gary line's (kept for voice); "training bones" (meetgary.02) is gone.
            [OnboardingStep.Farewell] = new[]
            {
                new DialogueLine("linda.meetgary.03", "And that completes your onboarding. Congratulations! We look forward to our future together.", true),
            },
        };

        /// <summary>The step's lines in order; empty when it has none.</summary>
        public static IReadOnlyList<DialogueLine> For(OnboardingStep step) =>
            Lines.TryGetValue(step, out var lines) ? lines : None;

        /// <summary>The top-centre prompt for the step, or null when the spec gives none.</summary>
        public static string Objective(OnboardingStep step)
        {
            switch (step)
            {
                case OnboardingStep.WalkOver: return "Walk over to Linda";
                case OnboardingStep.Dig: return "Hold the left mouse button to dig";
                case OnboardingStep.PickUpBone: return "Press E to pick up the bone";
                case OnboardingStep.DepositBone: return "Set it on the portal's base";
                case OnboardingStep.GraspCoin: return "Hold F to pull the coin to you";
                case OnboardingStep.DepositCoin: return "Now the coin";
                case OnboardingStep.BreakCross: return "Punch the grave marker";
                case OnboardingStep.BreakTree: return "Punch the dead tree";
                case OnboardingStep.DepositWood: return "Take the wood to the portal";
                case OnboardingStep.CleanUp: return "Clean up after yourself: take the last branch to the portal";
                case OnboardingStep.ClockOff: return "Return to the crypt to end your shift";
                case OnboardingStep.TalkToGary: return "Talk to Gary";
                case OnboardingStep.BuyApprenticeship: return "Buy Your Apprenticeship from Gary";
                default: return null;
            }
        }

        /// <summary>
        /// Gary's one-time shop greeting, the header line of the upgrade tree the first time the shop opens in a run (the
        /// Skip path); on the onboarding path it is his first line in the dialog box instead (<see cref="GaryTree"/>).
        /// </summary>
        public const string GaryGreeting = "Ah. {name}. Linda's new one.";

        /// <summary>His name on the dialog box.</summary>
        public const string GaryName = "Gary";

        /// <summary>
        /// Gary explains the tree (owner, 2026-11-22) in the dialog box over the shop, on the onboarding path only: one
        /// after another on a timer (E closes the shop, so none waits for it); the last stays up. ASCII only.
        /// </summary>
        public static readonly IReadOnlyList<DialogueLine> GaryTree = System.Array.AsReadOnly(new[]
        {
            new DialogueLine("gary.tree.01", GaryGreeting),
            new DialogueLine("gary.tree.02", "This is the tree. Everything you can become, if you keep showing up."),
            new DialogueLine("gary.tree.03", "You pay in Power, Metal and Wood. The portal pays you; I take it back."),
            new DialogueLine("gary.tree.04", "Start with this one. Your Apprenticeship. It costs everything you have. Fitting."),
        });

        /// <summary>Replaces {name} with the sanitized player name.</summary>
        public static string Format(string text, string name) =>
            text.Replace("{name}", PlayerName.Sanitize(name));
    }
}
