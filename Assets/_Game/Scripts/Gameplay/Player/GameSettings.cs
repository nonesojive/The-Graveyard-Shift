using System;
using GraveyardShift.Core.Audio;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// Player settings, persisted in PlayerPrefs (the three comfort keys keep their old names, the rest are
    /// <c>gs.opt.*</c>). Plain statics read lazily; <see cref="Changed"/> fires after every write. The audio levels
    /// live in <see cref="AudioBus"/>; <see cref="SettingsApplier"/> pushes everything to the engine.
    /// </summary>
    public static class GameSettings
    {
        const string SensKey = "gs.sensitivity";
        const string InvertKey = "gs.invertY";
        const string FovKey = "gs.fov";
        const string BrightnessKey = "gs.opt.brightness";
        const string ShakeKey = "gs.opt.shake";
        const string SwayKey = "gs.opt.sway";
        const string VSyncKey = "gs.opt.vsync";
        const string FrameCapKey = "gs.opt.framecap";
        const string DisplayModeKey = "gs.opt.displaymode";
        const string ResolutionKey = "gs.opt.resolution";
        const string BindingsKey = "gs.opt.bindings";
        const string LanguageKey = "gs.opt.language";

        public const float MinBrightness = -1f, MaxBrightness = 1f;
        public const int MinFrameCap = 30, MaxFrameCap = 360;

        static bool s_loaded;
        static float s_sensitivity = 1f;
        static bool s_invertY;
        static float s_fov = 75f;
        static float s_brightness;
        static bool s_shake = true, s_sway = true, s_vsync = true;
        static int s_frameCap;
        static FullScreenMode s_displayMode = FullScreenMode.FullScreenWindow;
        static int s_resolution = -1;
        static string s_bindings = "";
        static string s_language = "";

        public static event Action Changed;

        /// <summary>The language code the player chose ("" = Auto: Steam's, else the system's). Saved only; <c>Loc</c> reads it at boot.</summary>
        public static string Language
        {
            get { Load(); return s_language; }
            set { Load(); s_language = value ?? ""; Save(); }
        }

        public static float MouseSensitivity
        {
            get { Load(); return s_sensitivity; }
            set { Load(); s_sensitivity = Mathf.Clamp(value, 0.1f, 5f); Save(); }
        }

        public static bool InvertY
        {
            get { Load(); return s_invertY; }
            set { Load(); s_invertY = value; Save(); }
        }

        public static float FieldOfView
        {
            get { Load(); return s_fov; }
            set { Load(); s_fov = Mathf.Clamp(value, 60f, 110f); Save(); }
        }

        /// <summary>Post-exposure added to the night grade, in EV (-1..+1, default 0 = the look as shipped).</summary>
        public static float Brightness
        {
            get { Load(); return s_brightness; }
            set { Load(); s_brightness = Mathf.Clamp(value, MinBrightness, MaxBrightness); Save(); }
        }

        /// <summary>Camera nod on a tool blow (comfort: off stops it).</summary>
        public static bool CameraShake
        {
            get { Load(); return s_shake; }
            set { Load(); s_shake = value; Save(); }
        }

        /// <summary>Walking bob and turn lag of the held props (comfort: off holds them still).</summary>
        public static bool ViewSway
        {
            get { Load(); return s_sway; }
            set { Load(); s_sway = value; Save(); }
        }

        public static bool VSync
        {
            get { Load(); return s_vsync; }
            set { Load(); s_vsync = value; Save(); }
        }

        /// <summary>Frames per second cap, 0 = off (a value is clamped to 30..360). Ignored while <see cref="VSync"/> is on.</summary>
        public static int FrameCap
        {
            get { Load(); return s_frameCap; }
            set { Load(); s_frameCap = value <= 0 ? 0 : Mathf.Clamp(value, MinFrameCap, MaxFrameCap); Save(); }
        }

        /// <summary>The window mode. Only applied once the player has chosen one (<see cref="DisplayChosen"/>).</summary>
        public static FullScreenMode DisplayMode
        {
            get { Load(); return s_displayMode; }
            set { Load(); s_displayMode = value; PlayerPrefs.SetInt(DisplayChosenKey, 1); Save(); }
        }

        /// <summary>Index into <c>Screen.resolutions</c>, -1 = leave the current one. Applied only when chosen.</summary>
        public static int ResolutionIndex
        {
            get { Load(); return s_resolution; }
            set { Load(); s_resolution = Mathf.Max(-1, value); PlayerPrefs.SetInt(DisplayChosenKey, 1); Save(); }
        }

        const string DisplayChosenKey = "gs.opt.displaychosen";

        /// <summary>True once the player picked a display mode or resolution; until then the build's own window settings stand.</summary>
        public static bool DisplayChosen { get { Load(); return PlayerPrefs.GetInt(DisplayChosenKey, 0) == 1; } }

        /// <summary>The Input System's binding overrides as JSON ("" = the defaults). <see cref="Rebinding"/> reads and writes it.</summary>
        public static string BindingOverridesJson
        {
            get { Load(); return s_bindings; }
            set { Load(); s_bindings = value ?? ""; Save(); }
        }

        /// <summary>Every setting back to its default, saved (the audio levels with them). Binding overrides are cleared
        /// here too; call <see cref="Rebinding.ResetAll"/> to also drop them from a live asset.</summary>
        public static void ResetToDefaults()
        {
            foreach (var k in new[] { SensKey, InvertKey, FovKey, BrightnessKey, ShakeKey, SwayKey, VSyncKey, FrameCapKey,
                         DisplayModeKey, ResolutionKey, BindingsKey, LanguageKey, DisplayChosenKey })
                PlayerPrefs.DeleteKey(k);
            s_loaded = true;
            SetDefaults();
            AudioBus.ResetToDefaults();
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Forget the cached values and read them from PlayerPrefs again (what a restart does).</summary>
        public static void ReloadFromPrefs() => s_loaded = false;

        static void SetDefaults()
        {
            s_sensitivity = 1f; s_invertY = false; s_fov = 75f; s_brightness = 0f;
            s_shake = true; s_sway = true; s_vsync = true; s_frameCap = 0;
            s_displayMode = FullScreenMode.FullScreenWindow; s_resolution = -1; s_bindings = ""; s_language = "";
        }

        static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            SetDefaults();
            s_sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensKey, 1f), 0.1f, 5f);
            s_invertY = PlayerPrefs.GetInt(InvertKey, 0) == 1;
            s_fov = Mathf.Clamp(PlayerPrefs.GetFloat(FovKey, 75f), 60f, 110f);
            s_brightness = Mathf.Clamp(PlayerPrefs.GetFloat(BrightnessKey, 0f), MinBrightness, MaxBrightness);
            s_shake = PlayerPrefs.GetInt(ShakeKey, 1) == 1;
            s_sway = PlayerPrefs.GetInt(SwayKey, 1) == 1;
            s_vsync = PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            int cap = PlayerPrefs.GetInt(FrameCapKey, 0);
            s_frameCap = cap <= 0 ? 0 : Mathf.Clamp(cap, MinFrameCap, MaxFrameCap);
            s_displayMode = (FullScreenMode)PlayerPrefs.GetInt(DisplayModeKey, (int)FullScreenMode.FullScreenWindow);
            s_resolution = PlayerPrefs.GetInt(ResolutionKey, -1);
            s_bindings = PlayerPrefs.GetString(BindingsKey, "");
            s_language = PlayerPrefs.GetString(LanguageKey, "");
        }

        /// <summary>
        /// While true a setter applies its value (and fires <see cref="Changed"/>) but does not write PlayerPrefs; the
        /// write waits for <see cref="FlushPending"/>. The Options sliders use it so a drag does not flush PlayerPrefs on
        /// every tick (they flush on release, after a short idle, and on close). Set it only around a single setter call.
        /// </summary>
        public static bool DeferSave { get; set; }

        static bool s_dirty;

        /// <summary>Writes whatever a deferred setter left unsaved (a no-op when nothing is pending).</summary>
        public static void FlushPending()
        {
            if (!s_dirty) return;
            s_dirty = false;
            Write();
        }

        static void Save()
        {
            if (DeferSave) { s_dirty = true; Changed?.Invoke(); return; }
            s_dirty = false;
            Write();
            Changed?.Invoke();
        }

        static void Write()
        {
            PlayerPrefs.SetFloat(SensKey, s_sensitivity);
            PlayerPrefs.SetInt(InvertKey, s_invertY ? 1 : 0);
            PlayerPrefs.SetFloat(FovKey, s_fov);
            PlayerPrefs.SetFloat(BrightnessKey, s_brightness);
            PlayerPrefs.SetInt(ShakeKey, s_shake ? 1 : 0);
            PlayerPrefs.SetInt(SwayKey, s_sway ? 1 : 0);
            PlayerPrefs.SetInt(VSyncKey, s_vsync ? 1 : 0);
            PlayerPrefs.SetInt(FrameCapKey, s_frameCap);
            PlayerPrefs.SetInt(DisplayModeKey, (int)s_displayMode);
            PlayerPrefs.SetInt(ResolutionKey, s_resolution);
            PlayerPrefs.SetString(BindingsKey, s_bindings);
            PlayerPrefs.SetString(LanguageKey, s_language);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_loaded = false;
            s_dirty = false;
            DeferSave = false;
            Changed = null;
        }
    }

    /// <summary>What <see cref="InputGate.ApplyCursor(bool)"/> does to the pointer lock this frame.</summary>
    public enum CursorCommand
    {
        /// <summary>Don't touch the lock (it is held, or the window is unfocused and the OS owns it).</summary>
        Leave,
        /// <summary>Free it (a screen needs the pointer).</summary>
        Release,
        /// <summary>Lock it (the getter says it isn't).</summary>
        Lock,
        /// <summary>Lock it whatever the getter says (None, then Locked: a real state change for the engine).</summary>
        ForceLock,
    }

    /// <summary>
    /// The cursor decision, plain C# (playtest 4, owner 2026-11-21: "when I leave the upgrade screen I still have to
    /// click to lock the cursor back in"). <c>Cursor.lockState</c>'s getter answers the last value set, not whether the
    /// lock is really held: the editor drops the lock on Escape by itself (Unity's documentation: "In the Editor the
    /// cursor is automatically reset when escape is pressed, or on switching applications"), the OS drops it on focus
    /// loss, and a lock set on the frame a screen closes can be lost (the editor's own Esc handling after ours, the
    /// panel still under the pointer). So after every close (shop, report, settings; E, Esc or a button), every Esc and
    /// every focus regain the lock is forced for <see cref="ForceFrames"/> consecutive frames, and only then is the
    /// getter trusted again. The first frames of play are forced too.
    /// </summary>
    public sealed class CursorLockLogic
    {
        public const int ForceFrames = 4;

        bool _wasBlocked;
        int _force = ForceFrames;

        /// <summary>Frames of forcing still owed (for tests and debugging).</summary>
        public int PendingForceFrames => _force;

        public void NotifyFocusRegained() => _force = ForceFrames;

        public CursorCommand Step(bool blocked, bool focused, bool escapePressed, CursorLockMode current)
        {
            if (blocked)
            {
                bool first = !_wasBlocked;
                _wasBlocked = true;
                _force = 0; // the close re-arms it
                return first || current != CursorLockMode.None ? CursorCommand.Release : CursorCommand.Leave;
            }
            if (_wasBlocked) { _wasBlocked = false; _force = ForceFrames; }
            if (escapePressed) _force = ForceFrames;
            if (!focused) return CursorCommand.Leave; // the OS owns it; the forcing waits for focus
            if (_force > 0) { _force--; return CursorCommand.ForceLock; }
            return current != CursorLockMode.Locked ? CursorCommand.Lock : CursorCommand.Leave;
        }
    }

    /// <summary>When UI is open, gameplay input is ignored and the cursor is freed.</summary>
    public static class InputGate
    {
        public static bool Blocked { get; set; }

        /// <summary>
        /// A dev tool's own screen is up (the map survey's note box, GS_SURVEY builds only): the HUD folds it into
        /// <see cref="Blocked"/> every frame, and Esc belongs to it (see <see cref="Rebinding.EscIsSpoken"/>).
        /// </summary>
        public static bool DevOverlay { get; set; }

        /// <summary>The frame the dev overlay last closed: the Esc that closed it must not also open the Esc menu.</summary>
        public static int DevOverlayClosedFrame { get; set; } = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDevOverlay() { DevOverlay = false; DevOverlayClosedFrame = -1; }

        static CursorLockLogic s_logic = new();

        /// <summary>The lock is wanted only when no screen needs the pointer and the window has focus.</summary>
        public static bool WantsLock(bool blocked, bool focused) => !blocked && focused;

        /// <summary>True when the lock is wanted and the engine does not report it as held (checked every frame, not on a state change).</summary>
        public static bool ShouldReapply(CursorLockMode current, bool wantsLock) => wantsLock && current != CursorLockMode.Locked;

        /// <summary>Call from OnApplicationFocus: the next frames re-lock whatever the getter says.</summary>
        public static void NotifyFocus(bool focused) { if (focused) s_logic.NotifyFocusRegained(); }

        /// <summary>Once a frame, after <see cref="Blocked"/> is set (<paramref name="escapePressed"/>: Esc went down this frame).</summary>
        public static void ApplyCursor(bool escapePressed)
        {
            switch (s_logic.Step(Blocked, Application.isFocused, escapePressed, Cursor.lockState))
            {
                case CursorCommand.Release:
                    Cursor.lockState = CursorLockMode.None;
                    break;
                case CursorCommand.ForceLock:
#if UNITY_EDITOR
                    AllowEditorCursorLock();
#endif
#if !(UNITY_WEBGL && !UNITY_EDITOR)
                    // In a browser None would exit a pointer lock that only a click can grant again: there Locked alone
                    // (re-requested on the next click as well, GreyboxHud).
                    Cursor.lockState = CursorLockMode.None;
#endif
                    Cursor.lockState = CursorLockMode.Locked;
                    break;
                case CursorCommand.Lock:
                    Cursor.lockState = CursorLockMode.Locked;
                    break;
            }
            if (Blocked) Cursor.visible = true;
            else if (Application.isFocused) Cursor.visible = false; // hidden whenever locked
        }

#if UNITY_EDITOR
        // In the editor Esc makes the Game view refuse cursor lock until the next mouse-down in it, so None-then-Locked
        // does nothing on screen. UnityEditor.Unsupported.SetAllowCursorLock(bool, DisallowCursorLockReasons) is
        // internal (Unity 6000.3: reasons None=0, PlayPause=1, Other=2, Focus=4, SizeMove=8, ModalDialog=16), so it is
        // called by reflection, the MethodInfo looked up once. Skipped silently if a Unity version lacks it.
        static System.Reflection.MethodInfo s_allowLock;
        static object[] s_allowArgs;
        static bool s_allowLookedUp;

        static void AllowEditorCursorLock()
        {
            if (!s_allowLookedUp)
            {
                s_allowLookedUp = true;
                try
                {
                    var unsupported = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Unsupported");
                    var reasons = unsupported?.GetNestedType("DisallowCursorLockReasons",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    if (reasons != null)
                    {
                        s_allowLock = unsupported.GetMethod("SetAllowCursorLock",
                            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                            null, new[] { typeof(bool), reasons }, null);
                        s_allowArgs = new object[] { true, System.Enum.ToObject(reasons, 2) }; // Other
                    }
                }
                catch (System.Exception) { s_allowLock = null; }
            }
            if (s_allowLock == null) return;
            try { s_allowLock.Invoke(null, s_allowArgs); }
            catch (System.Exception) { s_allowLock = null; }
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Blocked = false; s_logic = new CursorLockLogic(); }
    }
}
