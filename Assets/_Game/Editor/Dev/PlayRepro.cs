using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

namespace GraveyardShift.EditorTools.Dev
{
    /// <summary>
    /// Debug harness (2026-11-22, the "Play froze my machine" investigation): opens a scene in the interactive
    /// editor, enters Play, logs memory and frame times once a second to a file, then exits Play and quits.
    /// Command line: -executeMethod GraveyardShift.EditorTools.Dev.PlayRepro.Run -reproOut FILE
    /// [-reproScene PATH] [-reproSeconds N] [-reproBridge on|off]. The bridge switch is the Unity AI Assistant MCP
    /// bridge; its previous setting is put back before the editor quits. Survives the play-mode domain reload via
    /// SessionState.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayRepro
    {
        const string Key = "GS.PlayRepro.";
        static double _next, _playStart = -1, _maxDt;
        static bool _exiting;

        static PlayRepro()
        {
            if (!SessionState.GetBool(Key + "Active", false)) return;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            string[] a = Environment.GetCommandLineArgs();
            string Arg(string name, string def)
            {
                for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
                return def;
            }
            string outPath = Arg("-reproOut", Path.Combine(Application.temporaryCachePath, "playrepro.txt"));
            SessionState.SetBool(Key + "Active", true);
            SessionState.SetString(Key + "Out", outPath);
            SessionState.SetFloat(Key + "Seconds", float.Parse(Arg("-reproSeconds", "45"), System.Globalization.CultureInfo.InvariantCulture));
            bool bridgeOn = Arg("-reproBridge", "on") == "on";
            bool was = Bridge;
            SessionState.SetBool(Key + "BridgeWas", was);
            Bridge = bridgeOn;
            File.WriteAllText(outPath, $"start {DateTime.Now:HH:mm:ss} bridgeWas {was} bridgeNow {bridgeOn}\n");
            EditorSceneManager.OpenScene(Arg("-reproScene", "Assets/_Game/Scenes/Intro.unity"));
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>-executeMethod entry: switch the MCP bridge off (persists in EditorPrefs until switched back on).</summary>
        public static void BridgeOff() { Bridge = false; Debug.Log($"[PlayRepro] MCP bridge enabled: {Bridge}"); }

        /// <summary>-executeMethod entry: switch the MCP bridge back on.</summary>
        public static void BridgeOn() { Bridge = true; Debug.Log($"[PlayRepro] MCP bridge enabled: {Bridge}"); }

        /// <summary>UnityMCPBridge.Enabled by reflection (no assembly reference to the AI package); true if absent.</summary>
        static bool Bridge
        {
            get
            {
                var p = Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetProperty("Enabled");
                return p == null || (bool)p.GetValue(null);
            }
            set => Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetProperty("Enabled")?.SetValue(null, value);
        }

        static void Log(string line)
        {
            try { File.AppendAllText(SessionState.GetString(Key + "Out", "playrepro.txt"), line + "\n"); } catch { }
        }

        static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (EditorApplication.isPlaying) _maxDt = Math.Max(_maxDt, Time.unscaledDeltaTime);
            if (now < _next) return;
            _next = now + 1.0;
            if (EditorApplication.isPlaying && _playStart < 0) _playStart = now;
            double inPlay = _playStart < 0 ? 0 : now - _playStart;
            Log($"{DateTime.Now:HH:mm:ss} playing {EditorApplication.isPlaying} t {inPlay:F0} frame {Time.frameCount} maxDt {_maxDt * 1000:F0}ms " +
                $"alloc {Profiler.GetTotalAllocatedMemoryLong() >> 20}MB reserved {Profiler.GetTotalReservedMemoryLong() >> 20}MB " +
                $"mono {GC.GetTotalMemory(false) >> 20}MB scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
            _maxDt = 0;
            if (_exiting) return;
            if (EditorApplication.isPlaying && inPlay >= SessionState.GetFloat(Key + "Seconds", 45f))
            {
                _exiting = true;
                Log("exiting play");
                EditorApplication.ExitPlaymode();
                EditorApplication.delayCall += Finish;
            }
        }

        static void Finish()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.delayCall += Finish; return; }
            Bridge = SessionState.GetBool(Key + "BridgeWas", true);
            Log($"done {DateTime.Now:HH:mm:ss}, bridge restored to {Bridge}");
            SessionState.SetBool(Key + "Active", false);
            EditorApplication.Exit(0);
        }
    }
}
