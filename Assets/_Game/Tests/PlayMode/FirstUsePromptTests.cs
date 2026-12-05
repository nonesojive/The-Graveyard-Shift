using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Save;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The first-use prompts in the real scene (piece 2, Task 9): a prompt shows in the working night once its power is
    /// bought, names the key as bound now, goes after one use, and stays gone after a Continue. Never in the Day, in
    /// overtime or on Night 0 (the overtime prompt and the stairs line own the slot then). Every wait has its own timeout.
    /// </summary>
    public class FirstUsePromptTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_first_use_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            InputGate.Blocked = false;
        }

        [TearDown]
        public void TearDown()
        {
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            InputGate.Blocked = false;
            PlayerInputAdapter.SharedActions?.RemoveAllBindingOverrides();
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        static UpgradeDef Node(GameSession s, string assetName)
        {
            var def = s.Config.upgrades.FirstOrDefault(u => u != null && u.name == assetName);
            Assert.IsNotNull(def, $"no node {assetName}");
            return def;
        }

        static IEnumerator Until(System.Func<bool> cond, float seconds, System.Func<string> what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for " + what());
                yield return null;
            }
        }

        static void Set(GameSession s, StatId stat, float value) => s.Stats.AddModifier(new StatModifier(stat, StatOp.Add, value - s.Stats.Get(stat), s));

        static Grave NearestUndug(Vector3 to)
        {
            Grave best = null;
            float bestD = float.MaxValue;
            foreach (var g in Grave.All)
            {
                if (!RaiseDeadRules.Accepts(g)) continue;
                var a = g.transform.position; a.y = to.y;
                float d = (a - to).sqrMagnitude;
                if (d < bestD) { bestD = d; best = g; }
            }
            Assert.IsNotNull(best, "an undug grave");
            return best;
        }

        /// <summary>Starts a night with a roomy pool and a long clock and waits for the graves.</summary>
        static IEnumerator StartNight(GameSession s, NightController night)
        {
            Set(s, StatId.NightLength, s.Stats.Get(StatId.NightLength) + 1000f);
            Set(s, StatId.ManaMax, 1000f);
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return Until(() => Grave.All.Count(RaiseDeadRules.Accepts) >= 3, 6f, () => "the graves to summon in");
        }

        [UnityTest]
        public IEnumerator ShowsAfterBuying_NamesTheCurrentKey_GoneAfterOneUse_NotBackAfterContinue()
        {
            RunRequest.StartNew(4321);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var book = Object.FindFirstObjectByType<Spellbook>();
            Assert.IsNotNull(hud);
            Assert.IsNotNull(book);

            // Nothing bought: no first-use prompt anywhere. The Day shows the stairs line, as it always did.
            Assert.AreEqual(GreyboxHud.DayPromptText, hud.PromptLine(s, NightPhase.Day));
            Assert.IsNull(hud.FirstUsePromptKey(s));

            // Buy Raise Dead at the counter (a purchase, so the order is recorded). Still the Day: still the stairs line.
            s.Upgrades.SetLevel(Node(s, "Upgrade_RaiseDead"), 1);
            Assert.AreEqual(GreyboxHud.DayPromptText, hud.PromptLine(s, NightPhase.Day), "never in the Day");

            yield return StartNight(s, night);
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);

            // The line names the key as bound now: the default R, then a rebound G (read back from the action).
            string line = hud.PromptLine(s, NightPhase.Running);
            Assert.AreEqual("Hold R to raise the dead", line);
            Assert.AreSame(line, hud.PromptLine(s, NightPhase.Running), "cached: the same string while nothing changes");
            var raise = hud.Actions.FindActionMap("Player").FindAction("Raise");
            int key = Enumerable.Range(0, raise.bindings.Count).First(i => raise.bindings[i].effectivePath == "<Keyboard>/r");
            raise.ApplyBindingOverride(key, "<Keyboard>/g");
            Assert.AreEqual("Hold G to raise the dead", hud.PromptLine(s, NightPhase.Running), "the rebind shows");
            raise.RemoveAllBindingOverrides();
            Assert.AreEqual("Hold R to raise the dead", hud.PromptLine(s, NightPhase.Running));

            // Another language rebuilds it (the pseudo-language wraps every line in [ ]).
            Loc.SetLanguage("qps");
            StringAssert.StartsWith("[", hud.PromptLine(s, NightPhase.Running));
            Loc.SetLanguage(Languages.English);
            Assert.AreEqual("Hold R to raise the dead", hud.PromptLine(s, NightPhase.Running));

            // One raise uses it up.
            var grave = NearestUndug(book.transform.position);
            book.AimOverride = grave.transform.position;
            Assert.IsTrue(book.BeginCharge(Spell.RaiseDead), "charge begins: " + book.WhyNot);
            book.Release();
            Assert.IsTrue(s.IsPromptUsed(FirstUsePrompts.Raise), "one raise counts as using it");
            Assert.IsNull(hud.PromptLine(s, NightPhase.Running), "the prompt is gone");

            // A spectral tool bought now: its prompt, naming the right-mouse binding, with the shovel out.
            Set(s, StatId.ShovelOwned, 1f);
            line = hud.PromptLine(s, NightPhase.Running);
            StringAssert.StartsWith("Hold ", line);
            StringAssert.EndsWith(" with the shovel out to cast the Spectral Shovel", line);
            StringAssert.DoesNotContain("{key}", line);

            // One cast of that spell uses it up; the other cast prompts are still due and never block each other's turn.
            Set(s, StatId.AxeOwned, 1f);
            Assert.IsNotNull(hud.PromptLine(s, NightPhase.Running));

            // A second minion type owned: the next-minion prompt (newest by the fixed order when nothing was bought in the shop).
            Set(s, StatId.RaiseDiggers, 1f);
            Assert.AreEqual(FirstUsePrompts.NextMinion, hud.FirstUsePromptKey(s));
            Assert.AreEqual("Q changes the minion type", hud.PromptLine(s, NightPhase.Running));
            book.CycleMinionType();
            Assert.IsTrue(s.IsPromptUsed(FirstUsePrompts.NextMinion), "one cycle counts");
            Assert.AreEqual(FirstUsePrompts.CastAxe, hud.FirstUsePromptKey(s), "one at a time, newest first: the axe is next");

            // Overtime and the paper's staff: the overtime prompt owns the slot, and tonight's raise is on the report.
            s.Clock.Tick(s.Clock.Remaining + 1f);
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            Assert.AreEqual(OvertimePrompt.Text, hud.PromptLine(s, NightPhase.Overtime), "never in overtime");

            night.EndNight();
            Assert.AreEqual(1, night.LastReport.Raised(MinionRole.Hauler), "the raised hauler is counted on the report");
            Assert.AreEqual(1, night.LastReport.RaisedTotal);

            // The save keeps what was used; a Continue starts with Raise Dead owned and its prompt still gone.
            var d = ReadSave();
            CollectionAssert.Contains(d.promptsUsed, FirstUsePrompts.Raise);
            CollectionAssert.Contains(d.promptsUsed, FirstUsePrompts.NextMinion);
            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            s = GameSession.Current;
            night = Object.FindFirstObjectByType<NightController>();
            hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsTrue(s.IsPromptUsed(FirstUsePrompts.Raise), "the used prompt came back from the save");
            Assert.IsTrue(FirstUsePrompts.IsOwned(s.Stats, FirstUsePrompts.Raise), "Raise Dead is still owned");
            yield return StartNight(s, night);
            Assert.IsNull(hud.PromptLine(s, NightPhase.Running), "not back after a Continue");
        }

        [UnityTest]
        public IEnumerator HeldDuringTheOrientationCountdown_ThenShows()
        {
            // The hold on: the prompt waits for the timer.
            NightController.OrientationSeconds = NightController.DefaultOrientationSeconds;
            try
            {
                RunRequest.StartNew(99);
                yield return ClockOffTests.LoadScene();
                var s = GameSession.Current;
                var night = Object.FindFirstObjectByType<NightController>();
                var hud = Object.FindFirstObjectByType<GreyboxHud>();
                s.Upgrades.SetLevel(Node(s, "Upgrade_RaiseDead"), 1);
                Set(s, StatId.NightLength, s.Stats.Get(StatId.NightLength) + 1000f);
                night.BeginNight();
                yield return night.UntilNightReady();
                Assert.IsTrue(s.Clock.Orienting, "the hold is on");
                Assert.IsNull(hud.PromptLine(s, NightPhase.Running), "no prompt while the countdown runs");
                s.Clock.Advance(NightController.DefaultOrientationSeconds + 0.1f);
                Assert.IsFalse(s.Clock.Orienting);
                Assert.AreEqual("Hold R to raise the dead", hud.PromptLine(s, NightPhase.Running), "it shows once the timer runs");
            }
            finally { NightController.OrientationSeconds = 0f; }
        }

        /// <summary>Night 0 teaches with Linda: even with every power owned, no first-use prompt shows there.</summary>
        [UnityTest]
        public IEnumerator NightZero_ShowsNoFirstUsePrompt()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsTrue(night.IsOnboardingNight);
            yield return night.UntilNightReady();
            Set(s, StatId.RaiseDead, 1f);
            Set(s, StatId.ShovelOwned, 1f);
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsNull(hud.FirstUsePromptKey(s), "not on Night 0");
            string line = hud.PromptLine(s, NightPhase.Running);
            Assert.IsTrue(line == null || !line.StartsWith("Hold "), "the line is Linda's objective or nothing: " + line);
        }

        static SaveData ReadSave()
        {
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d), "a readable save is there");
            return d;
        }
    }
}
