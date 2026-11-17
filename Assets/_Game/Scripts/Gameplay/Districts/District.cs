using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// Sits on the root of every district prefab. Data only: what the district is and where things may spawn.
    /// Spawn areas are rectangles in the district's local XZ (pivot = footprint centre, x/y of the Rect = min
    /// corner in local X/Z); graves and nodes are placed inside them each night, clear of the colliders under
    /// <see cref="dressing"/>.
    /// </summary>
    public sealed class District : MonoBehaviour
    {
        public DistrictDef def;
        [Tooltip("Where graves may go (local XZ rects).")]
        public List<Rect> graveAreas = new();
        [Tooltip("Where trees / ore nodes may go (local XZ rects).")]
        public List<Rect> nodeAreas = new();
        [Tooltip("Static set dressing; nothing spawns within clearance of its colliders.")]
        public Transform dressing;

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.6f, 0.4f, 0.2f, 0.6f);
            foreach (var r in graveAreas) Gizmos.DrawWireCube(new Vector3(r.center.x, 0.05f, r.center.y), new Vector3(r.width, 0.1f, r.height));
            Gizmos.color = new Color(0.3f, 0.8f, 0.3f, 0.6f);
            foreach (var r in nodeAreas) Gizmos.DrawWireCube(new Vector3(r.center.x, 0.05f, r.center.y), new Vector3(r.width, 0.1f, r.height));
        }
    }
}
