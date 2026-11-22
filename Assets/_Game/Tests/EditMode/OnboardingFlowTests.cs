using System;
using System.Collections.Generic;
using GraveyardShift.Core.Onboarding;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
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
            Assert.AreEqual(14, seen.Count);
            Assert.AreEqual((OnboardingStep.Arrival, OnboardingStep.Terms), seen[0]);
            Assert.AreEqual((OnboardingStep.MeetGary, OnboardingStep.Done), seen[13]);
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
            Run(f, OnboardingStep.Dig, OnboardingStep.PickUpBone, OnboardingStep.DepositBone, OnboardingStep.DepositCoin);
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
            Assert.AreEqual(OnboardingStep.DepositCoin, f.Current);
            Assert.IsTrue(f.IsDone(OnboardingStep.DepositBone));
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
            Assert.AreEqual(OnboardingStep.Dig, f.Current);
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
                bool expect = s == OnboardingStep.Arrival || s == OnboardingStep.Terms || s == OnboardingStep.MeetGary;
                foreach (var l in OnboardingLines.For(s)) Assert.AreEqual(expect, l.WaitsForE, l.Id);
            }
            Assert.IsFalse(OnboardingLines.NotYet.WaitsForE);
            Assert.IsFalse(OnboardingLines.Keen.WaitsForE);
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
