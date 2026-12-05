using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Owner's playtest (2026-11-27): "Add connectors beside the crypt to the area behind it — potters field". The yard's
    /// south side gets a passage each side of the crypt, and the Potter's Field opens straight off the yard: with only it
    /// open (Overflow Rows still locked) every one of its graves is reachable from the portal, through those passages.
    /// Also the stone headstones (same playtest): in the real scene a plain grave's headstone is a Metal breakable.
    /// </summary>
    public class DistrictPassageSceneTests
    {
        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset.Invoke(null, null);
        }

        static UpgradeDef Node(GameSession s, string name)
        {
            foreach (var u in s.Config.upgrades) if (u != null && u.name == name) return u;
            Assert.Fail($"{name} is not in the config");
            return null;
        }

        [UnityTest]
        public IEnumerator PottersField_IsReachedThroughThePassagesBesideTheCrypt()
        {
            var edition = Edition.Current;
            Edition.Current = EditionKind.Full;
            try
            {
                yield return ClockOffTests.LoadScene();
                var s = GameSession.Current;
                // The districts are off the core-loop web (2026-12-04; they return with the map): open the Potter's Field on
                // the map itself. No node governs it, so all its plots open.
                var map = Object.FindFirstObjectByType<DistrictMap>();
                DistrictDef potter = null;
                foreach (var pl in map.Placements) if (pl != null && pl.def != null && pl.def.name == "District_PottersField") potter = pl.def;
                Assert.IsNotNull(potter, "the Potter's Field is on the map");
                Assert.IsTrue(map.SetUnlocked(potter, true));
                LateGameSetup.LongNight(s);

                // Only the Potter's Field is open: no way round through Overflow Rows.
                District potters = null;
                foreach (var d in map.UnlockedDistricts)
                {
                    Assert.AreEqual("District_PottersField", d.def.name, "only the Potter's Field is open");
                    potters = d;
                }
                Assert.IsNotNull(potters, "the Potter's Field opened");

                // Its side with the yard: two passages, either side of the crypt, none in the middle behind it.
                var south = new List<Vector3>();
                foreach (var (at, a, b) in map.Passages())
                {
                    bool yardSouth = (a.Equals(new Cell(0, -2)) && b.Equals(new Cell(0, -1))) || (a.Equals(new Cell(0, -1)) && b.Equals(new Cell(0, -2)));
                    if (yardSouth) south.Add(at);
                }
                Assert.AreEqual(2, south.Count, "two passages on the yard's south side");
                south.Sort((p, q) => p.x.CompareTo(q.x));
                Assert.AreEqual(-DistrictMap.DefaultBesideOffset, south[0].x, 0.01f);
                Assert.AreEqual(DistrictMap.DefaultBesideOffset, south[1].x, 0.01f);
                Assert.AreEqual(-20f, south[0].z, 0.01f);

                var night = Object.FindFirstObjectByType<NightController>();
                night.BeginNight();
                yield return night.UntilNightReady();
                for (float giveUp = Time.realtimeSinceStartup + 10f; Time.realtimeSinceStartup < giveUp;) yield return null; // the summons

                Assert.IsTrue(NavMesh.SamplePosition(Portal.Active.BaseCentre, out var from, 3f, NavMesh.AllAreas), "NavMesh at the portal");
                var path = new NavMeshPath();
                var failures = new List<string>();
                // Each passage itself: walkable ground through the fence, joined to the portal.
                var root = map.transform;
                foreach (var p in south)
                    foreach (float dz in new[] { 1.5f, -1.5f })
                    {
                        var at = root.TransformPoint(p + new Vector3(0f, 0f, dz));
                        if (!NavMesh.SamplePosition(at, out var hit, 1.0f, NavMesh.AllAreas)) { failures.Add($"no NavMesh at the passage {at}"); continue; }
                        NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                        if (path.status != NavMeshPathStatus.PathComplete) failures.Add($"no path from the portal to {at} ({path.status})");
                    }

                // Every Potter's Field grave within a minion's reach of NavMesh joined to the portal.
                float reach = 1.7f;
                var brain = Object.FindFirstObjectByType<MinionBrain>();
                if (brain != null) reach = brain.DigReach;
                int graves = 0;
                foreach (var g in Grave.All)
                {
                    if (g.transform.position.z > root.position.z - 20f) continue; // the yard's graves
                    graves++;
                    if (!NavMesh.SamplePosition(g.transform.position, out var hit, reach + 0.5f, NavMesh.AllAreas)) { failures.Add($"{g.name} at {g.transform.position}: no NavMesh near"); continue; }
                    var d = hit.position - g.transform.position;
                    d.y = 0f;
                    if (d.magnitude > reach) { failures.Add($"{g.name}: nearest NavMesh {d.magnitude:0.00} m"); continue; }
                    NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path);
                    if (path.status != NavMeshPathStatus.PathComplete) failures.Add($"{g.name} at {g.transform.position}: no path from the portal ({path.status})");
                }
                Assert.AreEqual(15, graves, "the Potter's Field's 15 graves");
                Assert.IsEmpty(failures, string.Join("\n", failures));
            }
            finally { Edition.Current = edition; }
        }

        /// <summary>In the built scene a plain grave's headstone is a Metal breakable called Headstone, and its grave still digs.</summary>
        [UnityTest]
        public IEnumerator YardHeadstones_AreMetalBreakables()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            // Grave tier 2 (Deeper Records I-II in the jam; the yard's land nodes are off the core-loop web).
            s.Stats.AddModifier(new GraveyardShift.Core.Stats.StatModifier(GraveyardShift.Core.Stats.StatId.GraveTier, GraveyardShift.Core.Stats.StatOp.Add, 2, s));
            LateGameSetup.LongNight(s);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            for (float giveUp = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < giveUp;) yield return null;
            int stones = 0;
            foreach (var g in Grave.All)
            {
                if (g.Type == null || g.Type.markerKind != WorkKind.Metal) continue;
                stones++;
                var b = g.Marker;
                Assert.IsNotNull(b, $"{g.name} has its headstone");
                Assert.AreEqual(WorkKind.Metal, b.Kind);
                Assert.AreEqual("Headstone", b.Label);
                Assert.IsTrue(b.IsWorkable, $"{g.name}: the headstone is workable");
                Assert.IsTrue(WorkRegistry.Breakables.Contains(b), "minions can find it");
            }
            Assert.Greater(stones, 0, "grave tier 2 brings plain graves and family plots");
        }
    }
}
