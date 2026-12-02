using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Finds text that does not fit where it sits (localization Task 9): a visible <see cref="TextElement"/> whose text,
    /// measured at the element's own width, is bigger than its content box, or whose box pokes out of an ancestor
    /// (sideways anywhere; downwards unless a scroll view lets it scroll). Used on every converted screen, in English
    /// and in the pseudo-language, which is padded to 1.4x of English.
    /// </summary>
    public static class TextFit
    {
        /// <summary>Slack in pixels: rounding and sub-pixel layout are not overflow.</summary>
        public const float Slack = 1f;

        /// <summary>Text that is a name and not table text: the game's logo, drawn in its own font and never translated.</summary>
        static bool Exempt(TextElement e) => e.ClassListContains("gs-title-logo-line");

        /// <summary><c>"&lt;path&gt;: &lt;text&gt;"</c> for each text that overflows, under <paramref name="root"/>.</summary>
        public static IEnumerable<string> Overflows(VisualElement root) => Scan(root, false);

        /// <summary>Like <see cref="Overflows"/> with the reason (needed vs available sizes) added after the text.</summary>
        public static IEnumerable<string> OverflowsWithReason(VisualElement root) => Scan(root, true);

        static List<string> Scan(VisualElement root, bool reason)
        {
            var found = new List<string>();
            if (root == null) return found;
            foreach (var e in root.Query<TextElement>().ToList())
            {
                if (string.IsNullOrEmpty(e.text) || Exempt(e) || !Visible(e)) continue;
                if (e.GetFirstAncestorOfType<TextField>() != null) continue; // what the player typed is not ours to fit
                string why = Why(e);
                if (why != null) found.Add(Path(root, e) + ": " + e.text.Replace('\n', ' ') + (reason ? "  [" + why + "]" : ""));
            }
            return found;
        }

        static bool Visible(VisualElement e)
        {
            if (e.resolvedStyle.visibility == Visibility.Hidden) return false;
            for (var v = e; v != null; v = v.hierarchy.parent)
            {
                if (v.resolvedStyle.display == DisplayStyle.None) return false;
                if (v.resolvedStyle.opacity <= 0.01f && v != e) return false;
            }
            var l = e.layout;
            return !float.IsNaN(l.width) && !float.IsNaN(l.height);
        }

        /// <summary>Null when the text fits; else what is wrong.</summary>
        static string Why(TextElement e)
        {
            var cr = e.contentRect;
            bool wraps = e.resolvedStyle.whiteSpace == WhiteSpace.Normal;
            // On one line: its width is what must fit (a wrapping element too: a line that fits wraps to nothing).
            Vector2 need = e.MeasureTextSize(e.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            if (wraps && need.x > cr.width + Slack)
            {
                // It wraps: its height at its width is its line count, and that must fit the element's own box.
                need = e.MeasureTextSize(e.text, cr.width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined);
            }
            else if (need.x > cr.width + Slack) return $"text {need.x:0} wide, room {cr.width:0}";
            else wraps = false;
            if (need.x > cr.width + Slack) return $"text {need.x:0} wide, room {cr.width:0}";
            if (wraps)
            {
                // A wrapped text's height is its line count: it must fit the element's own box (the line box may use the padding).
                var rs = e.resolvedStyle;
                float room = e.layout.height - rs.borderTopWidth - rs.borderBottomWidth;
                if (need.y > room + Slack) return $"text {need.y:0} tall, room {room:0}";
            }

            // The box itself must sit inside every ancestor sideways, and downwards too unless a scroll view holds it.
            var b = e.worldBound;
            bool scrolled = e.GetFirstAncestorOfType<ScrollView>() != null;
            for (var a = e.hierarchy.parent; a != null; a = a.hierarchy.parent)
            {
                var p = a.worldBound;
                if (p.width <= 0 || float.IsNaN(p.width)) continue;
                if (b.xMin < p.xMin - Slack || b.xMax > p.xMax + Slack)
                    return $"box x {b.xMin:0}..{b.xMax:0} outside '{a.name}' {p.xMin:0}..{p.xMax:0}";
                if (!scrolled && (b.yMin < p.yMin - Slack || b.yMax > p.yMax + Slack))
                    return $"box y {b.yMin:0}..{b.yMax:0} outside '{a.name}' {p.yMin:0}..{p.yMax:0}";
            }
            return null;
        }

        static string Path(VisualElement root, VisualElement e)
        {
            var parts = new List<string>();
            for (var v = e; v != null && v != root; v = v.hierarchy.parent)
                parts.Add(string.IsNullOrEmpty(v.name) ? v.GetType().Name : v.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }

    /// <summary>
    /// Every converted screen fits its text in the pseudo-language (<c>qps</c>: every line wrapped in [ ], accented and
    /// padded to 1.4x) and in English, at 1280x720 and 1920x1080 (localization Task 9). The screens: the title, its two
    /// questions, Options (each tab), the feedback form, the Esc menu, its question, the Day and overtime prompts.
    /// <para>Screen size: the shared panel (<c>PS_UpgradeTree</c>, scale with screen size, 1280x720 reference) is pointed
    /// at a RenderTexture of the case's size for the run, which is how batch mode (no game view) gets a panel of a known
    /// size; put back afterwards. Both sizes are 16:9, so the panel's scale is 1 and 1.5 and the layout in panel units is
    /// the same: the second case proves the scaling, the first is the real one.</para>
    /// Screenshots of each screen in <c>qps</c> at 1280x720 go to <c>Review/loc/qps_*.png</c> (git-ignored).
    /// </summary>
    public class TextFitTests
    {
        const string TitleScene = "Assets/_Game/Scenes/Title.unity";
        const string PanelPath = "Assets/_Game/Data/UI/PS_UpgradeTree.asset";
        const string Pseudo = "qps";

        string _folder;
        EditionKind _edition;
        PanelSettings _panel;
        RenderTexture _rt;
        RenderTexture _oldTarget;
        bool _oldClear;
        Color _oldClearValue;
        readonly List<string> _found = new List<string>();
        string _shotDir;
        Texture2D _back;

        [SetUp]
        public void SetUp()
        {
            Loc.SetLanguage(Languages.English);
            _folder = Path.Combine(Path.GetTempPath(), "gs_textfit_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
            _edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            TitleScreen.ForceWebGL = null;
            TitleScreen.SceneLoader = name => { };
            PauseMenu.SceneLoader = name => { };
            _found.Clear();
            _shotDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "loc");
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(Languages.English);
            TitleScreen.SceneLoader = null;
            TitleScreen.ForceWebGL = null;
            PauseMenu.SceneLoader = null;
            Edition.Current = _edition;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            Time.timeScale = 1f;
            ReleasePanel();
            if (_back != null) Object.Destroy(_back);
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        // ───────────────────────── the cases ─────────────────────────

        [UnityTest]
        public IEnumerator EveryConvertedScreen_FitsInPseudo([Values(1280, 1920)] int w)
        {
            int h = w * 9 / 16;
            yield return Run(Pseudo, w, h, shots: w == 1280);
            Report(Pseudo, w, h);
        }

        [UnityTest]
        public IEnumerator EveryConvertedScreen_FitsInEnglish([Values(1280, 1920)] int w)
        {
            int h = w * 9 / 16;
            yield return Run(Languages.English, w, h, shots: false);
            Report(Languages.English, w, h);
        }

        /// <summary>
        /// The binder's shrink-to-fit on its own: a button text too wide for its box loses font size, a step at most (down to
        /// 0.8 x); a shorter text on the next refresh gets the original size back; a text that is far too long stops at the
        /// floor (the layout has to make room then).
        /// </summary>
        [UnityTest]
        public IEnumerator ShrinkToFit_ShrinksToTheFloor_AndGrowsBackOnRefresh()
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var settings = Object.Instantiate(asset);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            settings.targetTexture = rt;
            var go = new GameObject("FitHost", typeof(UIDocument));
            go.GetComponent<UIDocument>().panelSettings = settings;
            yield return null;
            var host = go.GetComponent<UIDocument>().rootVisualElement;
            var box = new VisualElement();
            box.style.width = 200;
            host.Add(box);
            var label = new Label();
            label.style.fontSize = 20;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.AddToClassList(LocBinder.FitClass);
            box.Add(label);
            string text = "Short";
            using var binder = new LocBinder();
            binder.BindText(label, () => text);
            for (int i = 0; i < 6; i++) yield return null;
            Assert.AreEqual(20f, label.resolvedStyle.fontSize, 0.01f, "a text that fits keeps its size");

            const string phrase = "A middling line of text for a button";
            text = phrase;
            binder.Refresh();
            for (int i = 0; i < 4; i++) yield return null;
            float wide = label.MeasureTextSize(phrase, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            box.style.width = wide * 0.9f; // ten percent too narrow at 20 px
            for (int i = 0; i < 12; i++) yield return null;
            float room = label.contentRect.width;
            float need = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            Assert.Less(label.resolvedStyle.fontSize, 20f, "shrunk");
            Assert.GreaterOrEqual(label.resolvedStyle.fontSize, 16f - 0.01f, "by at most a fifth");
            Assert.LessOrEqual(need, room + 1f, "and it fits now");

            text = "Short";
            binder.Refresh();
            for (int i = 0; i < 12; i++) yield return null;
            Assert.AreEqual(20f, label.resolvedStyle.fontSize, 0.01f, "the original size comes back with a short text");

            text = phrase;
            box.style.width = wide * 0.5f; // far too narrow at any size
            binder.Refresh();
            for (int i = 0; i < 12; i++) yield return null;
            Assert.AreEqual(16f, label.resolvedStyle.fontSize, 0.01f, "the floor holds");

            Object.Destroy(go);
            Object.Destroy(settings);
            rt.Release();
            Object.Destroy(rt);
#else
            yield break;
#endif
        }

        void Report(string lang, int w, int h)
        {
            Assert.IsEmpty(_found, $"{lang} {w}x{h}: {_found.Count} text(s) do not fit:\n  " + string.Join("\n  ", _found));
        }

        // ───────────────────────── the run ─────────────────────────

        IEnumerator Run(string lang, int w, int h, bool shots)
        {
#if UNITY_EDITOR
            _panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            Assert.IsNotNull(_panel, PanelPath);
            _oldTarget = _panel.targetTexture;
            _oldClear = _panel.clearColor;
            _oldClearValue = _panel.colorClearValue;
            _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            _panel.targetTexture = _rt;
            _panel.clearColor = true;
            if (shots) Directory.CreateDirectory(_shotDir);
            Loc.SetLanguage(lang);

            // ── the title scene ──
            _panel.colorClearValue = Color.black;
            WriteSave(4, 4335);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(TitleScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return Settle();
            var t = TitleScreen.Active;
            Assert.IsNotNull(t, "the title screen");
            yield return Check("title", t.Root, shots, "title");

            t.OpenOptions();
            yield return Settle();
            for (int i = 0; i < t.Options.TabCount; i++)
            {
                t.Options.SelectTab(i);
                yield return Settle();
                yield return Check("title options tab " + i, t.Options.Root, shots, "title_options_" + i);
            }
            t.Options.Close();
            yield return Settle();

            t.NewShift(); // a save exists: the overwrite question first
            yield return Settle();
            yield return Check("title question 1", t.Root, shots, "title_question_overwrite");
            Press(t.Root.Q<Button>(ConfirmDialog.YesName));
            yield return Settle();
            yield return Check("title question 2", t.Root, shots, "title_question_onboard");
            ConfirmDialog.Dismiss(t.Root);
            yield return Settle();

            t.OpenFeedback();
            yield return Settle();
            yield return Check("title feedback", t.Feedback.Root, shots, "title_feedback");
            t.Feedback.Close();
            yield return Settle();

            // ── the graveyard scene ──
            _panel.colorClearValue = Color.clear;
            RunRequest.StartNew(4242);
            yield return ClockOffTests.LoadScene();
            yield return Settle();
            var night = Object.FindFirstObjectByType<NightController>();
            var menu = PauseMenu.Active;
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            var cam = Object.FindFirstObjectByType<FirstPersonMotor>().GetComponentInChildren<Camera>();
            if (shots) _back = ClockOffTests.RenderCamera(cam, w, h);

            prompt.Show(true, Loc.Get("hud.prompt.day"), null);
            yield return Settle();
            yield return Check("day prompt", prompt.Root, shots, "prompt_day");
            prompt.Show(false, null, null);

            night.BeginNight();
            yield return night.UntilNightReady();
            yield return Settle();
            menu.Open();
            yield return Settle();
            yield return Check("pause menu", menu.Root, shots, "pause");

            menu.OpenOptions();
            yield return Settle();
            for (int i = 0; i < menu.Options.TabCount; i++)
            {
                menu.Options.SelectTab(i);
                yield return Settle();
                yield return Check("pause options tab " + i, menu.Options.Root, shots, "pause_options_" + i);
            }
            menu.Options.Close();
            yield return Settle();

            menu.ReturnToMenu(); // mid-night: asks first
            yield return Settle();
            yield return Check("pause question", menu.Root, shots, "pause_question");
            ConfirmDialog.Dismiss(menu.Root);
            yield return Settle();

            menu.OpenFeedback();
            yield return Settle();
            yield return Check("pause feedback", menu.Feedback.Root, shots, "pause_feedback");
            menu.Feedback.Close();
            menu.Close();
            yield return Settle();

            // The overtime prompt: its line, with the haul line at its longest and with counts.
            prompt.Show(true, Loc.Get("hud.prompt.overtime"), Loc.Get("hud.haul.none"));
            yield return Settle();
            yield return Check("overtime prompt", prompt.Root, shots, "prompt_overtime");
            prompt.Show(true, Loc.Get("hud.prompt.overtime"), Loc.Format("hud.haul.counts", ("lying", 128), ("coming", 64)));
            yield return Settle();
            yield return Check("overtime prompt (counts)", prompt.Root, false, null);
            prompt.Show(false, null, null);
#else
            yield break;
#endif
        }

        void ReleasePanel()
        {
            if (_panel != null)
            {
                _panel.targetTexture = _oldTarget;
                _panel.clearColor = _oldClear;
                _panel.colorClearValue = _oldClearValue;
                _panel = null;
            }
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); _rt = null; }
        }

        /// <summary>Lets the layout run (and the title's focus and fades settle).</summary>
        static IEnumerator Settle()
        {
            for (int i = 0; i < 8; i++) yield return null;
        }

        IEnumerator Check(string screen, VisualElement root, bool shot, string file)
        {
            foreach (var o in TextFit.OverflowsWithReason(root)) _found.Add(screen + " > " + o);
            if (shot && file != null) Snap("qps_" + file + ".png");
            yield break;
        }

        // ───────────────────────── helpers ─────────────────────────

        static void WriteSave(int nextNight, double playSeconds)
        {
            var d = new SaveData
            {
                edition = Edition.Current.ToString(),
                nextNight = nextNight,
                playSeconds = playSeconds,
                walletCurrent = new double[ResourceSet.Count],
                walletLifetime = new double[ResourceSet.Count],
            };
            d.Seed = 12345;
            Assert.IsTrue(SaveStore.Write(d), "the test save was written");
        }

        static void Press(VisualElement button)
        {
            using var e = NavigationSubmitEvent.GetPooled();
            e.target = button;
            button.SendEvent(e);
        }

        /// <summary>The panel's RenderTexture as a PNG, over the game camera's render when there is one (the Graveyard scene).</summary>
        void Snap(string file)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            var ui = new Texture2D(_rt.width, _rt.height, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            ui.Apply();
            RenderTexture.active = prev;
            Texture2D outTex = ui;
            if (_back != null && _panel.colorClearValue.a < 0.5f)
            {
                var b = _back.GetPixels32();
                var u = ui.GetPixels32();
                for (int i = 0; i < b.Length; i++)
                {
                    float a = u[i].a / 255f;
                    b[i] = new Color32(
                        (byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
                }
                outTex = new Texture2D(_back.width, _back.height, TextureFormat.RGBA32, false);
                outTex.SetPixels32(b);
                outTex.Apply();
            }
            File.WriteAllBytes(Path.Combine(_shotDir, file), outTex.EncodeToPNG());
            if (outTex != ui) Object.Destroy(outTex);
            Object.Destroy(ui);
        }
    }
}
