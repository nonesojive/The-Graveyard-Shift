using GraveyardShift.Core.Onboarding;
using GraveyardShift.UI;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>The name sticker's basic filter and the stray-E guard (owner's playtest, 2026-11-23).</summary>
    public class PlayerNameFilterTests
    {
        [TestCase("fuck")]
        [TestCase("FUCK you")]
        [TestCase("f u c k")]
        [TestCase("fuuuck")]
        [TestCase("sh1t")]
        [TestCase("Big Ass")]
        [TestCase("Mr Hitler")]
        [TestCase("dickhead")]
        public void Blocks_SwearingAndSlurs_HoweverItIsSpelled(string name)
        {
            Assert.IsTrue(PlayerName.IsBlocked(name), name);
            Assert.AreEqual(PlayerName.Default, PlayerName.Sanitize(name), "a blocked name becomes HR's number");
        }

        [TestCase("Cassandra")]
        [TestCase("Dickens")]
        [TestCase("Hancock")]
        [TestCase("Scunthorpe")]
        [TestCase("Therapist Tom")]
        [TestCase("Fukuda")]
        [TestCase("Spicy Kat")]
        [TestCase("Sam")]
        [TestCase("Jo as Bob")]
        [TestCase("Mikkel")]
        public void Lets_OrdinaryNamesThrough(string name)
        {
            Assert.IsFalse(PlayerName.IsBlocked(name), name);
            Assert.AreEqual(name, PlayerName.Sanitize(name));
        }

        [Test]
        public void TheDefault_IsNeverBlocked() => Assert.IsFalse(PlayerName.IsBlocked(PlayerName.Default));

        [Test]
        public void StrayKey_OnlyOneCharacter_OnlyJustAfterOpening()
        {
            Assert.IsTrue(NameSticker.IsStrayKey(0.05f, PlayerName.Default, "e"), "the E that opened it replaced the selected number");
            Assert.IsTrue(NameSticker.IsStrayKey(0.05f, "", "e"));
            Assert.IsFalse(NameSticker.IsStrayKey(0.05f, "", "Sam"), "a set or pasted name goes in");
            Assert.IsFalse(NameSticker.IsStrayKey(NameSticker.SwallowSeconds + 0.01f, "Sa", "Sam"), "real typing later goes in");
            Assert.IsFalse(NameSticker.IsStrayKey(1f, "", "e"));
        }
    }
}
