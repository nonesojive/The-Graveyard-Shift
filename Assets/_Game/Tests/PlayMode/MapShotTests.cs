using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the piece 4 map beside the owner's concept images (Task 14; Explicit; run with
    /// <c>-testFilter MapShotTests</c>, never in the suites). Each test loads the built scene, opens the districts its shot
    /// needs by owning their Open nodes (as <see cref="MapSceneTests"/> does), starts a night so the carts run, puts the
    /// camera where the <see cref="MapLayout"/> and the scene's named objects say, and writes to <c>Review/map/</c>:
    /// <c>{overview_south,yard_eye,cart_stop,depot,row}.png</c> at 1920x1080 and <c>*_vs_concept.png</c> at 3840x1080
    /// (the concept image letterboxed into the left half, the shot on the right; both blitted into one texture in code).
    /// No world coordinates are written here. Concepts: <c>Docs/concepts/map-piece4/</c> 01, 03, 04, 05, 06.
    /// </summary>
    [Explicit]
    public class MapShotTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";
        const string LayoutPath = "Assets/_Game/Data/Map/MapLayout.asset";
        const int W = 1920, H = 1080;

        [SetUp, TearDown]
        public void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset");
            reset.Invoke(null, null);
        }

        static string ProjectRoot() => Path.GetDirectoryName(Application.dataPath);

        static string Folder()
        {
            string folder = Path.Combine(ProjectRoot(), "Review", "map");
            Directory.CreateDirectory(folder);
            return folder;
        }

        static MapLayout Layout()
        {
#if UNITY_EDITOR
            var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<MapLayout>(LayoutPath);
            Assert.IsNotNull(layout, LayoutPath);
            return layout;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        /// <summary>Loads the scene, owns each district's Open node and opens it on the map, then starts a night so carts and plots are live.</summary>
        static IEnumerator Prepare(params string[] districtIds)
        {
            var nodes = new string[districtIds.Length];
            for (int i = 0; i < districtIds.Length; i++) nodes[i] = "Upgrade_Open" + districtIds[i];
            yield return PrepareNodes(nodes);
        }

        /// <summary><see cref="Prepare"/> with the upgrade nodes named outright (an Open node and its Plots chain, say).</summary>
        static IEnumerator PrepareNodes(params string[] nodeIds)
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null;
            var s = GameSession.Current;
            Assert.IsNotNull(s, "a session");
            foreach (var id in nodeIds)
            {
                UpgradeDef node = null;
                foreach (var u in s.Config.upgrades) if (u != null && u.name == id) node = u;
                Assert.IsNotNull(node, $"{id} is in the config");
                s.Upgrades.SetLevel(node, 1);
            }
            Object.FindFirstObjectByType<DistrictMap>().SyncWith(s.Districts);
            LateGameSetup.LongNight(s);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.EndOrientation();
            // The summons settle and the carts roll.
            for (float until = Time.realtimeSinceStartup + 4f; Time.realtimeSinceStartup < until;) yield return null;
        }

        static void Settle(FirstPersonMotor player, Vector3 pos, Vector3 look)
        {
            look.y = 0f;
            player.Teleport(pos, Quaternion.LookRotation(look.normalized));
        }

        static Texture2D Render(Camera cam)
        {
            var rt = new RenderTexture(W, H, 24);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            Object.Destroy(rt);
            return tex;
        }

        /// <summary>The shot, then the concept (letterboxed in 1920x1080) and the shot blitted side by side into one 3840x1080 PNG. Destroys <paramref name="shot"/>.</summary>
        static void Write(string name, Texture2D shot, string conceptFile, string conceptFolder = "map-piece4")
        {
            string folder = Folder();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG());
            string conceptPath = Path.Combine(ProjectRoot(), "Docs", "concepts", conceptFolder, conceptFile);
            Assert.IsTrue(File.Exists(conceptPath), conceptPath);
            var concept = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(ImageConversion.LoadImage(concept, File.ReadAllBytes(conceptPath)), "concept image loads");
            float scale = Mathf.Min((float)W / concept.width, (float)H / concept.height);
            float cw = concept.width * scale, ch = concept.height * scale;
            var rt = new RenderTexture(W * 2, H, 0);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.black);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W * 2, H, 0); // y down: a RenderTexture is drawn flipped otherwise
            Graphics.DrawTexture(new Rect((W - cw) * 0.5f, (H - ch) * 0.5f, cw, ch), concept);
            Graphics.DrawTexture(new Rect(W, 0, W, H), shot);
            GL.PopMatrix();
            var both = new Texture2D(W * 2, H, TextureFormat.RGB24, false);
            both.ReadPixels(new Rect(0, 0, W * 2, H), 0, 0);
            both.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(folder, name + "_vs_concept.png"), both.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(both); Object.Destroy(concept); Object.Destroy(shot); // the shot is Render's, written once
            Debug.Log($"[MapShotTests] {name}: {Path.Combine(folder, name + "_vs_concept.png")}");
        }

        /// <summary>Concept 01: a high view from the south over the whole map (yard, row to the west, production to the east).</summary>
        [UnityTest]
        public IEnumerator OverviewSouth()
        {
            var layout = Layout();
            var ids = new List<string>();
            foreach (var d in layout.districts) if (d.id != "StartYard") ids.Add(d.id);
            yield return Prepare(ids.ToArray());
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            // The map's bounds from every outline; the camera stands south of them, high, looking at the middle.
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var d in layout.districts)
                foreach (var v in d.outline) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
            var centre = new Vector3((min.x + max.x) * 0.5f, 0f, (min.y + max.y) * 0.5f);
            float width = max.x - min.x, depth = max.y - min.y;
            var pos = centre + new Vector3(0f, Mathf.Max(width, depth) * 0.3f, -(depth * 0.5f + width * 0.1f));
            yield return null;
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            var tr = cam.transform; var p0 = tr.position; var r0 = tr.rotation; float far0 = cam.farClipPlane;
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32]; // 0 = the far clip
            RenderSettings.fogStartDistance = 150f; RenderSettings.fogEndDistance = 520f;
            cam.farClipPlane = 600f;
            tr.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
            var shot = Render(cam);
            tr.SetPositionAndRotation(p0, r0);
            cam.farClipPlane = far0;
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
            if (cull != null) { cull.enabled = false; cull.enabled = true; }
            Write("overview_south", shot, "01-whole-map-overview.png");
        }

        /// <summary>
        /// Concept 12 (map-rework): the Potter's Field gate from player height 7 m out, locked; then opened (the leaves swung
        /// in, the seal gone); then from 1.5 m out, walking in. Writes gate_locked, gate_open, gate_walk (+ _vs_concept).
        /// </summary>
        [UnityTest]
        public IEnumerator GateShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return Prepare();
            var s = GameSession.Current;
            var map = Object.FindFirstObjectByType<DistrictMap>();
            var e = Layout().District("PottersField");
            var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Vector3 Ground(Vector3 at) =>
                Physics.Raycast(at + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : at;

            Settle(player, Ground(e.gate + outward * 7f) + Vector3.up * 0.05f, -outward);
            for (int i = 0; i < 40; i++) yield return null;
            Write("gate_locked", Render(player.Camera), "12-locked-district-gate.png", "map-rework");

            UpgradeDef node = null;
            foreach (var u in s.Config.upgrades) if (u != null && u.name == "Upgrade_OpenPottersField") node = u;
            s.Upgrades.SetLevel(node, 1);
            map.SyncWith(s.Districts);
            for (int i = 0; i < 60; i++) yield return null;
            Write("gate_open", Render(player.Camera), "12-locked-district-gate.png", "map-rework");

            Settle(player, Ground(e.gate + outward * 1.5f) + Vector3.up * 0.05f, -outward);
            for (int i = 0; i < 20; i++) yield return null;
            Write("gate_walk", Render(player.Camera), "12-locked-district-gate.png", "map-rework");
        }

        /// <summary>
        /// Concept 06 (map-rework): the sunken Potter's Field with all 40 plots up: from the gate at player height, from
        /// above over the whole field, and from the paths at the great tree on its rise. Writes potters_field_{gate,above,tree}
        /// (+ _vs_concept).
        /// </summary>
        [UnityTest]
        public IEnumerator PottersFieldShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenPottersField", "Upgrade_PottersFieldPlots", "Upgrade_PottersFieldPlots_2",
                "Upgrade_PottersFieldPlots_3", "Upgrade_PottersFieldPlots_4");
            var e = Layout().District("PottersField");
            var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            Vector3 Ground(Vector3 at) =>
                Physics.Raycast(at + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : at;

            Settle(player, Ground(e.gate + outward * 3f) + Vector3.up * 0.05f, -outward);
            for (int i = 0; i < 20; i++) yield return null;
            Write("potters_field_gate", Render(cam), "06-potters-field.png", "map-rework");

            Settle(player, Ground(new Vector3(e.rise.x, 0f, e.rise.y - 16f)) + Vector3.up * 0.05f, Vector3.forward);
            for (int i = 0; i < 20; i++) yield return null;
            Write("potters_field_tree", Render(cam), "06-potters-field.png", "map-rework");

            Vector2 min = e.outline[0], max = e.outline[0];
            foreach (var v in e.outline) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
            var centre = new Vector3((min.x + max.x) * 0.5f, e.floorY, (min.y + max.y) * 0.5f);
            var pos = centre + new Vector3(0f, 32f, -(max.y - min.y) * 0.75f);
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            var tr = cam.transform; var p0 = tr.position; var r0 = tr.rotation;
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 60f; RenderSettings.fogEndDistance = 200f;
            tr.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
            var above = Render(cam);
            tr.SetPositionAndRotation(p0, r0);
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
            if (cull != null) { cull.enabled = false; cull.enabled = true; }
            Write("potters_field_above", above, "06-potters-field.png", "map-rework");
        }

        /// <summary>Map rework, piece 2 (greybox): the Deadwood Thicket (<c>Review/map/deadwood_{gate,hollow,above}.png</c>, + _vs_concept).</summary>
        [UnityTest]
        public IEnumerator DeadwoodThicketShots() => ForestShots("DeadwoodThicket", "deadwood", "hollow", "07-deadwood-thicket.png",
            "Upgrade_OpenDeadwoodThicket", "Upgrade_DeadwoodThicketMoreTrees", "Upgrade_DeadwoodThicketMoreTrees_2",
            "Upgrade_DeadwoodThicketMoreTrees_3", "Upgrade_DeadwoodThicketMoreTrees_4");

        /// <summary>Map rework, piece 3 (greybox): the Hollow Grove (<c>Review/map/grove_{gate,giants,above}.png</c>; beside the thicket's concept, the Grove has none), the Production Yard open across the road.</summary>
        [UnityTest]
        public IEnumerator HollowGroveShots() => ForestShots("HollowGrove", "grove", "giants", "07-deadwood-thicket.png",
            "Upgrade_OpenHollowGrove", "Upgrade_OpenProductionYard", "Upgrade_HollowGroveMoreTrees", "Upgrade_HollowGroveMoreTrees_2",
            "Upgrade_HollowGroveMoreTrees_3", "Upgrade_HollowGroveMoreTrees_4");

        /// <summary>Map rework, piece 4 (greybox): the Open Quarry (<c>Review/map/quarry_{gate,crane,above}.png</c>, + _vs_concept).</summary>
        [UnityTest]
        public IEnumerator OpenQuarryShots() => ForestShots("OpenQuarry", "quarry", "crane", "01-above-l-shaped-cut.png",
            "Upgrade_OpenOpenQuarry", "Upgrade_OpenHollowGrove", "Upgrade_OpenProductionYard", "Upgrade_OpenQuarryRicherVeins", "Upgrade_OpenQuarryRicherVeins_2",
            "Upgrade_OpenQuarryRicherVeins_3", "Upgrade_OpenQuarryRicherVeins_4");

        /// <summary>Map rework, piece 5 (greybox): the Old Mine (<c>Review/map/mine_{road,gate,entrance,cavern,above}.png</c>, + _vs_concept).</summary>
        [UnityTest]
        public IEnumerator OldMineShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenOldMineEntrance", "Upgrade_OpenOpenQuarry", "Upgrade_OldMineEntranceRicherVeins",
                "Upgrade_OldMineEntranceRicherVeins_2", "Upgrade_OldMineEntranceRicherVeins_3", "Upgrade_OldMineEntranceRicherVeins_4");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, x, z, concept) in new[] { ("mine_road", 80f, 1f, "04-approach.png"), ("mine_gate", 114f, 0f, "04-approach.png"), ("mine_entrance", 122f, -2f, "05-reaper-scythe-arch.png"), ("mine_cavern", 170f, -5f, "09-inside-burial.png") })
            {
                Settle(player, new Vector3(x, 0.05f, z), Vector3.right);
                for (int i = 0; i < 20; i++) yield return null;
                var turn = cam.transform.rotation;
                if (name == "mine_entrance") cam.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 0.32f, 0.05f));
                Write(name, Render(cam), concept, "old-mine");
                cam.transform.rotation = turn;
            }
            // From over the road, down at the yard and the reaper.
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 60f; RenderSettings.fogEndDistance = 200f;
            cam.transform.SetPositionAndRotation(new Vector3(98f, 30f, -24f), Quaternion.LookRotation(new Vector3(140f, 4f, -4f) - new Vector3(98f, 30f, -24f)));
            var above = Render(cam);
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
            Write("mine_above", above, "01-above-one-cavern.png", "old-mine");
        }

        /// <summary>Workshop Row's greybox: from the road at its gate, from the square at each building, and from over the road.</summary>
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator WorkshopRowShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenWorkshopRow", "Upgrade_OpenProductionYard", "Upgrade_BuildNailPress", "Upgrade_CoffinBench");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, x, z, look) in new[] { ("workshop_gate", 91f, 3f, Vector3.back), ("workshop_smithy", 93f, -15f, Vector3.left), ("workshop_shed", 90f, -15f, Vector3.right), ("workshop_coffins", 91f, -12f, Vector3.back) })
            {
                Settle(player, new Vector3(x, 0.05f, z), look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), "11-production-quarter.png", "map-rework");
            }
            cam.transform.SetPositionAndRotation(new Vector3(91f, 22f, 6f), Quaternion.LookRotation(new Vector3(91f, 0f, -17f) - new Vector3(91f, 22f, 6f)));
            Write("workshop_above", Render(cam), "11-production-quarter.png", "map-rework");
        }

        /// <summary>The Production Yard's greybox: from the gate on the dock, from the floor at each building, up each ramp and from over the road.</summary>
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator ProductionYardShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenWorkshopRow", "Upgrade_OpenProductionYard", "Upgrade_BuildKiln", "Upgrade_BuildSmelter", "Upgrade_BuildSawmill");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, x, y, z, look) in new[]
            {
                ("production_gate", 55f, 0f, -5.5f, Vector3.back), ("production_floor", 55f, -2f, -24f, Vector3.forward), ("production_kiln", 55f, -2f, -22f, new Vector3(-1f, 0f, 0.35f)),
                ("production_smelter", 60f, -2f, -14f, Vector3.right), ("production_saw", 56f, -2f, -21f, Vector3.back), ("production_ramp", 46.5f, -2f, -28.5f, new Vector3(-1f, 0f, 0.4f)),
                ("production_backway", 62f, -2f, -24f, new Vector3(1f, 0f, 0.15f)),
            })
            {
                Settle(player, new Vector3(x, y + 0.05f, z), look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), "03-above-two-levels.png", "production-yard");
            }
            cam.transform.SetPositionAndRotation(new Vector3(55f, 26f, 8f), Quaternion.LookRotation(new Vector3(55f, 0f, -20f) - new Vector3(55f, 26f, 8f)));
            Write("production_above", Render(cam), "03-above-two-levels.png", "production-yard");
        }

        /// <summary>Map rework, piece 8 (greybox): the South Field from the gate, the middle, the barn, the yard and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator SouthFieldShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenSouthField", "Upgrade_SouthFieldPlots", "Upgrade_SouthFieldPlots_2", "Upgrade_SouthFieldPlots_3", "Upgrade_SouthFieldPlots_4");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, x, z, look) in new[]
            {
                ("south_gate", -9.5f, -17f, new Vector3(0.35f, 0f, -1f)), ("south_scarecrow", -2f, -25f, new Vector3(0.45f, 0.15f, -1f)),
                ("south_barn", 4f, -49f, new Vector3(0f, 0.15f, -1f)), ("south_yard", 9f, 2f, new Vector3(-0.1f, 0.05f, -1f)),
            })
            {
                Settle(player, new Vector3(x, 0.05f, z), look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), "14-field-together.png", "south-field/round2");
            }
            cam.transform.SetPositionAndRotation(new Vector3(3f, 42f, -14f), Quaternion.LookRotation(new Vector3(3f, 0f, -45f) - new Vector3(3f, 42f, -14f)));
            Write("south_above", Render(cam), "01-field-above.png", "south-field/round2");
        }

        /// <summary>Map rework, piece 9 (greybox): the Chapel Ruin from its gate, inside, the crypt, the yard and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator ChapelRuinShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenSouthField", "Upgrade_OpenChapelRuin", "Upgrade_ChapelRuinPlots", "Upgrade_ChapelRuinPlots_2", "Upgrade_ChapelRuinPlots_3", "Upgrade_ChapelRuinPlots_4", "Upgrade_ChapelRuinOlderDead");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("chapel_gate", new Vector3(-23.5f, 1.55f, -41f), new Vector3(-1f, 0.1f, 0.08f), "02-gate.png"), ("chapel_inside", new Vector3(-35f, 1.55f, -41f), new Vector3(-1f, 0.05f, 0f), "03-inside.png"),
                ("chapel_crypt", new Vector3(-71f, -2.25f, -41f), new Vector3(1f, 0.05f, 0.1f), "09-crypt-vault.png"), ("chapel_crypt_in", new Vector3(-57f, -2.25f, -41f), new Vector3(-1f, -0.05f, 0f), "09-crypt-vault.png"),
                ("chapel_tower", new Vector3(-29f, 1.55f, -36f), new Vector3(-0.6f, 0.35f, 1f), "06-tower-leaning.png"), ("chapel_yard", new Vector3(-9f, 0.05f, -8f), new Vector3(-1f, 0.15f, -0.6f), "01-above.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "chapel-ruin");
            }
            cam.transform.SetPositionAndRotation(new Vector3(-12f, 34f, -41f), Quaternion.LookRotation(new Vector3(-50f, 0f, -41f) - new Vector3(-12f, 34f, -41f)));
            Write("chapel_above", Render(cam), "01-above.png", "chapel-ruin");
        }

        /// <summary>Map rework, piece 10 (greybox): the Family Terraces from the gate, each ledge, the top looking back and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator FamilyTerracesShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenSouthField", "Upgrade_OpenChapelRuin", "Upgrade_OpenFamilyTerraces", "Upgrade_FamilyTerracesPlots", "Upgrade_FamilyTerracesPlots_2", "Upgrade_FamilyTerracesPlots_3", "Upgrade_FamilyTerracesPlots_4");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("terraces_gate", new Vector3(-81f, 3.05f, -48f), new Vector3(-1f, 0.15f, -0.15f), "02-gate.png"), ("terraces_middle", new Vector3(-92f, 6.05f, -43.8f), new Vector3(-1f, 0.15f, -0.4f), "06-ledges-crumbling.png"),
                ("terraces_vault", new Vector3(-109f, 9.05f, -60f), new Vector3(-1f, 0.28f, 0.15f), "09-vault-hillface.png"), ("terraces_view", new Vector3(-111f, 9.05f, -58f), new Vector3(1f, -0.12f, 0.15f), "03-view.png"),
                ("terraces_from_chapel", new Vector3(-72f, 1.55f, -52f), new Vector3(-1f, 0.2f, -0.1f), "02-gate.png"), ("terraces_from_field", new Vector3(-8f, 0.05f, -30f), new Vector3(-1f, 0.1f, -0.25f), "02-gate.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "family-terraces");
            }
            cam.transform.SetPositionAndRotation(new Vector3(-66f, 34f, -52f), Quaternion.LookRotation(new Vector3(-104f, 4f, -58f) - new Vector3(-66f, 34f, -52f)));
            Write("terraces_above", Render(cam), "01-above.png", "family-terraces");
        }

        /// <summary>Map rework, piece 13 (greybox): the Drowned Acre from its gate, at the middle pool, at the ramp, on the north path and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator DrownedAcreShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenPottersField", "Upgrade_OpenDrownedAcre", "Upgrade_DrownedAcrePlots", "Upgrade_DrownedAcrePlots_2", "Upgrade_DrownedAcrePlots_3", "Upgrade_DrownedAcrePlots_4");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("acre_gate", new Vector3(-36f, -0.95f, 34.4f), new Vector3(-1f, 0.04f, 0.45f), "02-gate.png"), ("acre_pool", new Vector3(-46.5f, -0.95f, 43f), new Vector3(-1f, 0.1f, 0.62f), "04-landmark-angel.png"),
                ("acre_bank", new Vector3(-61.8f, -0.95f, 37.5f), new Vector3(0.55f, -0.05f, 1f), "08-ground-sinking.png"), ("acre_ramp", new Vector3(-57.5f, -0.95f, 59f), new Vector3(-1f, 0.12f, -0.5f), "01-above.png"),
                ("acre_from_garden", new Vector3(-78.5f, 3.05f, 52.5f), new Vector3(1f, -0.18f, -0.15f), "03-pool.png"), ("acre_fence", new Vector3(-30f, -0.95f, 46f), new Vector3(-1f, 0.05f, 0f), "02-gate.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "waiting-list");
            }
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 80f; RenderSettings.fogEndDistance = 260f;
            cam.transform.SetPositionAndRotation(new Vector3(-27f, 30f, 26f), Quaternion.LookRotation(new Vector3(-59f, -1f, 50f) - new Vector3(-27f, 30f, 26f)));
            Write("acre_above", Render(cam), "01-above.png", "waiting-list");
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
        }

        /// <summary>Map rework, piece 12 (greybox): the Ossuary Garden from its gate, at the fountain, in a bed and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator OssuaryGardenShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenPottersField", "Upgrade_OpenDrownedAcre", "Upgrade_OpenOssuaryGarden", "Upgrade_OssuaryGardenPlots", "Upgrade_OssuaryGardenPlots_2", "Upgrade_OssuaryGardenPlots_3", "Upgrade_OssuaryGardenPlots_4");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("garden_gate", new Vector3(-78.5f, 3.05f, 51.6f), new Vector3(-1f, 0.06f, 0f), "07-garden-formal.png"), ("garden_fountain", new Vector3(-104f, 3.05f, 50.5f), new Vector3(-1f, 0.1f, 0.06f), "04-fountain-skull.png"),
                ("garden_back", new Vector3(-110.8f, 3.05f, 50f), new Vector3(1f, -0.02f, 0.1f), "03-at-fountain.png"), ("garden_side", new Vector3(-81f, 3.05f, 61f), new Vector3(-1f, 0f, -0.12f), "07-garden-formal.png"),
                ("garden_from_list", new Vector3(-62f, -0.95f, 55.5f), new Vector3(-1f, 0.1f, 0f), "02-gate.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "ossuary-garden");
            }
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 80f; RenderSettings.fogEndDistance = 260f;
            cam.transform.SetPositionAndRotation(new Vector3(-60f, 30f, 52f), Quaternion.LookRotation(new Vector3(-106f, 3f, 52f) - new Vector3(-60f, 30f, 52f)));
            Write("garden_above", Render(cam), "01-above.png", "ossuary-garden");
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
        }

        /// <summary>Map rework, piece 11 (greybox): the west lane from behind the portal, down the street, in the plaza and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator WestLaneShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenCrypts", "Upgrade_CryptsPlots", "Upgrade_CryptsPlots_2", "Upgrade_CryptsPlots_3", "Upgrade_OpenMausoleums", "Upgrade_MausoleumsPlots", "Upgrade_MausoleumsPlots_2", "Upgrade_MausoleumsPlots_3");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("lane_forecourt", new Vector3(-22f, 0.05f, 9f), new Vector3(-1f, 0.05f, -0.3f), "02-street.png"), ("lane_street", new Vector3(-43.5f, 0.05f, 0.8f), new Vector3(-1f, 0.06f, 0f), "04-street-rowhouses.png"),
                ("lane_houses", new Vector3(-62f, 0.05f, -1.8f), new Vector3(-0.8f, 0.1f, 1f), "04-street-rowhouses.png"), ("lane_plaza", new Vector3(-107f, 0.05f, 0.8f), new Vector3(-1f, 0.1f, 0f), "07-plaza-fountain.png"),
                ("lane_tomb", new Vector3(-143f, 0.05f, 7f), new Vector3(-1f, 0.3f, -0.35f), "03-plaza.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "west-lane");
            }
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 80f; RenderSettings.fogEndDistance = 260f;
            cam.transform.SetPositionAndRotation(new Vector3(-28f, 42f, -38f), Quaternion.LookRotation(new Vector3(-112f, 0f, 0f) - new Vector3(-28f, 42f, -38f)));
            Write("lane_above", Render(cam), "01-above.png", "west-lane");
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
        }

        /// <summary>The portal's sealed tomb (greybox): from the stairs, the yard, the drop spot, its side, the crypt street's gate and above.</summary>
        [UnityTest, Explicit]
        public IEnumerator PortalTombShots()
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes("Upgrade_OpenCrypts", "Upgrade_OpenMausoleums");
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            foreach (var (name, at, look, concept) in new[]
            {
                ("tomb_stairs", new Vector3(13f, 0.05f, 0f), new Vector3(-1f, 0.1f, 0f), "01-front.png"), ("tomb_front", new Vector3(1f, 0.05f, -1.2f), new Vector3(-1f, 0.16f, 0.05f), "06-front-mourners.png"),
                ("tomb_porch", new Vector3(-8.5f, 0.05f, 1f), new Vector3(-1f, 0.35f, -0.1f), "06-front-mourners.png"), ("tomb_side", new Vector3(-9f, 0.05f, 12.5f), new Vector3(-1f, 0.15f, -0.45f), "03-above.png"),
                ("tomb_back", new Vector3(-43f, 0.05f, 0.5f), new Vector3(1f, 0.2f, 0f), "07-back-chains.png"), ("tomb_street", new Vector3(-70f, 0.05f, 0.5f), new Vector3(1f, 0.08f, 0f), "02-back.png"),
            })
            {
                Settle(player, at, look);
                for (int i = 0; i < 20; i++) yield return null;
                Write(name, Render(cam), concept, "portal-tomb");
            }
            cam.transform.SetPositionAndRotation(new Vector3(4f, 24f, 22f), Quaternion.LookRotation(new Vector3(-24f, 3f, 0f) - new Vector3(4f, 24f, 22f)));
            Write("tomb_above", Render(cam), "03-above.png", "portal-tomb");
        }

        static string Folder(string district) =>  district == "OpenQuarry" ? "open-quarry" : "map-rework";

        /// <summary>A forest from outside its gate, from half way up its path toward its landmark, and from high over its slot.</summary>
        IEnumerator ForestShots(string district, string prefix, string backName, string concept, params string[] nodes)
        {
            LogAssert.ignoreFailingMessages = true; // the first render in a batch run can log a URP editor shader import error, not ours
            yield return PrepareNodes(nodes);
            var e = Layout().District(district);
            var outward = Quaternion.Euler(0f, e.gateYaw, 0f) * Vector3.forward;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var cam = player.Camera;
            Vector3 Ground(Vector3 at) =>
                Physics.Raycast(at + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : at;

            Settle(player, Ground(e.gate + outward * 4f) + Vector3.up * 0.05f, -outward);
            for (int i = 0; i < 20; i++) yield return null;
            Write(prefix + "_gate", Render(cam), concept, Folder(district));

            var path = e.paths[0].points;
            var mid = path[path.Count / 2];
            var look = new Vector3(e.landmark.x - mid.x, 0f, e.landmark.z - mid.y).normalized;
            Settle(player, Ground(new Vector3(mid.x, 0f, mid.y)) + Vector3.up * 0.05f, look);
            for (int i = 0; i < 20; i++) yield return null;
            Write(prefix + "_" + backName, Render(cam), concept, Folder(district));

            Vector2 min = e.outline[0], max = e.outline[0];
            foreach (var v in e.outline) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
            var centre = new Vector3((min.x + max.x) * 0.5f, e.floorY, (min.y + max.y) * 0.5f);
            var pos = centre + new Vector3(0f, 32f, -(max.y - min.y) * 0.75f);
            float fogStart = RenderSettings.fogStartDistance, fogEnd = RenderSettings.fogEndDistance;
            var cull = cam.GetComponent<LayerCullDistances>();
            var tr = cam.transform; var p0 = tr.position; var r0 = tr.rotation;
            if (cull != null) cull.enabled = false;
            cam.layerCullDistances = new float[32];
            RenderSettings.fogStartDistance = 60f; RenderSettings.fogEndDistance = 200f;
            tr.SetPositionAndRotation(pos, Quaternion.LookRotation(centre - pos));
            var above = Render(cam);
            tr.SetPositionAndRotation(p0, r0);
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
            if (cull != null) { cull.enabled = false; cull.enabled = true; }
            Write(prefix + "_above", above, concept, Folder(district));
        }

        /// <summary>Concept 03: player height at the crypt stairs' top, looking west over the yard at the portal gate.</summary>
        [UnityTest]
        public IEnumerator YardEye()
        {
            yield return Prepare();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var stairTop = GameObject.Find("StairTop");
            Assert.IsNotNull(stairTop, "StairTop");
            Settle(player, stairTop.transform.position + Vector3.up * 0.1f, Vector3.left);
            for (int i = 0; i < 40; i++) yield return null;
            Write("yard_eye", Render(player.Camera), "03-start-yard.png");
        }

        /// <summary>Concept 04: at the North graves' cart stop, looking along its track toward the portal.</summary>
        [UnityTest]
        public IEnumerator CartStop()
        {
            yield return Prepare("PottersField", "DrownedAcre");
            var layout = Layout();
            var stop = layout.Stop("NorthGraves");
            var along = stop.track[stop.track.Count - 1] - stop.track[0];
            along.y = 0f;
            along.Normalize();
            var right = Vector3.Cross(Vector3.up, along);
            var pos = stop.track[0] - along * 6f + right * 3f + Vector3.up * 0.1f;
            var look = stop.track[0] + along * 8f - pos;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Settle(player, pos, look);
            for (int i = 0; i < 40; i++) yield return null;
            Write("cart_stop", Render(player.Camera), "04-ghost-cart-stop.png");
        }

        /// <summary>Concept 05: in the production yard at the depot, looking at its pad from the road.</summary>
        [UnityTest]
        public IEnumerator Depot()
        {
            yield return Prepare("ProductionYard", "WorkshopRow", "DeadwoodThicket", "OpenQuarry");
            var layout = Layout();
            var depot = layout.Site("Depot").position;
            var pos = depot + Quaternion.Euler(0f, layout.Site("Depot").yaw, 0f) * Vector3.back * 9f + Vector3.up * 0.1f;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Settle(player, pos, depot - pos);
            for (int i = 0; i < 40; i++) yield return null;
            Write("depot", Render(player.Camera), "05-production-depot.png");
        }

        /// <summary>Concept 06: on the row lane, looking down it past the crypts toward the mausoleums.</summary>
        [UnityTest]
        public IEnumerator Row()
        {
            yield return Prepare("Crypts", "Mausoleums");
            var layout = Layout();
            var lane = layout.Site("RowLane").position;
            var far = layout.District("Mausoleums").landmark;
            var pos = lane + Vector3.up * 0.1f;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Settle(player, pos, far - pos);
            for (int i = 0; i < 40; i++) yield return null;
            Write("row", Render(player.Camera), "06-crypts-row.png");
        }
    }
}
