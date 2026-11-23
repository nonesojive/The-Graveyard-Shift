using System.Linq;
using GraveyardShift.Data;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The tree's node icons (tree revamp, 2026-11-23): white silhouettes of our own models for every icon key.</summary>
    public class TreeIconTests
    {
        [Test]
        public void EveryNodeIconKey_HasATexture()
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var set = AssetDatabase.LoadAssetAtPath<TreeIconSet>("Assets/_Game/Data/UI/TreeIcons.asset");
            Assert.IsNotNull(set, "Render Tree Icons first");
            var missing = config.upgrades.Where(u => u != null && !string.IsNullOrEmpty(u.icon) && !u.icon.StartsWith("glyph:") && set.Get(u.icon) == null)
                .Select(u => $"{u.name} ({u.icon})").Distinct().ToList();
            CollectionAssert.IsEmpty(missing);
        }

        [Test]
        public void IconsAreWhiteSilhouettes()
        {
            var set = AssetDatabase.LoadAssetAtPath<TreeIconSet>("Assets/_Game/Data/UI/TreeIcons.asset");
            Assert.IsNotEmpty(set.entries);
            foreach (var e in set.entries)
            {
                Assert.IsNotNull(e.texture, e.key);
                int opaque = 0;
                foreach (var c in e.texture.GetPixels())
                {
                    if (c.a < 0.05f) continue;
                    opaque++;
                    Assert.IsTrue(c.r >= 0.95f && c.g >= 0.95f && c.b >= 0.95f, $"{e.key} has a non-white pixel {c}");
                }
                Assert.Greater(opaque, 200, $"{e.key} is nearly empty");
            }
        }
    }
}
