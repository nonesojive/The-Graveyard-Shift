using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Graves are big enough for what they can hold, goods on and around the body (owner, 2026-11-17): a family
    /// plot can hold a corpse plus a helm, sword and shield, and nothing pokes through the walls or above ground.
    /// </summary>
    public class GraveFitTests
    {
        static readonly LootShape Skeleton = new(new Vector3(1.17f, 0.59f, 0.61f), new Vector3(0f, 0.3f, 0f));
        static readonly LootShape Pitchfork = new(new Vector3(0.35f, 0.11f, 1.28f), new Vector3(0f, 0.05f, 0f));
        static readonly LootShape CoinStack = new(new Vector3(0.76f, 0.35f, 0.77f), new Vector3(0f, 0.17f, 0f));

        static Rect Footprint(LootShape s, LootPlacement p)
        {
            var rot = Quaternion.Euler(0f, p.Yaw, 0f);
            var c = p.Position + rot * s.Center;
            var e = rot * (s.Size * 0.5f);
            float w = Mathf.Abs(e.x), l = Mathf.Abs(e.z);
            return Rect.MinMaxRect(c.x - w, c.z - l, c.x + w, c.z + l);
        }

        static void AssertInside(Vector2 pit, float depth, IReadOnlyList<LootShape> shapes, List<LootPlacement> placed, string what)
        {
            for (int i = 0; i < shapes.Count; i++)
            {
                var r = Footprint(shapes[i], placed[i]);
                Assert.That(r.xMin >= -pit.x * 0.5f - 1e-3f && r.xMax <= pit.x * 0.5f + 1e-3f
                            && r.yMin >= -pit.y * 0.5f - 1e-3f && r.yMax <= pit.y * 0.5f + 1e-3f, $"{what}: item {i} through a wall");
                float topY = placed[i].Position.y + shapes[i].MinY + shapes[i].Size.y;
                Assert.LessOrEqual(topY, depth + 1e-3f, $"{what}: item {i} sticks out above the ground");
            }
            // Nothing on the floor overlaps anything else on the floor.
            for (int i = 0; i < shapes.Count; i++)
            for (int j = i + 1; j < shapes.Count; j++)
                if (!placed[i].OnTop && !placed[j].OnTop)
                    Assert.IsFalse(Footprint(shapes[i], placed[i]).Overlaps(Footprint(shapes[j], placed[j])), $"{what}: items {i} and {j} overlap");
        }

        [Test]
        public void RemainsLieLengthwise_AndALongGoodLiesAlongside()
        {
            var placed = new List<LootPlacement>();
            var shapes = new[] { Skeleton, Pitchfork };
            Assert.IsTrue(GraveLayout.Pack(new Vector2(1.1f, 2f), 0.8f, shapes, placed));
            var body = Footprint(Skeleton, placed[0]);
            Assert.Greater(body.height, body.width, "the remains lie along the grave");
            var fork = Footprint(Pitchfork, placed[1]);
            Assert.Greater(fork.height, fork.width, "the pitchfork lies along the grave, not across it");
            AssertInside(new Vector2(1.1f, 2f), 0.8f, shapes, placed, "skeleton + pitchfork");
        }

        [Test]
        public void TooSmallAPit_SaysSo()
        {
            var placed = new List<LootPlacement>();
            Assert.IsFalse(GraveLayout.Pack(new Vector2(0.62f, 1.54f), 0.6f, new[] { Skeleton, CoinStack, CoinStack }, placed));
            Assert.AreEqual(3, placed.Count, "still lays everything out somewhere");
        }

        [Test]
        public void OnePerGraveGoods_NeverComeUpTwice()
        {
            var stack = ScriptableObject.CreateInstance<LootDef>();
            stack.onePerGrave = true;
            var coin = ScriptableObject.CreateInstance<LootDef>();
            var bones = ScriptableObject.CreateInstance<LootDef>();
            var type = ScriptableObject.CreateInstance<GraveTypeDef>();
            type.remainsTable = new[] { new LootEntry { loot = bones, weight = 1f } };
            type.goodsRolls = 3;
            type.goodsChance = 1f;
            type.goodsTable = new[] { new LootEntry { loot = stack, weight = 100f }, new LootEntry { loot = coin, weight = 1f } };
            try
            {
                var roller = new GraveyardShift.Gameplay.Progression.GraveLootRoller();
                var rng = new GraveyardShift.Core.Rng.RngStream(7);
                var got = new List<LootDef>();
                for (int i = 0; i < 50; i++)
                {
                    got.Clear();
                    roller.Roll(type, rng, got);
                    Assert.LessOrEqual(got.Count(d => d == stack), 1);
                }
                Assert.IsFalse(GraveLayout.Combinations(type).Any(c => c.Count(d => d == stack) > 1), "fit checks skip it too");
            }
            finally
            {
                Object.DestroyImmediate(type); Object.DestroyImmediate(stack); Object.DestroyImmediate(coin); Object.DestroyImmediate(bones);
            }
        }

        /// <summary>
        /// Final review 5: Night 0's fixed grave (a bone and a coin in a shallow pit) lays the coin beside the bone, not
        /// on it, so the first E ("Press E to pick up the bone") takes the bone. A normal grave still puts its flat good
        /// on the body.
        /// </summary>
        [Test]
        public void OnboardingGrave_LaysTheCoinBesideTheBone()
        {
            LootDef Load(string n) => AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{n}.asset");
            var bone = Load("Loot_Bones");
            var coin = Load("Loot_Coin");
            var shallow = AssetDatabase.LoadAssetAtPath<GraveTypeDef>("Assets/_Game/Data/Graves/Grave_Shallow.asset");
            Assert.IsNotNull(bone); Assert.IsNotNull(coin); Assert.IsNotNull(shallow);
            var grave = shallow.prefab.GetComponent<Grave>();
            var shapes = new List<LootShape> { GraveLayout.Measure(bone), GraveLayout.Measure(coin) };
            var placed = new List<LootPlacement>();

            GraveLayout.Pack(grave.PitSize, grave.PitDepth, shapes, placed);
            Assert.IsTrue(placed[1].OnTop, "a rolled grave lays its flat good on the remains (unchanged)");

            Assert.IsTrue(GraveLayout.Pack(grave.PitSize, grave.PitDepth, shapes, placed, out _, besideBody: true), "bone + coin fit side by side");
            Assert.IsFalse(placed[1].OnTop, "the coin lies on the pit floor, not on the bone");
            AssertInside(grave.PitSize, grave.PitDepth, shapes, placed, "onboarding bone + coin");
            var b = Footprint(shapes[0], placed[0]);
            var c = Footprint(shapes[1], placed[1]);
            Assert.IsFalse(b.Overlaps(c), "the coin is beside the bone");
            Assert.Greater(Vector2.Distance(b.center, c.center), 0.15f, "far enough apart for the crosshair to tell them apart");
        }

        [Test]
        public void EveryGraveType_FitsEverythingItCanRoll()
        {
            var types = AssetDatabase.FindAssets("t:GraveTypeDef")
                .Select(g => AssetDatabase.LoadAssetAtPath<GraveTypeDef>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(t => t != null && t.prefab != null && !t.structure).ToArray(); // a structure's loot spills out of its door: no pit to fit
            Assert.IsNotEmpty(types);
            var placed = new List<LootPlacement>();
            foreach (var type in types)
            {
                var grave = type.prefab.GetComponent<Grave>();
                Assert.IsNotNull(grave, type.name);
                int n = 0;
                foreach (var combo in GraveLayout.Combinations(type))
                {
                    var shapes = combo.Select(GraveLayout.Measure).ToList();
                    string what = type.name + ": " + string.Join(", ", combo.Select(d => d.name));
                    Assert.IsTrue(GraveLayout.Pack(grave.PitSize, grave.PitDepth, shapes, placed), what + " doesn't fit");
                    AssertInside(grave.PitSize, grave.PitDepth, shapes, placed, what);
                    n++;
                }
                Assert.Greater(n, 0, type.name);
            }
        }
    }
}
