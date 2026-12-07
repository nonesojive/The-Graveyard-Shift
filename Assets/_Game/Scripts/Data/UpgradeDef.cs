using System;
using GraveyardShift.Core.Economy;
using UnityEngine;

namespace GraveyardShift.Data
{
    public enum UpgradeBranch
    {
        Graveyard = 0,
        Tools = 1,
        Minions = 2,
        Portal = 3,
        Night = 4,
    }

    /// <summary>What a district-branch node does to its district (owner, 2026-11-17).</summary>
    public enum DistrictUpgrade
    {
        None = 0,
        Unlock = 1, // opens the district, with districtAmount of its plots
        Plots = 2,  // opens districtAmount more of its plots
        Tier = 3,   // its graves are lifted to the district's liftedGrave
        Nodes = 4,  // opens districtAmount more of a forest's or mine's nodes
    }

    /// <summary>The upgrade tree's areas round the centre (tree revamp, 2026-11-23; the powers web from 2026-12-04). Append only.</summary>
    public enum TreeArea
    {
        Centre = 0,
        Minions = 1,
        Night = 2,
        Portal = 3,
        Graveyard = 4,
        Wilds = 5,
        Tools = 6,
        // The core-loop rebuild (2026-12-04): the powers web. Append only.
        Mana = 7,
        Grasp = 8,
        RaiseDead = 9,
        Spectral = 10,
        Production = 11,
        Promotion = 12,
        // The map rebuild (piece 4, 2026-12-06): the Land area opens districts and grows their plots. Append only.
        Land = 13,
    }

    /// <summary>The small corner badge on a tree node: what kind of upgrade it is.</summary>
    public enum NodeBadge
    {
        None = 0,
        Speed = 1,   // chevrons: walking or drawing faster
        Swing = 2,   // spark: swinging faster
        Plus = 3,    // more of something
        Percent = 4, // a multiplier
        Reach = 5,   // a ring: further
        Time = 6,    // a clock: longer
    }

    [Serializable]
    public struct UpgradePrerequisite
    {
        public UpgradeDef upgrade;
        [Min(1)] public int minLevel;
    }

    /// <summary>One purchasable upgrade. New upgrades are new assets, not new code.</summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Upgrade", fileName = "Upgrade_")]
    public sealed class UpgradeDef : ScriptableObject
    {
        [Tooltip("Stable save/lookup key. Defaults to the asset name if empty.")]
        [SerializeField] string id;
        public string displayName;
        [TextArea] public string description;
        public UpgradeBranch branch;

        [Min(1)] public int maxLevel = 5;
        [Tooltip("Power: minions and the Necromancer's magic. Metal: tools and equipment. Wood: building and expansion.")]
        public Resource costResource = Resource.Power;
        [Min(0)] public double baseCost = 10;
        [Tooltip("Cost multiplier per level owned. cost = baseCost × growth^level")]
        [Min(1)] public float costGrowth = 1.6f;
        [Tooltip("Your Apprenticeship only (owner, 2026-11-22): the price is everything held, Power, Metal and Wood, " +
                 "whatever that is; buying it also zeroes lifetime earnings. costResource and baseCost are then unused.")]
        public bool costsEverythingHeld;

        [Tooltip("Optional name per level, e.g. Garden Spade / Wooden Shovel / Iron Shovel. Index 0 = level 1.")]
        public string[] levelNames = Array.Empty<string>();

        [Tooltip("Hard requirements: every one must be owned (a minion's boosts need the minion, tool tiers in order, a district's plots need it open).")]
        public UpgradePrerequisite[] prerequisites = Array.Empty<UpgradePrerequisite>();

        [Tooltip("The promotion rank the player must hold before this node opens (0 = no gate). For a promotion seal it is the rank the seal grants.")]
        [Min(0)] public int rank;
        [Tooltip("A promotion seal: free, bought once enough marks are earned; buying it promotes the player to its rank.")]
        public bool isPromotion;

        [Tooltip("Web links to neighbouring nodes (tree revamp, 2026-11-23), written on both ends: the node opens when any " +
                 "linked node is owned (and every prerequisite is). Empty only for the centre.")]
        public UpgradeDef[] links = Array.Empty<UpgradeDef>();

        [Tooltip("Where the node sits on the upgrade tree (UI units; Your Apprenticeship is at 0,0, +y is down). " +
                 "Lines are drawn along the links.")]
        public Vector2 treePosition;

        [Header("Tree look (tree revamp, 2026-11-23)")]
        public TreeArea area;
        [Tooltip("The family the node belongs to (\"Bone Appetit\"): the popup says how many of it are owned. Empty = none.")]
        public string family = "";
        [Tooltip("A big moment: drawn as a diamond.")]
        public bool big;
        [Tooltip("Icon key: a prefab name without PF_ (rendered as a white silhouette), or glyph:moon|wind|boot|sack.")]
        public string icon = "";
        public NodeBadge badge;
        public StatModifierSpec[] modifiersPerLevel = Array.Empty<StatModifierSpec>();

        [Header("District branch (leave None for ordinary upgrades)")]
        [Tooltip("The district this node opens or improves.")]
        public DistrictDef district;
        public DistrictUpgrade districtEffect;
        [Tooltip("Unlock / Plots: how many of the district's plots it opens. Tier: grave tiers added.")]
        [Min(0)] public int districtAmount;

        public string Id => string.IsNullOrEmpty(id) ? name : id;

        /// <summary>Name of level <paramref name="level"/> (1-based) if levelNames has one, else the display name.</summary>
        public string NameForLevel(int level) =>
            levelNames != null && level >= 1 && level <= levelNames.Length && !string.IsNullOrEmpty(levelNames[level - 1])
                ? levelNames[level - 1] : displayName;

        /// <param name="ownedLevel">Levels already owned; returns the price of the next one.</param>
        public double CostForLevel(int ownedLevel) => Math.Round(baseCost * Math.Pow(costGrowth, ownedLevel));
    }
}
