using System;
using GraveyardShift.Core.Economy;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// Something that comes out of a grave and gets carried to the portal. Remains (bone → fresh corpse)
    /// pay Power; grave goods pay Metal and/or Wood (or, rarely, Power).
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Loot", fileName = "Loot_")]
    public sealed class LootDef : ScriptableObject
    {
        public string displayName;
        public LootKind kind;
        [Tooltip("What the portal pays for it, before upgrades.")]
        public ResourceAmount[] yields = Array.Empty<ResourceAmount>();
        [Tooltip("Room it takes in a carry stack. A bone is 1, a fresh corpse 5. An empty stack can always take one item, however big.")]
        [Min(1)] public int slots = 1;
        [Tooltip("At most one in a grave (owner, 2026-11-17: one coin stack). Further goods rolls skip it.")]
        public bool onePerGrave;

        [Tooltip("Optional model. If empty a greybox block in greyboxColor is used, longer for bigger items.")]
        public GameObject prefab;
        public Color greyboxColor = Color.white;
        [Min(0.05f)] public float stackHeight = 0.25f;
    }
}
