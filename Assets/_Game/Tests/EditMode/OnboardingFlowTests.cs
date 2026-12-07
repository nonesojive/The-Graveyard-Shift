using System;
using System.Collections.Generic;
using GraveyardShift.Core.Onboarding;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    [Ignore("redone after the map and core loop are stable")]
    public class OnboardingFlowTests
    {
        static void Run(OnboardingFlow f, params OnboardingStep[] steps)
        {
            foreach (var s in steps) f.Complete(s);
        }

        [Test]
        public void Steps_RunInOrder()
        {
            var f = new OnboardingFlow();
            var seen = new List<(OnboardingStep, OnboardingStep)>();
            f.StepChanged += (a, b) => seen.Add((a, b));
            Assert.AreEqual(OnboardingStep.Arrival, f.Current);
            for (var s = OnboardingStep.Arrival; s < OnboardingStep.Done; s++)
            {
                Assert.AreEqual(s, f.Current);
                f.Complete(s);
                Assert.IsTrue(f.IsDone(s));
            }
            Assert.AreEqual(OnboardingStep.Done, f.Current);
            Assert.AreEqual(18, seen.Count);
            Assert.AreEqual((OnboardingStep.Arrival, OnboardingStep.Terms), seen[0]);
            // The Grasp (owner's playtest, 2026-11-27): after the bone is in, the coin comes by the Grasp.
            Assert.AreEqual((OnboardingStep.DepositBone, OnboardingStep.GraspCoin), seen[5]);
            Assert.AreEqual((OnboardingStep.GraspCoin, OnboardingStep.DepositCoin), seen[6]);
            // Your Apprenticeship (owner, 2026-11-22): after Meet Gary, talk to him, buy it, Linda's farewell, then Done.
            Assert.AreEqual((OnboardingStep.MeetGary, OnboardingStep.TalkToGary), seen[14]);
            Assert.AreEqual((OnboardingStep.TalkToGary, OnboardingStep.BuyApprenticeship), seen[15]);
            Assert.AreEqual((OnboardingStep.BuyApprenticeship, OnboardingStep.Farewell), seen[16]);
            Assert.AreEqual((OnboardingStep.Farewell, OnboardingStep.Done), seen[17]);
        }

        [Test]
        public void LaterStepDoneEarly_IsSkipped()
        {
            var f = new OnboardingFlow();
            Run(f, OnboardingStep.Arrival, OnboardingStep.Terms, OnboardingStep.WalkOver);
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
            f.Complete(OnboardingStep.BreakCross);
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
            Assert.IsTrue(f.IsDone(OnboardingStep.BreakCross));
            Run(f, OnboardingStep.Dig, OnboardingStep.PickUpBone, OnboardingStep.DepositBone, OnboardingStep.GraspCoin, OnboardingStep.DepositCoin);
            Assert.AreEqual(OnboardingStep.BreakTree, f.Current);
        }

        [Test]
        public void DepositBeforePickUp_CompletesBoth()
        {
            var f = new OnboardingFlow();
            Run(f, OnboardingStep.Arrival, OnboardingStep.Terms, OnboardingStep.WalkOver, OnboardingStep.Dig);
            Assert.AreEqual(OnboardingStep.PickUpBone, f.Current);
            f.Complete(OnboardingStep.DepositBone);
            Assert.AreEqual(OnboardingStep.PickUpBone, f.Current);
            f.Complete(OnboardingStep.PickUpBone);
            Assert.AreEqual(OnboardingStep.GraspCoin, f.Current, "the Grasp's step (2026-11-27) comes before the coin");
            Assert.IsTrue(f.IsDone(OnboardingStep.DepositBone));
        }

        [Test]
        public void GraspStep_HasLindasLineAndAnObjective_AndCanBeDoneEarly()
        {
            var lines = OnboardingLines.For(OnboardingStep.GraspCoin);
            Assert.AreEqual(1, lines.Count);
            Assert.AreEqual("linda.graspcoin.01", lines[0].Id);
            StringAssert.Contains("Hold F", lines[0].Text);
            StringAssert.Contains("F", OnboardingLines.Objective(OnboardingStep.GraspCoin));
            var f = new OnboardingFlow();
            Run(f, OnboardingStep.Arrival, OnboardingStep.Terms, OnboardingStep.WalkOver, OnboardingStep.Dig);
            f.Complete(OnboardingStep.GraspCoin); // a Grasp catch while the bone is still to pick up
            Assert.IsTrue(f.IsDone(OnboardingStep.GraspCoin));
            Run(f, OnboardingStep.PickUpBone, OnboardingStep.DepositBone);
            Assert.AreEqual(OnboardingStep.DepositCoin, f.Current, "skipped when reached");
        }

        [Test]
        public void GatedSteps_IgnoreEarlyCompletion()
        {
            var f = new OnboardingFlow();
            Run(f, OnboardingStep.Arrival, OnboardingStep.Terms, OnboardingStep.WalkOver);
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
            f.Complete(OnboardingStep.Dawn);
            f.Complete(OnboardingStep.ClockOff);
            f.Complete(OnboardingStep.MeetGary);
            f.Complete(OnboardingStep.TalkToGary);
            f.Complete(OnboardingStep.BuyApprenticeship);
            f.Complete(OnboardingStep.Farewell);
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
            Assert.IsFalse(f.IsDone(OnboardingStep.BuyApprenticeship));
            Assert.IsFalse(f.IsDone(OnboardingStep.Farewell));
            Assert.IsFalse(f.IsDone(OnboardingStep.Dawn));
            Assert.IsFalse(f.IsDone(OnboardingStep.ClockOff));
            Assert.IsFalse(f.IsDone(OnboardingStep.MeetGary));
        }

        [Test]
        public void EarlierOrDoneStep_IsNoOp()
        {
            var f = new OnboardingFlow();
            Run(f, OnboardingStep.Arrival, OnboardingStep.Terms);
            int changes = 0;
            f.StepChanged += (a, b) => changes++;
            f.Complete(OnboardingStep.Arrival);
            f.Complete(OnboardingStep.WalkOver);
            f.Complete(OnboardingStep.WalkOver);
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void LineIds_AreUniqueAndPrefixed()
        {
            var ids = new HashSet<string>();
            void Check(DialogueLine l)
            {
                Assert.IsTrue(l.Id.StartsWith("linda."), l.Id);
                Assert.IsTrue(ids.Add(l.Id), "duplicate " + l.Id);
                Assert.IsFalse(string.IsNullOrEmpty(l.Text), l.Id);
            }
            for (var s = OnboardingStep.Arrival; s <= OnboardingStep.Done; s++)
                foreach (var l in OnboardingLines.For(s)) Check(l);
            Check(OnboardingLines.NotYet);
            Check(OnboardingLines.Keen);
            Assert.AreEqual("Not yet, hon.", OnboardingLines.NotYet.Text);
            Assert.AreEqual("linda.stairs.notyet", OnboardingLines.NotYet.Id);
            Assert.AreEqual("linda.wood.keen", OnboardingLines.Keen.Id);
            Assert.IsTrue(ids.Contains(OnboardingLines.NameStickerAfter));
        }

        [Test]
        public void EveryStepBeforeDone_HasLinesOrAnObjective()
        {
            for (var s = OnboardingStep.Arrival; s < OnboardingStep.Done; s++)
                Assert.IsTrue(OnboardingLines.For(s).Count > 0 || OnboardingLines.Objective(s) != null, s.ToString());
            Assert.AreEqual(0, OnboardingLines.For(OnboardingStep.Done).Count);
            Assert.IsNull(OnboardingLines.Objective(OnboardingStep.Terms));
            Assert.AreEqual("Walk over to Linda", OnboardingLines.Objective(OnboardingStep.WalkOver));
        }

        [Test]
        public void WaitsForE_OnlyArrivalTermsAndMeetGary()
        {
            for (var s = OnboardingStep.Arrival; s <= OnboardingStep.Done; s++)
            {
                bool expect = s == OnboardingStep.Arrival || s == OnboardingStep.Terms || s == OnboardingStep.MeetGary || s == OnboardingStep.Farewell;
                foreach (var l in OnboardingLines.For(s)) Assert.AreEqual(expect, l.WaitsForE, l.Id);
            }
            Assert.IsFalse(OnboardingLines.NotYet.WaitsForE);
            Assert.IsFalse(OnboardingLines.Keen.WaitsForE);
        }

        /// <summary>Owner, 2026-11-22: Linda stays for the purchase and says her closing line after the shop closes.</summary>
        [Test]
        public void MeetGary_HasNoTrainingBones_AndTheFarewellComesLast()
        {
            var meet = OnboardingLines.For(OnboardingStep.MeetGary);
            Assert.AreEqual(1, meet.Count, "only her introduction of Gary");
            Assert.AreEqual("linda.meetgary.01", meet[0].Id);
            for (var s = OnboardingStep.Arrival; s <= OnboardingStep.Done; s++)
                foreach (var l in OnboardingLines.For(s))
                    StringAssert.DoesNotContain("Training bones", l.Text, l.Id);
            var bye = OnboardingLines.For(OnboardingStep.Farewell);
            Assert.AreEqual(1, bye.Count);
            Assert.AreEqual("linda.meetgary.03", bye[0].Id, "the old id, kept for voice");
            Assert.AreEqual("And that completes your onboarding. Congratulations! We look forward to our future together.", bye[0].Text);
            Assert.AreEqual(0, OnboardingLines.For(OnboardingStep.TalkToGary).Count);
            Assert.AreEqual(0, OnboardingLines.For(OnboardingStep.BuyApprenticeship).Count);
            Assert.AreEqual("Talk to Gary", OnboardingLines.Objective(OnboardingStep.TalkToGary));
            Assert.IsNotNull(OnboardingLines.Objective(OnboardingStep.BuyApprenticeship));
            Assert.IsNull(OnboardingLines.Objective(OnboardingStep.Farewell));
        }

        /// <summary>Gary explains the tree: four lines, ids gary.tree.nn, the greeting first, none waiting for E, ASCII.</summary>
        [Test]
        public void GaryTreeLines_GreetFirst_IdsAndAscii()
        {
            var lines = OnboardingLines.GaryTree;
            Assert.AreEqual(4, lines.Count);
            var ids = new HashSet<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                Assert.AreEqual($"gary.tree.{i + 1:00}", lines[i].Id);
                Assert.IsTrue(ids.Add(lines[i].Id));
                Assert.IsFalse(lines[i].WaitsForE, "E closes the shop: his lines run on a timer");
                Assert.LessOrEqual(lines[i].Text.Length, 160, lines[i].Id);
                foreach (char c in lines[i].Text) Assert.Less(c, 128, lines[i].Id);
            }
            Assert.AreEqual(OnboardingLines.GaryGreeting, lines[0].Text, "his greeting is his first line on this path");
            Assert.AreEqual("Ah. Sam. Linda's new one.", OnboardingLines.Format(lines[0].Text, "Sam"));
            StringAssert.Contains("Your Apprenticeship", lines[3].Text);
            Assert.AreEqual("Gary", OnboardingLines.GaryName);
        }

        [Test]
        public void Format_ReplacesName_AndSanitizes()
        {
            Assert.AreEqual("OK, Bob, go", OnboardingLines.Format("OK, {name}, go", "Bob"));
            Assert.AreEqual("OK, ix, go", OnboardingLines.Format("OK, {name}, go", "<i>x"));
            Assert.AreEqual("hi " + PlayerName.Default, OnboardingLines.Format("hi {name}", ""));
        }

        [Test]
        public void CopyUsesTheFullCompanyName()
        {
            bool found = false;
            foreach (var l in OnboardingLines.For(OnboardingStep.Arrival))
                if (l.Text.Contains("Afterlife Necromancer Industries")) found = true;
            Assert.IsTrue(found);
        }

        [Test]
        public void NoLineIsLongerThan160Characters_AndAllAscii()
        {
            void Check(DialogueLine l)
            {
                Assert.LessOrEqual(l.Text.Length, 160, l.Id);
                foreach (char c in l.Text) Assert.Less(c, 128, l.Id);
            }
            for (var s = OnboardingStep.Arrival; s <= OnboardingStep.Done; s++)
                foreach (var l in OnboardingLines.For(s)) Check(l);
            Check(OnboardingLines.NotYet);
            Check(OnboardingLines.Keen);
        }
    }
}
