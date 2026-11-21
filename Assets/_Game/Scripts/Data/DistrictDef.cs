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
    }

    [Serializable]
    public struct GraveTypeEntry
    {
        public GraveTypeDef type;
        [Min(0)] public float weight;
    }

    [Serializable]
    public struct ResourceNodeEntry
    {
        public ResourceNodeDef node;
        [Min(0)] public float weight;
    }

    /// <summary>
    /// One modular district (owner, 2026-11-17): a 30 x 20 m cell (or a few) of the map, built as a prefab and
    /// placed on the DistrictGrid. The order districts are placed and unlocked in is decided later; a district
    /// only says what it is and what it spawns each night. Graves and resource nodes are generated every night
    /// inside its District spawn areas, like the starting yard's graves, and banished at overtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/District", fileName = "District_")]
    public sealed class DistrictDef : ScriptableObject
    {
        public string displayName;
        public DistrictKind kind;
        [TextArea] public string description;
        [Tooltip("Cells it covers on the DistrictGrid (x = east, y = north). Most are 1 x 1 (30 x 20 m).")]
        public Vector2Int footprint = Vector2Int.one;
        [Tooltip("Ring it is meant for (1-3). Outer rings hold better graves and richer nodes.")]
        [Range(1, 3)] public int ring = 1;
        [Tooltip("The dressed district: ground, set dressing, a District component with spawn areas. Pivot = centre of its footprint, ground at y = 0.")]
        public GameObject prefab;

        [Header("Graves (every night)")]
        [Min(0)] public int plotCount;
        public GraveTypeEntry[] graveTypes = Array.Empty<GraveTypeEntry>();

        [Header("Resource nodes (every night)")]
        [Min(0)] public int nodeCount;
        public ResourceNodeEntry[] nodes = Array.Empty<ResourceNodeEntry>();

        [Header("Progression sim (written by GreyboxSetup's district branch from its map placement)")]
        [Tooltip("Metres from the portal's deposit point to the middle of its footprint.")]
        [Min(0)] public float portalDistance;
    }
}
