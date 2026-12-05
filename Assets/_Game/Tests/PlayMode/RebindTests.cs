using System.Collections;
using System.IO;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using UnityEngine.UIElements;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Rebinding (conflict swap, save and reload, reset) on a private copy of the action asset, and the scene's HUD and
    /// adapter sharing one asset, with Esc reaching the HUD through the Pause action.
    /// </summary>
    public class RebindTests
    {
        static string AssetPath => Path.Combine(Application.dataPath, "InputSystem_Actions.inputactions");

        /// <summary>A fresh in-memory copy of the project's action asset, so no test touches the shared one.</summary>
        static InputActionAsset Copy() => InputActionAsset.FromJson(File.ReadAllText(AssetPath));

        static InputAction Act(InputActionAsset a, string name) => a.FindActionMap("Player", true).FindAction(name, true);

        static int KeyIdx(InputAction a) => Rebinding.KeyboardMouseBindings(a)[0];

        [SetUp]
        public void SetUp() => GameSettings.ResetToDefaults();

        [TearDown]
        public void TearDown() => GameSettings.ResetToDefaults();

        [Test]
        public void TheAssetHasEveryPlayerAction_OnTheOldKeys()
        {
            var a = Copy();
            void Has(string action, string path)
            {
                var act = Act(a, action);
                foreach (var b in act.bindings)
                    if (b.effectivePath == path) return;
                Assert.Fail($"{action} has no binding {path}");
            }
            Has("Interact", "<Keyboard>/e");
            Has("Grasp", "<Keyboard>/f");
            Has("Slot1", "<Keyboard>/1");
            Has("Slot2", "<Keyboard>/2");
            Has("Slot3", "<Keyboard>/3");
            Has("Slot4", "<Keyboard>/4");
            Has("CycleTool", "<Mouse>/scroll/y");
            Has("Pause", "<Keyboard>/escape");
            Has("Pause", "<Gamepad>/start");
            Assert.AreEqual("", Act(a, "Interact").interactions, "Interact is a plain press, not a Hold");
        }

        [Test]
        public void Rebind_ConflictSwaps()
        {
            var a = Copy();
            var interact = Act(a, "Interact");
            var jump = Act(a, "Jump");
            int ii = KeyIdx(interact), ji = KeyIdx(jump);
            Assert.AreEqual("<Keyboard>/e", interact.bindings[ii].effectivePath);
            Assert.AreEqual("<Keyboard>/space", jump.bindings[ji].effectivePath);

            var partner = Rebinding.Apply(interact, ii, "<Keyboard>/space");

            Assert.AreSame(jump, partner);
            Assert.AreEqual("<Keyboard>/space", interact.bindings[ii].effectivePath);
            Assert.AreEqual("<Keyboard>/e", jump.bindings[ji].effectivePath, "Jump is now on E");
        }

        [Test]
        public void Rebind_ToAFreeKey_JustMoves()
        {
            var a = Copy();
            var grasp = Act(a, "Grasp");
            Assert.IsNull(Rebinding.Apply(grasp, KeyIdx(grasp), "<Keyboard>/g"));
            Assert.AreEqual("<Keyboard>/g", grasp.bindings[KeyIdx(grasp)].effectivePath);
        }

        [Test]
        public void Rebind_SwapsInsideAComposite()
        {
            var a = Copy();
            var move = Act(a, "Move");
            var parts = Rebinding.KeyboardMouseBindings(move);
            int w = -1;
            for (int i = 0; i < parts.Length; i++) if (move.bindings[parts[i]].effectivePath == "<Keyboard>/w") w = parts[i];
            Assert.GreaterOrEqual(w, 0);
            var slot1 = Act(a, "Slot1");
            Rebinding.Apply(slot1, KeyIdx(slot1), "<Keyboard>/w");
            Assert.AreEqual("<Keyboard>/1", move.bindings[w].effectivePath, "Move's W part took Slot1's old key");
        }

        [Test]
        public void Rebind_SurvivesReload()
        {
            var a = Copy();
            var interact = Act(a, "Interact");
            Rebinding.Apply(interact, KeyIdx(interact), "<Keyboard>/space");
            Rebinding.Save(a);
            Assert.IsNotEmpty(GameSettings.BindingOverridesJson);

            GameSettings.ReloadFromPrefs(); // a restart
            var b = Copy();
            Assert.AreEqual("<Keyboard>/e", Act(b, "Interact").bindings[KeyIdx(Act(b, "Interact"))].effectivePath);
            Rebinding.Load(b);
            Assert.AreEqual("<Keyboard>/space", Act(b, "Interact").bindings[KeyIdx(Act(b, "Interact"))].effectivePath);
            Assert.AreEqual("<Keyboard>/e", Act(b, "Jump").bindings[KeyIdx(Act(b, "Jump"))].effectivePath, "the swap came back too");
        }

        [Test]
        public void Rebind_ResetAllRestoresDefaults()
        {
            var a = Copy();
            var interact = Act(a, "Interact");
            Rebinding.Apply(interact, KeyIdx(interact), "<Keyboard>/space");
            Rebinding.Save(a);

            Rebinding.ResetAll(a);

            Assert.AreEqual("<Keyboard>/e", interact.bindings[KeyIdx(interact)].effectivePath);
            Assert.AreEqual("<Keyboard>/space", Act(a, "Jump").bindings[KeyIdx(Act(a, "Jump"))].effectivePath);
            Assert.AreEqual("", GameSettings.BindingOverridesJson);
        }

        [Test]
        public void Pause_IsNotOnTheRebindList()
        {
            var a = Copy();
            Assert.IsFalse(Rebinding.CanRebind(Act(a, "Pause")));
            Assert.IsFalse(Rebinding.CanRebind(Act(a, "Look")));
            Assert.IsFalse(Rebinding.CanRebind(Act(a, "CycleTool")));
            foreach (var n in new[] { "Move", "Jump", "Sprint", "Attack", "Interact", "Grasp", "Slot1", "Slot2", "Slot3", "Slot4" })
                Assert.IsTrue(Rebinding.CanRebind(Act(a, n)), n);
        }

        [UnityTest]
        public IEnumerator Hud_AndAdapterShareOneAsset_AndEscReachesTheHudThroughPause()
        {
            yield return ClockOffTests.LoadScene();
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(adapter);
            Assert.IsNotNull(hud);
            yield return null;
            Assert.IsNotNull(adapter.Actions);
            Assert.AreSame(adapter.Actions, hud.Actions, "a rebind on one asset reaches both");

            // Esc pressed on a keyboard reaches the HUD through the Pause action (it toggles the settings panel).
            // Batch runs have no focus: let the fake keyboard's events through anyway.
            var oldBackground = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var oldEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var kb = InputSystem.AddDevice<Keyboard>("rebindtest");
            try
            {
                Assert.IsFalse(InputGate.Blocked);
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Escape));
                yield return null;
                yield return null;
                Assert.IsTrue(InputGate.Blocked, "Esc through the Pause action opened the settings panel");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Escape));
                yield return null;
                yield return null;
                Assert.IsFalse(InputGate.Blocked, "and a second Esc closed it");
            }
            finally
            {
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.RemoveDevice(kb);
                InputSystem.settings.backgroundBehavior = oldBackground;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = oldEditor;
#endif
            }
        }

        // ── fix round 1 ──

        [Test]
        public void Load_WithGarbageSavedJson_FallsBackToDefaults()
        {
            GameSettings.BindingOverridesJson = "{not json at all <<<";
            var a = Copy();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("binding overrides"));
            Assert.DoesNotThrow(() => Rebinding.Load(a));
            var interact = Act(a, "Interact");
            Assert.AreEqual("<Keyboard>/e", interact.bindings[KeyIdx(interact)].effectivePath);
            Assert.AreEqual("<Keyboard>/space", Act(a, "Jump").bindings[KeyIdx(Act(a, "Jump"))].effectivePath);
            Assert.AreEqual("", GameSettings.BindingOverridesJson, "the bad pref is cleared");
        }

        sealed class FakeKeys
        {
            public Keyboard Kb;
            InputSettings.BackgroundBehavior _bg;
#if UNITY_EDITOR
            InputSettings.EditorInputBehaviorInPlayMode _ed;
#endif
            public FakeKeys()
            {
                _bg = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
                _ed = InputSystem.settings.editorInputBehaviorInPlayMode;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Kb = InputSystem.AddDevice<Keyboard>("rebindstart");
            }
            public void Press(Key k) => InputSystem.QueueStateEvent(Kb, new KeyboardState(k));
            public void Release() => InputSystem.QueueStateEvent(Kb, new KeyboardState());
            public void Dispose()
            {
                Release();
                InputSystem.RemoveDevice(Kb);
                InputSystem.settings.backgroundBehavior = _bg;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = _ed;
#endif
            }
        }

        /// <summary>
        /// Powers, Task 3: Cast (right mouse), Raise (R) and Next minion type (Q) are Player actions on their default keys,
        /// Options' Controls tab lists a row for each, and a rebind of Raise to T is kept, survives a restart and is undone
        /// by a reset.
        /// </summary>
        [UnityTest]
        public IEnumerator TheNewPowerActions_AreListedAndRebindable()
        {
            var a = Copy();
            string[] names = { "Cast", "Raise", "NextMinionType" };
            string[] keys0 = { "<Mouse>/rightButton", "<Keyboard>/r", "<Keyboard>/q" };
            for (int i = 0; i < names.Length; i++)
            {
                var act = Act(a, names[i]);
                Assert.IsTrue(Rebinding.CanRebind(act), names[i] + " is rebindable");
                Assert.AreEqual(keys0[i], act.bindings[KeyIdx(act)].effectivePath, names[i] + "'s default");
            }

            // Options' Controls tab: a row for each, showing the action's key.
            RunRequest.StartNew(4246);
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            yield return null;
            menu.OpenOptions();
            yield return null;
            var shared = PlayerInputAdapter.SharedActions;
            Assert.IsNotNull(shared, "the scene's adapter published its asset");
            var buttons = menu.Root.Query<Button>().Build().ToList();
            for (int i = 0; i < names.Length; i++)
            {
                var act = Act(shared, names[i]);
                var row = buttons.Find(b => b.name != null && b.name.StartsWith("Opt_Bind_" + names[i] + "_"));
                Assert.IsNotNull(row, "the Controls tab lists " + names[i]);
                Assert.AreEqual(act.GetBindingDisplayString(KeyIdx(act)), row.text, names[i] + "'s row shows its key");
            }
            Assert.AreEqual("R", Act(shared, "Raise").GetBindingDisplayString(KeyIdx(Act(shared, "Raise"))));
            Assert.AreEqual("Q", Act(shared, "NextMinionType").GetBindingDisplayString(KeyIdx(Act(shared, "NextMinionType"))));
            menu.Close();
            RunRequest.Clear();
        }

        /// <summary>A rebind of Raise to T is kept, survives a restart and is undone by a reset (no scene: the fake keyboard
        /// must not re-resolve the live game's enabled actions).</summary>
        [UnityTest]
        public IEnumerator RaiseRebound_ToT_Sticks_AndResets()
        {
            var a = Copy();
            var fake = new FakeKeys();
            try
            {
                var raise = Act(a, "Raise");
                raise.actionMap.Enable();
                int idx = KeyIdx(raise);
                Rebinding.Start(raise, idx, () => { });
                yield return null;
                fake.Press(Key.T);
                yield return new WaitForSecondsRealtime(0.4f);
                fake.Release();
                yield return null;
                Assert.AreEqual("<Keyboard>/t", raise.bindings[idx].effectivePath, "Raise is on T");
                Assert.IsNotEmpty(GameSettings.BindingOverridesJson, "saved");

                GameSettings.ReloadFromPrefs(); // a restart
                var b = Copy();
                Rebinding.Load(b);
                Assert.AreEqual("<Keyboard>/t", Act(b, "Raise").bindings[KeyIdx(Act(b, "Raise"))].effectivePath, "still T after a restart");

                Rebinding.ResetAll(b);
                Assert.AreEqual("<Keyboard>/r", Act(b, "Raise").bindings[KeyIdx(Act(b, "Raise"))].effectivePath, "reset puts R back");
                Assert.AreEqual("", GameSettings.BindingOverridesJson);
            }
            finally { fake.Dispose(); }
        }

        [UnityTest]
        public IEnumerator Start_ThenEsc_CancelsAndReenablesTheAction()
        {
            var keys = new FakeKeys();
            try
            {
                var a = Copy();
                var grasp = Act(a, "Grasp");
                grasp.actionMap.Enable();
                int idx = KeyIdx(grasp), done = 0;
                Rebinding.Start(grasp, idx, () => done++);
                Assert.IsTrue(Rebinding.InProgress);
                Assert.IsFalse(grasp.enabled, "disabled while it waits");
                yield return null;
                keys.Press(Key.Escape);
                yield return null;
                yield return null;
                keys.Release();
                yield return null;
                Assert.IsFalse(Rebinding.InProgress);
                Assert.AreEqual(1, done);
                Assert.IsTrue(grasp.enabled, "enabled again after a cancel");
                Assert.AreEqual("<Keyboard>/f", grasp.bindings[idx].effectivePath, "unchanged");
                Assert.AreEqual("", GameSettings.BindingOverridesJson, "a cancel saves nothing");
            }
            finally { keys.Dispose(); }
        }

        [UnityTest]
        public IEnumerator Start_ThenAKey_BindsItAndSaves()
        {
            var keys = new FakeKeys();
            try
            {
                var a = Copy();
                var grasp = Act(a, "Grasp");
                grasp.actionMap.Enable();
                int idx = KeyIdx(grasp), done = 0;
                Rebinding.Start(grasp, idx, () => done++);
                yield return null;
                keys.Press(Key.G);
                yield return new WaitForSecondsRealtime(0.4f);
                keys.Release();
                yield return null;
                Assert.IsFalse(Rebinding.InProgress);
                Assert.AreEqual(1, done);
                Assert.IsTrue(grasp.enabled);
                Assert.AreEqual("<Keyboard>/g", grasp.bindings[idx].effectivePath);
                Assert.IsNotEmpty(GameSettings.BindingOverridesJson, "saved");
            }
            finally { keys.Dispose(); }
        }

        [UnityTest]
        public IEnumerator SecondStart_CancelsTheFirst_NeverLeavesAnActionDisabled()
        {
            var keys = new FakeKeys();
            try
            {
                var a = Copy();
                var grasp = Act(a, "Grasp");
                var jump = Act(a, "Jump");
                grasp.actionMap.Enable();
                int first = 0, second = 0;
                Rebinding.Start(grasp, KeyIdx(grasp), () => first++);
                Rebinding.Start(jump, KeyIdx(jump), () => second++);
                Assert.AreEqual(1, first, "the first rebind was cancelled (its onDone ran)");
                Assert.IsTrue(grasp.enabled, "and its action is enabled again");
                Assert.IsTrue(Rebinding.InProgress, "the second is the one waiting");
                Assert.IsFalse(jump.enabled);
                yield return null;
                keys.Press(Key.Escape);
                yield return null;
                yield return null;
                keys.Release();
                yield return null;
                Assert.AreEqual(1, second);
                Assert.IsFalse(Rebinding.InProgress);
                Assert.IsTrue(jump.enabled);
                Assert.IsTrue(grasp.enabled);
            }
            finally { keys.Dispose(); }
        }
    }
}




