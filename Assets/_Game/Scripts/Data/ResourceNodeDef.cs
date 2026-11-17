using System;
using GraveyardShift.Gameplay;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// A tree or an ore vein that grows back every night in a district (owner, 2026-11-17). Spawned with a
    /// Breakable configured from this (Configure(displayName, workKind, work, drops)) and banished at overtime
    /// like graves. The starting yard's nine trees are not nodes: they stay broken for the run.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Resource Node", fileName = "Node_")]
    public sealed class ResourceNodeDef : ScriptableObject
    {
        public string displayName;
        public WorkKind workKind = WorkKind.Wood;
        [Tooltip("Seconds of work at speed 1 (bare hands are 0.5).")]
        [Min(0.1f)] public float work = 8f;
        public LootDef[] drops = Array.Empty<LootDef>();
        [Tooltip("Model with colliders on the root or children. Pivot at the base.")]
        public GameObject prefab;
        [Tooltip("Clear ground it needs around its pivot, metres.")]
        [Min(0.5f)] public float radius = 1.5f;
    }
}
