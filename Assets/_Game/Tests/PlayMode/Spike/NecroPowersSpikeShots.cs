// SPIKE (necro powers, 2026-12-02): renders a few frames of the powers in play. Explicit; throwaway.
using System.Collections;
using System.IO;
using System.Text;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Spike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    [Explicit("spike capture: -testFilter NecroPowersSpikeShots")]
    public class NecroPowersSpikeShots
    {
        string _dir;
        readonly StringBuilder _log = new();
        Camera _cam;
        FirstPersonMotor _player;

        void Shot(string name)
        {
            var tex = ClockOffTests.RenderCamera(_cam, 1280, 720);
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            Note($"shot {name}");
        }

        void Note(string line)
        {
            var s = GameSession.Current;
            _log.AppendLine($"[t={Time.time:0.0} night {(s != null ? s.Clock.Remaining : 0):0.0}s left] mana {NecroPowers.Mana:0}/{NecroPowers.ManaMax:0} · {line}");
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        /// <summary>Stands back from <paramref name="at"/> on the portal side, looking at it.</summary>
        IEnumerator Look(Vector3 at, float back = 7f, float up = 0f)
        {
            var portal = Portal.Active != null ? Portal.Active.transform.position : Vector3.zero;
            var dir = portal - at; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.back;
            var feet = at + dir * back;
            feet.y = at.y + 0.1f;
            yield return OvertimeLookShotTests.View(_player, _cam, feet, at + Vector3.up * (0.6f + up), 0.3f);
        }

        IEnumerator Hold(Vector3 at, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                _cam.transform.LookAt(at + Vector3.up * 0.6f);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Capture()
        {
            _dir = System.Environment.GetEnvironmentVariable("SPIKE_SHOTS");
            if (string.IsNullOrEmpty(_dir)) _dir = Path.Combine(Application.dataPath, "..", "Review", "necro-spike");
            Directory.CreateDirectory(_dir);

            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var map = Object.FindFirstObjectByType<Gameplay.Districts.DistrictMap>();
            if (map != null) map.UnlockAll();
            LateGameSetup.LongNight(s);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return Wait(2f);
            var powers = Object.FindFirstObjectByType<NecroPowers>();
            Assert.IsNotNull(powers, "the spike bootstrapped itself into the scene");
            var input = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            _cam = verbs.GetComponentInChildren<Camera>();
            _player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Note($"night ready: {Grave.All.Count} graves, {WorkRegistry.Breakables.Count} breakables, nightly crew suppressed: {NecroPowers.SuppressNightlyCrew}");

            // 1. Raise three diggers from a cluster of graves near the portal.
            NecroPowers.TargetsPerCast = 3;
            NecroPowers.MinionSeconds = 12f;
            Grave first = null;
            float best = float.MaxValue;
            var portal = Portal.Active.transform.position;
            foreach (var g in Grave.All)
            {
                float d = Vector3.Distance(g.transform.position, portal);
                if (g.IsDiggable && d < best) { best = d; first = g; }
            }
            Assert.IsNotNull(first);
            var raiseAt = first.transform.position;
            yield return Look(raiseAt, 8f);
            Shot("01_before_raise");
            int gravesBefore = Grave.All.Count;
            powers.CastAt(raiseAt, true, MinionRole.Digger);
            Note($"raised: minions out {powers.MinionsOut}");
            yield return Hold(raiseAt, 0.35f);
            Shot("02_raising");
            yield return Hold(raiseAt, 2.5f);
            Shot("03_raised_diggers_working");
            Note($"graves {gravesBefore} -> {Grave.All.Count}");

            // 2. Animated tools on three graves elsewhere (the far side of the yard).
            Grave far = null;
            best = -1f;
            foreach (var g in Grave.All)
            {
                if (!g.IsDiggable || g.State != GraveState.Untouched) continue;
                float d = Vector3.Distance(g.transform.position, raiseAt);
                if (d > best && Vector3.Distance(g.transform.position, portal) < 25f) { best = d; far = g; }
            }
            Assert.IsNotNull(far);
            var toolAt = far.transform.position;
            yield return Look(toolAt, 6f);
            powers.CastAt(toolAt, false);
            Note($"tools sent: {MageTool.All.Count}");
            yield return Hold(toolAt, 0.25f);
            Shot("04_tools_flying");
            yield return Hold(toolAt, 1.5f);
            Shot("05_tools_digging");
            float worst = 1f;
            foreach (var t in MageTool.All) if (t != null && t.Target != null) worst = Mathf.Min(worst, t.Target.Progress);
            Note($"tool targets' least progress after ~1.7 s: {worst:0.00}");

            // 3. A tool on a tree (wood: the axe).
            Breakable tree = null;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.IsWorkable && !b.OnGrave && b.Kind == WorkKind.Wood) { tree = b; break; }
            if (tree != null)
            {
                NecroPowers.TargetsPerCast = 1;
                NecroPowers.Mana = NecroPowers.ManaMax;
                powers.CastAt(tree.transform.position, false);
                yield return Look(tree.transform.position, 5f, 0.8f);
                yield return Hold(tree.transform.position, 1.5f);
                Shot("06_axe_on_tree");
            }
            else Note("no workable tree found");

            // 4. Ore (the pick), if a quarry opened.
            Breakable ore = null;
            foreach (var b in WorkRegistry.Breakables)
                if (b != null && b.IsWorkable && !b.OnGrave && b.Kind == WorkKind.Metal) { ore = b; break; }
            if (ore != null)
            {
                NecroPowers.Mana = NecroPowers.ManaMax;
                powers.CastAt(ore.transform.position, false);
                yield return Look(ore.transform.position, 5f, 0.5f);
                yield return Hold(ore.transform.position, 1.5f);
                Shot("07_pick_on_ore");
            }
            else Note("no ore found");

            // 5. Back at the diggers: wait until their time is up and watch them sink.
            yield return Look(raiseAt, 8f);
            yield return Hold(raiseAt, 3f);
            Shot("08_diggers_later");
            float until = Time.time + 12f;
            while (Time.time < until && powers.MinionsOut > 0) { _cam.transform.LookAt(raiseAt); yield return null; }
            Note($"after the lifetime: minions out {powers.MinionsOut}");
            yield return Hold(raiseAt, 0.3f);
            Shot("09_after_lifetime");

            // 6. Mana gone: one more cast is refused.
            NecroPowers.Mana = 5f;
            int toolsBefore = MageTool.All.Count;
            powers.CastAt(raiseAt, false);
            Note($"cast with 5 mana: tools {toolsBefore} -> {MageTool.All.Count}");

            File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString());
            if (input != null) input.enabled = true;
        }
    }
}
