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

    /// <summary>When UI is open, gameplay input is ignored and the cursor is freed.</summary>
    public static class InputGate
    {
        public static bool Blocked { get; set; }

        public static void ApplyCursor()
        {
            var lockState = Blocked ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != lockState) Cursor.lockState = lockState;
            Cursor.visible = Blocked;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Blocked = false;
    }
}
