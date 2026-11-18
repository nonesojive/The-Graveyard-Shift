using System.Linq;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The loot lies in the grave under the dirt while it is dug, and can be picked up where it lies once the
    /// grave is dug out (owner, 2026-11-17).
    /// </summary>
    public class GraveDigTests
    {
        GameObject _go;
        GraveTypeDef _type;
        LootDef _bones;

        [SetUp]
        public void SetUp()
        {
            LootPickup.ReleaseAllLoose();
            _bones = ScriptableObject.CreateInstance<LootDef>();
            _type = ScriptableObject.CreateInstance<GraveTypeDef>();
            _type.digTime = 2f;
            _type.goodsRolls = 0;
            _type.remainsTable = new[] { new LootEntry { loot = _bones, weight = 1f } };
            _go = new GameObject("Grave");
            _go.AddComponent<Grave>().Init(_type, new RngStream(42));
        }

        [TearDown]
        public void TearDown()
        {
            LootPickup.ReleaseAllLoose(); // back to the pool (destroying them would leave dead ones in it)
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_type);
            Object.DestroyImmediate(_bones);
        }

        static LootPickup[] InWorld() =>
            Object.FindObjectsByType<LootPickup>(FindObjectsSortMode.None).Where(p => p.gameObject.activeInHierarchy).ToArray();

        [Test]
        public void UntouchedGrave_HoldsNothingYet()
        {
            Assert.AreEqual(0, InWorld().Length);
        }

        [Test]
        public void HalfDug_LootLiesInTheGrave_ButCannotBeTaken()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.IsFalse(grave.ApplyDig(1f, 1f));
            var inGrave = InWorld();
            Assert.AreEqual(1, inGrave.Length);
            Assert.AreSame(_bones, inGrave[0].Item.Def);
            Assert.IsFalse(inGrave[0].IsCollectable);
            Assert.AreEqual(0, LootPickup.Loose.Count);
        }

        [Test]
        public void TheDirtInThePitGoesDownAsTheGraveIsDug()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.AreEqual(1f, grave.DirtLevel);
            grave.ApplyDig(1f, 1f); // half dug
            Assert.That(grave.DirtLevel, Is.InRange(0.3f, 0.5f));
            grave.ApplyDig(1f, 1f);
            Assert.AreEqual(0f, grave.DirtLevel, "all the dirt is out once the grave is dug");
        }

        [Test]
        public void DugOut_LootStaysInTheGrave_AndCanBeTaken()
        {
            var grave = _go.GetComponent<Grave>();
            grave.ApplyDig(1f, 1f);
            Assert.IsTrue(grave.ApplyDig(1f, 1f));
            Assert.AreEqual(1, LootPickup.Loose.Count);
            var p = LootPickup.Loose[0];
            Assert.IsTrue(p.IsCollectable);
            var flat = p.transform.position - _go.transform.position;
            flat.y = 0f;
            Assert.Less(flat.magnitude, 0.6f, "the loot lies in the grave, not thrown out of it");
        }
    }
}
