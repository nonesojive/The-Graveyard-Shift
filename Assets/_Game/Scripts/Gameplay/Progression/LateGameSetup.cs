// Editor (the PlayMode stress test) and the bench build only: never in the shipping demo or full game.
#if UNITY_EDITOR || GS_BENCH
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Smelting;
using UnityEngine;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// The late game, set up through the game's own seams (UpgradeService, NightController, IWorkTarget.ApplyWork):
    /// buy everything the edition sells, a long night, half the graves dug out and half the breakables broken so loot
    /// lies about. Shared by the late-game stress test (Tests/PlayMode/LateGameStressTests) and the browser bench
    /// (Dev/BrowserBench, GS_BENCH builds only). Nothing in the game itself calls it, and it is compiled only in the
    /// editor and in GS_BENCH builds.
    /// </summary>
    public static class LateGameSetup
    {
        /// <summary>What a setup did, for the reports.</summary>
        public sealed class Result
        {
            public int Bought;
            public long BuyMs;        // including the fence rebuilds districts trigger
            public long BeginNightMs; // generate, NavMesh bake, spawn
            public int Dug;
            public int Broken;
        }

        /// <summary>
        /// A rich wallet, then buy whatever is buyable until nothing more is (the edition's cap applies). Promotions gate
        /// the web's rings (core-loop rebuild, 2026-12-04): when nothing more is buyable at a rank, the orders the next
        /// seal needs count as met (its marks), and buying goes on, up to the top rank. Then the map and crew the web no
        /// longer sells (<see cref="OpenMapAndCrew"/>).
        /// </summary>
        public static int BuyEverything(GameSession s, Result r = null)
        {
            foreach (Resource res in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(res, 1e12);
            var sw = Stopwatch.StartNew();
            int bought = 0;
            // Late game is past the onboarding: the centre (Your Apprenticeship, sold only in its lesson) is owned, and
            // the first seal needs it.
            var centre = s.Config.Apprenticeship;
            if (centre != null && s.Upgrades.LevelOf(centre) == 0) s.Upgrades.SetLevel(centre, 1);
            var promo = s.Promotions;
            while (true)
            {
                for (bool any = true; any;)
                {
                    any = false;
                    foreach (var u in s.Config.upgrades)
                        if (u != null && s.Upgrades.TryPurchase(u)) { any = true; bought++; }
                }
                if (promo == null || promo.Rank >= Promotions.TopRank) break;
                int next = promo.Rank + 1;
                if (promo.Marks >= Promotions.MarksNeeded(next)) break; // marks in hand and still stuck: the cap
                while (promo.Marks < Promotions.MarksNeeded(next)) promo.AddMark();
            }
            OpenMapAndCrew(s);
            if (r != null) { r.Bought = bought; r.BuyMs = sw.ElapsedMilliseconds; }
            return bought;
        }

        /// <summary>The late-game crew's size per kind: the jam tree's last level of each crew node (Interns stopped at 3).</summary>
        public const int LateCrew = 5;

        static readonly object CrewSource = new object();

        /// <summary>
        /// What the core-loop web (2026-12-04) no longer buys: every district open (each with its whole plotCount, as no
        /// node governs it) and a late-game crew of <paramref name="crew"/> diggers, haulers, loggers, miners and carpenters
        /// (interns capped at 3), set on the stat sheet. Both come back with the map and the Raise Dead powers.
        /// <see cref="BuyEverything"/> calls it; call it again with other counts to replace the crew. The powers spike's
        /// <c>NecroPowers.SuppressNightlyCrew</c> still decides whether that crew rises at nightfall.
        /// </summary>
        public static void OpenMapAndCrew(GameSession s, int crew = LateCrew)
        {
            var map = Object.FindFirstObjectByType<Districts.DistrictMap>();
            if (map != null) map.UnlockAll();
            s.Stats.RemoveModifiersFromSource(CrewSource);
            foreach (var id in new[] { StatId.MinionDiggers, StatId.MinionHaulers, StatId.MinionLoggers, StatId.MinionMiners, StatId.MinionCarpenters })
                s.Stats.AddModifier(new StatModifier(id, StatOp.Add, crew, CrewSource));
            s.Stats.AddModifier(new StatModifier(StatId.MinionInterns, StatOp.Add, Mathf.Min(crew, 3), CrewSource));
        }

        /// <summary>A night so long that overtime never clears the graves during a run.</summary>
        public static void LongNight(GameSession s) =>
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 100000, s));

        /// <summary>
        /// Starts the night, lets the summon wave finish and the minions rise (120 frames), digs out every other grave
        /// and breaks every other tree, cross and ore vein, then lets the loot land (60 frames).
        /// </summary>
        public static IEnumerator NightWithLoot(NightController night, Result r)
        {
            var sw = Stopwatch.StartNew();
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            r.BeginNightMs = sw.ElapsedMilliseconds; // to the night being ready, over several frames
            // The stair top's orientation countdown (3 s, 2026-11-27): the minions start with the timer, so wait it out
            // before the summon-wave wait below (the stress test and the Windows bench measure a working night).
            yield return night.UntilNightStarted();
            // Frames and game time both: the stress test steps 1/30 s a frame (120 frames = 4 s), a player runs at
            // hundreds of fps, where 120 frames ended before the summon wave (graves aren't diggable until it is done).
            float t0 = Time.time;
            for (int i = 0; i < 120 || Time.time - t0 < 4f; i++) yield return null;
            BreakHalf(r);
            t0 = Time.time;
            for (int i = 0; i < 60 || Time.time - t0 < 2f; i++) yield return null;
        }

        /// <summary>Every other grave dug out, every other breakable broken.</summary>
        public static void BreakHalf(Result r)
        {
            int dug = 0, broken = 0;
            var graves = Grave.All.ToList();
            for (int i = 0; i < graves.Count; i += 2)
                if (graves[i] != null && graves[i].IsDiggable) { for (int k = 0; k < 50 && graves[i].IsDiggable; k++) graves[i].ApplyWork(10f, 1f); dug++; }
            var breakables = WorkRegistry.Breakables.ToList();
            for (int i = 0; i < breakables.Count; i += 2)
                if (breakables[i] != null) { for (int k = 0; k < 50 && breakables[i] != null && breakables[i].isActiveAndEnabled; k++) breakables[i].ApplyWork(10f, 1f); broken++; }
            r.Dug = dug;
            r.Broken = broken;
        }

        /// <summary>
        /// Keeps the smelter busy the way a player would: while it has room, set 2 ore and a branch on the hearth.
        /// Returns true if it fed it.
        /// </summary>
        public static bool FeedSmelter(LootDef ore, LootDef branch)
        {
            var sm = Smelter.Active;
            if (sm == null || !sm.Built || sm.Core.Ore >= 6 || ore == null || branch == null) return false;
            for (int k = 0; k < 2; k++)
            {
                var at = sm.HearthCentre + new Vector3(k * 0.3f - 0.15f, 0f, 0f);
                LootPickup.Spawn(new LootItem(ore), at + Vector3.up * 0.5f, at);
            }
            var b = sm.HearthCentre + new Vector3(0f, 0f, 0.3f);
            LootPickup.Spawn(new LootItem(branch), b + Vector3.up * 0.5f, b);
            return true;
        }

        /// <summary>
        /// Keeps the Coffin Bench busy the way a player would (Coffin Contract, Task 9): while the table has room for
        /// them, set a branch (2 wood) and an iron ingot on it, so the carpenters (bought with everything else) keep
        /// crafting and crates keep dropping for the haulers. Bench Supply haulers feed it too, on top of this.
        /// Returns true if it fed it.
        /// </summary>
        public static bool FeedBench(LootDef branch, LootDef ingot)
        {
            var b = Coffins.CoffinBench.Active;
            if (b == null || !b.Built || branch == null || ingot == null) return false;
            if (b.WoodRoom < 2 || b.IngotRoom < 1) return false;
            var c = b.TableCentre;
            var w = c + new Vector3(-0.25f, 0f, 0.2f);
            var i = c + new Vector3(0.25f, 0f, 0.2f);
            LootPickup.Spawn(new LootItem(branch), w + Vector3.up * 0.5f, w);
            LootPickup.Spawn(new LootItem(ingot), i + Vector3.up * 0.5f, i);
            return true;
        }

        /// <summary>A loaded LootDef by asset name (Loot_IronOre, Loot_DeadBranch), or null; for players without AssetDatabase.</summary>
        public static LootDef FindLoot(string assetName)
        {
            foreach (var d in Resources.FindObjectsOfTypeAll<LootDef>())
                if (d != null && d.name == assetName) return d;
            return null;
        }

        /// <summary>The three views the stress test measures: stair top north, the yard west into the districts, the portal south over the map.</summary>
        public static IReadOnlyList<(string name, Vector3 pos, Vector3 look)> Views()
        {
            var stairTop = GameObject.Find("StairTop").transform.position;
            var portal = Object.FindFirstObjectByType<Portal>().transform.position;
            return new (string, Vector3, Vector3)[]
            {
                ("stairtop_north", stairTop + Vector3.up * 0.1f, Vector3.forward),
                ("yard_west_into_districts", new Vector3(-6f, 0.1f, 0f), Vector3.left),
                ("portal_south_over_map", portal + new Vector3(0f, 0.6f, -2f), new Vector3(0.3f, 0f, -1f)),
            };
        }
    }
}
#endif
