using System.Collections;
using System.IO;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the five crafting stations (piece 3, Task 10; Explicit; writes Review/stations/{id}_{idle,working,output}.png,
    /// git-ignored): each station built, seen from its porch side with the player's own camera drawn into a 1280x720
    /// texture, idle, while it works (stocked, and worked by hand for the worked ones), and with its output lying beside
    /// it. Run with -testFilter StationShotTests (batch is fine: the camera is rendered by hand).
    /// </summary>
    [Explicit]
    public class StationShotTests
    {
        const int Width = 1280, Height = 720;
        static readonly string[] Ids = { "kiln", "smelter", "sawmill", "nailpress", "bench" };

        static string Folder()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "stations");
            Directory.CreateDirectory(folder);
            return folder;
        }

        [SetUp]
        public void SetUp() => OnboardingPolishTests.ForgetLoot();

        [TearDown]
        public void TearDown() => OnboardingPolishTests.ForgetLoot();

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        /// <summary>The camera 3.2 m out over the intake (the porch side), at eye height, looking at the station's body.</summary>
        static void Frame(Camera cam, Station st)
        {
            var body = st.WorkPoint;
            var flat = st.IntakeCentre - body;
            flat.y = 0f;
            var dir = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.back;
            var eye = st.IntakeCentre + dir * 2.4f + Vector3.up * 1.7f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(body - eye, Vector3.up));
        }

        static IEnumerator Shoot(Camera cam, RenderTexture rt, Station st, string state)
        {
            Frame(cam, st);
            yield return null;
            Frame(cam, st);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(Folder(), $"{st.Def.id}_{state}.png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        /// <summary>Stocks each input of the station to what one job needs, straight into its core (the scene's own rules).</summary>
        static void Stock(Station st)
        {
            var inputs = st.Core.Recipe.inputs;
            for (int k = 0; k < inputs.Length; k++)
            {
                int need = inputs[k].perJob;
                // One whole material unit at a time: charcoal is worth 2 units at the smelter, the rest 1.
                for (int u = 0; u * inputs[k].unitsPerMaterialUnit < need; u++) st.Core.TryAdd(inputs[k].material, 1);
            }
        }

        [UnityTest]
        public IEnumerator CaptureTheFiveStations()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            foreach (var built in new[] { StatId.KilnBuilt, StatId.SmelterBuilt, StatId.SawmillBuilt, StatId.NailPressBuilt, StatId.CoffinBenchBuilt })
                s.Stats.AddModifier(new StatModifier(built, StatOp.Add, 1, s));
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 1000, s));
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            s.Clock.EndOrientation();
            s.Order = null;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(new Vector3(-1f, 0.1f, 4f), Quaternion.identity);
            yield return null;
            yield return Wait(2.2f); // the stations' summon plays on the first Running frames
            var cam = player.Camera;
            var rt = new RenderTexture(Width, Height, 24);
            foreach (var id in Ids)
            {
                var st = Station.Find(id);
                Assert.IsNotNull(st, id);
                Assert.IsTrue(st.Built, $"{id} built");
                yield return Shoot(cam, rt, st, "idle");
            }
            foreach (var id in Ids)
            {
                var st = Station.Find(id);
                Stock(st);
                float t = 0f;
                // Worked stations glow only while someone works them: swing for them each frame until hot.
                while (!st.IsHot && t < 6f)
                {
                    if (st.IsWorked) st.ApplyWork(Time.deltaTime, 1f);
                    t += Time.deltaTime;
                    yield return null;
                }
                for (float w = 0f; w < 0.6f; w += Time.deltaTime)
                {
                    if (st.IsWorked) st.ApplyWork(Time.deltaTime, 1f);
                    yield return null;
                }
                Assert.IsTrue(st.IsHot, $"{id} is hot while it works");
                yield return Shoot(cam, rt, st, "working");

                var item = st.Def.outputItem;
                Assert.IsNotNull(item, $"{id} has an output item");
                var at = st.OutputPoint;
                LootPickup.Spawn(new LootItem(item), at + Vector3.up * 0.5f, at);
                yield return Wait(1.5f);
                yield return Shoot(cam, rt, st, "output");
            }
            Object.Destroy(rt);
            Debug.Log($"[StationShotTests] station shots in {Folder()}");
        }
    }
}
