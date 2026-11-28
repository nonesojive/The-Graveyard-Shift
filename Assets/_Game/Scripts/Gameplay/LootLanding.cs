using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Where loot lands (post-playtest fix, 2026-11-21: a bone lay through a cross at a pit edge, since no landing spot
    /// ever looked at other loot). When dropped, tossed, popped or broken-out loot is about to land within
    /// <see cref="Clearance"/> of other loose loot (resting, or already in the air to a spot), the landing is nudged
    /// out along a fixed golden-angle spiral to the first spot that is clear of it, and is still fair ground: not over
    /// a grave's pit, not on the portal's base, not on the smelter's hearth, not inside a collider, and no further off
    /// the NavMesh than the spot it was thrown at (so minions can still fetch it). If none is, it lands where thrown.
    /// Landings on the portal's base or the hearth are never moved (they are meant to be there). Deterministic: no
    /// RNG, the spiral depends only on the step.
    /// </summary>
    public static class LootLanding
    {
        /// <summary>The clear ground each landing keeps from other loose loot.</summary>
        public const float Clearance = 0.3f;
        /// <summary>Spiral steps tried (step k sits 0.315 x sqrt(k) m out: step 24 is about 1.54 m).</summary>
        public const int Steps = 24;
        const float GoldenAngle = 2.39996323f;
        const float PitMargin = 0.15f;
        static readonly Collider[] s_hits = new Collider[16];

        /// <summary>Spiral step k (1-based) as a flat offset: radius grows with sqrt(k), so the spots are about evenly spread.</summary>
        public static Vector3 Offset(int k)
        {
            float r = Clearance * 1.05f * Mathf.Sqrt(k);
            float a = k * GoldenAngle;
            return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

        /// <summary>The landing for <paramref name="self"/> aimed at <paramref name="to"/>.</summary>
        public static Vector3 Nudge(Vector3 to, LootPickup self)
        {
            if (Claimed(to)) return to;
            if (Clear(to, self)) return to;
            float navFrom = NavDistance(to);
            for (int k = 1; k <= Steps; k++)
            {
                var c = to + Offset(k);
                if (!Clear(c, self) || Claimed(c) || OverPit(c) || Solid(c)) continue;
                if (navFrom < float.PositiveInfinity && NavDistance(c) > Mathf.Max(0.1f, navFrom)) continue;
                return c;
            }
            return to;
        }

        /// <summary>Spiral steps a kept item may move to get off a new grave (step 120 is about 3.6 m out: a whole footprint).</summary>
        public const int ResettleSteps = 120;

        /// <summary>
        /// Where loot the Night Watchman's Ledger kept goes when the next night is generated (overtime redesign,
        /// 2026-11-21): where it lay, unless a new grave's footprint (<see cref="Grave.FootprintContains"/>, which works
        /// while graves are still summoning in), a node's trunk or rock, or other loose loot now covers that spot. Then
        /// it moves out along the same spiral as <see cref="Nudge"/> to the first clear, fair spot (not on a footprint,
        /// node, the portal's base or a hearth, inside a collider, or further off the NavMesh than where it lay). If
        /// none is, it stays where it was.
        /// </summary>
        public static Vector3 Resettle(Vector3 at, LootPickup self, IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes)
        {
            s_inResettle = true;
            try
            {
                var r = ResettleCore(at, self, graves, nodes);
                if (s_batch) MovedInBatch(self, r);
                return r;
            }
            finally { s_inResettle = false; }
        }

        static Vector3 ResettleCore(Vector3 at, LootPickup self, IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes)
        {
            // Solid too (fix round 1): a smelter built by day stands where kept loot lay on its pad.
            if (!Covered(at, graves, nodes) && Clear(at, self) && !Solid(at, graves, nodes)) return at;
            float navFrom = NavDistance(at);
            for (int k = 1; k <= ResettleSteps; k++)
            {
                var c = at + Offset(k);
                if (Covered(c, graves, nodes) || !Clear(c, self) || Claimed(c) || OverPit(c) || Solid(c, graves, nodes)) continue;
                if (navFrom < float.PositiveInfinity && NavDistance(c) > Mathf.Max(0.1f, navFrom)) continue;
                return c;
            }
            return at;
        }

        // ---- The nightfall batch (Task 4, the 60 fps floor) ----
        // Restoring the Ledger's kept loot resettles every item against every grave, node and other loose item: with
        // ~250 items and ~180 graves and nodes that was ~50 ms of transform reads in one frame (editor profile). Between
        // BeginBatch and EndBatch the same tests read cached copies of the same values (grave poses, node positions,
        // loose positions and landing points), so every answer is bit-for-bit what the uncached code gives; a resettled
        // item's cached position follows it (RestoreKept moves it to the returned spot, flat).
        static bool s_batch;
        static IReadOnlyList<Grave> s_batchGraves;
        static IReadOnlyList<Breakable> s_batchNodes;
        static readonly List<Vector3> s_gravePos = new(), s_graveCentre = new();
        static readonly List<Quaternion> s_graveInv = new();
        static readonly List<Vector2> s_graveHalf = new(); // footprint hx, hz without the margin
        static readonly List<bool> s_graveAlive = new();
        static readonly List<Vector3> s_nodePos = new();
        static readonly List<float> s_nodeR = new();
        static readonly List<Vector3> s_loosePos = new(), s_flyingTo = new();
        static readonly Dictionary<LootPickup, int> s_looseIndex = new();
        static readonly List<LootPickup> s_looseRefs = new();
        static readonly List<LootPickup> s_flyingRefs = new();
        static bool s_inResettle; // the cache answers only Resettle's own checks, never another landing's Nudge

        /// <summary>
        /// Caches the graves, nodes and loose loot for a run of <see cref="Resettle"/> calls (nightfall). <paramref name="alsoLoose"/>:
        /// items that count as loose for the resettle but are not in <see cref="LootPickup.Loose"/> yet (the staged
        /// nightfall resettles the kept loot while it is still hidden, then puts it all back at once).
        /// </summary>
        public static void BeginBatch(IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes, IReadOnlyList<LootPickup> alsoLoose = null)
        {
            s_batch = true;
            s_batchGraves = graves;
            s_batchNodes = nodes;
            s_gravePos.Clear(); s_graveCentre.Clear(); s_graveInv.Clear(); s_graveHalf.Clear(); s_graveAlive.Clear();
            if (graves != null)
                for (int i = 0; i < graves.Count; i++)
                {
                    var g = graves[i];
                    bool alive = g != null;
                    s_graveAlive.Add(alive);
                    if (!alive) { s_gravePos.Add(default); s_graveCentre.Add(default); s_graveInv.Add(Quaternion.identity); s_graveHalf.Add(default); continue; }
                    g.FootprintFrame(out var centre, out var inv, out float hx, out float hz);
                    s_gravePos.Add(g.transform.position);
                    s_graveCentre.Add(centre);
                    s_graveInv.Add(inv);
                    s_graveHalf.Add(new Vector2(hx, hz));
                }
            s_nodePos.Clear(); s_nodeR.Clear();
            if (nodes != null)
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    s_nodePos.Add(n != null ? n.transform.position : default);
                    s_nodeR.Add(n != null ? n.Radius : -1f);
                }
            s_loosePos.Clear(); s_looseIndex.Clear(); s_looseRefs.Clear();
            AddLoose(LootPickup.Loose);
            if (alsoLoose != null) AddLoose(alsoLoose);
            s_flyingTo.Clear(); s_flyingRefs.Clear();
            var flying = LootPickup.Flying;
            for (int i = 0; i < flying.Count; i++)
            {
                s_flyingRefs.Add(flying[i]);
                s_flyingTo.Add(flying[i] != null ? flying[i].LandingPoint : default);
            }
        }

        static void AddLoose(IReadOnlyList<LootPickup> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p != null && s_looseIndex.ContainsKey(p)) continue;
                if (p != null) s_looseIndex[p] = s_looseRefs.Count;
                s_looseRefs.Add(p);
                s_loosePos.Add(p != null ? p.transform.position : default);
            }
        }

        public static void EndBatch()
        {
            s_batch = false;
            s_batchGraves = null;
            s_batchNodes = null;
            s_looseIndex.Clear();
            s_looseRefs.Clear();
            s_flyingRefs.Clear();
        }

        // Fix round 1 (M-6): a nightfall coroutine stopped mid-batch never runs its finally; nothing may stay batched.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            EndBatch();
            s_inResettle = false;
            System.Array.Clear(s_hits, 0, s_hits.Length); // overlap scratch: drop colliders of the old scene
        }

        /// <summary>True while a nightfall batch is open (tests).</summary>
        public static bool InBatch => s_batch;

        static void MovedInBatch(LootPickup self, Vector3 to)
        {
            if (self == null || !s_looseIndex.TryGetValue(self, out int i)) return;
            var at = s_loosePos[i];
            s_loosePos[i] = new Vector3(to.x, at.y, to.z);
        }

        static bool BatchFor(IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes) =>
            s_batch && s_inResettle && ReferenceEquals(graves, s_batchGraves) && ReferenceEquals(nodes, s_batchNodes)
            && (graves == null || graves.Count == s_gravePos.Count) && (nodes == null || nodes.Count == s_nodePos.Count);

        static bool Covered(Vector3 at, IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes)
        {
            if (BatchFor(graves, nodes))
            {
                for (int i = 0; i < s_gravePos.Count; i++)
                {
                    if (!s_graveAlive[i]) continue;
                    // Grave.FootprintContains, on the cached frame (same arithmetic, same order).
                    var local = s_graveInv[i] * (at - s_graveCentre[i]);
                    float hx = s_graveHalf[i].x + PitMargin, hz = s_graveHalf[i].y + PitMargin;
                    float maxX = hx + Grave.FootprintPileSide;
                    if (local.x >= -hx && local.x <= maxX && Mathf.Abs(local.z) <= hz) return true;
                }
                for (int i = 0; i < s_nodePos.Count; i++)
                {
                    if (s_nodeR[i] < 0f) continue;
                    float r = s_nodeR[i] + Clearance;
                    if (Flat2(s_nodePos[i], at) < r * r) return true;
                }
                return false;
            }
            if (graves != null)
                for (int i = 0; i < graves.Count; i++)
                    if (graves[i] != null && graves[i].FootprintContains(at, PitMargin)) return true;
            if (nodes != null)
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    if (n == null) continue;
                    float r = n.Radius + Clearance;
                    if (Flat2(n.transform.position, at) < r * r) return true;
                }
            return false;
        }

        /// <summary>No other loose loot (resting, or in the air towards its spot) within Clearance, flat.</summary>
        public static bool Clear(Vector3 at, LootPickup self)
        {
            float c2 = Clearance * Clearance;
            var loose = LootPickup.Loose;
            if (s_batch && s_inResettle)
            {
                for (int i = 0; i < s_looseRefs.Count; i++)
                {
                    var p = s_looseRefs[i];
                    if (ReferenceEquals(p, self) || p == null) continue;
                    if (Flat2(s_loosePos[i], at) < c2) return false;
                }
                for (int i = 0; i < s_flyingRefs.Count; i++)
                {
                    var p = s_flyingRefs[i];
                    if (ReferenceEquals(p, self) || p == null) continue;
                    if (Flat2(s_flyingTo[i], at) < c2) return false;
                }
                return true;
            }
            for (int i = 0; i < loose.Count; i++)
            {
                var p = loose[i];
                if (p == null || ReferenceEquals(p, self)) continue;
                if (Flat2(p.transform.position, at) < c2) return false;
            }
            var flying = LootPickup.Flying;
            for (int i = 0; i < flying.Count; i++)
            {
                var p = flying[i];
                if (p == null || ReferenceEquals(p, self)) continue;
                if (Flat2(p.LandingPoint, at) < c2) return false;
            }
            return true;
        }

        // On the portal's base, an open hearth or a built coffin bench's table: those are delivered, never moved on or off.
        static bool Claimed(Vector3 at)
        {
            if (Portal.Active != null && Portal.Active.IsOnBase(at)) return true;
            var sm = Smelting.Smelter.Active;
            if (sm != null && sm.Built && sm.OnHearth(at)) return true;
            var bench = GraveyardShift.Gameplay.Coffins.CoffinBench.Active;
            return bench != null && bench.Built && bench.OnTable(at);
        }

        static bool OverPit(Vector3 at)
        {
            var graves = Grave.All;
            for (int i = 0; i < graves.Count; i++)
                if (graves[i] != null && graves[i].PitContains(at, PitMargin)) return true;
            return false;
        }

        // A small sphere just above the ground: headstones, trunks, the furnace, walls (not the ground itself). Moving
        // bodies don't count (fix round 1, 2026-11-21): the player's CharacterController and anything on a NavMeshAgent
        // (minions) walk off again, so they must not push landing spots around. Nor does other loot.
        static bool Solid(Vector3 at) => Solid(at, null, null);

        /// <summary>
        /// The resettle's Solid (fix wave after the night-6 review, finding 2): colliders on the night's own graves and
        /// nodes are skipped, since <see cref="Covered"/> already keeps loot off them with scale-free footprints and radii.
        /// Their colliders scale with the summon: the all-at-once nightfall resettles in the summons' first frame (physics
        /// still has them full size), the staged one frames later with each at its own, timing-dependent scale (the async
        /// bake's real-time length), so the two disagreed whenever Solid alone decided a spot. Without them Solid sees only
        /// what does not summon (decor, walls, the furnace), the same in both.
        /// </summary>
        static bool Solid(Vector3 at, IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes)
        {
            int n = Physics.OverlapSphereNonAlloc(at + Vector3.up * 0.3f, 0.12f, s_hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_hits[i];
                if (c == null || c is CharacterController) continue;
                if (c.GetComponentInParent<NavMeshAgent>() != null || c.GetComponentInParent<LootPickup>() != null) continue;
                if (OnSpawned(c, graves, nodes)) continue;
                return true;
            }
            return false;
        }

        static bool OnSpawned(Collider c, IReadOnlyList<Grave> graves, IReadOnlyList<Breakable> nodes)
        {
            if (graves != null)
            {
                var g = c.GetComponentInParent<Grave>(true);
                if (g != null)
                    for (int i = 0; i < graves.Count; i++)
                        if (ReferenceEquals(graves[i], g)) return true;
            }
            if (nodes != null)
            {
                // A node's collider may sit on a child of the Breakable or on the node root itself.
                for (var t = c.transform; t != null; t = t.parent)
                {
                    var b = t.GetComponent<Breakable>();
                    if (b == null) continue;
                    for (int i = 0; i < nodes.Count; i++)
                        if (ReferenceEquals(nodes[i], b)) return true;
                }
            }
            return false;
        }

        // Flat distance to the nearest NavMesh (infinite when there is none within 2 m, or no NavMesh at all).
        static float NavDistance(Vector3 at)
        {
            if (!NavMesh.SamplePosition(at, out var hit, 2f, NavMesh.AllAreas)) return float.PositiveInfinity;
            return Mathf.Sqrt(Flat2(hit.position, at));
        }

        static float Flat2(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}
