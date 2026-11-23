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
        Tier = 3,   // its graves are districtAmount grave tiers better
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

        public UpgradePrerequisite[] prerequisites = Array.Empty<UpgradePrerequisite>();

        [Tooltip("Where the node sits on the upgrade tree (UI units; the Necromancer's seal is at 0,0, +y is down). " +
                 "Links come from the prerequisites; a node without any links to the seal.")]
        public Vector2 treePosition;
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
