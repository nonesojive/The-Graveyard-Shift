namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// Carrying by slots: a bone takes 1, a fresh corpse 5. An empty stack can always take one item,
    /// however big, so a corpse can always be carried (alone) even before capacity upgrades.
    /// </summary>
    public static class CarryRules
    {
        public static bool CanFit(int usedSlots, int itemCount, int capacity, int itemSlots) =>
            itemCount == 0 || usedSlots + itemSlots <= capacity;

        /// <summary>No room left even for a 1-slot item.</summary>
        public static bool IsFull(int usedSlots, int itemCount, int capacity) =>
            itemCount > 0 && usedSlots >= capacity;
    }
}
