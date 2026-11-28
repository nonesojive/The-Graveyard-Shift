using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests.Marketing
{
    /// <summary>
    /// Re-shoots of the round-1 weak stills (plan Task 3): a district with its crew at work (b), the workshop close on
    /// Gary (b), first person carrying a full stack (b). Same folders as MarketingStillsCapture. Explicit:
    /// <c>-testFilter MarketingStillsFixCapture</c>.
    /// </summary>
    public class MarketingStillsFixCapture
    {
        const int W = 3840, H = 2160;

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Fix_Demo() => Run(EditionKind.Demo, "demo");

        [UnityTest, Explicit("Marketing capture")]
        public IEnumerator Fix_Full() => Run(EditionKind.Full, "full");

        static IEnumerator Run(EditionKind edition, string label)
        {
            var ctx = new MarketingStates.Ctx();
            yield return MarketingStates.Load(edition, true, ctx, settleFrames: 450);
            var dir = Path.Combine(MarketingShot.Root, "captures", "stills", label);
            MarketingStates.HidePlayerModel(ctx, true);
            var mid = Vector3.Lerp(ctx.StairTop, ctx.Portal, 0.5f);

            // A district with its crew: the minion furthest from the yard's long axis, framed with its neighbours.
            var minions = Object.FindObjectsByType<MinionBrain>(FindObjectsSortMode.None).Where(m => m != null && m.isActiveAndEnabled).ToList();
            float Lateral(Vector3 p) => Mathf.Abs(Vector3.Dot(p - mid, ctx.Right));
            var far = minions.OrderByDescending(m => Lateral(m.transform.position)).Take(1).FirstOrDefault();
            if (far != null)
            {
                var c = far.transform.position;
                var crew = minions.Where(m => Vector3.Distance(m.transform.position, c) < 9f).Select(m => m.transform.position).ToList();
                var centre = crew.Aggregate(Vector3.zero, (a, b) => a + b) / crew.Count;
                var away = (centre - mid); away.y = 0; away.Normalize();
                var side = Vector3.Cross(Vector3.up, away);
                MarketingShot.Still(Path.Combine(dir, "07b_district_crew.png"), W, H,
                    new CamKey(0, centre - away * 7.5f + side * 3f + Vector3.up * 4.2f, centre + Vector3.up * 0.6f, 50), ctx.PlayerCam);
                Debug.Log($"[Marketing] district crew {crew.Count} at lateral {Lateral(c):0.0} m");
            }

            // The workshop, close on Gary behind his counter.
            var gary = GameObject.Find("Necromancer");
            if (gary != null)
            {
                var g = gary.transform.position;
                var face = gary.transform.forward; face.y = 0; face.Normalize();
                ctx.Player.Teleport(g + face * 4f + Vector3.up * 0.1f, Quaternion.LookRotation(-face));
                for (int i = 0; i < 10; i++) yield return null;
                var side = Vector3.Cross(Vector3.up, face);
                MarketingShot.Still(Path.Combine(dir, "10b_workshop_gary.png"), W, H,
                    new CamKey(0, g + face * 3.4f + side * 1.1f + Vector3.up * 1.55f, g + Vector3.up * 1.35f, 42), ctx.PlayerCam);
            }

            // First person with a full stack, walking toward the portal.
            MarketingStates.HidePlayerModel(ctx, false);
            var adapter = Object.FindFirstObjectByType<PlayerInputAdapter>();
            if (adapter != null) adapter.enabled = false;
            var verbs = Object.FindFirstObjectByType<PlayerVerbs>();
            verbs.Select(Equip.Hands);
            var stack = verbs.GetComponent<CarryStack>();
            float len = Vector3.Distance(ctx.StairTop, ctx.Portal);
            yield return MarketingStillsCapture.AimAt(ctx, ctx.StairTop + ctx.Fwd * (len * 0.5f), ctx.Portal + Vector3.up * 0.6f);
            foreach (var p in LootPickup.Loose.Where(l => l != null).OrderBy(l => Vector3.Distance(l.transform.position, ctx.Player.transform.position)).ToList())
            {
                if (stack.Count >= 6) break;
                if (stack.CanFit(p)) stack.TryAdd(p);
                yield return null;
            }
            for (int i = 0; i < 45; i++) yield return null; // the pieces fly in and the sway settles
            MarketingShot.StillFrom(ctx.PlayerCam, Path.Combine(dir, "12b_fp_carry.png"), W, H);
            Debug.Log($"[Marketing] carry {label}: {stack.Count} items");
            if (adapter != null) adapter.enabled = true;
            Assert.IsTrue(stack.Count > 0, "nothing carried");
        }
    }
}
