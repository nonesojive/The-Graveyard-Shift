using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay.Progression;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// What is left in the yard when the player walks down the stairs (post-playtest fix, 2026-11-21: the newsletter
    /// said "dropped on the stairs" for every minion's stack too and never mentioned loot left lying about). Counted
    /// from the registries just before <see cref="NightController.EndNight"/> clears them, after the portal has
    /// flushed its base (so nothing on the base is left): loose loot off the base (refused ore and fuel on a full hearth
    /// included: dawn releases it, Banked Coals or not), loot still in the air, and every stack except the player's own (minions' loads that never land). Valued with
    /// <see cref="LootValue"/>, Power only, which is what the portal would have paid (core-loop rebuild, 2026-12-04: it pays
    /// only the Power part; a material counts on the shift order instead, so its Metal and Wood are not "lost"). Information only.
    /// <para>With the Night Watchman's Ledger (<see cref="StatId.LootPersists"/>, overtime redesign 2026-11-21), loose
    /// loot that <see cref="Keeps"/> says stays for the next night is counted apart, as <see cref="Kept"/>, not lost.
    /// Loot in the air, on a minion's head, or inside the smelter is still lost.</para>
    /// </summary>
    public readonly struct LeftBehind
    {
        public readonly int Items;
        public readonly ResourceSet Value;
        /// <summary>Loose loot the Ledger keeps for the next night (not in <see cref="Items"/>).</summary>
        public readonly int Kept;
        public readonly ResourceSet KeptValue;

        /// <summary>Coffins in the crates counted in <see cref="Items"/> (a crate pays nothing, so this names them).</summary>
        public readonly int Coffins;

        public LeftBehind(int items, ResourceSet value, int kept = 0, ResourceSet keptValue = default, int coffins = 0)
        {
            Items = items; Value = value; Kept = kept; KeptValue = keptValue; Coffins = coffins;
        }

        /// <summary>The Ledger is owned: loose loot resting in the yard at clock-off stays for the next night.</summary>
        public static bool LedgerOwned(StatSheet stats) => stats != null && stats.GetInt(StatId.LootPersists) >= 1;

        /// <summary>
        /// Would the Ledger keep this loose item at clock-off? Only loot resting on the ground: not in the air or carried
        /// (those are not loose), not buried (not loose either), not on the portal's base (paid), and not down in an open
        /// grave's pit (the pit resets with the grave).
        /// </summary>
        public static bool Keeps(LootPickup p)
        {
            if (p == null || !p.IsCollectable) return false;
            var portal = Portal.Active;
            if (portal != null && portal.IsOnBase(p.transform.position)) return false;
            if (p.OnDepot || Carts.CartStop.InAnyBin(p.transform.position)) return false; // the depot's or a cart's
            var graves = Grave.All;
            for (int i = 0; i < graves.Count; i++)
                if (graves[i] != null && graves[i].PitContains(p.transform.position, 0.15f)) return false;
            return true;
        }

        /// <summary>What the portal would pay for it: the Power part of its value only (as <see cref="Portal"/>'s Swallow pays).</summary>
        static double PowerOf(LootPickup p, StatSheet stats) => LootValue.Evaluate(p.Item, stats)[Resource.Power];

        public static LeftBehind Count(CarryStack playerStack, StatSheet stats)
        {
            int n = 0, kept = 0, coffins = 0;
            var value = default(ResourceSet);
            var keptValue = default(ResourceSet);
            bool ledger = LedgerOwned(stats);
            var crateDef = GameSession.Current != null && GameSession.Current.Config != null ? GameSession.Current.Config.coffinCrate : null;
            void Add(LootPickup p)
            {
                if (p == null) return;
                n++;
                if (crateDef != null && p.Item.Def == crateDef) coffins += p.Coffins;
                if (stats != null) value[Resource.Power] += PowerOf(p, stats);
            }

            var portal = Portal.Active;
            // Refused ore and fuel waiting on a full hearth are counted too (fix round 1, 2026-11-21): they are loose
            // pickups, which the generator's Clear releases at dawn. Banked Coals (SmelterKeep) keeps only what is
            // inside the smelter (the station core: stock and jobs), never the loot lying on the hearth.
            var loose = LootPickup.Loose;
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (p == null) continue;
                if (portal != null && portal.IsOnBase(p.transform.position)) continue; // the portal's (paid by FlushOffered)
                if (p.OnDepot || Carts.CartStop.InAnyBin(p.transform.position)) continue; // stocked again / paid by the carts' clock-off
                if (ledger && Keeps(p))
                {
                    kept++;
                    if (stats != null) keptValue[Resource.Power] += PowerOf(p, stats);
                    continue;
                }
                Add(p);
            }
            var flying = LootPickup.Flying;
            for (int i = 0; i < flying.Count; i++) Add(flying[i]);
            var stacks = CarryStack.All;
            for (int i = 0; i < stacks.Count; i++)
            {
                var c = stacks[i];
                if (c == null || ReferenceEquals(c, playerStack)) continue;
                var carried = c.Carried;
                for (int k = 0; k < carried.Count; k++) Add(carried[k]);
            }
            return new LeftBehind(n, value, kept, keptValue, coffins);
        }
    }
}
