using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// The trailers' wide/cinematic shots, HUD off (plan Task 5; ids match Marketing/trailers/*/edl.json). Each test loads
    /// one game state and renders its shots at 1920x1080 / 30 fps into Marketing/captures/raw/&lt;id&gt;/ with about
    /// 0.5 s of handle at each end. Shared shots are filmed in the demo state (the demo cut may show nothing more);
    /// full-only shots (W_busy_full, W_smelter) in the full state. Explicit:
    /// <c>-testFilter MarketingTrailerCapture</c> (or one test, e.g. <c>MarketingTrailerCapture.Night1_Dusk</c>).
    /// </summary>
    public class MarketingTrailerCapture
    {
        const int W = 1920, H = 1080;
        static string Raw(string id) => Path.Combine(MarketingShot.Root, "captures", "raw", id);

        sealed class Rig
        {
            public MarketingStates.Ctx C;
            public float Len;
            public Vector3 P(float fwd, float right, float h) => C.StairTop + C.Fwd * fwd + C.Right * right + Vector3.up * h;
            public IEnumerator Keys(string id, float seconds, params CamKey[] keys) =>
                MarketingShot.Render(Raw(id), W, H, seconds, keys, C.PlayerCam);
            public IEnumerator Slow(string id, float seconds, float simScale, params CamKey[] keys) =>
                MarketingShot.Render(Raw(id), W, H, seconds, keys, C.PlayerCam, 30f, simScale);
            public IEnumerator Follow(string id, float seconds, Func<float, CamKey> pose) =>
                MarketingShot.Render(Raw(id), W, H, seconds, pose, C.PlayerCam);
        }

        static IEnumerator Setup(Rig r, EditionKind edition, bool buy, int settle, Action<GameSession> extra = null)
        {
            r.C = new MarketingStates.Ctx();
            yield return MarketingStates.Load(edition, buy, r.C, settle, extra);
            MarketingStates.HidePlayerModel(r.C, true);
            r.Len = Flat(r.C.Portal - r.C.StairTop).magnitude;
        }

        // ── Night 1 at nightfall: the graves summon in ──────────────────────────────────────
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Night1_Dusk()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, false, 0);
            yield return r.Slow("W_yard_dusk", 6f, 0.35f,
                new CamKey(0, r.P(-4, -8, 11), r.P(r.Len * 0.55f, 0, 0), 55),
                new CamKey(6, r.P(-1, -4, 9), r.P(r.Len * 0.6f, 1, 0), 52));
        }

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Night1_Mound()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, false, 0);
            yield return UntilGraves();
            var g = NearestGrave(r.P(6, 0, 0));
            var gp = g.transform.position;
            yield return r.Slow("W_mound_twitch", 5f, 0.3f,
                new CamKey(0, gp - r.C.Fwd * 2.6f + r.C.Right * 1.2f + Vector3.up * 0.6f, gp + Vector3.up * 0.3f, 40),
                new CamKey(5, gp - r.C.Fwd * 2.0f + r.C.Right * 0.7f + Vector3.up * 0.5f, gp + Vector3.up * 0.4f, 38));
        }

        // ── Night 1, settled, one intern bought: the quiet yard ──────────────────────────────
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Night1_Quiet()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, false, 300, s => MarketingStates.BuyOne(s, "Intern"));
            var intern = Minions().FirstOrDefault();
            Vector3 Lone() => intern != null ? intern.transform.position : r.P(r.Len * 0.3f, 0, 0);
            var lone0 = Lone();
            // One small worker in a big, quiet yard: framed from behind-left, the intern a third of the way in.
            yield return r.Follow("W_lonely_grave", 5f, t =>
            {
                var at = Vector3.Lerp(lone0, Lone(), 0.5f);
                return new CamKey(t, at - r.C.Fwd * 6.5f - r.C.Right * (3.5f - 0.15f * t) + Vector3.up * 2.2f, at + r.C.Fwd * 2f + Vector3.up * 0.6f, 40);
            });

            // A headstone close, from the portal side (headstones face the portal), above the grave's cross.
            var hs = NearestGrave(r.P(r.Len * 0.35f, -3, 0)).transform.position;
            yield return r.Keys("W_fog_headstone", 6f,
                new CamKey(0, hs + r.C.Fwd * 2.6f + r.C.Right * 1.6f + Vector3.up * 1.15f, hs + Vector3.up * 0.5f, 36),
                new CamKey(6, hs + r.C.Fwd * 2.3f + r.C.Right * 0.4f + Vector3.up * 1.0f, hs + Vector3.up * 0.55f, 34));
            yield return r.Keys("W_moon_sky", 5f,
                new CamKey(0, r.P(1, 0, 1.7f), r.P(r.Len * 0.6f, 0, 1.5f), 55),
                new CamKey(5, r.P(1, 0, 1.7f), r.P(r.Len * 0.8f, -r.Len * 0.35f, r.Len * 0.5f), 55));
            yield return r.Keys("W_portal_fog", 5f,
                new CamKey(0, r.P(r.Len * 0.15f, 1.5f, 1.6f), r.P(r.Len + 1, 0, 3.5f), 18),
                new CamKey(5, r.P(r.Len * 0.17f, 1.2f, 1.6f), r.P(r.Len + 1, 0, 3.6f), 15));
        }

        // ── The demo at its cap, at nightfall: the summon wave ──────────────────────────────
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Demo_Rise()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, true, 0);
            yield return r.Slow("W_rise", 5f, 0.33f,
                new CamKey(0, r.P(r.Len * 0.22f, -9, 1.0f), r.P(r.Len * 0.55f, 3, 1.4f), 48),
                new CamKey(5, r.P(r.Len * 0.30f, -8, 1.2f), r.P(r.Len * 0.6f, 3, 1.6f), 46));
        }

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Demo_RiseClose()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, true, 0);
            yield return UntilGraves();
            var gp = NearestGrave(r.P(r.Len * 0.4f, 0, 0)).transform.position;
            yield return r.Slow("W_rise_close", 5f, 0.3f,
                new CamKey(0, gp - r.C.Fwd * 3.0f - r.C.Right * 1.4f + Vector3.up * 0.5f, gp + Vector3.up * 0.8f, 42),
                new CamKey(5, gp - r.C.Fwd * 2.4f - r.C.Right * 0.8f + Vector3.up * 0.4f, gp + Vector3.up * 1.2f, 40));
        }

        // ── The demo at its cap, the night under way ───────────────────────────────────────
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Demo_Work()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, true, 450);
            yield return WorkShots(r, "");

            // Workshop and the mailman last: the player goes downstairs, then the night ends.
            var gary = GameObject.Find("Necromancer");
            if (gary != null)
            {
                var g = gary.transform.position;
                var face = gary.transform.forward; face.y = 0; face.Normalize();
                var side = Vector3.Cross(Vector3.up, face);
                r.C.Player.Teleport(g + face * 4.5f + Vector3.up * 0.1f, Quaternion.LookRotation(-face));
                // Round 4: his idle routine walked him off to another stop mid-shot (his back to the lens); hold him at the counter.
                var idle = gary.GetComponentInChildren<WorkshopIdle>();
                if (idle != null) idle.enabled = false;
                for (int i = 0; i < 10; i++) yield return null;
                // High and from the side, so the counter's bottles and candles don't cover his face.
                yield return r.Keys("W_workshop_gary", 5f,
                    new CamKey(0, g + face * 3.4f + side * 2.6f + Vector3.up * 2.8f, g + Vector3.up * 1.6f, 38),
                    new CamKey(5, g + face * 2.8f + side * 1.9f + Vector3.up * 2.6f, g + Vector3.up * 1.7f, 36));
                r.C.Night.EndNight();
                for (int i = 0; i < 45; i++) yield return null;
                var spot = GameObject.Find("MailmanSpot");
                if (spot != null)
                {
                    var m = spot.transform.position;
                    // The first pass looked at his back along +forward: the camera goes on the other side.
                    var mf = -spot.transform.forward; mf.y = 0; mf.Normalize();
                    yield return r.Keys("BUTTON_mailman", 4f,
                        new CamKey(0, m + mf * 3.2f + Vector3.up * 1.5f, m + Vector3.up * 1.1f, 40),
                        new CamKey(4, m + mf * 2.6f + Vector3.Cross(Vector3.up, mf) * 0.5f + Vector3.up * 1.4f, m + Vector3.up * 1.2f, 38));
                }
            }
        }

        // ── The full late game: only what the demo can't show ───────────────────────────────
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Full_Work()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Full, true, 450);
            yield return r.Keys("W_busy_full", 6f,
                new CamKey(0, r.P(r.Len * 0.10f, -8, 8), r.P(r.Len * 0.7f, 1, 0), 52),
                new CamKey(6, r.P(r.Len * 0.18f, -5, 7), r.P(r.Len * 0.72f, 1.5f, 0), 50));
            var smelter = Object.FindObjectsByType<Smelter>(FindObjectsSortMode.None).FirstOrDefault(s => s.Built);
            if (smelter != null)
            {
                var sp = smelter.transform.position;
                var to = Flat(r.C.StairTop - sp).normalized;
                var side = Vector3.Cross(Vector3.up, to);
                yield return r.Keys("W_smelter", 4f,
                    new CamKey(0, sp + to * 6.5f + side * 3f + Vector3.up * 1.8f, sp + Vector3.up * 1.2f, 42),
                    new CamKey(4, sp + to * 5.5f - side * 1f + Vector3.up * 1.5f, sp + Vector3.up * 1.2f, 40));
            }
        }

        static IEnumerator WorkShots(Rig r, string suffix)
        {
            yield return r.Keys("W_stairtop_push" + suffix, 5f,
                new CamKey(0, r.P(-1, 0, 1.8f), r.P(r.Len + 1, 0, 3), 55),
                new CamKey(5, r.P(r.Len * 0.42f, 0, 2.6f), r.P(r.Len + 1, 0, 3.2f), 52));

            var digger = Minions().Where(m => m.Role == MinionRole.Digger || m.Role == MinionRole.Intern)
                                  .OrderBy(m => Vector3.Distance(m.transform.position, r.P(r.Len * 0.45f, 0, 0))).FirstOrDefault();
            if (digger != null) yield return r.Follow("W_minions_dig" + suffix, 4f, SideFollow(r, digger.transform, 3.4f, 1.3f, 44));

            var hauler = Carrying(MinionRole.Hauler) ?? Minions().FirstOrDefault(m => m.Role == MinionRole.Hauler);
            if (hauler != null)
                yield return FollowClear(r, "W_zombies_haul" + suffix, 5f,
                    new[] { hauler }.Concat(Minions().Where(m => m.Role == MinionRole.Hauler && m != hauler)
                        .OrderByDescending(m => { var s = m.GetComponentInChildren<CarryStack>(); return s != null && s.Count > 0 ? 1 : 0; })),
                    t => SideFollow(r, t, 3.2f, 1.5f, 46));

            var cheerful = Carrying(MinionRole.Intern) ?? Minions().FirstOrDefault(m => m.Role == MinionRole.Intern);
            // Its own id: Demo_Reshoot's off-avenue take is the one the trailers use (W_skeleton_cheerful).
            if (cheerful != null) yield return r.Follow("W_skeleton_work" + suffix, 6f, FrontFollow(r, cheerful.transform, 2.6f, 1.0f, 44));

            var zombie = Carrying(MinionRole.Hauler, skip: hauler) ?? hauler;
            if (zombie != null)
                yield return FollowClear(r, "BUTTON_topple" + suffix, 4f,
                    new[] { zombie }.Concat(Minions().Where(m => m.Role == MinionRole.Hauler && m != zombie)),
                    t => FrontFollow(r, t, 3.2f, 1.5f, 42)); // round 4: stacks got taller; 2.2 m put the lens in its face

            var logger = Minions().FirstOrDefault(m => m.Role == MinionRole.Logger);
            if (logger != null) yield return r.Follow("W_logger" + suffix, 4f, SideFollow(r, logger.transform, 3.6f, 1.6f, 44));

            // A district at work (round 3: picking one minion gave an empty forest): the view centred outside the yard that
            // frames the most minions, a slow rise and drift.
            var mid = r.P(r.Len * 0.5f, 0, 0);
            var probe = MarketingShot.MakeCamera(r.C.PlayerCam);
            (Vector3 pos, Vector3 at, int count) dv;
            try { dv = BestView(r, probe, 50f, 30f, (c, dir) => (c - dir * 10f + Vector3.up * 4.5f, c + Vector3.up * 0.4f), p => Flat(p - mid).magnitude > 16f); }
            finally { Object.Destroy(probe.gameObject); }
            Debug.Log($"[MarketingTrailerCapture] W_district_open{suffix}: {dv.count} minions in view");
            var dfwd = Flat(dv.at - dv.pos).normalized;
            yield return r.Keys("W_district_open" + suffix, 5f,
                new CamKey(0, dv.pos, dv.at, 50),
                new CamKey(5, dv.pos + dfwd * 1.5f + Vector3.Cross(Vector3.up, dfwd) * 2f + Vector3.up * 1.5f, dv.at, 50));

            yield return r.Keys("W_portal_flood" + suffix, 4f,
                new CamKey(0, r.P(r.Len - 14, 0.6f, 0.8f), r.P(r.Len + 1, 0, 1.8f), 28),
                new CamKey(4, r.P(r.Len - 13, 0.3f, 0.8f), r.P(r.Len + 1, 0, 1.9f), 24));
            yield return r.Keys("W_busy_top" + suffix, 5f,
                new CamKey(0, r.P(r.Len * 0.45f, -1, 24), r.P(r.Len * 0.55f, 0, 0), 55),
                new CamKey(5, r.P(r.Len * 0.5f, 1, 20), r.P(r.Len * 0.6f, 0.5f, 0), 55));
            yield return r.Keys("W_busy_yard" + suffix, 6f,
                new CamKey(0, r.P(r.Len * 0.10f, -8, 8), r.P(r.Len * 0.7f, 1, 0), 52),
                new CamKey(6, r.P(r.Len * 0.18f, -5, 7), r.P(r.Len * 0.72f, 1.5f, 0), 50));
            yield return r.Keys("W_yard_dusk_busy" + suffix, 6f,
                new CamKey(0, r.P(r.Len * 0.3f, -3, 5), r.P(r.Len * 0.7f, 0, 1), 50),
                new CamKey(6, r.P(-2, -6, 10), r.P(r.Len * 0.7f, 0, 1), 55));
        }

        // ── Reshoots (round 1 review): a district with a crew in it; a skeleton clear of the lantern posts ──
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Demo_Reshoot()
        {
            var r = new Rig();
            yield return Setup(r, EditionKind.Demo, true, 450);
            var mid = r.P(r.Len * 0.5f, 0, 0);

            // The busiest spot outside the yard: the minion with the most minions and graves within 8 m, at least 18 m out.
            var all = Minions().ToList();
            var graves = Grave.All.Where(g => g != null).Select(g => g.transform.position).ToList();
            MinionBrain hub = null; int best = -1;
            foreach (var m in all)
            {
                var p = m.transform.position;
                if (Flat(p - mid).magnitude < 18f) continue;
                int score = all.Count(o => Vector3.Distance(o.transform.position, p) < 8f) * 2 + graves.Count(g => Vector3.Distance(g, p) < 8f);
                if (score > best) { best = score; hub = m; }
            }
            if (hub != null)
            {
                var c = hub.transform.position;
                var away = Flat(c - mid).normalized;
                var side = Vector3.Cross(Vector3.up, away);
                Debug.Log($"[MarketingTrailerCapture] W_district_open at {c} score {best}");
                // High the whole way (round 1 opened low on a mausoleum wall): a slow drift across, looking down on the crew.
                // Its own id (W_district_hub): Demo_Work's W_district_open is the take the trailers use.
                yield return r.Keys("W_district_hub", 5f,
                    new CamKey(0, c - away * 9f + side * 4f + Vector3.up * 7.5f, c + Vector3.up * 0.5f, 50),
                    new CamKey(5, c - away * 8f - side * 2f + Vector3.up * 6.5f, c + away * 1f + Vector3.up * 0.5f, 50));
            }

            // A carrying intern well off the avenue (the lantern posts stand on the centre line), led closely from the front.
            var cheerful = Minions().Where(m => m.Role == MinionRole.Intern)
                .OrderByDescending(m => { var s = m.GetComponentInChildren<CarryStack>(); return (s != null && s.Count > 0 ? 100f : 0f) + Mathf.Abs(Vector3.Dot(m.transform.position - mid, r.C.Right)); })
                .ToList();
            yield return FollowClear(r, "W_skeleton_cheerful", 6f, cheerful, t => FrontFollow(r, t, 2.1f, 0.95f, 46));
        }

        // ── Owner's notes (2026-11-23): "Apply tonight" with more of the crew at work; Night 9 / Night 40 as the late game,
        // districts open and the crew moving. Filmed early in the night, while every grave and node still has work, from the
        // view that frames the most working minions.
        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Demo_Busy() => Busy(EditionKind.Demo, "W_busy_top", "W_busy_yard");

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Full_Busy() => Busy(EditionKind.Full, "W_busy_top_full", "W_busy_full");

        static IEnumerator Busy(EditionKind edition, string topId, string yardId)
        {
            var r = new Rig();
            yield return Setup(r, edition, true, 240);
            var probe = MarketingShot.MakeCamera(r.C.PlayerCam);
            try
            {
                // The late game from above: high, wide, the yard and its open districts, the crew fanning out.
                var top = BestView(r, probe, 55f, 75f, (c, dir) => (c - dir * 22f + Vector3.up * 18f, c + dir * 6f));
                Debug.Log($"[MarketingTrailerCapture] {topId}: {top.count} minions in view");
                yield return r.Keys(topId, 5f,
                    new CamKey(0, top.pos, top.at, 55),
                    new CamKey(5, top.pos + (top.at - top.pos).normalized * 3f + r.C.Right * 2f, top.at + r.C.Right * 1.5f, 53));

                for (int i = 0; i < 90; i++) yield return null;
                // "Apply tonight": closer, the crew digging and hauling, a slow push.
                var yard = BestView(r, probe, 50f, 26f, (c, dir) => (c - dir * 11f + Vector3.up * 6.5f, c + Vector3.up * 0.3f));
                Debug.Log($"[MarketingTrailerCapture] {yardId}: {yard.count} minions in view");
                var push = (yard.at - yard.pos).normalized;
                yield return r.Keys(yardId, 6f,
                    new CamKey(0, yard.pos, yard.at, 50),
                    new CamKey(6, yard.pos + push * 2.2f + Vector3.down * 0.6f, yard.at, 48));
            }
            finally { Object.Destroy(probe.gameObject); }
        }

        /// <summary>
        /// Tries a camera around every working minion from eight directions (<paramref name="place"/> gives the position and
        /// look-at for a centre and a flat direction) and keeps the one with the most minions on screen, inside a margin and
        /// within <paramref name="range"/> metres. Ties go to the view nearer the portal's side of the yard.
        /// </summary>
        static (Vector3 pos, Vector3 at, int count) BestView(Rig r, Camera probe, float fov, float range,
                                                             Func<Vector3, Vector3, (Vector3 pos, Vector3 at)> place,
                                                             Func<Vector3, bool> centre = null)
        {
            var all = Minions().Select(m => m.transform.position).ToList();
            var best = (pos: r.P(r.Len * 0.1f, -8, 8), at: r.P(r.Len * 0.7f, 1, 0), count: -1);
            float bestTie = float.MaxValue;
            probe.fieldOfView = fov;
            foreach (var c in all.Where(p => centre == null || centre(p)))
                for (int k = 0; k < 8; k++)
                {
                    var dir = Quaternion.Euler(0f, k * 45f, 0f) * r.C.Fwd;
                    var (pos, at) = place(c, dir);
                    if (Physics.CheckSphere(pos, 0.8f) || Physics.Raycast(pos, Vector3.up, 30f)) continue; // inside or under something
                    probe.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(at - pos));
                    int n = 0;
                    foreach (var m in all)
                    {
                        var v = probe.WorldToViewportPoint(m + Vector3.up * 0.6f);
                        if (v.z > 0f && v.z < range && v.x > 0.08f && v.x < 0.92f && v.y > 0.1f && v.y < 0.9f && Seen(pos, m + Vector3.up * 0.6f)) n++;
                    }
                    float tie = Vector3.Distance(c, r.C.Portal);
                    if (n > best.count || (n == best.count && tie < bestTie)) { best = (pos, at, n); bestTie = tie; }
                }
            return best;
        }

        /// <summary>Follows each candidate in turn until a take keeps the subject in clear view (at most 8 % of frames
        /// blocked); the crypt and lantern posts hid the subject in round 3. The last take stays if none is clear.</summary>
        static IEnumerator FollowClear(Rig r, string id, float seconds, IEnumerable<MinionBrain> candidates,
                                       Func<Transform, Func<float, CamKey>> make, int tries = 5)
        {
            foreach (var m in candidates.Where(c => c != null).Take(tries))
            {
                var pose = make(m.transform);
                int bad = 0, n = 0;
                yield return r.Follow(id, seconds, t =>
                {
                    var k = pose(t);
                    n++;
                    // both ways (a ray from inside a wall never hits that wall) and never inside geometry
                    // three points across the subject (a trunk beside the centre ray still hid half of it, round 4)
                    var at = m.transform.position + Vector3.up * 0.8f;
                    var across = Vector3.Cross(Vector3.up, (at - k.pos).normalized) * 0.45f;
                    bool hidden = Physics.CheckSphere(k.pos, 0.3f, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var p in new[] { at, at + across, at - across })
                        hidden |= !Seen(k.pos, p) || !Seen(p, k.pos);
                    if (hidden) bad++;
                    return k;
                });
                Debug.Log($"[MarketingTrailerCapture] {id} following {m.name}: {bad}/{n} frames blocked");
                if (bad <= n * 0.08f) yield break;
            }
        }

        /// <summary>Nothing solid between the camera and a point (stopping short of the minion's own body).</summary>
        static bool Seen(Vector3 from, Vector3 to)
        {
            var d = to - from;
            return !Physics.Raycast(from, d.normalized, Mathf.Max(0f, d.magnitude - 0.7f), ~0, QueryTriggerInteraction.Ignore);
        }

        static IEnumerable<MinionBrain> Minions() =>
            Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Where(m => m != null && m.isActiveAndEnabled && !m.IsOffDuty);

        static MinionBrain Carrying(MinionRole role, MinionBrain skip = null) =>
            Minions().Where(m => m.Role == role && m != skip)
                     .FirstOrDefault(m => { var s = m.GetComponentInChildren<CarryStack>(); return s != null && s.Count > 0; });

        static IEnumerator UntilGraves()
        {
            for (int i = 0; i < 120 && !Grave.All.Any(g => g != null); i++) yield return null;
        }

        static Grave NearestGrave(Vector3 near) =>
            Grave.All.Where(g => g != null).OrderBy(g => Vector3.Distance(g.transform.position, near)).First();

        /// <summary>Tracks beside a walking minion (smoothed), looking at it.</summary>
        static Func<float, CamKey> SideFollow(Rig r, Transform target, float dist, float height, float fov)
        {
            Vector3 sm = target.position;
            Vector3 side = r.C.Right;
            return t =>
            {
                sm = Vector3.Lerp(sm, target.position, 0.12f);
                var pos = sm - side * dist - r.C.Fwd * 1.2f + Vector3.up * height;
                return new CamKey(t, pos, sm + Vector3.up * 0.7f, fov);
            };
        }

        /// <summary>Leads a walking minion from the front, looking back at it.</summary>
        static Func<float, CamKey> FrontFollow(Rig r, Transform target, float dist, float height, float fov)
        {
            Vector3 sm = target.position;
            return t =>
            {
                sm = Vector3.Lerp(sm, target.position, 0.12f);
                var head = Flat(target.forward).sqrMagnitude > 0.01f ? Flat(target.forward).normalized : r.C.Fwd;
                var pos = sm + head * dist + Vector3.Cross(Vector3.up, head) * 0.8f + Vector3.up * height;
                return new CamKey(t, pos, sm + Vector3.up * 0.8f, fov);
            };
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    }
}
