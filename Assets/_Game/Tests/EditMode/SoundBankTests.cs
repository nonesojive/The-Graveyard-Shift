using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.EditorTools;
using GraveyardShift.Gameplay.Audio;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The sound bank (2026-11-23): every sound has a slot, the folders split the way the owner's picks need, and a clip never repeats twice running.</summary>
    public class SoundBankTests
    {
        readonly List<UnityEngine.Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _made) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        AudioClip Clip(string name)
        {
            var c = AudioClip.Create(name, 441, 1, 44100, false);
            _made.Add(c);
            return c;
        }

        [Test]
        public void EverySound_HasAnEntry()
        {
            var entries = SoundBankBuilder.BuildEntries(_ => Enumerable.Empty<(string, AudioClip)>());
            var ids = entries.Select(e => e.id).ToHashSet();
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
                if (id != SoundId.None) Assert.IsTrue(ids.Contains(id), id + " has a slot folder");
            Assert.AreEqual(entries.Count, ids.Count, "one entry per sound");
            Assert.IsTrue(entries.All(e => !e.HasClips), "no files: every sound silent, nothing breaks");
        }

        [Test]
        public void LootLands_SplitsByFileName_AndTheTreeOpensWithTheJournal()
        {
            var stone = Clip("Drop Stone A");
            var metal = Clip("Drop Metal Dull A");
            var wood = Clip("Drop Wood B");
            var body = Clip("Drop Organic C");
            var map = Clip("Open Map A");
            var journal = Clip("Open Journal A");
            IEnumerable<(string, AudioClip)> Find(string folder) => folder switch
            {
                "03 Loot/Loot lands" => new[] { ("Drop Stone A", stone), ("Drop Metal Dull A", metal), ("Drop Wood B", wood), ("Drop Organic C", body) },
                "09 Workshop/Paper unfold" => new[] { ("Open Map A", map), ("Open Journal A", journal) },
                _ => Enumerable.Empty<(string, AudioClip)>(),
            };
            var entries = SoundBankBuilder.BuildEntries(Find).ToDictionary(e => e.id);
            CollectionAssert.AreEqual(new[] { stone }, entries[SoundId.LandBone].clips);
            CollectionAssert.AreEqual(new[] { metal }, entries[SoundId.LandMetal].clips);
            CollectionAssert.AreEqual(new[] { wood }, entries[SoundId.LandWood].clips);
            CollectionAssert.AreEqual(new[] { body }, entries[SoundId.LandBody].clips);
            CollectionAssert.AreEqual(new[] { map }, entries[SoundId.PaperUnfold].clips);
            CollectionAssert.AreEqual(new[] { journal }, entries[SoundId.TreeOpen].clips);
            Assert.IsFalse(entries[SoundId.NightfallSting].spatial, "stingers are heard flat");
            Assert.IsTrue(entries[SoundId.AxeChop].spatial, "blows are placed in the world");
        }

        [Test]
        public void Pick_NeverRepeatsTwiceRunning_AndSkipsMissingClips()
        {
            var e = new SoundBank.Entry { clips = new[] { Clip("a"), Clip("b"), Clip("c") } };
            uint x = 12345;
            float Next() { x ^= x << 13; x ^= x >> 17; x ^= x << 5; return (x & 0xFFFFFF) / (float)0x1000000; }
            AudioClip last = null;
            for (int i = 0; i < 200; i++)
            {
                var c = e.Pick(Next);
                Assert.IsNotNull(c);
                Assert.AreNotSame(last, c, "no clip twice in a row");
                last = c;
            }
            var missing = new SoundBank.Entry { clips = new AudioClip[] { null, null } };
            Assert.IsNull(missing.Pick(Next), "a fresh clone (git-ignored clips) is silent");
            Assert.IsFalse(missing.HasClips);
        }

        [Test]
        public void LootSounds_FollowWhatTheLootIs()
        {
            LootDef Def(string name, LootKind kind, int slots, params Core.Economy.Resource[] pays)
            {
                var d = ScriptableObject.CreateInstance<LootDef>();
                _made.Add(d);
                d.name = name;
                d.kind = kind;
                d.slots = slots;
                d.yields = pays.Select(r => new ResourceAmount { resource = r, amount = 1 }).ToArray();
                return d;
            }
            Assert.AreEqual(GameAudio.LootSound.Bone, GameAudio.SoundOf(Def("Loot_Bone", LootKind.Remains, 1, Core.Economy.Resource.Power)));
            Assert.AreEqual(GameAudio.LootSound.Body, GameAudio.SoundOf(Def("Loot_Corpse", LootKind.Remains, 5, Core.Economy.Resource.Power)));
            Assert.AreEqual(GameAudio.LootSound.Wood, GameAudio.SoundOf(Def("Loot_Branch", LootKind.Goods, 1, Core.Economy.Resource.Wood)));
            Assert.AreEqual(GameAudio.LootSound.Metal, GameAudio.SoundOf(Def("Loot_Dagger", LootKind.Goods, 1, Core.Economy.Resource.Metal)));
            Assert.AreEqual(GameAudio.LootSound.Coin, GameAudio.SoundOf(Def("Loot_CoinStack", LootKind.Goods, 1, Core.Economy.Resource.Metal)));
        }

        [Test]
        public void IntroRadio_PlaysWhatTheDisplayShows()
        {
            Assert.AreEqual(SoundId.IntroRadioJazz, Intro.IntroCues.StationSound("SMOOTH JAZZ 88.1"));
            Assert.AreEqual(SoundId.IntroRadioSquirrel, Intro.IntroCues.StationSound("SQUIRREL FACTS FM"));
            Assert.AreEqual(SoundId.IntroRadioStatic, Intro.IntroCues.StationSound("STATIC"));
            foreach (var station in Intro.RadioDisplay.Stations)
                Assert.AreNotEqual(SoundId.None, Intro.IntroCues.StationSound(station), station + " has a sound");
            Assert.AreEqual(SoundId.IntroCrash, Intro.IntroCues.SoundFor(Intro.IntroCue.Crash));
            Assert.AreEqual(SoundId.IntroTyreScreech, Intro.IntroCues.SoundFor(Intro.IntroCue.TyreScreech));
            Assert.AreEqual(SoundId.IntroAlert, Intro.IntroCues.SoundFor(Intro.IntroCue.SquirrelSqueak));
        }

        [Test]
        public void ImportRule_StreamsMusicAndLongLoops_Only()
        {
            Assert.IsTrue(GameAudioImport.IsStreamed("Assets/_Game/Audio/Ovani/12 Music/Title/x.wav"));
            Assert.IsTrue(GameAudioImport.IsStreamed("Assets/_Game/Audio/Ovani/11 Ambience/Graveyard night/x.wav"));
            Assert.IsFalse(GameAudioImport.IsStreamed("Assets/_Game/Audio/Ovani/11 Ambience/Workshop/Dungeon Drip A.wav"), "the drips are one-shots");
            Assert.IsFalse(GameAudioImport.IsStreamed("Assets/_Game/Audio/Ovani/02 Digging/Axe chop/Axe Hit A.wav"));
        }
    }
}
