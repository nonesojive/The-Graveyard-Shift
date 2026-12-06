using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Save;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stations;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>The one-slot save (Task 2 of the title/save/options work): the store and the restore hooks.</summary>
    public class SaveTests
    {
        string _dir;
        readonly List<UnityEngine.Object> _made = new();

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "gs-savetests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            SaveStore.PathOverride = _dir;
        }

        [TearDown]
        public void TearDown()
        {
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { }
            foreach (var o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        string[] BadFiles() => Directory.GetFiles(_dir, "save.bad-*.json");

        static SaveData Full() => new SaveData
        {
            edition = "Full",
            Seed = 18446744073709551557UL, // far above 2^53
            nextNight = 7,
            playSeconds = 1234.5,
            tutorialDone = true,
            walletCurrent = new[] { 1.5e12, 33.0, 4.0 },
            walletLifetime = new[] { 9.9e15, 330.0, 40.0 },
            nodes = new List<OwnedNode> { new OwnedNode { id = "Upgrade_A", level = 1 }, new OwnedNode { id = "Upgrade_B_2", level = 1 } },
            pity = new List<PityEntry> { new PityEntry { graveType = "Grave_Shallow", chance = 0.43f } },
            brokenTrees = new List<string> { "Tree_3", "Tree_8" },
            kept = new List<KeptItem> { new KeptItem { loot = "Loot_Coin", x = 1.25f, y = 0.5f, z = -7.75f, still = true } },
            stations = new[] { new StationSave { id = "smelter", units = new[] { 3, 2 }, progress = new[] { -1f, 2.5f } } },
            lastTip = 4,
            minionsLastNight = 9,
            benchAnnounced = true,
        };

        [Test]
        public void RoundTrip_EveryFieldSurvives()
        {
            var a = Full();
            Assert.IsFalse(SaveStore.Exists);
            SaveStore.Write(a);
            Assert.IsTrue(SaveStore.Exists);

            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual(SaveStore.Version, b.version);
            Assert.AreEqual("Full", b.edition);
            Assert.AreEqual(18446744073709551557UL, b.Seed);
            Assert.AreEqual(7, b.nextNight);
            Assert.AreEqual(1234.5, b.playSeconds);
            Assert.IsTrue(b.tutorialDone);
            CollectionAssert.AreEqual(a.walletCurrent, b.walletCurrent);
            CollectionAssert.AreEqual(a.walletLifetime, b.walletLifetime);
            Assert.AreEqual(2, b.nodes.Count);
            Assert.AreEqual("Upgrade_B_2", b.nodes[1].id);
            Assert.AreEqual(1, b.nodes[1].level);
            Assert.AreEqual("Grave_Shallow", b.pity[0].graveType);
            Assert.AreEqual(0.43f, b.pity[0].chance);
            CollectionAssert.AreEqual(a.brokenTrees, b.brokenTrees);
            Assert.AreEqual("Loot_Coin", b.kept[0].loot);
            Assert.AreEqual(-7.75f, b.kept[0].z);
            Assert.AreEqual(1.25f, b.kept[0].x);
            Assert.AreEqual(0.5f, b.kept[0].y);
            Assert.IsTrue(b.kept[0].still);
            Assert.AreEqual("smelter", b.stations[0].id);
            CollectionAssert.AreEqual(new[] { 3, 2 }, b.stations[0].units);
            CollectionAssert.AreEqual(new[] { -1f, 2.5f }, b.stations[0].progress);
            Assert.AreEqual(4, b.lastTip);
            Assert.AreEqual(9, b.minionsLastNight);
            Assert.IsTrue(b.benchAnnounced, "the bulk-order flag round-trips");
            Assert.IsFalse(new SaveData().benchAnnounced, "an older save without the field reads false");
        }

        /// <summary>Powers (piece 2, Task 9): the first-use prompts already used are saved; an older version-2 save has no such field and reads an empty list.</summary>
        [Test]
        public void PromptsUsed_RoundTrips_OldV2SaveReadsEmpty()
        {
            var a = Full();
            a.promptsUsed = new List<string> { "prompt.raise", "prompt.cast.axe" };
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            CollectionAssert.AreEqual(a.promptsUsed, b.promptsUsed, "the used prompts round-trip, in order");
            Assert.AreEqual(SaveStore.Version, b.version, "no version bump for the new field");

            // An older save: today's JSON with the new key cut out.
            string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(a), @"""promptsUsed"":\[[^\]]*\],?", "");
            Assert.IsFalse(json.Contains("promptsUsed"), json);
            File.WriteAllText(Path.Combine(_dir, "save.json"), json);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var old));
            Assert.IsNotNull(old.promptsUsed);
            Assert.AreEqual(0, old.promptsUsed.Count, "an old save reads an empty list");
            Assert.AreEqual(0, new SaveData().promptsUsed.Count);

            // A Skip save starts the prompts over with everything else.
            GraveyardShift.Gameplay.Save.RunSaver.MakeSkipSave(a);
            Assert.AreEqual(0, a.promptsUsed.Count);
        }

        /// <summary>
        /// Final review (M2): the newsletter's welcomed minion types are their own field, <c>hiredTypes</c>, keyed on
        /// <c>1 &lt;&lt; (int)MinionRole</c>; <c>minionsLastNight</c> is no longer a mask. An older save without the field
        /// reads 0 (the next report welcomes the owned types once), and a Skip save starts it over.
        /// </summary>
        [Test]
        public void HiredTypes_RoundTrips_OldSaveReadsZero()
        {
            var a = Full();
            int mask = (1 << (int)GraveyardShift.Gameplay.Minions.MinionRole.Hauler) | (1 << (int)GraveyardShift.Gameplay.Minions.MinionRole.Carpenter);
            a.hiredTypes = mask;
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual(mask, b.hiredTypes, "the welcomed types round-trip");
            Assert.AreEqual(9, b.minionsLastNight, "the old field is left alone");
            Assert.AreEqual(SaveStore.Version, b.version, "no version bump for the new field");

            // An older save: today's JSON with the new key cut out.
            string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(a), @"""hiredTypes"":-?\d+,?", "");
            Assert.IsFalse(json.Contains("hiredTypes"), json);
            File.WriteAllText(Path.Combine(_dir, "save.json"), json);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var old));
            Assert.AreEqual(0, old.hiredTypes, "an old save reads 0: the owned types are welcomed once");
            Assert.AreEqual(0, new SaveData().hiredTypes);

            GraveyardShift.Gameplay.Save.RunSaver.MakeSkipSave(a);
            Assert.AreEqual(0, a.hiredTypes, "a Skip save starts the welcomes over");
        }

        [Test]
        public void PlayerNameAndGaryGreeted_RoundTrip()
        {
            var a = Full();
            a.playerName = "Sam Ray";
            a.garyGreeted = true;
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual("Sam Ray", b.playerName);
            Assert.IsTrue(b.garyGreeted);
        }

        [Test]
        public void OldSaveWithoutName_ReadsAsDefault()
        {
            // A save from before the name existed: today's JSON with the two new keys cut out.
            var a = Full();
            a.version = SaveStore.Version;
            string json = JsonUtility.ToJson(a).Replace("\"playerName\":\"\",", "").Replace("\"garyGreeted\":false,", "");
            Assert.IsFalse(json.Contains("playerName"), json);
            File.WriteAllText(Path.Combine(_dir, "save.json"), json);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(GraveyardShift.Core.Onboarding.PlayerName.Default,
                GraveyardShift.Core.Onboarding.PlayerName.Sanitize(d.playerName));
            Assert.IsFalse(d.garyGreeted);
        }

        [Test]
        public void NewOnboardingSave_IsASkipSave()
        {
            var d = Full();
            d.tutorialDone = false;
            d.playerName = "Sam";
            GraveyardShift.Gameplay.Save.RunSaver.MakeSkipSave(d);
            Assert.IsTrue(d.tutorialDone);
            Assert.AreEqual(1, d.nextNight);
            Assert.AreEqual(0, d.nodes.Count);
            Assert.AreEqual("Sam", d.playerName);
            foreach (double v in d.walletCurrent) Assert.AreEqual(0.0, v);
            foreach (double v in d.walletLifetime) Assert.AreEqual(0.0, v);
            Assert.AreEqual(ResourceSet.Count, d.walletCurrent.Length);
            Assert.IsFalse(d.benchAnnounced, "a Skip save starts the contract over");
        }

        /// <summary>Owner, 2026-11-22: a Skip run owns Your Apprenticeship, so a Skip save holds it and nothing else.</summary>
        [Test]
        public void SkipSave_OwnsYourApprenticeship_AndNothingElse()
        {
            var app = UnityEngine.ScriptableObject.CreateInstance<GraveyardShift.Data.UpgradeDef>();
            app.name = "Upgrade_Apprenticeship";
            app.costsEverythingHeld = true;
            try
            {
                var d = Full();
                d.tutorialDone = false;
                Assert.Greater(d.nodes.Count, 0);
                GraveyardShift.Gameplay.Save.RunSaver.MakeSkipSave(d, app);
                Assert.IsTrue(d.tutorialDone);
                Assert.AreEqual(1, d.nextNight);
                Assert.AreEqual(1, d.nodes.Count, "only Your Apprenticeship");
                Assert.AreEqual("Upgrade_Apprenticeship", d.nodes[0].id);
                Assert.AreEqual(1, d.nodes[0].level);
                foreach (double v in d.walletCurrent) Assert.AreEqual(0.0, v, "wallet zero");
                foreach (double v in d.walletLifetime) Assert.AreEqual(0.0, v, "lifetime zero");
            }
            finally { UnityEngine.Object.DestroyImmediate(app); }
        }

        [Test]
        public void Missing_IsNone()
        {
            Assert.AreEqual(LoadResult.None, SaveStore.TryRead(out var d));
            Assert.IsNull(d);
        }

        [Test]
        public void Corrupt_IsSetAside_NotDeleted()
        {
            File.WriteAllBytes(Path.Combine(_dir, "save.json"), new byte[] { 0xFF, 0x00, 0x13, 0x37, 0xAB, 0xCD });
            Assert.AreEqual(LoadResult.SetAside, SaveStore.TryRead(out var d));
            Assert.IsNull(d);
            Assert.AreEqual(1, BadFiles().Length, "the bad file is kept");
            Assert.IsFalse(SaveStore.Exists);
            Assert.AreEqual(LoadResult.None, SaveStore.TryRead(out _));
        }

        [Test]
        public void SaveStore_RejectsAVersion1Save()
        {
            Assert.AreEqual(2, SaveStore.Version, "the core-loop rebuild is save version 2");
            var a = Full();
            a.version = 1;
            File.WriteAllText(Path.Combine(_dir, "save.json"), JsonUtility.ToJson(a));
            Assert.IsFalse(SaveStore.IsLoadable(a), "a version 1 save is not loadable");
            Assert.AreEqual(LoadResult.TooOld, SaveStore.TryRead(out var d));
            Assert.IsNull(d);
            Assert.IsTrue(SaveStore.Exists, "an old save is left on disk, not set aside, so the title can say why Continue is gone");
            Assert.AreEqual(0, BadFiles().Length);

            a.version = SaveStore.Version;
            Assert.IsTrue(SaveStore.IsLoadable(a));
        }

        [Test]
        public void Save_RoundTripsRankMarksAndTheOrder()
        {
            var a = Full();
            a.rank = 3;
            a.marks = 2;
            a.orderBonus = 700.0;
            a.order = new[]
            {
                new OrderLineSave { material = (int)GraveyardShift.Core.Orders.MaterialKind.Ingot, wanted = 12, delivered = 5.5 },
                new OrderLineSave { material = (int)GraveyardShift.Core.Orders.MaterialKind.Nails, wanted = 8, delivered = 0 },
            };
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual(3, b.rank);
            Assert.AreEqual(2, b.marks);
            Assert.AreEqual(700.0, b.orderBonus);
            Assert.AreEqual(2, b.order.Length);
            Assert.AreEqual((int)GraveyardShift.Core.Orders.MaterialKind.Ingot, b.order[0].material);
            Assert.AreEqual(12.0, b.order[0].wanted);
            Assert.AreEqual(5.5, b.order[0].delivered);
            Assert.AreEqual((int)GraveyardShift.Core.Orders.MaterialKind.Nails, b.order[1].material);
            Assert.AreEqual(8.0, b.order[1].wanted);
        }

        [Test]
        public void Save_WithoutAnOrder_ReadsAsNoOrder()
        {
            var a = Full();
            a.order = null;
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.IsNotNull(b.order);
            Assert.AreEqual(0, b.order.Length);
            Assert.AreEqual(0, b.rank);
            Assert.AreEqual(0, b.marks);
        }

        [Test]
        public void NewerVersion_IsSetAside()
        {
            var a = Full();
            a.version = SaveStore.Version + 1;
            File.WriteAllText(Path.Combine(_dir, "save.json"), JsonUtility.ToJson(a));
            Assert.AreEqual(LoadResult.SetAside, SaveStore.TryRead(out var d));
            Assert.IsNull(d);
            Assert.AreEqual(1, BadFiles().Length);
            Assert.IsFalse(SaveStore.Exists);
        }

        [Test]
        public void Write_IsAtomic()
        {
            // A crash mid-write leaves a half-written .tmp next to the real save.
            SaveStore.Write(Full());
            File.WriteAllText(Path.Combine(_dir, "save.json.tmp"), "{ \"version\": 2, \"edi");
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(7, d.nextNight);

            // The next write overwrites the stray .tmp and leaves none behind.
            var next = Full(); next.nextNight = 8;
            SaveStore.Write(next);
            Assert.IsFalse(File.Exists(Path.Combine(_dir, "save.json.tmp")));
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out d));
            Assert.AreEqual(8, d.nextNight);

            // The same with no save yet.
            SaveStore.Delete();
            File.WriteAllText(Path.Combine(_dir, "save.json.tmp"), "garbage");
            Assert.AreEqual(LoadResult.None, SaveStore.TryRead(out _));
            SaveStore.Write(Full());
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out _));
        }

        [Test]
        public void Write_ReturnsTrueOnSuccess()
        {
            Assert.IsTrue(SaveStore.Write(Full()));
        }

        [Test]
        public void Write_LockedSave_ReturnsFalse_KeepsTheGoodSave()
        {
            SaveStore.Write(Full());
            var path = Path.Combine(_dir, "save.json");
            string before = File.ReadAllText(path);
            var next = Full(); next.nextNight = 99;
            bool ok;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("SaveStore"));
                ok = SaveStore.Write(next);
            }
            Assert.IsFalse(ok);
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(7, d.nextNight);
            // Once the lock is gone the next write goes through over any stray .tmp.
            Assert.IsTrue(SaveStore.Write(next));
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out d));
            Assert.AreEqual(99, d.nextNight);
        }

        [Test]
        public void TryRead_TransientReadFailure_LeavesTheGoodSaveAlone()
        {
            SaveStore.Write(Full());
            var path = Path.Combine(_dir, "save.json");
            string before = File.ReadAllText(path);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("SaveStore"));
                Assert.AreEqual(LoadResult.None, SaveStore.TryRead(out var d), "a locked file is not a bad file");
                Assert.IsNull(d);
            }
            Assert.IsTrue(File.Exists(path));
            Assert.AreEqual(before, File.ReadAllText(path));
            Assert.AreEqual(0, BadFiles().Length, "nothing set aside");
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var again), "released: the save reads");
            Assert.AreEqual(7, again.nextNight);
        }

        [Test]
        public void Write_UnwritableFolder_ReturnsFalse_DoesNotThrow()
        {
            var file = Path.Combine(_dir, "iamafile");
            File.WriteAllText(file, "x");
            SaveStore.PathOverride = Path.Combine(file, "sub"); // its parent is a file
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("SaveStore"));
            bool ok = true;
            Assert.DoesNotThrow(() => ok = SaveStore.Write(Full()));
            Assert.IsFalse(ok);
        }

        static readonly string[] WrongShapes =
        {
            "{}",
            "{\"nextNight\":3,\"seed\":\"5\",\"walletCurrent\":[1,2,3],\"walletLifetime\":[1,2,3]}", // no version
            "{\"version\":0,\"nextNight\":3,\"seed\":\"5\",\"walletCurrent\":[1,2,3],\"walletLifetime\":[1,2,3]}",
            "{\"version\":2,\"nextNight\":0,\"seed\":\"5\",\"walletCurrent\":[1,2,3],\"walletLifetime\":[1,2,3]}",
            "{\"version\":2,\"nextNight\":3,\"seed\":\"abc\",\"walletCurrent\":[1,2,3],\"walletLifetime\":[1,2,3]}",
            "{\"version\":2,\"nextNight\":3,\"seed\":\"5\",\"walletCurrent\":[1,2],\"walletLifetime\":[1,2,3]}",
            "{\"version\":2,\"nextNight\":3,\"seed\":\"5\",\"walletCurrent\":[1,2,3],\"walletLifetime\":[]}",
            "",
        };

        [TestCaseSource(nameof(WrongShapes))]
        public void WrongShape_IsSetAside(string json)
        {
            File.WriteAllText(Path.Combine(_dir, "save.json"), json);
            Assert.AreEqual(LoadResult.SetAside, SaveStore.TryRead(out var d));
            Assert.IsNull(d);
            Assert.AreEqual(1, BadFiles().Length, "the bad file is kept");
            Assert.IsFalse(SaveStore.Exists);
        }

        [Test]
        public void MinimalValidSave_ReadsOk()
        {
            // Absent lists and stations are fine: they read as empty.
            File.WriteAllText(Path.Combine(_dir, "save.json"),
                "{\"version\":2,\"nextNight\":1,\"seed\":\"5\",\"walletCurrent\":[0,0,0],\"walletLifetime\":[0,0,0]}");
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.IsNotNull(d.nodes);
            Assert.IsNotNull(d.kept);
            Assert.IsNotNull(d.stations);
        }

        /// <summary>Crafting stations (piece 3): every station's units and progress survive a write and read, by id.</summary>
        [Test]
        public void Stations_RoundTrip()
        {
            var a = Full();
            a.stations = new[]
            {
                new StationSave { id = "kiln", units = new[] { 1 }, progress = new[] { 0.25f } },
                new StationSave { id = "smelter", units = new[] { 3, 2 }, progress = new[] { -1f, 0.5f } },
                new StationSave { id = "sawmill", units = new[] { 2 }, progress = new[] { -1f, -1f } },
                new StationSave { id = "nailpress", units = new[] { 0 }, progress = new[] { -1f } },
                new StationSave { id = "bench", units = new[] { 2, 4 }, progress = new[] { 0.4f, -1f } },
            };
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual(5, b.stations.Length);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(a.stations[i].id, b.stations[i].id);
                CollectionAssert.AreEqual(a.stations[i].units, b.stations[i].units, a.stations[i].id);
                CollectionAssert.AreEqual(a.stations[i].progress, b.stations[i].progress, a.stations[i].id);
            }
        }

        /// <summary>A save naming a station this build does not have still loads; no station answers to the id, so it is ignored.</summary>
        [Test]
        public void UnknownStationId_IsIgnored()
        {
            var a = Full();
            a.stations = new[]
            {
                new StationSave { id = "teleporter", units = new[] { 9 }, progress = new[] { 0.5f } },
                new StationSave { id = null },
            };
            SaveStore.Write(a);
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var b));
            Assert.AreEqual(2, b.stations.Length);
            Assert.IsNotNull(b.stations[1].units, "a missing array reads as empty");
            // The load path: every entry is looked up by id; one no station answers to is skipped without a throw.
            var asked = new List<string>();
            Assert.DoesNotThrow(() => GraveyardShift.Gameplay.Save.RunSaver.RestoreStations(b.stations, id => { asked.Add(id); return null; }));
            CollectionAssert.AreEqual(new[] { "teleporter" }, asked, "the unknown id is looked up, the entry with no id is skipped");
            Assert.DoesNotThrow(() => GraveyardShift.Gameplay.Save.RunSaver.RestoreStations(null, id => null), "a save with no stations loads");
        }

        [Test]
        public void Delete_RemovesTheSave()
        {
            SaveStore.Write(Full());
            SaveStore.Delete();
            Assert.IsFalse(SaveStore.Exists);
        }

        [Test]
        public void Wallet_Restore_KeepsLifetimeForTheWin()
        {
            var w = new Wallet();
            int changed = 0;
            w.Add(Resource.Power, 5);
            w.Changed += () => changed++;
            w.Restore(new ResourceSet(10, 20, 30), new ResourceSet(1000, 200, 300));
            Assert.AreEqual(1, changed);
            Assert.AreEqual(10, w.Get(Resource.Power));
            Assert.AreEqual(30, w.Get(Resource.Wood));
            Assert.AreEqual(1000, w.LifetimeEarned(Resource.Power));
            Assert.IsTrue(w.EarnedThisNight.IsZero);
            w.Add(Resource.Power, 1);
            Assert.AreEqual(1001, w.LifetimeEarned(Resource.Power));
        }

        [Test]
        public void PityRoll_SetChance_IsClamped()
        {
            var p = new PityRoll(0.1f, 0.05f, 0.6f);
            p.SetChance(0.3f); Assert.AreEqual(0.3f, p.CurrentChance);
            p.SetChance(5f); Assert.AreEqual(0.6f, p.CurrentChance);
            p.SetChance(-1f); Assert.AreEqual(0.1f, p.CurrentChance);
        }

        T Make<T>(string name) where T : ScriptableObject
        {
            var o = ScriptableObject.CreateInstance<T>(); o.name = name; _made.Add(o); return o;
        }

        GraveTypeDef GraveWithGoods()
        {
            var bone = Make<LootDef>("Bone");
            var coin = Make<LootDef>("Coin");
            var key = Make<LootDef>("Key");
            var g = Make<GraveTypeDef>("Grave_Test");
            g.remainsTable = new[] { new LootEntry { loot = bone, weight = 1f } };
            g.goodsTable = new[] { new LootEntry { loot = coin, weight = 1f }, new LootEntry { loot = key, weight = 2f } };
            g.goodsRolls = 2; g.goodsChance = 0.15f; g.goodsPityStep = 0.1f;
            return g;
        }

        static string Rolls(GraveLootRoller r, GraveTypeDef g, RngStream rng, int n)
        {
            var sb = new System.Text.StringBuilder();
            var into = new List<LootDef>();
            for (int i = 0; i < n; i++)
            {
                into.Clear();
                r.Roll(g, rng, into);
                sb.Append(string.Join("+", into.Select(l => l.name))).Append(';');
            }
            return sb.ToString();
        }

        [Test]
        public void Pity_RestoredChanceRollsTheSame()
        {
            var g = GraveWithGoods();
            var original = new GraveLootRoller();
            Rolls(original, g, new RngStream(7), 6); // builds up some pity
            var captured = original.CapturePity();
            Assert.AreEqual(1, captured.Count);
            Assert.AreSame(g, captured[0].type);
            Assert.Greater(captured[0].chance, g.goodsChance, "some pity has built up, or the test proves nothing");

            var restored = new GraveLootRoller(); // never rolled: the counter must be created by the restore
            foreach (var (type, chance) in captured) restored.RestorePity(type, chance);

            Assert.AreEqual(Rolls(original, g, new RngStream(99), 50), Rolls(restored, g, new RngStream(99), 50));
        }

        [Test]
        public void Clock_RestoreNightIndex_NextNightIsPlusOne()
        {
            var c = new NightClock();
            c.RestoreNightIndex(4);
            c.EnterDay();
            c.BeginNight(60f);
            Assert.AreEqual(5, c.NightIndex);

            var started = new NightClock();
            started.EnterDay();
            Assert.Throws<InvalidOperationException>(() => started.RestoreNightIndex(2));
        }

        [Test]
        public void Smelter_RestoreKeepsStockAndProgress()
        {
            var a = new StationCore(StationRecipes.Smelter) { Accepting = true, Slots = 2 };
            for (int i = 0; i < 5; i++) a.TryAdd(MaterialKind.Ore, 1);
            a.TryAdd(MaterialKind.Charcoal, 1); a.TryAdd(MaterialKind.Charcoal, 1); // 2 charcoal = 4 fuel units
            a.Tick(2f, 1f); // two jobs under way, 2 s in
            var (units, progress) = a.Capture();
            Assert.AreEqual(3, units[0], "ore left");
            Assert.AreEqual(2, units[1], "fuel units left");
            Assert.AreEqual(2, a.Busy);

            var b = new StationCore(StationRecipes.Smelter) { Accepting = true, Slots = 2 };
            b.Restore(units, progress);
            Assert.AreEqual(3, b.Units(0));
            Assert.AreEqual(2, b.Units(1));
            Assert.AreEqual(2, b.Busy);

            // Same progress: both finish their first two ingots on the same tick, and the rest follow alike.
            int da = 0, db = 0;
            for (int i = 0; i < 40; i++) { da += a.Tick(0.5f, 1f); db += b.Tick(0.5f, 1f); Assert.AreEqual(da, db, "tick " + i); }
            Assert.AreEqual(4, da);

            // The captured array is a copy.
            progress[0] = 99f;
            Assert.AreNotEqual(99f, a.Capture().progress[0]);
        }
    }
}
