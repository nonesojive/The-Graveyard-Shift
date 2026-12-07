using UnityEngine;

namespace GraveyardShift.Gameplay.Rendering
{
    /// <summary>
    /// Per-layer draw distances on the player camera, measured spherically (<c>layerCullSpherical</c>). Unity logs that the
    /// flag is for the built-in renderer only, but the culling here follows it: with the flag off (planar) the late-game
    /// stair-top view drew 2,689 calls and 1.75 M triangles instead of about 2,230 and 1.18 M (Task 13 fix round 1, run A
    /// against runs 1-4; the A/B is in the task 13 report), since planar culling keeps everything off to the side out to
    /// 68 m of depth. Under spherical culling a thing off to the side can be culled while its fog is short of full; at
    /// 68 m it is already past the 62 m fog's end either way.
    /// <list type="bullet">
    /// <item>Draw-call pass (optimization branch, 2026-11-24): the small static props (merged into the SmallProps layer
    /// by the editor's StaticMerge) stop at <see cref="SmallPropsDistance"/> m; a sub-1.2 m prop is a smudge long before
    /// the fog's end.</item>
    /// <item>Sight lines (piece 4, Task 13, "silhouettes far, fog near"): the far clip is 350 m, but every other layer
    /// stops <see cref="FogMargin"/> m past the fog's end (the scene's own <see cref="RenderSettings.fogEndDistance"/>,
    /// 62 m: so 68 m, the old far clip), where fog has already hidden it. Only the <see cref="SilhouetteLayer"/> (the
    /// skyline's low-detail stand-ins) draws out to the far clip (a distance of 0 means the far clip).</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class LayerCullDistances : MonoBehaviour
    {
        /// <summary>The layer small static props are merged onto (ProjectSettings/TagManager index 9, "SmallProps").</summary>
        public const int SmallPropsLayer = 9;
        public const string SmallPropsLayerName = "SmallProps";
        public const float SmallPropsDistance = 36f;

        /// <summary>The skyline's stand-ins (TagManager index 10, "Silhouette"): drawn to the far clip.</summary>
        public const int SilhouetteLayer = 10;
        public const string SilhouetteLayerName = "Silhouette";
        /// <summary>How far past the fog's end every ordinary layer still draws.</summary>
        public const float FogMargin = 6f;

        static readonly float[] s_distances = new float[32];

        /// <summary>Fills <paramref name="into"/> (32 entries) for a fog ending at <paramref name="fogEnd"/> metres.</summary>
        public static void Fill(float[] into, float fogEnd)
        {
            float ordinary = fogEnd + FogMargin;
            for (int i = 0; i < into.Length; i++) into[i] = ordinary;
            into[SmallPropsLayer] = SmallPropsDistance;
            into[SilhouetteLayer] = 0f;
        }

        void OnEnable()
        {
            var cam = GetComponent<Camera>();
            Fill(s_distances, RenderSettings.fogEndDistance);
            cam.layerCullDistances = s_distances;
            cam.layerCullSpherical = true; // logs a built-in-only warning, but cuts the draws: see the class summary
        }
    }
}
