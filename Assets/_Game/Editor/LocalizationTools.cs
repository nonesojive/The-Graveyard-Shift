using System.IO;
using System.Text;
using GraveyardShift.Core.Localization;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>Localization tooling. Batch: <c>-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit</c>.</summary>
    public static class LocalizationTools
    {
        const string Folder = "Assets/StreamingAssets/Localization";

        [MenuItem("Graveyard Shift/Localization/Build Pseudo Language")]
        public static void BuildPseudo()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
            string enPath = Path.Combine(dir, Languages.English + ".csv");
            var en = LocTable.Parse(File.ReadAllText(enPath, Encoding.UTF8), out var problems);
            foreach (string p in problems) Debug.LogWarning("en.csv: " + p);
            string outPath = Path.Combine(dir, Languages.Pseudo + ".csv");
            File.WriteAllText(outPath, PseudoLoc.MakeTable(en), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            Debug.Log("Wrote " + outPath + " (" + en.Count + " keys)");
        }
    }
}
