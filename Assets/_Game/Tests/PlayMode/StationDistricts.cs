using System.Collections;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Piece 4 (Task 9): the stations stand in two districts, the Production Yard (kiln, sawmill, smelter) and the Workshop
    /// Row (nail press, coffin bench), each behind a gate until its Open node is bought; in play every station's Build node
    /// needs its district open first. The station tests build stations by stat, so they open both districts the same way
    /// a purchase does (owned node, then <see cref="DistrictMap.SyncWith"/>), before nightfall bakes the NavMesh.
    /// </summary>
    public static class StationDistricts
    {
        static readonly string[] OpenNodes = { "Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow" };

        /// <summary>Owns each named Open node and opens its district on the map (before nightfall, so the graves and the bake include it).</summary>
        public static void Open(params string[] nodeNames)
        {
            var s = GameSession.Current;
            Assert.IsNotNull(s, "a session");
            foreach (var name in nodeNames)
            {
                UpgradeDef node = null;
                foreach (var u in s.Config.upgrades) if (u != null && u.name == name) node = u;
                Assert.IsNotNull(node, $"{name} is in the config");
                s.Upgrades.SetLevel(node, 1);
            }
            Object.FindFirstObjectByType<DistrictMap>().SyncWith(s.Districts);
        }

        public static void Open()
        {
            var s = GameSession.Current;
            Assert.IsNotNull(s, "a session");
            foreach (var name in OpenNodes)
            {
                UpgradeDef node = null;
                foreach (var u in s.Config.upgrades) if (u != null && u.name == name) node = u;
                Assert.IsNotNull(node, $"{name} is in the config");
                s.Upgrades.SetLevel(node, 1);
            }
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Assert.IsNotNull(map, "the scene has a DistrictMap");
            map.SyncWith(s.Districts);
        }

        /// <summary>The clock-off load (<see cref="ClockOffTests.LoadScene"/>), then both station districts open.</summary>
        public static IEnumerator LoadScene()
        {
            yield return ClockOffTests.LoadScene();
            Open();
        }
    }
}
