using System;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Core.Stations;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>The asset form of <see cref="StationInput"/>: one thing a station takes in.</summary>
    [Serializable]
    public struct StationInputDef
    {
        public MaterialKind material;
        [Min(1)] public int capacity;
        [Min(1)] public int perJob;
        [Tooltip("Units one item of the material is worth (1, except charcoal at the smelter: 2).")]
        [Min(1)] public int unitsPerMaterialUnit;

        public StationInputDef(MaterialKind material, int capacity, int perJob, int unitsPerMaterialUnit = 1)
        {
            this.material = material;
            this.capacity = capacity;
            this.perJob = perJob;
            this.unitsPerMaterialUnit = unitsPerMaterialUnit;
        }
    }

    /// <summary>
    /// One crafting station as data (kiln, smelter, sawmill, nail press, coffin bench): its rules, what it makes and the
    /// stats that build, keep, speed up and widen it. Written by <c>StationContent</c> every content build.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Station", fileName = "Station_")]
    public sealed class StationDef : ScriptableObject
    {
        [Tooltip("kiln, smelter, sawmill, nailpress or bench (the same ids as StationRecipes).")]
        public string id;
        [Tooltip("Localization key of the station's name.")]
        public string nameKey;
        public StationMode mode;
        public StationInputDef[] inputs = Array.Empty<StationInputDef>();
        [Tooltip("What one finished job drops. Its material is the recipe's output.")]
        public LootDef outputItem;
        [Min(0.1f)] public float jobSeconds = 5f;
        [Min(1)] public int maxSlots = 4;

        [Header("Stats")]
        public StatId builtStat;
        [Tooltip("Owned = the station keeps its stock and jobs through dawn and takes input in overtime.")]
        public StatId keepStat;
        public StatId speedStat;
        [Tooltip("Jobs at once (timed stations) or work spots (worked stations).")]
        public StatId slotsStat;
        [Tooltip("Owned = raised haulers carry input to this station.")]
        public StatId feederStat;

        /// <summary>The plain rules for <c>StationCore</c>. The output material is the output item's.</summary>
        public StationRecipe ToRecipe()
        {
            var list = new StationInput[inputs.Length];
            for (int i = 0; i < list.Length; i++)
                list[i] = new StationInput(inputs[i].material, inputs[i].capacity, inputs[i].perJob, Mathf.Max(1, inputs[i].unitsPerMaterialUnit));
            return new StationRecipe(id, mode, list, outputItem != null ? outputItem.material : MaterialKind.None, jobSeconds, maxSlots);
        }
    }
}
