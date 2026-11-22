using System;
using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>Comfort settings, persisted in PlayerPrefs. First-person jam games need these on day one.</summary>
    public static class GameSettings
    {
        const string SensKey = "gs.sensitivity";
        const string InvertKey = "gs.invertY";
        const string FovKey = "gs.fov";

        static bool s_loaded;
        static float s_sensitivity = 1f;
        static bool s_invertY;
        static float s_fov = 75f;

        public static event Action Changed;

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

        static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_sensitivity = PlayerPrefs.GetFloat(SensKey, 1f);
            s_invertY = PlayerPrefs.GetInt(InvertKey, 0) == 1;
            s_fov = PlayerPrefs.GetFloat(FovKey, 75f);
        }

        static void Save()
        {
            PlayerPrefs.SetFloat(SensKey, s_sensitivity);
            PlayerPrefs.SetInt(InvertKey, s_invertY ? 1 : 0);
            PlayerPrefs.SetFloat(FovKey, s_fov);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_loaded = false;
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
