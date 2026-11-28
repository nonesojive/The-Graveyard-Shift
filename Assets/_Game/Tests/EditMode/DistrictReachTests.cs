using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using GraveyardShift.Core.Map;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Owner's playtest (2026-11-26): "I bought Open The Potter's Field first and there was no way to get to it until I
    /// unlocked Overflow Rows". A district's unlock node hangs off the district it is reached through
    /// (GreyboxSetup.DistrictVia; none = the yard), so that area must share a cell edge with it where a passage can
    /// open. The yard's north edge toward (0,1) is the portal wall and never opens. Its south edge toward (0,-2) has the
    /// crypt and its stairwell in the middle: since the owner's playtest of 2026-11-27 ("connectors beside the crypt to
    /// the area behind it") it gets a passage each side of the crypt instead (DistrictMap.passagesBeside), so the
    /// Potter's Field opens straight off the yard again.
    /// </summary>
    public class DistrictReachTests
    {
        static readonly Vector2Int[] Yard = { new(0, -1), new(0, 0) };
        // Yard edges with no passage: (yard cell, neighbour cell).
        static readonly (Vector2Int, Vector2Int)[] Blocked = { (new(0, 0), new(0, 1)) };

        static Array Layout() =>
            (Array)typeof(EditorTools.GreyboxSetup).GetField("MapLayout", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        static IDictionary Via() =>
            (IDictionary)typeof(EditorTools.GreyboxSetup).GetField("DistrictVia", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        [Test]
        public void EveryDistrict_OpensOffAnAreaYouCanWalkInFrom()
        {
            var layout = Layout();
            var via = Via();
            Assert.IsNotNull(layout, "GreyboxSetup.MapLayout");
            Assert.IsNotNull(via, "GreyboxSetup.DistrictVia");

            var cells = new Dictionary<string, List<Vector2Int>>();
            foreach (var entry in layout)
            {
                var t = entry.GetType();
                string def = (string)t.GetField("Item1").GetValue(entry);
                int x = (int)t.GetField("Item2").GetValue(entry), z = (int)t.GetField("Item3").GetValue(entry);
                var asset = AssetDatabase.LoadAssetAtPath<DistrictDef>($"Assets/_Game/Data/Districts/{def}.asset");
                Assert.IsNotNull(asset, def);
                var list = new List<Vector2Int>();
                for (int i = 0; i < Mathf.Max(1, asset.footprint.x); i++)
                    for (int j = 0; j < Mathf.Max(1, asset.footprint.y); j++)
                        list.Add(new Vector2Int(x + i, z + j));
                cells[def] = list;
            }

            // Open by the time a district can be bought: the yard and every district up its chain of unlocks (the Collapsed
            // Vault opens off the Old Mine, which needs the Open Quarry: you walk into the vault from the quarry).
            foreach (var kv in cells)
            {
                var open = new List<Vector2Int>(Yard);
                string chain = "the yard";
                for (string p = via.Contains(kv.Key) ? (string)via[kv.Key] : null; p != null; p = via.Contains(p) ? (string)via[p] : null)
                {
                    open.AddRange(cells[p]);
                    chain += ", " + p;
                }
                Assert.IsTrue(Touches(open, kv.Value), $"{kv.Key} can be bought with only {chain} open, and none of them has a passage to it");
            }
        }

        /// <summary>The Potter's Field (behind the crypt, cells (-1,-2) and (0,-2)) opens straight off the yard (ruling, 2026-11-27).</summary>
        [Test]
        public void PottersField_IsBehindTheCrypt_AndOpensOffTheYard()
        {
            bool found = false;
            foreach (var entry in Layout())
            {
                var t = entry.GetType();
                if ((string)t.GetField("Item1").GetValue(entry) != "District_PottersField") continue;
                found = true;
                Assert.AreEqual(-1, (int)t.GetField("Item2").GetValue(entry));
                Assert.AreEqual(-2, (int)t.GetField("Item3").GetValue(entry), "its footprint (-1,-2)-(0,-2) is behind the crypt");
            }
            Assert.IsTrue(found);
            var via = Via();
            Assert.IsTrue(via.Contains("District_PottersField"));
            Assert.IsNull(via["District_PottersField"], "a first district: needs the yard full, not Overflow Rows");
            Assert.AreEqual("District_OverflowRows", via["District_WaitingList"], "the Waiting List (behind the portal wall) still opens off Overflow Rows");
        }

        /// <summary>
        /// The yard's south side gets two 4 m passages, ±9.5 m either side of the crypt (x ±3.65), instead of one in the
        /// middle; every other side keeps its one in the middle.
        /// </summary>
        [Test]
        public void TheCryptSide_HasAPassageEachSideOfTheCrypt()
        {
            var beside = new HashSet<(Cell, Cell)> { (new Cell(0, -1), new Cell(0, -2)) };
            var centres = new List<float>();
            // As Walls lists it: from (0,-2), the cell that sorts first; its north side runs west to east, x -15..15.
            DistrictBoundary.PassageCentres(new Cell(0, -2), new Cell(0, -1), beside, DistrictMap.DefaultBesideOffset, centres);
            Assert.AreEqual(2, centres.Count);
            Assert.AreEqual(15f - 9.5f, centres[0], 1e-4f);
            Assert.AreEqual(15f + 9.5f, centres[1], 1e-4f);
            var runs = DistrictBoundary.FenceRuns(30f, centres, 4f);
            Assert.AreEqual(3, runs.Count, "fence west of the west passage, behind the crypt, east of the east one");
            Assert.AreEqual((0f, 3.5f), runs[0]);
            Assert.AreEqual((7.5f, 22.5f), runs[1], "the fence runs on behind the crypt (x -7.5..7.5)");
            Assert.AreEqual((26.5f, 30f), runs[2]);
            const float cryptHalf = 3.315f * 2.2f * 0.5f;
            float westInner = runs[1].Item1 - 15f, eastInner = runs[1].Item2 - 15f; // the passages' inner edges, world x
            Assert.Less(westInner, -cryptHalf - 3f, "the west passage is well clear of the crypt");
            Assert.Greater(eastInner, cryptHalf + 3f, "and so is the east one");

            DistrictBoundary.PassageCentres(new Cell(-1, -1), new Cell(0, -1), beside, DistrictMap.DefaultBesideOffset, centres);
            Assert.AreEqual(1, centres.Count, "any other side: one passage");
            Assert.AreEqual(10f, centres[0], 1e-4f, "in the middle");
            var mid = DistrictBoundary.FenceRuns(20f, centres, 4f);
            Assert.AreEqual(2, mid.Count);
            Assert.AreEqual((0f, 8f), mid[0]);
            Assert.AreEqual((12f, 20f), mid[1]);
        }

        static bool Touches(List<Vector2Int> a, List<Vector2Int> b)
        {
            foreach (var p in a)
            foreach (var q in b)
            {
                if (Mathf.Abs(p.x - q.x) + Mathf.Abs(p.y - q.y) != 1) continue;
                bool blocked = false;
                foreach (var (y, n) in Blocked)
                    if ((p == y && q == n) || (p == n && q == y)) blocked = true;
                if (!blocked) return true;
            }
            return false;
        }
    }
}
