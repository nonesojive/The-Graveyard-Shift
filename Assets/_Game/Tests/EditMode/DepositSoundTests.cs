using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Economy;
using GraveyardShift.Gameplay.Audio;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>A deposit that pays nothing (a material, a coffin crate) must not play the Power deposit sound (Task 10, review leftover).</summary>
    public class DepositSoundTests
    {
        [Test]
        public void ZeroSet_PlaysNoDepositSound()
        {
            Assert.IsFalse(GameAudio.TryDepositSound(new ResourceSet(0, 0, 0), out _));
        }

        [Test]
        public void TheBiggestResourceChoosesTheSound()
        {
            Assert.IsTrue(GameAudio.TryDepositSound(new ResourceSet(5, 1, 1), out var power));
            Assert.AreEqual(SoundId.DepositPower, power);
            Assert.IsTrue(GameAudio.TryDepositSound(new ResourceSet(1, 5, 1), out var metal));
            Assert.AreEqual(SoundId.DepositMetal, metal);
            Assert.IsTrue(GameAudio.TryDepositSound(new ResourceSet(0, 0, 3), out var wood));
            Assert.AreEqual(SoundId.DepositWood, wood);
        }
    }
}
