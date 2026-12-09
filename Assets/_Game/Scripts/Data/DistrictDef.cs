using System;
using GraveyardShift.Gameplay;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>What a district is for. Append only.</summary>
    public enum DistrictKind
    {
        Start = 0,   // the starting yard (capped grave count)
        Graves = 1,  // more graves, better graves further out
        Forest = 2,  // trees that grow back every night (Wood)
        Mine = 3,    // ore nodes that come back every night (Metal, via ore)
        Stations = 4, // production stations (kiln, sawmill, smelter, depot, workshop)
        Row = 5,      // crypts and mausoleums
    }

    [Serializable]
    public struct ResourceNodeEntry
    {
        public ResourceNodeDef node;
        [Min(0)] public float weight;
    }

    /// <summary>
    /// One district of the map (owner, 2026-11-17; piece 4 map, 2026-12-06): where it is comes from its entry in the
    /// MapLayout (outline, plots, node spots), what it is and what it spawns each night from here. Graves and resource
    /// nodes are generated every night on its layout spots, like the starting yard's graves, and banished at overtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/District", fileName = "District_")]
    public sealed class DistrictDef : ScriptableObject
    {
        public string displayName;
        public DistrictKind kind;
        [TextArea] public string description;
        [Tooltip("Localization key of the district's display name (district.<id>.name). Written by DistrictContent.")]
        public string nameKey;
        [Tooltip("The rank the district's Open node needs (map spec, 'Open rank'). Written by DistrictContent.")]
        [Min(0)] public int openRank;

        [Header("Graves (every night)")]
        [Min(0)] public int plotCount;
        [Tooltip("The grave this district digs until Older Dead. Null for forests, mines and stations.")]
        public GraveTypeDef baseGrave;
        [Tooltip("The grave once a Tier node of this district is owned. Null when the district has no lift.")]
        public GraveTypeDef liftedGrave;

        [Header("Resource nodes (every night)")]
        [Min(0)] public int nodeCount;
        public ResourceNodeEntry[] nodes = Array.Empty<ResourceNodeEntry>();

        [Tooltip("The node on every spot from deepFrom on (spots run nearest the gate first): the mine's cavern. Null: every spot draws from nodes.")]
        public ResourceNodeDef deepNode;
        [Min(0)] public int deepFrom;

        [Header("Progression sim (jam era: no longer written since piece 4; the sim is ignored)")]
        [Tooltip("Metres from the portal's deposit point to the middle of its footprint.")]
        [Min(0)] public float portalDistance;
    }
}
