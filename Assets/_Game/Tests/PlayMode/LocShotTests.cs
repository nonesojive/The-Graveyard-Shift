using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Save;
using GraveyardShift.Gameplay.Localization;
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
    /// Localization Task 11 review shots: the title screen and Options in ru, ja, zh-Hans, ko (machine-drafted sample
    /// lines, not a shipped table) and qps (the real table), 2560x1440, into <c>Review/loc/build_&lt;code&gt;_{title,options}.png</c>.
    /// Explicit (normal runs write no files); run with <c>-testFilter LocShotTests</c>. Same panel-to-RenderTexture trick as
    /// <see cref="TitleShotTests"/>. Lines the samples don't cover fall back to English, as a half-translated table would.
    /// </summary>
    [Explicit]
    public class LocShotTests
    {
        const string TitleScene = "Assets/_Game/Scenes/Title.unity";
        const string PanelPath = "Assets/_Game/Data/UI/PS_UpgradeTree.asset";

        /// <summary>The real en and qps tables, plus the sample languages (each a few lines over English).</summary>
        sealed class SampleSource : ILocSource
        {
            readonly StreamingLocSource _real = new StreamingLocSource();
            readonly Dictionary<string, string> _samples = new Dictionary<string, string>();

            public SampleSource()
            {
                Add("ru", "Продолжить", "Новая смена", "Настройки", "Отзыв", "Выход",
                    "Каждую ночь мертвецы начинают заново. И вы тоже.",
                    "НАСТРОЙКИ", "Управление", "Графика", "Звук", "Комфорт", "Назад", "Сбросить настройки", "Язык");
                Add("ja", "つづきから", "新しいシフト", "オプション", "フィードバック", "終了",
                    "毎晩、死者は生まれ変わる。あなたもね。",
                    "オプション", "操作", "グラフィック", "サウンド", "快適さ", "戻る", "初期設定に戻す", "言語");
                Add("zh-Hans", "继续", "新的轮班", "选项", "反馈", "退出",
                    "每个夜晚，亡者都会重新开始。你也一样。",
                    "选项", "操作", "画面", "音频", "舒适", "返回", "恢复默认设置", "语言");
                Add("ko", "계속하기", "새 교대", "설정", "피드백", "종료",
                    "밤마다 죽은 자들은 새로 시작합니다. 당신도요.",
                    "설정", "조작", "그래픽", "오디오", "편의", "뒤로", "기본값으로 재설정", "언어");
            }

            void Add(string code, string cont, string newShift, string options, string feedback, string quit, string tagline,
                string optTitle, string controls, string graphics, string audio, string comfort, string back, string reset, string language)
            {
                var sb = new StringBuilder("key,text,context\n");
                void Row(string key, string text) => sb.Append(key).Append(",\"").Append(text.Replace("\"", "\"\"")).Append("\",\n");
                Row("menu.title.continue", cont); Row("menu.title.newShift", newShift); Row("menu.title.options", options);
                Row("menu.title.feedback", feedback); Row("menu.title.quit", quit); Row("menu.title.tagline", tagline);
                Row("options.title", optTitle); Row("options.tab.controls", controls); Row("options.tab.graphics", graphics);
                Row("options.tab.audio", audio); Row("options.tab.comfort", comfort); Row("options.back", back);
                Row("options.reset", reset); Row("options.language", language);
                _samples[code] = sb.ToString();
            }

            public bool Has(string code) => _samples.ContainsKey(code) || _real.Has(code);

            public bool TryRead(string code, out string csv)
            {
                if (_samples.TryGetValue(code, out csv)) return true;
                return _real.TryRead(code, out csv);
            }
        }

        [UnityTest]
        public IEnumerator CaptureLanguageShots()
        {
#if UNITY_EDITOR
            string folder = Path.Combine(Path.GetTempPath(), "gs_loc_shots_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            SaveStore.PathOverride = folder;
            var edition = Edition.Current;
            Edition.Current = EditionKind.Demo; // the painted still, no video to wait for
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "loc");
            Directory.CreateDirectory(dir);
            var panel = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            var oldTarget = panel.targetTexture;
            bool oldClear = panel.clearColor;
            var oldClearValue = panel.colorClearValue;
            var rt = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = rt;
            panel.clearColor = true;
            panel.colorClearValue = Color.black;
            try
            {
                var d = new SaveData
                {
                    edition = EditionKind.Demo.ToString(), nextNight = 4, playSeconds = 4335,
                    walletCurrent = new double[ResourceSet.Count], walletLifetime = new double[ResourceSet.Count],
                };
                d.Seed = 12345;
                SaveStore.Write(d);
                foreach (string code in new[] { "ru", "ja", "zh-Hans", "ko", "qps" })
                {
                    Loc.Init(new SampleSource(), Languages.English);
                    yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(TitleScene, new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    var t = TitleScreen.Active;
                    Loc.SetLanguage(code);
                    for (int i = 0; i < 8; i++) yield return null;
                    Save(rt, Path.Combine(dir, "build_" + code + "_title.png"));
                    t.OpenOptions();
                    for (int i = 0; i < 8; i++) yield return null;
                    Save(rt, Path.Combine(dir, "build_" + code + "_options.png"));
                    t.Options.Close();
                }
            }
            finally
            {
                Loc.SetLanguage(Languages.English);
                Loc.Init(new StreamingLocSource(), Languages.English);
                panel.targetTexture = oldTarget;
                panel.clearColor = oldClear;
                panel.colorClearValue = oldClearValue;
                rt.Release();
                Object.Destroy(rt);
                Edition.Current = edition;
                SaveStore.PathOverride = null;
                RunRequest.Clear();
                try { Directory.Delete(folder, true); } catch (IOException) { }
            }
            Debug.Log("[LocShotTests] shots in " + dir);
#else
            yield break;
#endif
        }

        static void Save(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
