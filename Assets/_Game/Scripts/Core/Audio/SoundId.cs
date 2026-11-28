namespace GraveyardShift.Core.Audio
{
    /// <summary>
    /// Every sound the game asks for (Docs/sound-list.md). Append only: the bank asset stores these as ints. A sound with
    /// no clips in the bank is silent, so a slot can be wired before its sound is chosen.
    /// </summary>
    public enum SoundId
    {
        None = 0,
        // Player
        Footstep = 1,
        HeavyBreathing = 2,
        CatchBreath = 3,
        FootstepStone = 4,
        // Digging and working
        SwingWhoosh = 10,
        HandsScoop = 11,
        ShovelDig = 12,
        GraveDugOut = 13,
        PunchWood = 14,
        AxeChop = 15,
        PickaxeRock = 16,
        CrossBreaks = 17,
        TreeFalls = 18,
        OreBreaks = 19,
        ToolEquip = 20,
        // Loot
        PickUpBone = 30,
        PickUpMetal = 31,
        PickUpWood = 32,
        PickUpBody = 33,
        TossWhoosh = 34,
        LandBone = 35,
        LandMetal = 36,
        LandWood = 37,
        LandBody = 38,
        TooFull = 39,
        LootPopsOut = 40,
        CoinJingle = 41,
        // Portal
        PortalHum = 50,
        LootDrawnIn = 51,
        DepositPower = 52,
        DepositMetal = 53,
        DepositWood = 54,
        BigDeposit = 55,
        GraspPull = 56,
        GraspCatch = 57,
        // Smelter
        FurnaceRoar = 60,
        OreIn = 61,
        IngotHiss = 62,
        Bellows = 63,
        // Minions
        SkeletonRises = 70,
        SkeletonClack = 71,
        ZombieGroan = 72,
        ZombieShuffle = 73,
        // Graves
        GraveSummoned = 80,
        GraveBanished = 81,
        // Night flow
        NightfallSting = 90,
        ClockTick = 91,
        OvertimeBell = 92,
        MinionsClockOff = 93,
        BackInWorkshop = 94,
        // Workshop
        PaperUnfold = 100,
        PaperFold = 101,
        StampThunk = 102,
        Buy = 103,
        CantAfford = 104,
        NodeHover = 105,
        TreeOpen = 106,
        TreeClose = 107,
        // UI
        UiHover = 110,
        UiClick = 111,
        UiBack = 112,
        SliderTick = 113,
        GameSaved = 114,
        // Ambience (loops, and the gusts sprinkled over the night)
        AmbNight = 120,
        AmbWorkshop = 121,
        AmbForest = 122,
        AmbMine = 123,
        WindGust = 124,
        WorkshopDrip = 125,
        AmbNightCrickets = 126,
        // Music
        MusicTitle = 140,
        MusicNight = 141,
        MusicOvertime = 142,
        MusicWorkshop = 143,
        MusicWin = 144,
        MusicDemoEnd = 145,
        // The intro (playtest 2026-11-23): the car radio's stations and the crash's beats
        IntroRadioStatic = 150,
        IntroAlert = 151,
        IntroTyreScreech = 152,
        IntroCrash = 153,
        IntroRadioJazz = 154,
        IntroRadioSquirrel = 155,
        IntroSwoosh = 156,
        IntroTunnelRush = 157,
        // Owner's audition, 2026-11-27: more radio stations to flick through, and the minions' own sink at clock-off
        IntroRadioCoffee = 158,
        IntroRadioFunk = 159,
        IntroRadioEasy = 160,
        IntroRadio8Bit = 161,
        MinionSinks = 82,
    }
}
