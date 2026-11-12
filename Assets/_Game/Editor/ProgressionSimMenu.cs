using System.IO;
using System.Text;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>Runs the progression bench on the real content and writes Docs/progression_sim.txt.</summary>
    public static class ProgressionSimMenu
    {
        [MenuItem("Graveyard Shift/Dev/Run Progression Sim", priority = 101)]
        public static void RunMenu() => Debug.Log(Run(3));

        public static string Run(int seeds)
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var sb = new StringBuilder();
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                var settings = ProgressionSim.Settings.Default;
                settings.seed = seed;
                var sim = new ProgressionSim(config, settings);
                sim.Run();
                sb.AppendLine(sim.Report());
            }
            File.WriteAllText("Docs/progression_sim.txt", sb.ToString());
            return sb.ToString();
        }
    }
}
