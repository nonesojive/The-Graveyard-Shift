using System;
using UnityEngine;

namespace GraveyardShift.Data
{
    [Serializable]
    public struct LootEntry
    {
        public LootDef loot;
        [Min(0)] public float weight;
    }

    /// <summary>
    /// Shallow → Plain → Family Plot → (Crypt → Mausoleum → Royal Tomb later).
    /// Every grave holds exactly one set of remains; better graves push the odds toward fresher bodies.
    /// On top of that, a few chances at grave goods, with a pity counter so long dry streaks end.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Grave Type", fileName = "Grave_")]
    public sealed class GraveTypeDef : ScriptableObject
    {
        public string displayName;
        [Tooltip("Spawns once the GraveTier stat reaches this value.")]
        [Min(0)] public int tier;
        [Min(0)] public float spawnWeight = 1f;
        [Tooltip("Seconds to dig at DigSpeed 1.")]
        [Min(0.1f)] public float digTime = 2f;

        [Header("Remains (always exactly one)")]
        public LootEntry[] remainsTable = Array.Empty<LootEntry>();

        [Header("Grave goods (optional)")]
        [Min(0)] public int goodsRolls = 1;
        [Tooltip("Chance per roll of finding anything.")]
        [Range(0f, 1f)] public float goodsChance = 0.1f;
        [Tooltip("Added to the chance after every miss, reset on a hit (pity).")]
        [Range(0f, 1f)] public float goodsPityStep = 0.03f;
        public LootEntry[] goodsTable = Array.Empty<LootEntry>();

        [Header("Breakable marker (the wooden cross on shallow graves)")]
        [Tooltip("What breaking the marker drops. Empty = the marker can't be broken.")]
        public LootDef markerLoot;
        [Tooltip("Seconds of work to break it at speed 1 (bare hands are 0.5).")]
        [Min(0f)] public float markerWork;

        [Tooltip("Optional model. If empty a greybox headstone + mound is built.")]
        public GameObject prefab;
        public Color greyboxColor = new(0.55f, 0.55f, 0.6f);
        [Tooltip("Faint emissive rarity glow so graves read in the dark.")]
        public Color rarityGlow = Color.black;
    }
}
