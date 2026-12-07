using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// One district of the piece 4 map, on its root under <c>Graveyard/Map</c>. Data only: what the district is and where
    /// its graves and resource nodes go, in world space, filled by <c>MapBuilder</c> from the <see cref="MapLayout"/>:
    /// plots nearest the gate first (the generator spawns the first <c>OpenPlots</c>), node spots nearest the gate first
    /// (the first <c>OpenNodes</c>).
    /// </summary>
    public sealed class District : MonoBehaviour
    {
        public DistrictDef def;
        [Tooltip("Where each plot goes, in world space, nearest the gate first (filled by MapBuilder from the MapLayout).")]
        public List<MapLayout.PlotSpot> plots = new();
        [Tooltip("Where each tree / ore node goes, in world space, nearest the gate first (filled by MapBuilder from the MapLayout).")]
        public List<Vector3> nodeSpots = new();
        [Tooltip("Static set dressing (the landmark); nothing spawns within clearance of its colliders.")]
        public Transform dressing;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.4f, 0.2f, 0.6f);
            foreach (var p in plots) Gizmos.DrawWireCube(p.position + Vector3.up * 0.05f, new Vector3(1.5f, 0.1f, 2.5f));
            Gizmos.color = new Color(0.3f, 0.8f, 0.3f, 0.6f);
            foreach (var n in nodeSpots) Gizmos.DrawWireSphere(n, 1f);
        }
    }
}
