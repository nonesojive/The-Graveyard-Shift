using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>The box a loot model fills, measured once in its own frame (unrotated, pivot at the origin).</summary>
    public readonly struct LootShape
    {
        public readonly Vector3 Size;
        public readonly Vector3 Center; // bounds centre relative to the pivot

        public LootShape(Vector3 size, Vector3 center) { Size = size; Center = center; }
        public float MinY => Center.y - Size.y * 0.5f;
    }

    /// <summary>Where a piece of loot goes, in pit space: origin at the floor's centre, X across, Z along the grave.</summary>
    public struct LootPlacement
    {
        public Vector3 Position; // the model's pivot
        public float Yaw;        // degrees about Y
        public bool OnTop;       // lying on the remains rather than on the floor
    }

    /// <summary>
    /// Lays a grave's loot out in its pit (owner, 2026-11-17: goods "on and around" the body). The remains lie
    /// lengthwise; the biggest flat good is laid on the body; the rest go on the floor as close to the body as
    /// they fit (or snug in the corners), long side along the grave if they can. Also sizes a pit so every combination
    /// a grave type can roll fits (the grave builder uses it, a test checks it). Plain logic, no scene needed.
    /// </summary>
    public static class GraveLayout
    {
        const float OnTopOverhang = 0.4f, OverSmallRemains = 1.3f, FlatEnough = 0.25f, MaxDepth = 1.0f, MinRatio = 1.3f;
        const float WallGap = 0.03f, Gap = 0.02f, Step = 0.05f, TurnedPenalty = 0.15f;
        static readonly Dictionary<LootDef, LootShape> s_shapes = new();

        struct Box
        {
            public float X0, X1, Z0, Z1;
            public Box(float x, float z, float w, float l) { X0 = x - w * 0.5f; X1 = x + w * 0.5f; Z0 = z - l * 0.5f; Z1 = z + l * 0.5f; }
            public bool Hits(in Box o, float gap) => X0 < o.X1 + gap && o.X0 < X1 + gap && Z0 < o.Z1 + gap && o.Z0 < Z1 + gap;
        }

        /// <summary>The model's box (cached per def). Loot without a model is the greybox block LootPickup builds.</summary>
        public static LootShape Measure(LootDef def)
        {
            if (def == null) return new LootShape(Vector3.one * 0.3f, new Vector3(0f, 0.15f, 0f));
            if (s_shapes.TryGetValue(def, out var shape)) return shape;
            if (def.prefab != null)
            {
                var go = Object.Instantiate(def.prefab);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = go.GetComponentsInChildren<Renderer>();
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.one * 0.3f);
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                Object.DestroyImmediate(go); // measured and gone the same frame, never drawn
                shape = new LootShape(b.size, b.center);
            }
            else
            {
                int slots = Mathf.Max(1, def.slots);
                shape = new LootShape(new Vector3(0.3f, 0.2f + 0.05f * slots, 0.3f + 0.22f * (slots - 1)), Vector3.zero);
            }
            s_shapes[def] = shape;
            return shape;
        }

        static float Lengthwise(in LootShape s) => s.Size.x > s.Size.z ? 90f : 0f;
        static void Footprint(in LootShape s, float yaw, out float w, out float l)
        {
            bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f;
            w = turned ? s.Size.z : s.Size.x;
            l = turned ? s.Size.x : s.Size.z;
        }

        static LootPlacement Place(in LootShape s, float cx, float bottom, float cz, float yaw, bool onTop)
        {
            var offset = Quaternion.Euler(0f, yaw, 0f) * new Vector3(s.Center.x, 0f, s.Center.z);
            return new LootPlacement
            {
                Position = new Vector3(cx - offset.x, bottom - s.MinY, cz - offset.z),
                Yaw = yaw,
                OnTop = onTop,
            };
        }

        static readonly List<Box> s_boxes = new();
        static readonly List<int> s_order = new();

        /// <summary>
        /// Lays out <paramref name="items"/> (items[0] = the remains) in a pit <paramref name="pit"/> wide (x) and
        /// long (y), <paramref name="depth"/> deep. Always fills <paramref name="into"/>; false if anything had to
        /// break the rules (through a wall, a second item on the body, or sticking out above the ground).
        /// </summary>
        public static bool Pack(Vector2 pit, float depth, IReadOnlyList<LootShape> items, List<LootPlacement> into)
            => Pack(pit, depth, items, into, out _);

        public static bool Pack(Vector2 pit, float depth, IReadOnlyList<LootShape> items, List<LootPlacement> into, out float top)
            => Pack(pit, depth, items, into, out top, besideBody: false);

        /// <param name="besideBody">Nothing goes on the remains while the floor has room (Night 0's fixed grave: the coin
        /// beside the bone, so the first E takes the bone); a good with no room on the floor still ends up on top.</param>
        public static bool Pack(Vector2 pit, float depth, IReadOnlyList<LootShape> items, List<LootPlacement> into, out float top, bool besideBody)
        {
            into.Clear();
            top = 0f;
            if (items.Count == 0) return true;
            var body = items[0];
            float bodyYaw = Lengthwise(body);
            Footprint(body, bodyYaw, out float bw, out float bl);
            float hw = pit.x * 0.5f - WallGap, hl = pit.y * 0.5f - WallGap;
            bool bodyFits = bw <= hw * 2f + 1e-4f && bl <= hl * 2f + 1e-4f;
            float sideX = Mathf.Max(0f, hw - bw * 0.5f), headZ = Mathf.Max(0f, hl - bl * 0.5f);
            // Body in the middle first, then pushed to one side and/or the head end to free a bigger space.
            Vector2[] spots = { new(0f, 0f), new(0f, -headZ), new(-sideX, 0f), new(-sideX, -headZ) };
            // Goods hug the body first; if that leaves gaps that waste the room, they go into the corners instead.
            for (int corners = 0; corners < 2; corners++)
            for (int s = 0; s < spots.Length; s++)
            {
                bool last = corners == 1 && s == spots.Length - 1;
                if (TryPack(pit, depth, items, spots[s], bodyYaw, corners == 1, into, out top, force: last, besideBody: besideBody) && bodyFits) return true;
                if (last) return false;
            }
            return false;
        }

        static readonly List<float> s_xs = new(), s_zs = new();

        /// <summary>Grid positions plus every position flush with a wall or with something already placed.</summary>
        static void Candidates(List<float> into, float range, float size, bool alongX)
        {
            into.Clear();
            for (float v = -range; v <= range + 1e-4f; v += Step) into.Add(v);
            into.Add(range);
            foreach (var b in s_boxes)
            {
                float lo = alongX ? b.X0 : b.Z0, hi = alongX ? b.X1 : b.Z1;
                float a = hi + Gap + size * 0.5f + 1e-3f, c = lo - Gap - size * 0.5f - 1e-3f;
                if (a <= range + 1e-4f) into.Add(a);
                if (c >= -range - 1e-4f) into.Add(c);
            }
        }

        static bool TryPack(Vector2 pit, float depth, IReadOnlyList<LootShape> items, Vector2 bodyAt, float bodyYaw,
            bool corners, List<LootPlacement> into, out float top, bool force, bool besideBody = false)
        {
            into.Clear();
            s_boxes.Clear();
            var body = items[0];
            Footprint(body, bodyYaw, out float bw, out float bl);
            var bodyBox = new Box(bodyAt.x, bodyAt.y, bw, bl);
            s_boxes.Add(bodyBox);
            for (int i = 0; i < items.Count; i++) into.Add(default);
            into[0] = Place(body, bodyAt.x, 0f, bodyAt.y, bodyYaw, false);
            top = body.Size.y;
            bool ok = top <= depth;
            float hw = pit.x * 0.5f - WallGap, hl = pit.y * 0.5f - WallGap;

            // Biggest goods first; each keeps its own index in the output.
            s_order.Clear();
            for (int i = 1; i < items.Count; i++) s_order.Add(i);
            s_order.Sort((a, b) => (items[b].Size.x * items[b].Size.z).CompareTo(items[a].Size.x * items[a].Size.z));
            bool bodyTaken = false;
            foreach (int i in s_order)
            {
                var item = items[i];
                float lengthwise = Lengthwise(item);
                // The biggest flat good (arms, a blade, a shield, a sign) is laid on the body, as it would be buried
                // with it; a hand wider than the body at most (or up to 1.3 m over small remains, a few bones), nudged in from the walls.
                Footprint(item, lengthwise, out float tw, out float tl);
                bool onBody = !besideBody && !bodyTaken && item.Size.y <= FlatEnough && tw <= Mathf.Max(bw + OnTopOverhang, OverSmallRemains) && tl <= Mathf.Max(bl + OnTopOverhang, OverSmallRemains)
                              && tw <= hw * 2f && tl <= hl * 2f && top + item.Size.y <= depth;
                if (onBody)
                {
                    bodyTaken = true;
                    into[i] = OnBody(item, bodyAt, hw, hl, tw, tl, top, lengthwise);
                    top += item.Size.y;
                    ok &= top <= depth;
                    continue;
                }
                float bestScore = float.MaxValue, bx = 0f, bz = 0f, byaw = 0f, bwid = 0f, blen = 0f;
                for (int turn = 0; turn < 2; turn++)
                {
                    float yaw = turn == 0 ? lengthwise : (lengthwise + 90f) % 180f;
                    Footprint(item, yaw, out float w, out float l);
                    float xr = hw - w * 0.5f, zr = hl - l * 0.5f;
                    if (xr < -1e-4f || zr < -1e-4f) continue;
                    Candidates(s_xs, xr, w, true);
                    Candidates(s_zs, zr, l, false);
                    foreach (float x in s_xs)
                    foreach (float z in s_zs)
                    {
                        var box = new Box(x, z, w, l);
                        bool free = true;
                        for (int k = 0; k < s_boxes.Count && free; k++) free = !box.Hits(s_boxes[k], Gap);
                        if (!free) continue;
                        float score = corners
                            ? Mathf.Min(xr - x, xr + x) + Mathf.Min(zr - z, zr + z) // snug in a corner
                            : new Vector2(x - bodyAt.x, z - bodyAt.y).magnitude; // as close to the body as it fits
                        score += turn * TurnedPenalty;
                        if (score < bestScore) { bestScore = score; bx = x; bz = z; byaw = yaw; bwid = w; blen = l; }
                    }
                }
                if (bestScore < float.MaxValue)
                {
                    s_boxes.Add(new Box(bx, bz, bwid, blen));
                    into[i] = Place(item, bx, 0f, bz, byaw, false);
                    ok &= item.Size.y <= depth;
                    continue;
                }
                // No room anywhere: it doesn't fit. Laid on the body anyway so there is still somewhere to show it.
                if (!force) return false;
                ok = false;
                into[i] = OnBody(item, bodyAt, hw, hl, tw, tl, top, lengthwise);
                top += item.Size.y;
            }
            return ok;
        }

        static LootPlacement OnBody(in LootShape item, Vector2 bodyAt, float hw, float hl, float tw, float tl, float top, float yaw)
        {
            float cx = Mathf.Clamp(bodyAt.x, -Mathf.Max(0f, hw - tw * 0.5f), Mathf.Max(0f, hw - tw * 0.5f));
            float cz = Mathf.Clamp(bodyAt.y, -Mathf.Max(0f, hl - tl * 0.5f), Mathf.Max(0f, hl - tl * 0.5f));
            return Place(item, cx, top, cz, yaw, true);
        }

        /// <summary>Every set of loot a grave type can roll: each remains with every multiset of up to goodsRolls goods.</summary>
        public static IEnumerable<List<LootDef>> Combinations(GraveTypeDef type)
        {
            var goods = new List<LootDef>();
            if (type.goodsTable != null)
                foreach (var e in type.goodsTable)
                    if (e.loot != null && e.weight > 0f && !goods.Contains(e.loot)) goods.Add(e.loot);
            var picked = new List<LootDef>();
            foreach (var r in type.remainsTable)
            {
                if (r.loot == null || r.weight <= 0f) continue;
                foreach (var set in Multisets(goods, Mathf.Max(0, type.goodsRolls), 0, picked))
                {
                    if (RepeatsOnePerGrave(set)) continue;
                    var combo = new List<LootDef>(set.Count + 1) { r.loot };
                    combo.AddRange(set);
                    yield return combo;
                }
            }
        }

        static bool RepeatsOnePerGrave(List<LootDef> set)
        {
            for (int i = 0; i < set.Count; i++)
                if (set[i].onePerGrave)
                    for (int j = i + 1; j < set.Count; j++)
                        if (set[j] == set[i]) return true;
            return false;
        }

        static IEnumerable<List<LootDef>> Multisets(List<LootDef> pool, int max, int from, List<LootDef> picked)
        {
            yield return new List<LootDef>(picked);
            if (picked.Count == max) yield break;
            for (int i = from; i < pool.Count; i++)
            {
                picked.Add(pool[i]);
                foreach (var m in Multisets(pool, max, i, picked)) yield return m;
                picked.RemoveAt(picked.Count - 1);
            }
        }

        /// <summary>
        /// The smallest grave-shaped pit (at least 1.3 times as long as wide, at most MaxDepth deep) every combination of the type fits,
        /// and how deep it must be so nothing sticks out above the ground.
        /// </summary>
        public static void SizePit(GraveTypeDef type, out Vector2 size, out float depth)
        {
            var combos = new List<List<LootShape>>();
            float minW = 0.5f, minL = 1.2f;
            foreach (var c in Combinations(type))
            {
                var shapes = new List<LootShape>(c.Count);
                foreach (var d in c) shapes.Add(Measure(d));
                combos.Add(shapes);
                Footprint(shapes[0], Lengthwise(shapes[0]), out float w, out float l);
                minW = Mathf.Max(minW, w + WallGap * 2f + 0.1f);
                minL = Mathf.Max(minL, l + WallGap * 2f + 0.2f);
            }
            // Hardest first (most goods area), so a size that is too small fails fast.
            combos.Sort((a, b) => GoodsArea(b).CompareTo(GoodsArea(a)));
            var scratch = new List<LootPlacement>();
            size = new Vector2(minW, Mathf.Max(minL, minW * MinRatio));
            float bestArea = float.MaxValue;
            bool found = false;
            for (float l = minL; l <= minL + 2f; l += Step)
            {
                for (float w = minW; w <= l / MinRatio + 1e-4f; w += Step)
                {
                    if (w * l >= bestArea) break;
                    bool all = true;
                    foreach (var c in combos)
                        if (!Pack(new Vector2(w, l), MaxDepth, c, scratch)) { all = false; break; }
                    if (all) { bestArea = w * l; size = new Vector2(w, l); found = true; break; }
                }
            }
            if (!found)
                Debug.LogError($"[GraveLayout] {type.name}: no pit up to {minL + 2f:F1} m long fits everything it can roll; using {size.x:F2} x {size.y:F2}");
            float top = 0f;
            foreach (var c in combos)
            {
                Pack(size, MaxDepth, c, scratch, out float t);
                top = Mathf.Max(top, t);
            }
            depth = Mathf.Max(0.45f, top + 0.08f);
        }

        static float GoodsArea(List<LootShape> c)
        {
            float a = 0f;
            for (int i = 1; i < c.Count; i++) a += c[i].Size.x * c[i].Size.z;
            return a;
        }

        /// <summary>Forget measured shapes (the builder calls it after rebuilding loot models).</summary>
        public static void ClearCache() => s_shapes.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => s_shapes.Clear();
    }
}
