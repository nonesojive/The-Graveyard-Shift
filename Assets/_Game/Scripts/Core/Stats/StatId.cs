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
        AxeTier = 5,    // 0 none, 1 hatchet, 2 woodsman's axe, 3 iron axe
        AxeSpeed = 6,   // axe work speed on wood
        PickTier = 7,   // 0 none, 1 old pick, 2 iron pick, 3 steel pick
        PickSpeed = 8,  // pickaxe work speed on metal
        // Strokes (2026-11-18, owner: hold to keep swinging; upgrades raise swing speed and power). A tool's power
        // stat (DigSpeed / AxeSpeed / PickSpeed) is how big a chunk one stroke takes; its swing stat how fast the
        // strokes come. Work per second = power x swing, so pacing is unchanged by the split.
        SwingSpeed = 9,  // digging-tool strokes (Sharper Shovel)
        AxeSwing = 11,   // axe strokes (Keener Edge)
        PickSwing = 12,  // pickaxe strokes (Tempered Pick)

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
        PortalSuck = 37,        // how fast the portal draws in what lies on its base (x; Portal Hunger)

        // Minions (owner, 2026-11-18): the Intern does every job a bit slower; specialists only do their own
        // job and leave what they free on the ground; zombies carry everything.
        MinionDiggers = 40,        // skeleton diggers
        MinionHaulers = 41,        // zombie haulers (were skeleton haulers)
        MinionDigSpeed = 42,       // diggers' swing speed
        MinionCarryCapacity = 43,  // zombies' carry slots
        MinionMoveSpeed = 44,      // diggers' walking speed
        MinionInterns = 45,
        MinionLoggers = 46,
        MinionMiners = 47,
        InternWorkSpeed = 48,      // interns' swing speed on anything
        InternMoveSpeed = 49,
        InternCarryCapacity = 50,
        ZombieMoveSpeed = 51,
        LoggerChopSpeed = 52,
        LoggerMoveSpeed = 53,
        MinerSwingSpeed = 54,
        MinerMoveSpeed = 55,

        // The Necromancer's Grasp (2026-11-18): hold F to draw loose loot into your hands. Owned from the start since 2026-11-27 (base 4 m, 3 m/s); 0 range would turn it off.
        PullRange = 56,     // metres
        PullStrength = 57,  // metres per second items fly at you

        // The smelter (2026-11-19). Built, Keep and Stoker are 0/1 switches the upgrade nodes flip.
        SmelterBuilt = 58,     // 1 once the smelter is built
        SmelterKeep = 59,      // 1 = Banked Coals: queue, fuel and in-progress smelts survive the night
        SmeltSpeed = 60,       // multiplier on smelting speed (base 1; each Bellows adds 35%)
        SmelterCrucibles = 61, // smelts at once (base 1)
        SmelterStoker = 62,    // 1 = a carrier feeds the smelter

        // Overtime (post-playtest redesign, 2026-11-21).
        MinionOvertime = 63,   // seconds minions keep working after the night timer ends (base 10; Overtime Pay adds)
        LootPersists = 64,     // 1 = Night Watchman's Ledger: loose loot resting in the yard at clock-off stays for the next night

        // Stamina (owner, playtest 2026-11-21): sprinting and every blow spend it; running out slows, never stops.
        StaminaMax = 65,       // the pool (base 100; Second Wind adds)
        StaminaCost = 66,      // multiplier on sprint and blow costs (base 1; Steady Breath takes 15% off each)
        StaminaRegen = 67,     // refill per second once resting (base 25)

        // The Coffin Bench (Coffin Contract, 2026-11-26): wood and iron ingots in, coffins out.
        CoffinBenchBuilt = 68,    // 1 once the bench is built
        CoffinKeep = 69,          // 1 = Lumber Stockpile: wood, ingots and progress survive the night
        CraftSpeed = 70,          // multiplier on crafting speed (base 1)
        CoffinSpots = 71,         // crafting spots at the bench (base 1, at most 4)
        CoffinsPerCraft = 72,     // coffins one finished craft makes (base 1)
        BenchSupply = 73,         // 1 = carriers feed the bench
        MinionCarpenters = 74,    // skeleton carpenters (base 0)
        CarpenterMoveSpeed = 75,  // carpenters' walking speed (base 3)
        CarpenterWorkSpeed = 76,  // carpenters' crafting speed (base 0.5)

        // The power rebuild (core loop, 2026-12-04): Power is the only currency; Mana is the pool the powers spend.
        ManaMax = 77,             // mana pool (base 100)
        ManaRegen = 78,           // mana per second (base 0)
        ManaCostMult = 79,        // multiplier on every power's cost (base 1)
        ManaPerDeposit = 80,      // mana gained per deposit (base 0)
        // The Grasp's own numbers (its reach and flight speed stay PullRange 56 and PullStrength 57).
        GraspStrength = 81,       // how much the Grasp can lift at once (base 3)
        GraspMaxTargets = 82,     // loose items held at once (base 3)
        GraspCost = 83,           // mana per item pulled (base 5)
        GraspCooldown = 84,       // seconds between casts (base 1)
        // Raise Dead: spectral minions.
        RaiseDead = 85,           // flag 0/1
        RaiseRange = 86,          // base 6
        RaiseStrength = 87,       // base 1
        RaiseCap = 88,            // most raised at once (base 2)
        RaiseCost = 89,           // base 25
        RaiseCooldown = 90,       // base 1
        RaiseMaxTargets = 91,     // base 1
        RaiseDuration = 92,       // seconds a raised minion lasts (base 30)
        RaiseUntilClockOff = 93,  // flag 0/1: raised minions last until clock-off
        RaiseDiggers = 94,        // flag 0/1
        RaiseLoggers = 95,        // flag 0/1
        RaiseMiners = 96,         // flag 0/1
        RaiseCarpenters = 97,     // flag 0/1
        RaiseInterns = 98,        // flag 0/1
        // Spectral tools (cast at a target from range).
        ShovelOwned = 99,         // flag 0/1
        ShovelRange = 100,        // base 6
        ShovelStrength = 101,     // base 1
        ShovelSpeed = 102,        // base 1
        ShovelMaxTargets = 103,   // base 1
        ShovelCost = 104,         // base 15
        ShovelCooldown = 105,     // base 1.5
        AxeOwned = 106,           // flag 0/1
        AxeRange = 107,           // base 6
        AxeStrength = 108,        // base 1.5 (the per-kind work speed folded in)
        SpectralAxeSpeed = 109,   // base 1 (named apart from AxeSpeed 6, the player's axe)
        AxeMaxTargets = 110,      // base 1
        AxeCost = 111,            // base 15
        AxeCooldown = 112,        // base 1.5
        PickOwned = 113,          // flag 0/1
        PickRange = 114,          // base 6
        PickStrength = 115,       // base 1.5 (the per-kind work speed folded in)
        SpectralPickSpeed = 116,  // base 1 (named apart from PickSpeed 8, the player's pick)
        PickMaxTargets = 117,     // base 1
        PickCost = 118,           // base 15
        PickCooldown = 119,       // base 1.5
        // Crafting stations (piece 3). Kiln, sawmill and nail press are built, kept overnight, sped up and widened by
        // nodes; the smelter and the bench keep their own stats above.
        KilnBuilt = 120,          // flag 0/1
        KilnKeep = 121,           // flag 0/1: stock and jobs survive dawn
        KilnSpeed = 122,          // base 1
        KilnSlots = 123,          // base 1
        SawmillBuilt = 124,       // flag 0/1
        SawmillKeep = 125,        // flag 0/1
        SawmillSpeed = 126,       // base 1
        SawmillSpots = 127,       // base 1
        NailPressBuilt = 128,     // flag 0/1
        NailPressKeep = 129,      // flag 0/1
        NailPressSpeed = 130,     // base 1
        NailPressSpots = 131,     // base 1
        RaiseSawyers = 132,       // flag 0/1: Raise Dead can raise skeleton sawyers (work the sawmill)
        SawyerMoveSpeed = 133,    // base 3
        SawyerWorkSpeed = 134,    // base 0.5
        RaiseSmiths = 135,        // flag 0/1: Raise Dead can raise skeleton smiths (work the nail press)
        SmithMoveSpeed = 136,     // base 3
        SmithWorkSpeed = 137,     // base 0.5
        // The carts (piece 4): Bigger Carts and Faster Carts, in the Portal area.
        CartCapacity = 138,       // base 12 slots
        CartSpeed = 139,          // base 6 m/s
    }
}
