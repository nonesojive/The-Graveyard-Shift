using System;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>Root content asset: base stats and every upgrade / grave type in the game.</summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Game Config", fileName = "GameConfig")]
    public sealed class GameConfig : ScriptableObject
    {
        public StatBaseValue[] baseStats = Array.Empty<StatBaseValue>();
        public UpgradeDef[] upgrades = Array.Empty<UpgradeDef>();
        public GraveTypeDef[] graveTypes = Array.Empty<GraveTypeDef>();
        [Tooltip("The five crafting stations (kiln, smelter, sawmill, nail press, bench). Written by StationContent.")]
        public StationDef[] stations = Array.Empty<StationDef>();

        [Tooltip("The 15 districts of the map in unlock order (StartYard first). Written by DistrictContent.")]
        public DistrictDef[] districts = Array.Empty<DistrictDef>();

        [Header("Layout")]
        [Tooltip("Walled yard, metres: x = width, y = length (world Z). Sized after Can 'Em All's factory floor.")]
        public Vector2 yardSize = new(30f, 40f);
        [Tooltip("No graves closer than this to a wall.")]
        [Min(0f)] public float yardMargin = 2.5f;
        [Tooltip("One yard plot, metres: x across the grave, y along it. Sized for the biggest grave (a family plot " +
                 "with its dug-out pile beside it) plus a walking lane, so every plot can take any grave (owner, 2026-11-17).")]
        public Vector2 plotCell = new(3.3f, 4f);
        [Tooltip("Open apron in front of the portal's deposit point.")]
        [Min(0f)] public float portalClearRadius = 5f;
        [Tooltip("Open ground around the player's start point.")]
        [Min(0f)] public float spawnClearRadius = 3f;
        [Tooltip("Most graves the starting yard holds, whatever PlotCount says (owner, 2026-11-17): more plots " +
                 "beyond this need districts, which bring their own graves.")]
        [Min(0)] public int startYardPlotCap = 12;

        [Header("Browser demo (owner, 2026-11-19)")]
        [Tooltip("Deepest node the demo sells, counted in steps from the seal (a root node is 1).")]
        [Min(1)] public int demoMaxDepth = 2;
        [Tooltip("The only districts the demo opens; their nodes are still subject to demoMaxDepth.")]
        public DistrictDef[] demoDistricts = Array.Empty<DistrictDef>();

        [Header("Ending")]
        [Tooltip("Coffins the Coffin Contract asks for.")]
        public int contractTarget = 6969;

        [Header("Scene content mirrored for the progression sim (written by the setup, never by hand)")]
        [Tooltip("What the smelter makes (the scene's Smelter.ingot). Written by GreyboxSetup.CreateDefaultContent.")]
        public LootDef smelterIngot;
        [Tooltip("What the coffin bench makes (the contract's coffin crate). Written by GreyboxSetup.CreateDefaultContent.")]
        public LootDef coffinCrate;
        [Tooltip("The yard's dead trees, as YardDressing.DressYard configures their Breakables (they stay broken for the run).")]
        public YardTree[] yardTrees = Array.Empty<YardTree>();

        /// <summary>
        /// Your Apprenticeship (owner, 2026-11-22): the tree's centre node, the one whose price is everything held
        /// (<see cref="UpgradeDef.costsEverythingHeld"/>), or null when the content has none. Scans the tree (no cache:
        /// never per frame).
        /// </summary>
        public UpgradeDef Apprenticeship
        {
            get
            {
                if (upgrades == null) return null;
                foreach (var u in upgrades) if (u != null && u.costsEverythingHeld) return u;
                return null;
            }
        }
    }

    /// <summary>One of the yard's dead trees: the same label, work and drops its scene Breakable is configured with.</summary>
    [Serializable]
    public struct YardTree
    {
        public string label;
        [Tooltip("Seconds of work at speed 1 (bare hands are 0.5).")]
        [Min(0f)] public float work;
        public LootDef[] drops;
        [Tooltip("Metres from the portal's deposit point.")]
        [Min(0f)] public float portalDistance;
    }
}
