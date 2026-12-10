namespace GraveyardShift.Core.Map
{
    /// <summary>
    /// The stencil value a grave opening writes and the ground on its floor skips (map rework, piece 1). An opening marks
    /// its pixels with no depth test, so with one value for every floor a pit in a sunken field cut holes in the yard
    /// ground in front of it (and a yard pit in a raised district's slab seen from above it). Each floor level gets its
    /// own bit (the shaders mask with it, so where a crypt's pit lies behind a churchyard's, both marks stand): ground skips
    /// only openings on its own floor. Plain C#.
    /// </summary>
    public static class GroundStencil
    {
        /// <summary>The yard and every district at yard level.</summary>
        public const int Level = 1;
        /// <summary>Districts sunk below the yard (the Potter's Field, floor -1).</summary>
        public const int Sunken = 2;
        /// <summary>Districts raised above the yard (terraces).</summary>
        public const int Raised = 4;
        /// <summary>The Family Terraces' middle and top ledges (6 m and 9 m up).</summary>
        public const int Ledge = 8, HighLedge = 16;

        /// <summary>The stencil value for a floor at <paramref name="floorY"/> (yard level is 0).</summary>
        public static int ForFloor(float floorY) => floorY < -0.01f ? Sunken : floorY > 7.5f ? HighLedge : floorY > 4.5f ? Ledge : floorY > 0.01f ? Raised : Level;
    }
}
