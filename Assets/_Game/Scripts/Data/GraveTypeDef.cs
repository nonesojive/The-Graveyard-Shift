using System;
using GraveyardShift.Gameplay;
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

        [Header("Structure (crypts and mausoleums)")]
        [Tooltip("A building, not a pit: its stone door is broken with the pick (WorkKind.Metal) instead of the grave being dug. " +
                 "It has no marker, and its loot is thrown out of the doorway when the door goes.")]
        public bool structure;
        [Tooltip("Seconds of work to break the door at speed 1 (structures only; digTime is the dig's).")]
        [Min(0f)] public float breakWork;

        [Header("Remains (exactly one set, or remainsRolls sets)")]
        public LootEntry[] remainsTable = Array.Empty<LootEntry>();
        [Tooltip("How many times the remains table is rolled (a mausoleum holds three bodies).")]
        [Min(1)] public int remainsRolls = 1;

        [Header("Grave goods (optional)")]
        [Min(0)] public int goodsRolls = 1;
        [Tooltip("Chance per roll of finding anything.")]
        [Range(0f, 1f)] public float goodsChance = 0.1f;
        [Tooltip("Added to the chance after every miss, reset on a hit (pity).")]
        [Range(0f, 1f)] public float goodsPityStep = 0.03f;
        public LootEntry[] goodsTable = Array.Empty<LootEntry>();

        [Header("Breakable marker (the wooden grave marker on shallow graves, the headstone on the others)")]
        [Tooltip("What breaking the marker drops. Empty = the marker can't be broken.")]
        public LootDef markerLoot;
        [Tooltip("Seconds of work to break it at speed 1 (bare hands are 0.5).")]
        [Min(0f)] public float markerWork;
        [Tooltip("What works it (ToolRules): Wood = hands or an axe (the wooden marker), Metal = hands or a pick (a stone headstone, owner 2026-11-27).")]
        public WorkKind markerKind = WorkKind.Wood;
        [Tooltip("The HUD's name for it. Empty = \"Wooden Grave Marker\" (Grave.MarkerLabel).")]
        public string markerLabel;

        [Header("Standard grave size (owner, 2026-11-17: one fixed size per type)")]
        [Tooltip("Inside of the pit in metres: width (x) and length (y). Everything the type can roll must fit, goods " +
                 "on and around the body (GraveFitTests checks). Zero = the builder works out the smallest that fits.")]
        public Vector2 pitSize;
        [Tooltip("Pit depth in metres, ground to floor. Zero = worked out with pitSize.")]
        [Min(0f)] public float pitDepth;

        [Tooltip("Optional model. If empty a greybox headstone + mound is built.")]
        public GameObject prefab;
        public Color greyboxColor = new(0.55f, 0.55f, 0.6f);
        [Tooltip("Faint emissive rarity glow so graves read in the dark.")]
        public Color rarityGlow = Color.black;
    }
}
