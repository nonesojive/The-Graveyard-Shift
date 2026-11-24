using UnityEngine;

namespace GraveyardShift.Gameplay.Rendering
{
    /// <summary>
    /// Draw-call pass (optimization branch, 2026-11-24): the small static props (merged into the SmallProps layer by
    /// the editor's StaticMerge) are not drawn past <see cref="SmallPropsDistance"/> metres. The fog runs 9-62 m, so a
    /// sub-1.2 m prop is a smudge long before then. Spherical, so turning on the spot doesn't make props pop.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class LayerCullDistances : MonoBehaviour
    {
        /// <summary>The layer small static props are merged onto (ProjectSettings/TagManager index 9, "SmallProps").</summary>
        public const int SmallPropsLayer = 9;
        public const string SmallPropsLayerName = "SmallProps";
        public const float SmallPropsDistance = 36f;

        static readonly float[] s_distances = new float[32];

        void OnEnable()
        {
            var cam = GetComponent<Camera>();
            s_distances[SmallPropsLayer] = SmallPropsDistance;
            cam.layerCullDistances = s_distances;
            cam.layerCullSpherical = true;
        }
    }
}
