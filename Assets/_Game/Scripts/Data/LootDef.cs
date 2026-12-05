using System;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// Something that comes out of a grave and gets carried to the portal. Remains (bone → fresh corpse) and the odd
    /// good pay Power; grave goods count as a material (<see cref="material"/>) toward the day's shift order.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Loot", fileName = "Loot_")]
    public sealed class LootDef : ScriptableObject
    {
        public string displayName;
        public LootKind kind;
        [Tooltip("What the portal pays for it, before upgrades. Only the Power part is paid; Metal and Wood entries are not (a good counts as its material on the order instead).")]
        public ResourceAmount[] yields = Array.Empty<ResourceAmount>();
        [Tooltip("What the portal counts it as on the day's shift order (None for remains and pure Power: they pay Power instead). " +
                 "Metal and Wood never go into the wallet any more.")]
        public MaterialKind material;
        [Tooltip("How many units of that material one piece is worth on an order. A coffin crate's units are set at swallow time.")]
        public double materialUnits;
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
