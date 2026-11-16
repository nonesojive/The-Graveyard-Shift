namespace GraveyardShift.Core.Stats
{
    /// <summary>
    /// Every tunable number in the game. Upgrades write modifiers against these;
    /// systems read them from the <see cref="StatSheet"/>. Append only — values are
    /// serialized by index in ScriptableObjects, so never reorder or delete.
    /// </summary>
    public enum StatId
    {
        // Tools / player
        DigSpeed = 0,
        CarryCapacity = 1,
        MoveSpeed = 2,
        ToolTier = 3,
        HandSpeed = 4,  // bare-hands work speed on anything (digging, punching wood)   // 0 bare hands, 1 garden spade, 2 wooden shovel, 3 iron shovel (what you hold, not how fast)

        // Night
        NightLength = 10,

        // Graveyard
        PlotCount = 20,
        GraveTier = 21,

        // Portal
        PortalRadius = 30,
        PowerMult_Bones = 31,   // Power from remains (bones and bodies)
        PowerMult_Gold = 32,    // unused since the three-resource economy (2026-11-11); kept for index stability
        PowerMult_Cursed = 33,  // unused, as above
        PowerMult_All = 34,     // all Power
        MetalMult = 35,
        WoodMult = 36,

        // Minions
        MinionDiggers = 40,
        MinionHaulers = 41,
        MinionDigSpeed = 42,
        MinionCarryCapacity = 43,
        MinionMoveSpeed = 44,
    }
}
