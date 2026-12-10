using System.Collections.Generic;
using GraveyardShift.EditorTools;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Rendering;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Sight lines on the piece 4 map (Task 13, owner: "silhouettes far, fog near"): the fog stays where it was, the far
    /// clip is 350 m, every layer but <c>Silhouette</c> stops drawing just past the fog's end, and the skyline's
    /// landmarks stand on that layer as low-detail stand-ins that cast no shadow.
    /// </summary>
    public class SightLineTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Graveyard.unity";
        const int SilhouetteLayer = 10;
        /// <summary>The style profile's <c>landmark</c> budget (3,000): the Potter's Field tree is an AssetForge landmark on this layer (it was 2,000 for the stand-ins).</summary>
        const int MaxSilhouetteTriangles = 3000;

        /// <summary>The skyline's stand-ins, by name (the spec's list: headframe, chimneys, bell tower, domes, ridge, crown line).</summary>
        static readonly string[] Skyline =
        {
            "Silhouette_Headframe",
            "Silhouette_KilnChimney",
            "Silhouette_SmelterChimney",
            "Silhouette_BellTower",
            "Silhouette_MausoleumDomes",
            "Silhouette_MountainRidge",
            "Silhouette_Reaper",
            "Silhouette_Windmill",
            "Silhouette_BarnTree",
            "Silhouette_MineRock",
            "Silhouette_ForestCrowns",
        };

        [SetUp]
        public void Open()
        {
            LootPickup.ReleaseAllLoose();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [TearDown]
        public void Close()
        {
            // Close what a test opened (final review): the scene is never saved, but the open-district shader globals
            // (_DistrictOpen0..7) outlive it and would show every district open in a later edit-mode render.
            var map = Object.FindFirstObjectByType<DistrictMap>();
            if (map != null) map.SetUnlocked(0);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
        }

        static Camera PlayerCamera()
        {
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            Assert.IsNotNull(motor, "the player in the built scene");
            var cam = motor.GetComponentInChildren<Camera>(true);
            Assert.IsNotNull(cam, "the player's camera");
            return cam;
        }

        static List<Renderer> SilhouetteRenderers()
        {
            var list = new List<Renderer>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (r.gameObject.layer == SilhouetteLayer) list.Add(r);
            return list;
        }

        [Test]
        public void FarClip_Is350_FogStays12To62()
        {
            // Literal values, not Atmosphere's constants (the scene is written from those, so comparing with them proves nothing).
            var cam = PlayerCamera();
            Assert.AreEqual(350f, cam.farClipPlane, 0.01f, "the player camera's far clip");
            Assert.IsTrue(RenderSettings.fog, "fog on");
            Assert.AreEqual(FogMode.Linear, RenderSettings.fogMode, "linear fog");
            // 9 m in the visual pass, 12 m since critic pass 18; Task 13 must not move it.
            Assert.AreEqual(12f, RenderSettings.fogStartDistance, 0.01f, "the fog starts at 12 m");
            Assert.AreEqual(62f, RenderSettings.fogEndDistance, 0.01f, "the fog ends at 62 m");
        }

        [Test]
        public void OnlySilhouettes_DrawPast68m()
        {
            Assert.AreEqual(SilhouetteLayer, LayerMask.NameToLayer("Silhouette"), "user layer 10 is named Silhouette");
            var cam = PlayerCamera();
            var cull = cam.GetComponent<LayerCullDistances>();
            Assert.IsNotNull(cull, "LayerCullDistances on the player camera");
            // It sets the camera up when enabled (edit mode never enables it): run it as Play mode would.
            typeof(LayerCullDistances).GetMethod("OnEnable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(cull, null);
            var d = cam.layerCullDistances;
            Assert.AreEqual(32, d.Length);
            float ordinary = Atmosphere.FogEnd + 6f;
            Assert.AreEqual(68f, ordinary, 0.01f);
            for (int layer = 0; layer < 32; layer++)
            {
                if (layer == SilhouetteLayer)
                    Assert.AreEqual(0f, d[layer], $"layer {layer} (Silhouette) draws to the far clip (0 = far clip)");
                else if (layer == LayerCullDistances.SmallPropsLayer)
                    Assert.AreEqual(36f, d[layer], 0.01f, $"layer {layer} (SmallProps) stays at 36 m");
                else
                    Assert.AreEqual(ordinary, d[layer], 0.01f, $"layer {layer} ({LayerMask.LayerToName(layer)}) culls at the fog's end + 6");
            }
            // Unity says this flag is for the built-in renderer only, but it measurably cuts the draws here (see
            // LayerCullDistances): keep it on.
            Assert.IsTrue(cam.layerCullSpherical, "layerCullSpherical stays on (it cut ~460 draws at the stair top)");
        }

        [Test]
        public void EverySilhouette_IsLowDetail_AndCastsNoShadow()
        {
            var list = SilhouetteRenderers();
            Assert.IsNotEmpty(list, "renderers on the Silhouette layer");
            var problems = new List<string>();
            foreach (var r in list)
            {
                if (r.shadowCastingMode != ShadowCastingMode.Off) problems.Add($"{r.name}: casts shadows ({r.shadowCastingMode})");
                if (r is not MeshRenderer || !r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) { problems.Add($"{r.name}: not a mesh renderer with a mesh"); continue; }
                var mesh = mf.sharedMesh;
                long tris = 0;
                for (int s = 0; s < mesh.subMeshCount; s++) tris += (long)mesh.GetIndexCount(s) / 3;
                if (tris > MaxSilhouetteTriangles) problems.Add($"{r.name}: {tris} triangles (at most {MaxSilhouetteTriangles})");
                foreach (var m in r.sharedMaterials)
                    if (m == null || !m.IsKeywordEnabled("_SILHOUETTE")) problems.Add($"{r.name}: material {(m != null ? m.name : "null")} without _SILHOUETTE");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        /// <summary>Map rework, piece 1: the Potter's Field's great tree stands past the 68 m cull from the stair top, so it is a silhouette, and nothing hides its crown from there.</summary>
        [Test]
        public void PottersFieldTree_ShowsFromTheYard()
        {
            Physics.SyncTransforms();
            var dressing = GameObject.Find("Graveyard/Map/Districts/District_PottersField/Dressing");
            Assert.IsNotNull(dressing);
            var tree = dressing.transform.Find("Landmark");
            Assert.IsNotNull(tree, "the field's tree");
            Renderer crown = null;
            foreach (var r in dressing.GetComponentsInChildren<MeshRenderer>(true))
                if (r.enabled && r.gameObject.layer == SilhouetteLayer) { crown = r; break; }
            Assert.IsNotNull(crown, "the tree draws on the Silhouette layer");
            var stair = GameObject.Find("StairTop");
            Assert.IsNotNull(stair);
            var eye = stair.transform.position + Vector3.up * 1.7f;
            var target = tree.position + Vector3.up * (crown.bounds.max.y - tree.position.y) * 0.6f;
            var to = target - eye;
            foreach (var h in Physics.RaycastAll(eye, to.normalized, to.magnitude - 1f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInChildren<Renderer>() != null) // invisible blockers (the fences' 3 m walls) hide nothing
                    Assert.IsTrue(h.collider.transform.IsChildOf(tree), $"{h.collider.name} at {h.point} hides the tree from the stair top");
        }

        [Test]
        public void TheSkylineHasItsSilhouettes()
        {
            Object.FindFirstObjectByType<DistrictMap>().UnlockAll(); // the domes are drawn only while the Mausoleums are open
            var missing = new List<string>();
            foreach (var name in Skyline)
            {
                var go = GameObject.Find(name);
                if (go == null) { missing.Add(name + " (not found)"); continue; }
                bool drawn = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                    if (r.enabled && r.gameObject.layer == SilhouetteLayer) drawn = true;
                if (!drawn) missing.Add(name + " (no renderer on the Silhouette layer)");
            }
            Assert.IsEmpty(missing, "the skyline's silhouettes:\n" + string.Join("\n", missing));
        }

        /// <summary>Fix round 1 (I2): the domes stand on the mausoleums' roofs, so they are drawn only while the district is open.</summary>
        [Test]
        public void MausoleumDomes_ShowOnlyWhileTheDistrictIsOpen()
        {
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Assert.IsNotNull(map, "the DistrictMap");
            DistrictDef def = null;
            foreach (var p in map.Placements)
                if (p != null && p.layoutIndex >= 0 && map.Layout.districts[p.layoutIndex].id == "Mausoleums") def = p.def;
            Assert.IsNotNull(def, "the Mausoleums placement");
            var domes = GameObject.Find("Silhouette_MausoleumDomes");
            Assert.IsNotNull(domes, "the domes");
            var r = domes.GetComponent<Renderer>();

            map.SetUnlocked(def, false);
            Assert.IsFalse(r.enabled, "hidden while the Mausoleums are locked");
            map.SetUnlocked(def, true);
            Assert.IsTrue(r.enabled, "drawn once they are open");
            map.SetUnlocked(def, false);
            Assert.IsFalse(r.enabled, "hidden again when closed (dev keys, tests)");
        }

        /// <summary>
        /// Fix round 1 (I1): the stress test's three views come from the layout, and none stands inside a collider (runs 1
        /// and 2 measured the production road from inside the breakroom crypt). The player's capsule and its camera are
        /// checked at each view's spot, every district open (the stress test opens them all; closed gates aren't on them).
        /// </summary>
        [Test]
        public void StressViews_StandClearOfColliders()
        {
            Object.FindFirstObjectByType<DistrictMap>().UnlockAll();
            Physics.SyncTransforms();
            var motor = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cc = motor.GetComponent<CharacterController>();
            Assert.IsNotNull(cc, "the player's CharacterController");
            var cam = PlayerCamera();
            float eye = cam.transform.position.y - motor.transform.position.y;
            var views = LateGameSetup.Views();
            Assert.AreEqual(3, views.Count, "three views");
            var names = new List<string>();
            var problems = new List<string>();
            foreach (var (name, pos, look) in views)
            {
                names.Add(name);
                float r = cc.radius * 0.95f;
                var bottom = pos + Vector3.up * (cc.center.y - cc.height * 0.5f + cc.radius + cc.skinWidth + 0.05f);
                var top = pos + Vector3.up * (cc.center.y + cc.height * 0.5f - cc.radius);
                foreach (var c in Physics.OverlapCapsule(bottom, top, r, ~0, QueryTriggerInteraction.Ignore))
                    if (c != cc) problems.Add($"{name}: the player's capsule at {pos} overlaps {Path(c.transform)}");
                foreach (var c in Physics.OverlapSphere(pos + Vector3.up * eye, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                    if (c != cc) problems.Add($"{name}: the camera at {pos + Vector3.up * eye} is inside {Path(c.transform)}");
                if (Physics.Raycast(pos + Vector3.up * eye, look.normalized, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                    problems.Add($"{name}: looks into {Path(hit.collider.transform)} {hit.distance:0.0} m ahead");
            }
            CollectionAssert.AreEqual(new[] { "stairtop_west", "north_terrace_at_the_row", "production_road_east" }, names);
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        /// <summary>Final review I1 (2026-12-08): the production road view stands on the east road (z -4..4, east of the crypt), outside every district, looking east along it.</summary>
        [Test]
        public void ProductionRoadView_StandsOnTheEastRoad_LookingEast()
        {
            var layout = Object.FindFirstObjectByType<DistrictMap>().Layout;
            var (name, pos, look) = LateGameSetup.Views()[2];
            Assert.AreEqual("production_road_east", name);
            Assert.That(pos.z, Is.InRange(-4f, 4f), $"on the road ({pos})");
            Assert.Greater(pos.x, 27f, $"east of the crypt ({pos})");
            foreach (var e in layout.districts)
                Assert.IsFalse(GraveyardShift.Core.Map.Outline.Contains(e.outline, new Vector2(pos.x, pos.z)), $"{pos} is inside {e.id}");
            Assert.Greater(look.x, 0.9f, $"looks east ({look})");
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    }
}
