namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// What is still to haul in overtime (final fix wave, 2026-11-20: the sim's player clocks off once the last hauls
    /// are a trickle, a real player had nothing to go on). Information only, read from the existing registries with no
    /// allocation; it changes no rule. Loot on the portal's base or drawn into it is not counted: it is safe already
    /// (<see cref="Portal.FlushOffered"/> pays it when the night ends).
    /// </summary>
    public readonly struct HaulLeft
    {
        /// <summary>Loose loot lying about, off the portal's base: someone still has to fetch it.</summary>
        public readonly int Lying;
        /// <summary>Carried (by you or a minion), in the air, or still smelting into an ingot.</summary>
        public readonly int OnTheWay;

        public HaulLeft(int lying, int onTheWay) { Lying = lying; OnTheWay = onTheWay; }

        public bool Nothing => Lying == 0 && OnTheWay == 0;

        public static HaulLeft Count()
        {
            int lying = 0, onTheWay = 0;
            var portal = Portal.Active;
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (p == null) continue;
                if (portal != null && portal.IsOnBase(p.transform.position)) continue; // the portal's already
                lying++;
            }
            onTheWay += LootPickup.FlyingCount;
            var stacks = CarryStack.All;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i] != null) onTheWay += stacks[i].Count;
            var smelter = Smelting.Smelter.Active;
            if (smelter != null && smelter.Built) onTheWay += smelter.Core.IngotsToCome;
            // The Coffin Bench: crafts under way and the crafts its table could still start are crates to come, while
            // someone can still work them (leaving would lose them at dawn without Lumber Stockpile).
            var bench = Coffins.CoffinBench.Active;
            if (bench != null && bench.Built && bench.IsWorkable) onTheWay += bench.Core.CraftsToCome;
            return new HaulLeft(lying, onTheWay);
        }

        /// <summary>The overtime HUD line, e.g. "3 lying · 5 on the way".</summary>
        public string Line() => Nothing
            ? Core.Localization.Loc.Get("hud.haul.none")
            : Core.Localization.Loc.Format("hud.haul.counts", ("lying", Lying), ("coming", OnTheWay));
    }
}
