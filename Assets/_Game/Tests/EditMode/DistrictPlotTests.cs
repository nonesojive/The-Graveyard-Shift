using System;
using System.Linq;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>Every grave district holds its plots (up to 15, owner 2026-11-17), fixed and never overlapping.</summary>
    public class DistrictPlotTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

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

        /// <summary>
        /// The dormant markers a locked district shows (critic pass 17: a sunken slab, a toppled cross; one combined mesh per
        /// district) never touch a plot: no vertex of any marker lies within the whole cell (4.0 x 3.3 m) of any plot the
        /// district can ever open, so when it opens its graves and their stencils are clear. They have no colliders (the
        /// generator and the NavMesh never see them), and they show only while the district is locked.
        /// </summary>
        [Test]
        public void LockedDistrictDressingStaysOffPlots()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var map = UnityEngine.Object.FindFirstObjectByType<GraveyardGenerator>().GetComponent<DistrictMap>();
            Assert.IsNotNull(map, "the scene has a DistrictMap");
            int districts = 0, markers = 0;
            for (int i = 0; i < map.Placements.Count; i++)
            {
                var inst = map.Placements[i]?.instance;
                if (inst == null) continue;
                var dormant = inst.transform.Find(DistrictMap.DormantName);
                Assert.IsNotNull(dormant, $"{inst.name} has its dormant markers");
                Assert.IsEmpty(dormant.GetComponentsInChildren<Collider>(true), $"{inst.name}: dormant markers have no colliders");
                var plots = DistrictPlots.Of(inst.graveAreas);
                foreach (var mf in dormant.GetComponentsInChildren<MeshFilter>(true))
                {
                    Assert.IsNotNull(mf.sharedMesh, $"{inst.name}: marker mesh");
                    foreach (var v in mf.sharedMesh.vertices)
                    {
                        // In the district's own frame, where its plots are laid out.
                        var p = inst.transform.InverseTransformPoint(mf.transform.TransformPoint(v));
                        foreach (var plot in plots)
                            Assert.IsFalse(Math.Abs(p.x - plot.Position.x) < DistrictPlots.CellX * 0.5f && Math.Abs(p.z - plot.Position.z) < DistrictPlots.CellZ * 0.5f,
                                $"{inst.name}: a dormant marker vertex at {p} is inside the plot cell at {plot.Position}");
                        markers++;
                    }
                }
                districts++;
                // Opening the district hides them; closing it again shows them.
                map.SetUnlocked(inst.def, true);
                Assert.IsFalse(dormant.gameObject.activeSelf, $"{inst.name}: markers hidden once open");
                map.SetUnlocked(inst.def, false);
                Assert.IsTrue(dormant.gameObject.activeSelf, $"{inst.name}: markers shown while locked");
            }
            Assert.Greater(districts, 0, "the map has districts");
            Assert.Greater(markers, 0, "and they have markers");
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); // drop the edit-mode unlocks
        }

        /// <summary>
        /// The ground shader tracks <see cref="DistrictMap.MaxTrackedDistricts"/> placements (four float4 globals, the
        /// index in the ground map's alpha). A placement past that gets alpha 0, which the shader reads as "not a
        /// district": its plots would show turned earth while it is still locked, and nothing would change on unlock.
        /// So the map must stay within the limit (13 today); raising it needs more globals in Toon.shader.
        /// </summary>
        /// <summary>
        /// Post-playtest fix (2026-11-21; the playtest logged ResourceNodeSpawner shortfalls, Deadwood Thicket 9-11 of
        /// 16): every forest and mine in the built scene lands its whole nodeCount, on the nights of 40 run seeds, with
        /// the scene's own decor clearance and the runtime spawner's darts. Fails if dressing grows over node ground
        /// without the kit lowering the count (DistrictKit.FitNodeCounts).
        /// </summary>
        [Test]
        public void EveryForestAndMine_SpawnsItsWholeNodeCount()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var gen = UnityEngine.Object.FindFirstObjectByType<GraveyardGenerator>();
            var map = gen.GetComponent<DistrictMap>();
            var blockers = new System.Collections.Generic.List<Bounds>();
            int checkedDistricts = 0;
            try
            {
                foreach (var placement in map.Placements)
                {
                    var district = placement.instance;
                    if (district == null || district.def == null || district.def.kind == DistrictKind.Graves) continue;
                    var def = district.def;
                    Assert.Greater(def.nodeCount, 0, def.name);
                    district.gameObject.SetActive(true); // locked districts are dormant; their colliders count when open
                    ResourceNodeSpawner.DressingBlockers(district.dressing, gen.DecorClearance, blockers);
                    for (ulong seed = 1; seed <= 40; seed++)
                        for (int night = 1; night <= 3; night++)
                        {
                            var rng = new Core.Rng.RunRng(seed).ForNight(night).Map;
                            int got = ResourceNodeSpawner.Plan(district, def.nodeCount, rng, blockers, null).Count;
                            Assert.AreEqual(def.nodeCount, got, $"{def.name}: seed {seed} night {night} lands {got} of {def.nodeCount}");
                        }
                    checkedDistricts++;
                }
            }
            finally { EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single); } // drop the edit-mode activation
            Assert.GreaterOrEqual(checkedDistricts, 6, "the forests and mines");
        }

        static System.Collections.Generic.IEnumerable<string> DistrictPrefabPaths() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Game/Art/Prefabs/Districts" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => System.IO.Path.GetFileName(p).StartsWith("PF_District_"));

        /// <summary>Playtest 3 (night 6): dressing trees in the Deadwood Thicket could be worked. Nothing under a
        /// district's Dressing may be a work target.</summary>
        [Test]
        public void NoDistrictDressing_IsWorkable()
        {
            int n = 0;
            foreach (var path in DistrictPrefabPaths())
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var dressing = prefab.transform.Find("Dressing");
                if (dressing == null) continue;
                n++;
                Assert.AreEqual(0, dressing.GetComponentsInChildren<Breakable>(true).Length, path + ": Breakable under Dressing");
                Assert.AreEqual(0, dressing.GetComponentsInChildren<Grave>(true).Length, path + ": Grave under Dressing");
                foreach (var mb in dressing.GetComponentsInChildren<MonoBehaviour>(true))
                    Assert.IsFalse(mb is IWorkTarget, path + ": " + mb.name + " is an IWorkTarget");
            }
            Assert.GreaterOrEqual(n, 10);
        }

        /// <summary>The owner's choice: a dressing tree must look different from a choppable one, so no renderer under
        /// a forest's Dressing may draw a mesh a Node_* prefab draws.</summary>
        [Test]
        public void ForestDressingTrees_DoNotUseNodeModels()
        {
            var nodeMeshes = new System.Collections.Generic.HashSet<Mesh>();
            foreach (var g in AssetDatabase.FindAssets("t:Prefab PF_Node_", new[] { "Assets/_Game/Art/Prefabs/Districts/Nodes" }))
            {
                if (AssetDatabase.GUIDToAssetPath(g).Contains("Vein")) continue; // ore veins are primitive blocks, not trees
                var node = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                foreach (var mf in node.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) nodeMeshes.Add(mf.sharedMesh);
                foreach (var sk in node.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sk.sharedMesh != null) nodeMeshes.Add(sk.sharedMesh);
            }
            Assert.Greater(nodeMeshes.Count, 0);
            int forests = 0;
            foreach (var path in DistrictPrefabPaths())
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var district = prefab.GetComponent<District>();
                if (district == null || district.def == null || district.def.kind != DistrictKind.Forest) continue;
                forests++;
                foreach (var mf in prefab.transform.Find("Dressing").GetComponentsInChildren<MeshFilter>(true))
                    Assert.IsFalse(mf.sharedMesh != null && nodeMeshes.Contains(mf.sharedMesh), $"{path}: {mf.name} draws node mesh {mf.sharedMesh.name}");
            }
            Assert.AreEqual(3, forests);
        }

        [Test]
        public void TheMapFitsTheGroundShadersDistrictLimit()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            var map = UnityEngine.Object.FindFirstObjectByType<GraveyardGenerator>().GetComponent<DistrictMap>();
            Assert.IsNotNull(map, "the scene has a DistrictMap");
            Assert.LessOrEqual(map.Placements.Count, DistrictMap.MaxTrackedDistricts,
                "more districts than the ground shader tracks: add _DistrictOpen globals (Toon.shader, DistrictMap.ApplyActive)");
            // The builder's own layout (what the next rebuild places), so a new entry fails here before a rebuild.
            var f = typeof(EditorTools.GreyboxSetup).GetField("MapLayout", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(f, "GreyboxSetup.MapLayout was renamed: update this test");
            Assert.LessOrEqual(((Array)f.GetValue(null)).Length, DistrictMap.MaxTrackedDistricts, "GreyboxSetup.MapLayout");
        }

        /// <summary>
        /// The crypt's courses (critic pass 17): SM_Crypt_Courses, a copy of the KayKit crypt, puts triangles on the
        /// Crypt palette's spare cells 2 (dark base course) and 3 (light coping), which the source mesh never uses; the
        /// yard crypt and both district mausoleum prefabs draw it.
        /// </summary>
        [Test]
        public void CryptCourses_UseCells2And3_OnTheYardCryptAndBothMausoleums()
        {
            var courses = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Game/Art/Atmosphere/SM_Crypt_Courses.asset");
            Assert.IsNotNull(courses, "SM_Crypt_Courses");
            int CellTris(Mesh m, int cell)
            {
                var uv = m.uv;
                int n = 0;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var c = (uv[t[i]] + uv[t[i + 1]] + uv[t[i + 2]]) / 3f;
                        int ci = Mathf.Clamp(Mathf.FloorToInt(c.y * 4f), 0, 3) * 8 + Mathf.Clamp(Mathf.FloorToInt(c.x * 8f), 0, 7);
                        if (ci == cell) n++;
                    }
                }
                return n;
            }
            Assert.Greater(CellTris(courses, 2), 0, "base-course triangles on cell 2");
            Assert.Greater(CellTris(courses, 3), 0, "coping triangles on cell 3");
            var crypt = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Prefabs/PF_Crypt.prefab");
            var source = crypt != null ? crypt.GetComponentInChildren<MeshFilter>()?.sharedMesh : null;
            if (source != null)
            {
                Assert.AreEqual(0, CellTris(source, 2) + CellTris(source, 3), "the forge crypt never used cells 2 and 3 (so the copy added them)");
                Assert.AreEqual(source.triangles.Length, courses.triangles.Length, "the copy keeps every triangle");
            }
            foreach (var path in new[] { "Assets/_Game/Art/Prefabs/Districts/PF_District_FamilyTerraces.prefab", "Assets/_Game/Art/Prefabs/Districts/PF_District_MausoleumLane.prefab" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                Assert.IsTrue(prefab.GetComponentsInChildren<MeshFilter>(true).Any(mf => mf.sharedMesh == courses), $"{path} draws SM_Crypt_Courses");
                Assert.IsFalse(source != null && prefab.GetComponentsInChildren<MeshFilter>(true).Any(mf => mf.sharedMesh == source), $"{path} still draws the plain crypt");
            }
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            Assert.IsTrue(UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Any(mf => mf.sharedMesh == courses), "the yard crypt draws SM_Crypt_Courses");
        }
    }
}
