using GraveyardShift.Gameplay.Progression;

namespace GraveyardShift.Core.Powers
{
    /// <summary>
    /// What the Necromancer's Grasp may start flying (piece 2, Task 8). Plain C#, no state. It is the carry stack's own
    /// slot rule (<see cref="CarryRules.CanFit"/>) applied to the pieces in flight, with GraspStrength as the capacity,
    /// plus the GraspMaxTargets cap on how many pieces fly at once.
    /// </summary>
    public static class GraspRules
    {
        /// <summary>
        /// Whether one more piece may start flying. An empty Grasp (nothing in flight) always takes one piece, however
        /// big, as long as it may take any at all (<paramref name="maxTargets"/> at least 1); after that the pieces in
        /// flight are capped by <paramref name="maxTargets"/> and by <paramref name="strength"/> in slots.
        /// </summary>
        /// <param name="inFlightCount">Pieces flying to the hand right now.</param>
        /// <param name="inFlightSlots">Their slots added up.</param>
        /// <param name="itemSlots">The candidate's slots.</param>
        /// <param name="maxTargets">GraspMaxTargets, whole pieces.</param>
        /// <param name="strength">GraspStrength, in slots.</param>
        public static bool CanStart(int inFlightCount, int inFlightSlots, int itemSlots, int maxTargets, int strength)
        {
            if (maxTargets <= 0 || inFlightCount >= maxTargets) return false;
            return CarryRules.CanFit(inFlightSlots, inFlightCount, strength, itemSlots);
        }
    }
}
