using System;
using System.Linq;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEditor;

namespace GraveyardShift.Tests
{
    /// <summary>Every grave district holds its plots (up to 15, owner 2026-11-17), fixed and never overlapping.</summary>
    public class DistrictPlotTests
    {
        [Test]
        public void EveryGraveDistrict_HoldsItsPlots_WithoutOverlap()
        {
            var defs = AssetDatabase.FindAssets("t:DistrictDef")
                .Select(g => AssetDatabase.LoadAssetAtPath<DistrictDef>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(d => d != null && d.kind == DistrictKind.Graves && d.prefab != null).ToArray();
            Assert.IsNotEmpty(defs);
            foreach (var def in defs)
            {
                Assert.AreEqual(15, def.plotCount, def.name);
                var plots = DistrictPlots.Of(def.prefab.GetComponent<District>().graveAreas);
                Assert.GreaterOrEqual(plots.Count, def.plotCount, def.name + " can't fit its plots");
                var again = DistrictPlots.Of(def.prefab.GetComponent<District>().graveAreas);
                for (int i = 0; i < plots.Count; i++) Assert.AreEqual(plots[i].Position, again[i].Position, "same plots every time");
                for (int i = 0; i < plots.Count; i++)
                for (int j = i + 1; j < plots.Count; j++)
                {
                    var a = plots[i].Position; var b = plots[j].Position;
                    Assert.IsTrue(Math.Abs(a.x - b.x) >= DistrictPlots.CellX - 1e-3f || Math.Abs(a.z - b.z) >= DistrictPlots.CellZ - 1e-3f,
                        $"{def.name}: plots {i} and {j} overlap");
                }
            }
        }
    }
}
