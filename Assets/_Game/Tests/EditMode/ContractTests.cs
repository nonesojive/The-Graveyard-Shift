using GraveyardShift.Core.Save;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The Coffin Contract's save fields (Task 2): the count, and a kept crate's coffins.</summary>
    public class ContractTests
    {
        [Test]
        public void OldSave_WithoutContract_LoadsZero()
        {
            const string json = "{\"version\":1,\"edition\":\"Full\",\"seed\":\"7\",\"nextNight\":3}";
            var d = JsonUtility.FromJson<SaveData>(json);
            Assert.AreEqual(0L, d.contract);
        }

        [Test]
        public void Contract_RoundTrips()
        {
            var d = new SaveData { contract = 5_000_000_000L };
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(d));
            Assert.AreEqual(5_000_000_000L, back.contract);
        }

        [Test]
        public void KeptCrate_RoundTripsItsCount()
        {
            var d = new SaveData();
            d.kept.Add(new KeptItem { loot = "Loot_CoffinCrate", x = 1f, y = 2f, z = 3f, coffins = 8 });
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(d));
            Assert.AreEqual("Loot_CoffinCrate", back.kept[0].loot);
            Assert.AreEqual(8, back.kept[0].coffins);
            Assert.AreEqual(8, back.kept[0].CoffinCount);

            // A save from before the field: the key is missing, and a kept piece counts as one coffin.
            var old = JsonUtility.FromJson<SaveData>("{\"kept\":[{\"loot\":\"Loot_Bones\",\"x\":0,\"y\":0,\"z\":0,\"still\":false}]}");
            Assert.AreEqual(1, old.kept[0].CoffinCount);
        }
    }
}
