using System.Collections;
using System.IO;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The Esc menu, the shared confirm dialog and the Options screen in the real scene (title/save/options Task 5).
    /// </summary>
    public class PauseMenuTests
    {
        string _folder;
        string _loadedScene;
        float _sensitivity;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_pause_menu_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            _loadedScene = null;
            _sensitivity = GameSettings.MouseSensitivity;
            PauseMenu.SceneLoader = name => _loadedScene = name; // no real scene change in a test
            PauseMenu.ForceWebGL = null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            PauseMenu.SceneLoader = null;
            PauseMenu.ForceWebGL = null;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            GameSettings.MouseSensitivity = _sensitivity;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        static void Press(VisualElement button)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        static string SaveText() => File.ReadAllText(Path.Combine(SaveStore.PathOverride, "save.json"));

        static readonly System.Reflection.FieldInfo ShopField =
            typeof(GreyboxHud).GetField("_shopOpen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        [UnityTest]
        public IEnumerator Esc_ClosesShopFirst_ThenOpensMenu()
        {
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var menu = PauseMenu.Active;
            Assert.IsNotNull(menu, "the scene has the Esc menu");
            Assert.IsNotNull(ShopField, "GreyboxHud._shopOpen was renamed");
            Assert.IsFalse(menu.IsOpen);

            // The shop first.
            ShopField.SetValue(hud, true);
            hud.OnPausePressed();
            Assert.IsFalse(hud.ShopOpen, "Esc closes the shop");
            Assert.IsFalse(menu.IsOpen, "...and nothing more");

            // Then, with nothing open, the menu.
            hud.OnPausePressed();
            Assert.IsTrue(menu.IsOpen, "Esc with nothing open opens the menu");
            yield return null;
            Assert.IsTrue(InputGate.Blocked, "the pointer is freed while the menu is up");

            // Options: Esc closes the options first, the menu stays.
            menu.OpenOptions();
            Assert.IsTrue(menu.OptionsOpen);
            yield return null;
            hud.OnPausePressed();
            Assert.IsFalse(menu.OptionsOpen, "Esc closes the options first");
            Assert.IsTrue(menu.IsOpen, "the menu is still up");
            yield return null;
            hud.OnPausePressed();
            Assert.IsFalse(menu.IsOpen, "Esc toggles the menu shut");
            Assert.AreEqual(1f, Time.timeScale);

            // The report (paper) comes first, too.
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            night.EndNight();
            var mailman = Object.FindFirstObjectByType<Mailman>();
            Object.FindFirstObjectByType<FirstPersonMotor>().Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsTrue(night.TakeReport());
            hud.OnPausePressed();
            Assert.IsFalse(night.ReportOpen, "Esc closes the paper first");
            Assert.IsFalse(menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator Menu_PausesTimerAndMinions_ResumeRestoresLock()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var menu = PauseMenu.Active;
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);

            menu.Open();
            yield return null;
            Assert.AreEqual(0f, Time.timeScale, "the game is frozen");
            float remaining = s.Clock.Remaining;
            var brains = Object.FindObjectsByType<GraveyardShift.Gameplay.Minions.MinionBrain>(FindObjectsSortMode.None);
            var at = new Vector3[brains.Length];
            for (int i = 0; i < brains.Length; i++) at[i] = brains[i].transform.position;
            for (int i = 0; i < 30; i++) yield return null;
            Assert.AreEqual(remaining, s.Clock.Remaining, 1e-4f, "the timer does not run while the menu is open");
            for (int i = 0; i < brains.Length; i++)
                Assert.AreEqual(at[i], brains[i].transform.position, "minion " + i + " stands still");
            Assert.IsTrue(InputGate.Blocked);

            Press(menu.ResumeButton);
            Assert.IsFalse(menu.IsOpen, "Resume closes the menu");
            Assert.AreEqual(1f, Time.timeScale, "Resume restores time");
            yield return null;
            yield return null;
            Assert.IsFalse(InputGate.Blocked, "Resume gives the lock back");
            Assert.Less(s.Clock.Remaining, remaining, "the timer runs again");
        }

        [UnityTest]
        public IEnumerator ReturnMidNight_AsksFirst()
        {
            RunRequest.StartNew(4242);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            var menu = PauseMenu.Active;
            Assert.IsTrue(SaveStore.Exists, "a new shift writes its save at once");
            string before = SaveText();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;

            menu.Open();
            menu.ReturnToMenu();
            Assert.IsTrue(ConfirmDialog.IsShowing(menu.Root), "mid-night the menu asks first");
            Assert.AreEqual(Loc.Get("menu.pause.leave"), ConfirmDialog.Text(menu.Root));
            Assert.IsNull(_loadedScene, "nothing has been left yet");
            Assert.AreEqual(before, SaveText(), "no save is written while it asks");
            Assert.IsTrue(menu.IsOpen);

            // No keeps the night.
            Press(menu.Root.Q<Button>(ConfirmDialog.NoName));
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root));
            Assert.IsNull(_loadedScene);
            Assert.IsTrue(menu.IsOpen);

            // Yes leaves, and still writes nothing (mid-night).
            menu.ReturnToMenu();
            Press(menu.Root.Q<Button>(ConfirmDialog.YesName));
            Assert.IsNotNull(_loadedScene, "yes leaves");
            Assert.AreEqual(Application.CanStreamedLevelBeLoaded("Title") ? "Title" : "Graveyard", _loadedScene);
            Assert.AreEqual(before, SaveText(), "leaving mid-night saves nothing");
            Assert.AreEqual(1f, Time.timeScale, "time is restored before the scene changes");
            Assert.IsFalse(menu.IsOpen);
        }

        static void Cancel(VisualElement target)
        {
            using var e = NavigationCancelEvent.GetPooled();
            e.target = target;
            target.SendEvent(e);
        }

        /// <summary>
        /// Esc reaches the game as the HUD's Pause action and as the UI cancel event. With a question up, both on one frame
        /// answer it once, in either order: the question closes and the menu / Options stay open.
        /// </summary>
        [UnityTest]
        public IEnumerator EscTwice_OnOneFrame_WithAQuestionUp_OnlyAnswersIt()
        {
            RunRequest.StartNew(4244);
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var night = Object.FindFirstObjectByType<NightController>();
            var menu = PauseMenu.Active;
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            menu.Open();
            yield return null;

            // The menu's own question, cancel event first.
            menu.ReturnToMenu();
            yield return null;
            Assert.IsTrue(ConfirmDialog.IsShowing(menu.Root));
            Cancel(menu.Root.Q<Button>(ConfirmDialog.NoName));
            hud.OnPausePressed();
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root), "the question is answered");
            Assert.IsTrue(menu.IsOpen, "cancel then Pause: the menu stays open");
            yield return null;

            // Pause first, then the cancel event.
            menu.ReturnToMenu();
            yield return null;
            hud.OnPausePressed();
            Cancel(menu.Root.Q<Button>(ConfirmDialog.NoName) ?? menu.Root.Q<Button>(PauseMenu.ResumeName));
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root));
            Assert.IsTrue(menu.IsOpen, "Pause then cancel: the menu stays open");
            yield return null;

            // Options' own question (Reset to defaults), both orders.
            menu.OpenOptions();
            yield return null;
            Press(menu.Root.Q<Button>("Opt_Reset"));
            yield return null;
            Assert.IsTrue(ConfirmDialog.IsShowing(menu.Root));
            Cancel(menu.Root.Q<Button>(ConfirmDialog.NoName));
            hud.OnPausePressed();
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root));
            Assert.IsTrue(menu.OptionsOpen, "cancel then Pause: Options stays open");
            yield return null;
            Press(menu.Root.Q<Button>("Opt_Reset"));
            yield return null;
            hud.OnPausePressed();
            Cancel(menu.Options.Root);
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root));
            Assert.IsTrue(menu.OptionsOpen, "Pause then cancel: Options stays open");
            Assert.IsTrue(menu.IsOpen);
        }

        /// <summary>
        /// Esc ends a rebind in the Input System update (clearing the Options view's own flag) and then arrives as a UI cancel
        /// event and the Pause action on the same frame: it must only cancel the rebind, never also close Options.
        /// </summary>
        [UnityTest]
        public IEnumerator EscThatCancelsARebind_DoesNotAlsoCloseOptions()
        {
            RunRequest.StartNew(4245);
            yield return ClockOffTests.LoadScene();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var menu = PauseMenu.Active;
            menu.Open();
            yield return null;
            menu.OpenOptions();
            yield return null;
            Assert.IsTrue(menu.OptionsOpen);

            for (int order = 0; order < 2; order++)
            {
                var bind = menu.Root.Query<Button>().Build().ToList().Find(b => b.name != null && b.name.StartsWith("Opt_Bind_Grasp_"));
                Assert.IsNotNull(bind, "the Controls tab has the Grasp binding");
                Press(bind);
                yield return null;
                Assert.IsTrue(Rebinding.InProgress, "a rebind is waiting");
                Assert.IsTrue(menu.Options.IsRebinding);

                // One frame: the rebind ends first (Input System update), then the UI cancel event and the Pause action.
                Rebinding.Cancel();
                Assert.IsFalse(menu.Options.IsRebinding, "the view's own flag is already clear");
                if (order == 0) { Cancel(menu.Options.Root); hud.OnPausePressed(); }
                else { hud.OnPausePressed(); Cancel(menu.Options.Root); }
                Assert.IsTrue(menu.OptionsOpen, "the Esc only cancelled the rebind (order " + order + ")");
                Assert.IsTrue(menu.IsOpen);
                yield return null;
                yield return null; // a later frame: Esc again does step back
            }
            hud.OnPausePressed();
            Assert.IsFalse(menu.OptionsOpen, "an ordinary Esc closes Options");
            Assert.IsTrue(menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator ReturnInDay_SavesAndLeaves()
        {
            RunRequest.StartNew(4243);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var menu = PauseMenu.Active;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            s.Wallet.Add(new Core.Economy.ResourceSet(77, 0, 0));
            string before = SaveText();

            menu.Open();
            menu.ReturnToMenu();
            Assert.IsFalse(ConfirmDialog.IsShowing(menu.Root), "no question in the Day");
            Assert.IsNotNull(_loadedScene, "it leaves at once");
            Assert.AreNotEqual(before, SaveText(), "the Day's state was saved on the way out");
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(77d, d.walletCurrent[(int)Core.Economy.Resource.Power], 1e-6);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Options_ChangeSensitivity_AppliesAndPersists()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            menu.OpenOptions();
            yield return null;
            var slider = menu.Root.Q<Slider>("Opt_Sensitivity");
            Assert.IsNotNull(slider, "the controls tab has a sensitivity slider");

            float target = Mathf.Abs(_sensitivity - 2.5f) < 0.01f ? 3f : 2.5f;
            slider.value = target;
            Assert.AreEqual(target, GameSettings.MouseSensitivity, 1e-4f, "applied live while dragging");
            Assert.AreNotEqual(target, PlayerPrefs.GetFloat("gs.sensitivity", -1f), "...but PlayerPrefs is not rewritten on every tick");

            menu.Options.Close();
            Assert.AreEqual(target, PlayerPrefs.GetFloat("gs.sensitivity", -1f), 1e-4f, "closing persists it");
            GameSettings.ReloadFromPrefs();
            Assert.AreEqual(target, GameSettings.MouseSensitivity, 1e-4f, "and it survives a reload from the prefs");
        }

        [UnityTest]
        public IEnumerator QuitHiddenOnWebGL()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            PauseMenu.ForceWebGL = true;
            menu.Open();
            Assert.AreEqual(DisplayStyle.None, menu.QuitButton.style.display.value, "Quit is hidden in the browser");
            menu.Close();
            PauseMenu.ForceWebGL = false;
            menu.Open();
            Assert.AreNotEqual(DisplayStyle.None, menu.QuitButton.style.display.value, "Quit shows on Windows");
            menu.Close();
        }

        [UnityTest]
        public IEnumerator Options_EveryTabBuilds_AndWindowsGraphicsAreGated()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            menu.OpenOptions();
            yield return null;
            var opt = menu.Options;
            Assert.AreEqual(4, opt.TabCount);
            for (int i = 0; i < opt.TabCount; i++)
            {
                opt.SelectTab(i);
                yield return null;
            }
            // Every control takes focus (arrows / Tab / Enter and the gamepad reach it through UI Toolkit navigation).
            foreach (var b in opt.Root.Query<Button>().ToList()) Assert.IsTrue(b.focusable, "button " + b.name + " is focusable");
            foreach (var sl in opt.Root.Query<Slider>().ToList()) Assert.IsTrue(sl.focusable, "slider " + sl.name + " is focusable");
            Assert.IsNotNull(opt.Root.Query<Button>().Where(b => b.name.StartsWith("Opt_Bind_Interact")).First(), "a row per key binding");
            Assert.IsNotNull(menu.Root.Q<Slider>("Opt_Brightness"));
            Assert.IsNotNull(menu.Root.Q<Slider>("Opt_Master"));
            Assert.IsNotNull(menu.Root.Q<Button>("Opt_ShakeToggle"));
            Assert.IsNotNull(menu.Root.Q<Button>("Opt_Reset"));
            menu.Close();
        }

        /// <summary>The menus' font (Task 6 fix round 1): the Esc menu, its Options and its question are in IM Fell English.</summary>
        [UnityTest]
        public IEnumerator Menu_Options_AndConfirm_UseTheMenuFont()
        {
            yield return ClockOffTests.LoadScene();
            var menu = PauseMenu.Active;
            menu.Open();
            yield return null;
            Assert.AreEqual(MenuFontName, FontOf(menu.ResumeButton), "the Esc menu's buttons");
            Assert.AreEqual(MenuFontName, FontOf(menu.Root.Q<Label>(className: "gs-title")), "the Esc menu's heading");

            menu.OpenOptions();
            yield return null;
            Assert.AreEqual(MenuFontName, FontOf(menu.Options.Root.Q<Label>()), "an Options label");
            Assert.AreEqual(MenuFontName, FontOf(menu.Options.Root.Q<Button>()), "an Options tab");
            menu.Options.Close();

            ConfirmDialog.Show(menu.Root, PauseMenu.LeaveText, "Leave", "Stay", null);
            yield return null;
            Assert.AreEqual(MenuFontName, FontOf(menu.Root.Q<Label>(ConfirmDialog.TextName)), "the question");
            Assert.AreEqual(MenuFontName, FontOf(menu.Root.Q<Button>(ConfirmDialog.NoName)), "its buttons");
            ConfirmDialog.Dismiss(menu.Root);
            menu.Close();
        }

        internal const string MenuFontName = "FA_IMFellEnglish";

        /// <summary>The font asset a text element is drawn with (its name), or "default".</summary>
        internal static string FontOf(VisualElement e)
        {
            Assert.IsNotNull(e, "no element to read the font of");
            var def = e.resolvedStyle.unityFontDefinition;
            if (def.fontAsset != null) return def.fontAsset.name;
            return def.font != null ? def.font.name : "default";
        }
    }
}
