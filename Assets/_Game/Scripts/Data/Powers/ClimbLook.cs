using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// The raise climb-out (piece 2): a raised minion rises from the pit floor to the rim, then hops onto the ground
    /// beside the grave. Seeded from the throwaway spike's climb-out numbers.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Powers/Climb Look", fileName = "ClimbLook")]
    public sealed class ClimbLook : ScriptableObject
    {
        [Tooltip("Pit floor to standing beside the grave, seconds.")]
        public float climbSeconds = 1.6f;
        [Tooltip("Of that, the part spent rising up out of the pit (the rest steps out).")]
        [Range(0.05f, 0.95f)] public float riseShare = 0.65f;
        [Tooltip("Height of the hop over the rim, metres.")]
        public float hopHeight = 0.18f;
        [Tooltip("Size of the scramble bob while rising, metres.")]
        public float scrambleBob = 0.04f;
        [Tooltip("The green glow welling up out of the pit is the graves' summon beam; no extra lights.")]
        public bool pitGlow = true;
    }
}
