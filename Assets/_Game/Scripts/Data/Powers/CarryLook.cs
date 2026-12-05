using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// The look of the Grasp's wisps and the carry orb (piece 2). Seeded from the spike's <c>NecroCarryLook</c> defaults.
    /// Looks only: the stack, its slots, pick-up, toss and set-down are the game's own. No lights.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Powers/Carry Look", fileName = "CarryLook")]
    public sealed class CarryLook : ScriptableObject
    {
        [Header("Grasp wisps")]
        public bool wispsOn = true;
        public float wispAlpha = 0.35f;
        public float wispWidth = 0.035f;
        [Tooltip("How far the strands writhe off the straight line, metres.")]
        public float wispWave = 0.12f;
        public float wispReachSeconds = 0.25f;
        [Tooltip("Strands per piece of loot.")]
        public int wispStrands = 2;

        [Header("Carry orb")]
        public bool orbOn = true;
        [Tooltip("Camera space; a little right of centre.")]
        public Vector3 orbOffset = new Vector3(0.4f, -0.4f, 1.35f);
        public float orbRadius = 0.32f;
        [Tooltip("Degrees a second round the ball.")]
        public float orbSpin = 70f;
        [Tooltip("x the stack's own carried scale: 1 = the size they had in the stack.")]
        public float orbItemScale = 1f;
        public float orbGlowAlpha = 0.16f;
        [Tooltip("Motes a second.")]
        public float orbMotes = 18f;

        public Color green = new Color(0.45f, 1f, 0.6f, 1f);
    }
}
