using System;
using System.Collections;
using System.IO;
using GraveyardShift.Core.Localization;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Review shots of the powers (piece 2, Task 10; Explicit; writes <c>Review/powers/*.png</c>, which git ignores), all at
    /// 1280x720: each spectral tool mid-work, a raise with its climb-out, the charge ring at a tap and at full charge, the
    /// Grasp's wisps and the carry orb, and a first-use prompt. Batch mode draws no IMGUI, so these render the player
    /// camera (world-space effects) and the UI Toolkit prompt over it; the mana bar and the minion type label are IMGUI and
    /// only <see cref="CaptureHud"/> (windowed editor, skipped in batch) can show them. Run with <c>-testFilter PowersShotTests</c>.
    /// Every waiting loop has its own timeout.
    /// </summary>
    [Explicit]
    public class PowersShotTests
    {
        const int W = 1280, H = 720;

        static string Folder()
        {
            string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Review", "powers");
            Directory.CreateDirectory(folder);
            return folder;
        }

        [SetUp, TearDown]
        public void Clean()
        {
            InputGate.Blocked = false;
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            reset?.Invoke(null, null);
        }

        GameSession _s;
        Spellbook _book;
        PlayerVerbs _verbs;
        FirstPersonMotor _player;
        Camera _cam;
        NightController _night;
        SpectralToolRig _rig;

        static IEnumerator Until(Func<bool> cond, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        /// <summary>Frames for <paramref name="seconds"/> of game time (capped by real time), the camera looking at <paramref name="at"/> each frame.</summary>
        IEnumerator Look(Vector3 at, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds * 4f + 5f;
            for (float t = 0f; t < seconds && Time.realtimeSinceStartup < end; t += Time.deltaTime)
            {
                _cam.transform.LookAt(at);
                yield return null;
            }
            _cam.transform.LookAt(at);
        }

        void Shoot(string name, Vector3 at)
        {
            _cam.transform.LookAt(at);
            var tex = ClockOffTests.RenderCamera(_cam, W, H);
            File.WriteAllBytes(Path.Combine(Folder(), name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            Debug.Log("[PowersShotTests] " + name + ".png");
        }

        void Add(StatId id, float v) => _s.Stats.AddModifier(new StatModifier(id, StatOp.Add, v, _s));

        /// <summary>A long night with every power owned, a big pool and short cooldowns; the graves summoned in.</summary>
        IEnumerator StartNight()
        {
            Loc.SetLanguage(Languages.English);
            yield return ClockOffTests.LoadScene();
            _s = GameSession.Current;
            _book = Object.FindFirstObjectByType<Spellbook>();
            _verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            _player = Object.FindFirstObjectByType<FirstPersonMotor>();
            _cam = _player.GetComponentInChildren<Camera>();
            _night = Object.FindFirstObjectByType<NightController>();
            _rig = Object.FindFirstObjectByType<SpectralToolRig>();
            Assert.IsNotNull(_book);
            Assert.IsNotNull(_rig);
            LateGameSetup.LongNight(_s);
            Add(StatId.ManaMax, 2000f);
            Add(StatId.GraveTier, 2);
            Add(StatId.ShovelOwned, 1); Add(StatId.AxeOwned, 1); Add(StatId.PickOwned, 1);
            Add(StatId.ToolTier, 1); Add(StatId.AxeTier, 1); Add(StatId.PickTier, 1);
            Add(StatId.RaiseDead, 1);
            Add(StatId.RaiseCap, 6);
            yield return Until(() => _rig.PoolShortfall == 0, 15f, "the ghost tool pool to warm");
            _night.BeginNight();
            yield return _night.UntilNightReady();
            float waveEnds = Time.time + 1.8f;
            yield return Until(() =>
            {
                bool all = Grave.All.Count > 0 && Time.time >= waveEnds;
                foreach (var g in Grave.All) all &= g != null && g.IsDiggable;
                return all;
            }, 12f, "the graves to summon in");
        }

        /// <summary>The nearest undug grave to the stair top, and a spot 5 m toward the portal's side to stand and watch from.</summary>
        Grave PickGrave(out Vector3 stand)
        {
            var top = GameObject.Find("StairTop").transform.position;
            Grave best = null;
            float bd = float.MaxValue;
            foreach (var g in Grave.All)
            {
                if (g == null || !g.IsDiggable || g.ClaimedBy != null) continue;
                float d = (g.transform.position - top).sqrMagnitude;
                if (d < bd) { bd = d; best = g; }
            }
            Assert.IsNotNull(best, "an undug grave");
            var p = best.transform.position;
            var toward = Portal.Active != null ? Portal.Active.transform.position - p : Vector3.forward;
            toward.y = 0f;
            stand = p + toward.normalized * 5f + Vector3.up * 0.1f;
            return best;
        }

        void Stand(Vector3 feet, Vector3 at)
        {
            var flat = at - feet; flat.y = 0f;
            _player.Teleport(feet, Quaternion.LookRotation(flat));
        }

        IEnumerator Charge(Spell spell, Vector3 centre)
        {
            _book.AimOverride = centre;
            yield return Until(() => _book.Cooldowns.Ready(spell, Time.time), 6f, "the cooldown");
            Assert.IsTrue(_book.BeginCharge(spell), "charge begins: " + _book.WhyNot);
        }

        [UnityTest]
        public IEnumerator CaptureChargeRing_TapAndFull()
        {
            yield return StartNight();
            var g = PickGrave(out var stand);
            _verbs.Select(Equip.Digger);
            Stand(stand, g.transform.position);
            yield return Charge(Spell.SpectralShovel, g.transform.position);
            yield return Look(g.transform.position, 0.1f);
            Shoot("ring_tap_1280x720", g.transform.position);
            yield return Until(() => _book.ChargeFraction >= 1f, 8f, "full charge");
            yield return Look(g.transform.position, 0.2f);
            Shoot("ring_full_1280x720", g.transform.position);
            _book.Cancel();
        }

        [UnityTest]
        public IEnumerator CaptureShovelMidWork()
        {
            yield return StartNight();
            var g = PickGrave(out var stand);
            _verbs.Select(Equip.Digger);
            Stand(stand, g.transform.position);
            yield return Charge(Spell.SpectralShovel, g.transform.position);
            yield return Look(g.transform.position, 0.1f);
            _book.Release();
            yield return MidWork(Spell.SpectralShovel, g.transform.position, "ghost_shovel_1280x720");
        }

        [UnityTest]
        public IEnumerator CaptureAxeMidWork()
        {
            yield return StartNight();
            Breakable tree = null;
            var top = GameObject.Find("StairTop").transform.position;
            float bd = float.MaxValue;
            foreach (var b in WorkRegistry.Breakables)
            {
                if (b == null || b.Kind != WorkKind.Wood || !b.isActiveAndEnabled) continue;
                float d = (b.transform.position - top).sqrMagnitude;
                if (d < bd) { bd = d; tree = b; }
            }
            Assert.IsNotNull(tree, "a yard tree");
            var at = tree.transform.position + Vector3.up * 1f;
            Stand(tree.transform.position + (top - tree.transform.position).normalized * 5f + Vector3.up * 0.1f, at);
            _verbs.Select(Equip.Axe);
            yield return Charge(Spell.SpectralAxe, tree.transform.position);
            yield return Look(at, 0.1f);
            _book.Release();
            yield return MidWork(Spell.SpectralAxe, at, "ghost_axe_1280x720");
        }

        [UnityTest]
        public IEnumerator CapturePickMidWork()
        {
            yield return StartNight();
            // The yard has no ore, so make a vein of our own on the lawn, dropping what a yard tree drops.
            LootDef[] drops = null;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.Drops != null && b.Drops.Count > 0) { drops = new LootDef[b.Drops.Count]; for (int i = 0; i < drops.Length; i++) drops[i] = b.Drops[i]; break; }
            Assert.IsNotNull(drops, "a scene breakable to borrow drops from");
            var top = GameObject.Find("StairTop").transform.position;
            var spot = top + new Vector3(4f, 0f, 8f);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Shot Vein";
            go.transform.localScale = new Vector3(1.4f, 1f, 1.2f);
            go.transform.position = spot + Vector3.up * 0.5f;
            var br = go.AddComponent<Breakable>();
            br.Configure("Iron Vein", WorkKind.Metal, 30f, drops);
            var at = spot + Vector3.up * 0.8f;
            Stand(spot + new Vector3(0f, 0.1f, -5f), at);
            _verbs.Select(Equip.Pick);
            yield return Charge(Spell.SpectralPick, spot);
            yield return Look(at, 0.1f);
            _book.Release();
            yield return MidWork(Spell.SpectralPick, at, "ghost_pick_1280x720");
            Object.Destroy(go);
        }

        IEnumerator MidWork(Spell spell, Vector3 at, string file)
        {
            float giveUp = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < giveUp)
            {
                bool busy = false;
                foreach (var t in _rig.Tools) busy |= t.IsBusy && t.Spell == spell;
                if (busy) break;
                _cam.transform.LookAt(at);
                yield return null;
            }
            // Let the swirl morph into the tool and the stroke begin.
            yield return Look(at, 1.0f);
            Shoot(file, at);
            yield return Look(at, 0.35f);
            Shoot(file.Replace("_1280", "_b_1280"), at);
        }

        [UnityTest]
        public IEnumerator CaptureRaiseWithClimbOut()
        {
            yield return StartNight();
            var g = PickGrave(out var stand);
            Stand(stand, g.transform.position);
            yield return Charge(Spell.RaiseDead, g.transform.position);
            yield return Look(g.transform.position, 0.1f);
            _book.Release();
            var at = g.transform.position + Vector3.up * 0.8f;
            yield return Look(at, 0.35f);
            Shoot("raise_climb_a_1280x720", at);
            yield return Look(at, 0.5f);
            Shoot("raise_climb_b_1280x720", at);
            yield return Look(at, 0.7f);
            Shoot("raise_climb_c_1280x720", at);
        }

        [UnityTest]
        public IEnumerator CaptureGraspWispsAndOrb()
        {
            yield return StartNight();
            var top = GameObject.Find("StairTop").transform.position;
            _player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
            _verbs.Select(Equip.Hands);
            // The input adapter's own idle Pull(false) would drop the pieces between frames: this test holds F itself.
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false;
            yield return null;
            LootDef bones = null;
#if UNITY_EDITOR
            bones = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
#endif
            Assert.IsNotNull(bones, "Loot_Bones");
            var pieces = new LootPickup[4];
            var tp = _player.transform;
            for (int i = 0; i < pieces.Length; i++)
            {
                var at = tp.position + tp.forward * (3.2f + i * 0.5f) + tp.right * ((i - 1.5f) * 0.8f);
                pieces[i] = LootPickup.Spawn(new LootItem(bones), at + Vector3.up * 0.5f, at);
            }
            yield return Until(() =>
            {
                foreach (var it in pieces) if (it != null && !it.IsCollectable && !it.IsOffered) return false;
                return true;
            }, 15f, "the bones to land");
            // Hold F, a frame at a time, and shoot while the strands reach out.
            var look = tp.position + tp.forward * 4f + Vector3.up * 0.8f;
            bool shot = false;
            float end = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < end && _verbs.Pulling.Count == 0) { _verbs.Pull(Time.deltaTime, true); _cam.transform.LookAt(look); yield return null; }
            for (int i = 0; i < 6 && Time.realtimeSinceStartup < end; i++)
            {
                _verbs.Pull(Time.deltaTime, true);
                _cam.transform.LookAt(look);
                yield return null;
                if (i == 3) { Shoot("grasp_wisps_1280x720", look); shot = true; }
            }
            Assert.IsTrue(shot);
            // Let go; wait for the pieces to arrive, then the stack swirls in the orb.
            var stack = _player.GetComponentInChildren<CarryStack>();
            Assert.IsNotNull(stack, "the player's carry stack");
            // Only Pull moves flying pieces, and letting go drops them: keep holding F until they have arrived.
            float arriveEnd = Time.realtimeSinceStartup + 8f;
            while (stack.Count < 2)
            {
                if (Time.realtimeSinceStartup > arriveEnd) Assert.Fail("timed out waiting for pieces to reach the stack");
                _verbs.Pull(Time.deltaTime, true);
                _cam.transform.LookAt(look);
                yield return null;
            }
            _verbs.Pull(Time.deltaTime, false);
            yield return Look(look, 0.6f); // the carried stack now swirls in the orb
            Shoot("carry_orb_1280x720", look);
        }

        [UnityTest]
        public IEnumerator CaptureFirstUsePrompt()
        {
            yield return StartNight();
            var top = GameObject.Find("StairTop").transform.position;
            var toPortal = Portal.Active.transform.position - top; toPortal.y = 0f;
            _player.Teleport(top + Vector3.up * 0.1f + toPortal.normalized * 2f, Quaternion.LookRotation(toPortal));
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var prompt = Object.FindFirstObjectByType<OvertimePrompt>();
            Assert.IsNotNull(prompt);
            yield return Until(() => hud.PromptLine(_s, NightPhase.Running) != null && prompt.IsShown, 6f, "the first-use prompt to show");
            Assert.IsNotNull(hud.FirstUsePromptKey(_s));
            var look = _player.transform.position + toPortal.normalized * 10f + Vector3.up * 1.2f;
            var doc = prompt.GetComponent<UIDocument>();
            var original = doc.panelSettings;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var settings = Object.Instantiate(original);
            settings.targetTexture = rt;
            settings.clearColor = true;
            settings.colorClearValue = Color.clear;
            doc.panelSettings = settings;
            for (int i = 0; i < 4; i++) { _cam.transform.LookAt(look); yield return null; }
            prompt.Tick(0.45f);
            yield return null;
            _cam.transform.LookAt(look);
            var back = ClockOffTests.RenderCamera(_cam, W, H);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var ui = new Texture2D(W, H, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            ui.Apply();
            RenderTexture.active = prev;
            var b = back.GetPixels32();
            var u = ui.GetPixels32();
            for (int i = 0; i < b.Length; i++)
            {
                float a = u[i].a / 255f;
                b[i] = new Color32((byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                    (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
            }
            back.SetPixels32(b);
            back.Apply();
            File.WriteAllBytes(Path.Combine(Folder(), "first_use_prompt_1280x720.png"), back.EncodeToPNG());
            doc.panelSettings = original;
            Object.Destroy(settings);
            Object.Destroy(ui);
            Object.Destroy(back);
            rt.Release();
            Object.Destroy(rt);
        }

        /// <summary>The mana bar and the minion type label: IMGUI, so a windowed editor only (skipped in batch).</summary>
        [UnityTest]
        public IEnumerator CaptureHud()
        {
            if (Application.isBatchMode) Assert.Ignore("the IMGUI HUD needs a windowed editor: run without -batchmode");
            Application.runInBackground = true;
#if UNITY_EDITOR
            System.Type.GetType("Unity.AI.MCP.Editor.UnityMCPBridge, Unity.AI.MCP.Editor")?.GetMethod("Stop")?.Invoke(null, null);
#endif
            yield return StartNight();
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false;
            var g = PickGrave(out var stand);
            Stand(stand, g.transform.position);
            Marketing.MarketingHudCapture.SetGameView(W, H);
            for (int i = 0; i < 20; i++) yield return null;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Folder(), "hud_mana_1280x720.png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
