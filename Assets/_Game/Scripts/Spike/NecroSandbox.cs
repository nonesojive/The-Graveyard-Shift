// SPIKE (necro powers, 2026-12-02): throwaway code to feel the powers. Not for merging.
using System.Collections;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Spike
{
    /// <summary>
    /// The necro powers sandbox (Scenes/Spike/NecroSandbox.unity): loads the game scene and drops you straight into an
    /// endless night at the top of the crypt stairs, every grave district open, infinite mana on. The panel (Tab) can
    /// put the graves back, slow time down and hold or release the night timer.
    /// </summary>
    public sealed class NecroSandbox : MonoBehaviour
    {
        public static bool Active;
        public static bool HoldTimer = true;
        public static bool OpenDistricts = true;
        static readonly object Source = new();
        static NecroSandbox s_instance;

        void Awake()
        {
            if (s_instance != null) { Destroy(gameObject); return; }
            s_instance = this;
            Active = true;
            NecroPowers.InfiniteMana = true;
            NecroPowers.PanelOpen = false;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnLoaded;
            SceneManager.LoadScene("Graveyard");
        }

        void OnDestroy()
        {
            if (s_instance != this) return;
            SceneManager.sceneLoaded -= OnLoaded;
            s_instance = null;
            Active = false;
            Time.timeScale = 1f;
        }

        void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "Graveyard") StartCoroutine(Setup());
        }

        IEnumerator Setup()
        {
            NightController.OrientationSeconds = 0f;
            yield return null; // every Start has run (the night controller puts the player in the workshop, in the Day)
            yield return null;
            var s = GameSession.Current;
            var night = FindFirstObjectByType<NightController>();
            if (s == null || night == null) { Debug.LogError("[NecroSandbox] no game session or night controller"); yield break; }
            if (s.Clock.Phase != NightPhase.Day) yield break; // the onboarding took it: leave it alone

            // Plenty of graves: the whole yard and, if asked, every district.
            s.Stats.AddModifier(new StatModifier(StatId.PlotCount, StatOp.Add, 20, Source));
            var map = FindFirstObjectByType<DistrictMap>();
            if (OpenDistricts && map != null) map.UnlockAll();

            var motor = FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop");
            if (motor != null && top != null) motor.Teleport(top.transform.position + Vector3.up * 0.05f + Vector3.forward * 2f, Quaternion.LookRotation(Vector3.forward));
            night.BeginNight();
            yield return night.UntilNightReady();
            NecroPowers.PanelOpen = false;
        }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;
            // An endless night (the panel can let the timer run).
            if (s.Clock.Phase == NightPhase.Running) s.Clock.TimerHeld = HoldTimer;
        }

        /// <summary>Puts every grave back (and the district trees and ore): a fresh layout, summoned in like at nightfall.</summary>
        public static void RespawnGraves()
        {
            var s = GameSession.Current;
            var gen = FindFirstObjectByType<GraveyardGenerator>();
            if (s == null || gen == null || s_instance == null) return;
            SpectralTool.ClearAll();
            MageTool.ClearAll();
            var map = FindFirstObjectByType<DistrictMap>();
            if (OpenDistricts && map != null) map.UnlockAll();
            gen.Clear();
            s_instance.StartCoroutine(Run(gen.GenerateOverFrames(s.Config, s.Stats, s.NightRng)));
        }

        static IEnumerator Run(IEnumerator e)
        {
            while (e.MoveNext()) yield return e.Current;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Active = false; s_instance = null; HoldTimer = true; OpenDistricts = true; }
    }
}
