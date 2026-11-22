using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Gameplay.Settings
{
    /// <summary>
    /// Pushes <see cref="GameSettings"/> and <see cref="AudioBus"/> to the engine: window mode and resolution, vsync, the
    /// frame cap, the night grade's brightness and the master volume. One instance, <c>DontDestroyOnLoad</c>, created by
    /// itself after the first scene loads (so it works whichever scene opens first: the title, or the Graveyard in the
    /// editor and in tests). Applies once at start, again when a scene loads (brightness lives on a scene's Volume) and
    /// when a setting changes; never per frame, and only the values that changed.
    /// <para>Display, vsync and the frame cap are applied in a built player only (not in the editor, not in batch
    /// mode): in the editor they would change the Game view's sync and the tests' timing
    /// (<c>Time.captureDeltaTime</c>, the stress test's vsync-off measurements). Brightness and master volume apply
    /// everywhere.</para>
    /// </summary>
    public sealed class SettingsApplier : MonoBehaviour
    {
        public static SettingsApplier Instance { get; private set; }

        /// <summary>True when vsync, frame cap and the window are applied (a player build outside batch mode).</summary>
        public static bool AppliesDisplay => AppliesDisplayOn(Application.platform, Application.isEditor, Application.isBatchMode);

        /// <summary>The rule, testable: vsync, frame cap and window apply in a built, non-batch player.</summary>
        public static bool AppliesDisplayOn(RuntimePlatform platform, bool isEditor, bool isBatchMode)
            => !isEditor && !isBatchMode && platform != RuntimePlatform.WebGLPlayer; // the browser keeps its own vsync and frame rate (Windows only, spec)

        // What was last applied, so a change event touches only what moved.
        float _brightness = float.NaN;
        float _master = float.NaN;
        int _vsync = -1, _cap = int.MinValue;
        int _display = int.MinValue, _resolution = int.MinValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null || FindFirstObjectByType<SettingsApplier>() != null) return;
            var go = new GameObject("SettingsApplier");
            go.AddComponent<SettingsApplier>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            GameSettings.Changed += ApplyChanged;
            AudioBus.Changed += ApplyChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyAll();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            GameSettings.Changed -= ApplyChanged;
            AudioBus.Changed -= ApplyChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _brightness = float.NaN; // a new scene has a new Volume
            ApplyBrightness();
        }

        void ApplyChanged() => ApplyAll();

        /// <summary>Applies everything that differs from what was last applied.</summary>
        public void ApplyAll()
        {
            ApplyBrightness();
            ApplyVolume();
            if (AppliesDisplay) ApplyDisplay();
        }

        void ApplyVolume()
        {
            float master = AudioBus.Volume(AudioBus.Channel.Master);
            if (master == _master) return;
            _master = master;
            AudioListener.volume = master;
        }

        void ApplyDisplay()
        {
            int vsync = GameSettings.VSync ? 1 : 0;
            if (vsync != _vsync) { _vsync = vsync; QualitySettings.vSyncCount = vsync; }

            // Off means -1 (the engine default); vsync on ignores the cap.
            int cap = GameSettings.VSync || GameSettings.FrameCap <= 0 ? -1 : GameSettings.FrameCap;
            if (cap != _cap) { _cap = cap; Application.targetFrameRate = cap; }

            if (!GameSettings.DisplayChosen) return; // until the player picks one, the build's own window settings stand
            int mode = (int)GameSettings.DisplayMode, res = GameSettings.ResolutionIndex;
            if (mode == _display && res == _resolution) return;
            _display = mode;
            _resolution = res;
            var fs = GameSettings.DisplayMode;
#if UNITY_WEBGL
            Screen.fullScreenMode = fs;
#else
            var all = Screen.resolutions;
            if (res >= 0 && res < all.Length)
                Screen.SetResolution(all[res].width, all[res].height, fs, all[res].refreshRateRatio);
            else
                Screen.fullScreenMode = fs;
#endif
        }

        // ───────────────────────────── brightness ─────────────────────────────

        /// <summary>
        /// Sets post-exposure on the scene's global Volume: the grade's own exposure (read from the shared profile, so it
        /// never compounds) plus <see cref="GameSettings.Brightness"/> EV. Edits the Volume's profile instance, never the
        /// asset. Adds a ColorAdjustments if the profile has none and the brightness isn't 0. Does nothing without a global
        /// Volume or when the value hasn't changed since this scene loaded.
        /// </summary>
        public void ApplyBrightness()
        {
            float b = GameSettings.Brightness;
            if (b == _brightness) return;
            _brightness = b;
            ApplyBrightnessTo(FindGlobalVolume(), b);
        }

        /// <summary>The global Volume to grade: the one whose profile already has a ColorAdjustments, else the first global one.</summary>
        public static Volume FindGlobalVolume()
        {
            Volume first = null;
            foreach (var v in FindObjectsByType<Volume>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!v.isGlobal) continue;
                if (v.sharedProfile != null && v.sharedProfile.TryGet<ColorAdjustments>(out _)) return v;
                first ??= v;
            }
            return first;
        }

        /// <summary>Sets <paramref name="volume"/>'s post-exposure to its shared profile's own value plus <paramref name="brightness"/>.</summary>
        public static void ApplyBrightnessTo(Volume volume, float brightness)
        {
            if (volume == null) return;
            float baseEv = 0f;
            var shared = volume.sharedProfile;
            if (shared != null && shared.TryGet<ColorAdjustments>(out var sca) && sca.postExposure.overrideState)
                baseEv = sca.postExposure.value;
            if (brightness == 0f && !volume.HasInstantiatedProfile())
                return; // the shared profile already is the unadjusted look: no instance needed
            var profile = volume.profile; // the instance
            if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(baseEv + brightness);
        }
    }
}


