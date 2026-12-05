using System.IO;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Makes the powers' look assets (piece 2): one <see cref="SpellLook"/> per spell, the Grasp's <see cref="CarryLook"/>
    /// and the raise <see cref="ClimbLook"/>, in Data/Powers, seeded with the spike's final defaults. An asset that
    /// already exists is never touched, so the owner's Inspector tuning survives a scene rebuild. The scene build calls
    /// <see cref="CreatePowerAssets"/> first, because the Spellbook serializes references to them.
    /// Batch: <c>-executeMethod GraveyardShift.EditorTools.PowersSetup.BatchCreatePowerAssets -quit</c>.
    /// </summary>
    public static class PowersSetup
    {
        public const string Folder = "Assets/_Game/Data/Powers";

        public static string LookPath(Spell spell) => $"{Folder}/Look_{spell}.asset";
        public const string CarryPath = Folder + "/CarryLook.asset";
        public const string ClimbPath = Folder + "/ClimbLook.asset";

        /// <summary>The spells that have a look asset (the Grasp's look is the CarryLook).</summary>
        public static readonly Spell[] LookSpells = { Spell.SpectralShovel, Spell.SpectralAxe, Spell.SpectralPick, Spell.RaiseDead };

        public static void BatchCreatePowerAssets()
        {
            CreatePowerAssets();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Graveyard Shift/Powers/Create Look Assets")]
        public static void CreatePowerAssets()
        {
            if (!Directory.Exists(Folder)) Directory.CreateDirectory(Folder);
            foreach (var spell in LookSpells)
            {
                var path = LookPath(spell);
                if (AssetDatabase.LoadAssetAtPath<SpellLook>(path) != null) continue;
                var look = ScriptableObject.CreateInstance<SpellLook>();
                look.ApplyDefaults(spell);
                AssetDatabase.CreateAsset(look, path);
            }
            if (AssetDatabase.LoadAssetAtPath<CarryLook>(CarryPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<CarryLook>(), CarryPath);
            if (AssetDatabase.LoadAssetAtPath<ClimbLook>(ClimbPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<ClimbLook>(), ClimbPath);
            AssetDatabase.SaveAssets();
        }

        public static SpellLook Look(Spell spell) => AssetDatabase.LoadAssetAtPath<SpellLook>(LookPath(spell));
    }
}
