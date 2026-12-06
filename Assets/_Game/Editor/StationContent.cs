using GraveyardShift.Core.Stations;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Writes the five station defs (<c>Data/Stations/Station_*.asset</c>) from <see cref="StationRecipes"/> and the stat
    /// ids each station uses, and lists them in <see cref="GameConfig.stations"/>. Rewritten on every content build.
    /// </summary>
    public static class StationContent
    {
        const string Folder = "Assets/_Game/Data/Stations";

        public static void Create(GameConfig config, LootDef charcoal, LootDef planks, LootDef nails, LootDef ingot, LootDef crate)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Game/Data", "Stations");
            config.stations = new[]
            {
                Make(StationRecipes.Kiln, "Kiln", charcoal, StatId.KilnBuilt, StatId.KilnKeep, StatId.KilnSpeed, StatId.KilnSlots, StatId.SmelterStoker),
                Make(StationRecipes.Smelter, "Smelter", ingot, StatId.SmelterBuilt, StatId.SmelterKeep, StatId.SmeltSpeed, StatId.SmelterCrucibles, StatId.SmelterStoker),
                Make(StationRecipes.Sawmill, "Sawmill", planks, StatId.SawmillBuilt, StatId.SawmillKeep, StatId.SawmillSpeed, StatId.SawmillSpots, StatId.BenchSupply),
                Make(StationRecipes.NailPress, "NailPress", nails, StatId.NailPressBuilt, StatId.NailPressKeep, StatId.NailPressSpeed, StatId.NailPressSpots, StatId.BenchSupply),
                Make(StationRecipes.Bench, "Bench", crate, StatId.CoffinBenchBuilt, StatId.CoffinKeep, StatId.CraftSpeed, StatId.CoffinSpots, StatId.BenchSupply),
            };
            EditorUtility.SetDirty(config);
        }

        static StationDef Make(StationRecipe r, string file, LootDef output, StatId built, StatId keep, StatId speed, StatId slots, StatId feeder)
        {
            string path = $"{Folder}/Station_{file}.asset";
            var def = AssetDatabase.LoadAssetAtPath<StationDef>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<StationDef>();
                AssetDatabase.CreateAsset(def, path);
            }
            def.id = r.id;
            def.nameKey = $"station.{r.id}.name";
            def.mode = r.mode;
            def.inputs = new StationInputDef[r.inputs.Length];
            for (int i = 0; i < r.inputs.Length; i++)
                def.inputs[i] = new StationInputDef(r.inputs[i].material, r.inputs[i].capacity, r.inputs[i].perJob, r.inputs[i].unitsPerMaterialUnit);
            def.outputItem = output;
            def.jobSeconds = r.jobSeconds;
            def.maxSlots = r.maxSlots;
            def.builtStat = built;
            def.keepStat = keep;
            def.speedStat = speed;
            def.slotsStat = slots;
            def.feederStat = feeder;
            EditorUtility.SetDirty(def);
            return def;
        }
    }
}
