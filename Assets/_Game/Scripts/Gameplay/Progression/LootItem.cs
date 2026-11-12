using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>A rolled piece of loot. Value type; the GameObject that shows it is a LootPickup.</summary>
    public readonly struct LootItem
    {
        public readonly LootDef Def;

        public LootItem(LootDef def) => Def = def;

        public int Slots => Def != null ? Def.slots : 1;
    }
}
