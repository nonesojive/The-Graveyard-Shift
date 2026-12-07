using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.Gameplay.Smelting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The one save slot in the real scene (title/save/options Task 3): a run is captured in the Day, restored into a
    /// freshly loaded Graveyard scene, and written at the end of a night, after a purchase by day and at once for a new
    /// shift. A continued run plays the same next night as one that never stopped.
    /// </summary>
    public class SaveSceneTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_save_scene_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
        }

        // ───────────────────────────── helpers ─────────────────────────────

        static UpgradeDef Node(GameSession s, string assetName)
        {
            var def = s.Config.upgrades.FirstOrDefault(u => u != null && u.name == assetName);
            Assert.IsNotNull(def, $"no node {assetName}");
            return def;
        }

        /// <summary>One station's entry in a save by its def id, or null.</summary>
        static StationSave StationOf(SaveData d, string id) => d.stations?.FirstOrDefault(x => x != null && x.id == id);

        static SaveData ReadSave()
        {
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d), "a readable save is there");
            return d;
        }

        static string RawSave() => File.ReadAllText(Path.Combine(SaveStore.PathOverride, "save.json"));

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        static void PlayerOnTheLawn()
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        /// <summary>Walk up to the mailman, take the paper, file it away: Day.</summary>
        static IEnumerator ReadTheReport(NightController night)
        {
            var mailman = Object.FindFirstObjectByType<Mailman>();
            Assert.IsNotNull(mailman);
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsTrue(night.TakeReport());
            night.CloseReport();
            Assert.AreEqual(NightPhase.Day, GameSession.Current.Clock.Phase);
        }

        static IEnumerable<Breakable> YardTrees() =>
            GameObject.Find("Graveyard/YardCore/Decor").GetComponentsInChildren<Breakable>(true);

        static LootDef Bones() => LateGameSetup.FindLoot("Loot_Bones");

        static string V(Vector3 p) => $"({p.x:F2},{p.y:F2},{p.z:F2})";

        /// <summary>
        /// Night 2's fingerprint without minions: what the generator lays out (each grave's type and spot, each
        /// breakable's spot), where the kept loot comes back, and the loot each grave holds, dug in the generator's
        /// order (the loot stream is drawn grave by grave as each is first dug).
        /// </summary>
        internal static IEnumerator Fingerprint(NightController night, List<string> into)
        {
            var s = GameSession.Current;
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            into.Add($"night {s.Clock.NightIndex} seed {s.Run.Seed}");
            foreach (var g in gen.Spawned) into.Add($"grave {g.Type.name} {V(g.transform.position)}");
            foreach (var n in gen.SpawnedNodes) into.Add($"node {n.Label} {V(n.transform.position)}");
            foreach (var p in LootPickup.Loose) into.Add($"kept {p.Item.Def.name} {V(p.transform.position)}");
            // The summons play over the first second or two; graves can't be dug until they are done.
            for (float t = 0f; t < 6f && gen.Spawned.Any(g => g != null && !g.IsDiggable && g.State != GraveState.Empty); t += Time.deltaTime)
                yield return null;
            yield return Wait(0.5f);
            // Workable things once every summon has started (yard trees still standing, crosses, nodes).
            foreach (var b in WorkRegistry.Breakables.OrderBy(b => b.transform.position.x).ThenBy(b => b.transform.position.z))
                into.Add($"breakable {b.Label} {V(b.transform.position)}");
            foreach (var g in gen.Spawned)
            {
                var before = new HashSet<LootPickup>(LootPickup.Loose);
                for (int k = 0; k < 50 && g.IsDiggable; k++) g.ApplyDig(10f, 1f);
                var got = LootPickup.Loose.Where(p => !before.Contains(p)).Select(p => p.Item.Def.name).OrderBy(n => n);
                into.Add($"dug {g.name}: {string.Join(",", got)}");
            }
            into.Add($"lifetime power {s.Wallet.LifetimeEarned(Resource.Power)}");
        }

        static string Levels(GameSession s) =>
            string.Join(";", s.Config.upgrades.Where(u => u != null && s.Upgrades.LevelOf(u) > 0).Select(u => u.Id + "=" + s.Upgrades.LevelOf(u)));

        static string WalletLine(GameSession s)
        {
            var w = s.Wallet;
            return $"{w.Get(Resource.Power)}/{w.Get(Resource.Metal)}/{w.Get(Resource.Wood)} life " +
                   $"{w.LifetimeEarned(Resource.Power)}/{w.LifetimeEarned(Resource.Metal)}/{w.LifetimeEarned(Resource.Wood)}";
        }

        // ───────────────────────────── tests ─────────────────────────────

        /// <summary>Review Focus 1: Continue plays the same night 2 as a run that never stopped.</summary>
        [UnityTest]
        public IEnumerator Continue_NextNightIsIdentical()
        {
            RunRequest.StartNew(12345);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.AreEqual(12345UL, s.Run.Seed);
            // The Ledger (kept loot) is part of what night 2 depends on.
            s.Upgrades.SetLevel(Node(s, "Upgrade_NightWatchmansLedger"), 1);

            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            yield return Wait(3f);
            LateGameSetup.BreakHalf(new LateGameSetup.Result());
            yield return Wait(3f);
            night.EndNight();
            Assert.Greater(LootPickup.Kept.Count, 0, "the Ledger kept some loot for night 2");
            yield return ReadTheReport(night);

            foreach (Resource r in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(r, 1000);
            // A purchase by day (core-loop web, 2026-12-04: the yard's land nodes and districts are out of the web, so a
            // Mana node): it opens through an owned neighbour and is bought with Power.
            var well = Node(s, "Upgrade_DeepWell");
            foreach (var p in well.prerequisites) s.Upgrades.SetLevel(p.upgrade, 1);
            s.Upgrades.SetLevel(well.links[0], 1);
            Assert.IsTrue(s.Upgrades.TryPurchase(well), "Deep Well I");
            RunSaver.Save();
            var saved = ReadSave();
            Assert.AreEqual(2, saved.nextNight);
            string levels = Levels(s), wallet = WalletLine(s);
            var broken = YardTrees().Where(b => b.Broken).Select(RunSaver.TreeId).OrderBy(x => x).ToList();
            Assert.Greater(broken.Count, 0, "night 1 broke some yard trees");

            var a = new List<string>();
            yield return Fingerprint(night, a);

            RunRequest.Continue(saved);
            yield return ClockOffTests.LoadScene();
            s = GameSession.Current;
            night = Object.FindFirstObjectByType<NightController>();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "Continue starts in the Day");
            Assert.IsNull(Object.FindFirstObjectByType<Mailman>(), "no mailman on Continue");
            Assert.AreEqual(levels, Levels(s), "owned levels");
            Assert.AreEqual(wallet, WalletLine(s), "wallet");
            CollectionAssert.AreEqual(broken, YardTrees().Where(b => b.Broken).Select(RunSaver.TreeId).OrderBy(x => x).ToList(), "broken trees");

            var b2 = new List<string>();
            yield return Fingerprint(night, b2);
            int plots = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Districts.DistrictMap>().Layout.District("StartYard").plots.Count; // the yard digs its layout plots (six, piece 4)
            Assert.Greater(plots, 0);
            Assert.AreEqual(plots, a.Count(l => l.StartsWith("grave ")), "every yard plot holds a grave");
            Assert.Greater(a.Count(l => l.StartsWith("kept ")), 0, "kept loot");
            CollectionAssert.AreEqual(a, b2, "night 2 after Continue:\n" + string.Join("\n", b2) + "\n\nnever stopped:\n" + string.Join("\n", a));
        }

        static string PaperText(NewsletterIssue issue) =>
            string.Join("\n--\n", issue.Sections.Select(x => x.Heading + ": " + x.Body));

        /// <summary>
        /// Task 8 review: the bulk-order announcement is part of what a night reads (its branch makes no rng draw), so it is saved.
        /// Announce on night 1 with nothing shipped (Contract 0), save, Continue: night 2's paper is the one a run that never
        /// stopped prints, and the order is not announced twice.
        /// </summary>
        [UnityTest]
        public IEnumerator BenchAnnounced_SurvivesContinue_EvenWithNothingShipped()
        {
            RunRequest.StartNew(777);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.AreEqual(0, s.Contract);
            // Night 1's paper is the onboarding message, so the bench comes after it (the real order: bought in a Day).
            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
            yield return ReadTheReport(night);
            s.Upgrades.SetLevel(Node(s, "Upgrade_CoffinBench"), 1);

            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
            StringAssert.Contains("bulk order", PaperText(night.LastIssue), "the bench's first night announces the order");
            Assert.IsTrue(night.BenchAnnounced);
            yield return ReadTheReport(night);
            RunSaver.Save();
            var saved = ReadSave();
            Assert.IsTrue(saved.benchAnnounced, "the flag is saved");
            Assert.AreEqual(0, saved.contract);

            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
            string unbroken = PaperText(night.LastIssue);
            StringAssert.DoesNotContain("bulk order", unbroken, "announced once");

            RunRequest.Continue(saved);
            yield return ClockOffTests.LoadScene();
            night = Object.FindFirstObjectByType<NightController>();
            Assert.IsTrue(night.BenchAnnounced, "the flag came back");
            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
            Assert.AreEqual(unbroken, PaperText(night.LastIssue), "the continued night 2's paper is the unbroken run's");
        }

        [UnityTest]
        public IEnumerator New_WritesASaveAtOnce()
        {
            Assert.IsFalse(SaveStore.Exists);
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(NightPhase.Day, GameSession.Current.Clock.Phase);
            Assert.IsTrue(SaveStore.Exists, "a new shift is saved at once");
            var d = ReadSave();
            Assert.AreEqual(1, d.nextNight);
            Assert.AreEqual(Edition.Current.ToString(), d.edition);
            Assert.AreEqual(GameSession.Current.Run.Seed, d.Seed);
            // Nothing bought but Your Apprenticeship, which a run that skips the onboarding owns from the start (2026-11-22).
            Assert.AreEqual(1, d.nodes.Count);
            Assert.AreEqual(GameSession.Current.Config.Apprenticeship.Id, d.nodes[0].id);
        }

        [UnityTest]
        public IEnumerator NewOnboarding_WritesASkipSaveAtOnce()
        {
            RunRequest.StartNew(onboard: true);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            Assert.IsTrue(s.Onboarding);
            Assert.IsFalse(s.TutorialDone);
            var d = ReadSave();
            Assert.IsTrue(d.tutorialDone, "quitting mid-Night 0 then Continue equals Skip");
            Assert.AreEqual(1, d.nextNight);
            Assert.AreEqual(1, d.nodes.Count, "a Skip save owns Your Apprenticeship");
            Assert.AreEqual(s.Config.Apprenticeship.Id, d.nodes[0].id);
            Assert.AreEqual(0, s.Upgrades.LevelOf(s.Config.Apprenticeship), "the live onboarding run has not bought it yet");
            Assert.AreEqual(GraveyardShift.Core.Onboarding.PlayerName.Default, d.playerName);
        }

        [UnityTest]
        public IEnumerator QuitMidNight_WritesNothing()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            string before = RawSave();
            Assert.AreEqual(1, ReadSave().nextNight);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            // A purchase mid-night (not possible at the counter, but the hook must not save outside the Day).
            s.Wallet.Add(Resource.Power, 1000);
            RunSaver.Save();
            yield return ClockOffTests.LoadScene(); // Return to Menu / Quit mid-night: nothing is written
            Assert.AreEqual(before, RawSave(), "the save is untouched");
            Assert.AreEqual(1, ReadSave().nextNight);
        }

        [UnityTest]
        public IEnumerator Ledger_KeptLootSurvivesContinue()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Upgrades.SetLevel(Node(s, "Upgrade_NightWatchmansLedger"), 1);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            var still = LootPickup.SpawnBuried(new LootItem(Bones()), lawn, Quaternion.identity);
            still.Unbury();
            var bobbing = LootPickup.Spawn(new LootItem(Bones()), lawn + new Vector3(1.5f, 0.5f, 0f), lawn + new Vector3(1.5f, 0f, 0f));
            yield return Wait(1f); // it lands
            var stillAt = still.transform.position;
            var bobAt = bobbing.transform.position;
            night.EndNight(); // writes the save
            Assert.AreEqual(2, LootPickup.Kept.Count);

            var d = ReadSave();
            Assert.AreEqual(2, d.nextNight);
            Assert.AreEqual(2, d.kept.Count);
            Assert.IsTrue(d.kept.All(k => k.loot == "Loot_Bones"));
            Assert.AreEqual(1, d.kept.Count(k => k.still));

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(2, LootPickup.Kept.Count, "both pieces wait through the Day");
            Assert.IsTrue(LootPickup.Kept.All(p => !p.gameObject.activeSelf), "hidden by day");
            Assert.AreEqual(0, LootPickup.Loose.Count);
            night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.AreEqual(0, LootPickup.Kept.Count);
            Assert.AreEqual(2, LootPickup.Loose.Count, "both back as loose loot");
            var at = LootPickup.Loose.Select(p => p.transform.position).ToList();
            Assert.IsTrue(at.Any(p => Vector3.Distance(p, stillAt) < 1e-3f), "the still piece is where it lay");
            Assert.IsTrue(at.Any(p => Vector3.Distance(p, bobAt) < 1e-3f), "the other piece is where it lay");
            Assert.IsTrue(LootPickup.Loose.All(p => p.IsCollectable));
        }

        [UnityTest]
        public IEnumerator BankedCoals_SmelterQueueSurvivesContinue()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Upgrades.SetLevel(Node(s, "Upgrade_BuildSmelter"), 1);
            s.Upgrades.SetLevel(Node(s, "Upgrade_BankedCoals"), 1);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            yield return null;
            var sm = Smelter.Active;
            Assert.IsTrue(sm.Built);
            for (int i = 0; i < 3; i++) Assert.IsTrue(sm.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Ore, 1));
            Assert.IsTrue(sm.Core.TryAdd(GraveyardShift.Core.Orders.MaterialKind.Charcoal, 1)); // 2 fuel units
            sm.Core.Tick(2f, 1f); // one smelt under way
            night.EndNight(); // Banked Coals keeps it; the save is written
            var (units, crucibles) = sm.Core.Capture();
            int ore = units[0], fuel = units[1];
            Assert.Greater(ore, 0);

            var d = ReadSave();
            var saved = StationOf(d, "smelter");
            Assert.IsNotNull(saved, "the smelter is in the save");
            Assert.AreEqual(ore, saved.units[0]);
            Assert.AreEqual(fuel, saved.units[1]);
            CollectionAssert.AreEqual(crucibles, saved.progress);

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            sm = Smelter.Active;
            var after = sm.Core.Capture();
            Assert.AreEqual(ore, after.units[0]);
            Assert.AreEqual(fuel, after.units[1]);
            CollectionAssert.AreEqual(crucibles, after.progress);
            Assert.IsTrue(sm.Built, "the furnace is up by day");
        }

        /// <summary>Lumber Stockpile keeps the bench's leftovers: 2 planks on the table are saved and are still 2 after Continue.</summary>
        [UnityTest]
        public IEnumerator Continue_KeepsLeftoverUnits_WithTheKeepNode()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Upgrades.SetLevel(Node(s, "Upgrade_CoffinBench"), 1);
            s.Upgrades.SetLevel(Node(s, "Upgrade_LumberStockpile"), 1);
            yield return null;
            var bench = GraveyardShift.Gameplay.Coffins.CoffinBench.Active;
            bench.RestoreCore(new[] { 2, 0 }, new[] { -1f });
            Assert.AreEqual(2, bench.Core.Units(0), "two planks on the table");
            RunSaver.Save();
            var d = ReadSave();
            Assert.AreEqual(2, StationOf(d, "bench").units[0], "saved with the keep node");

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(2, GraveyardShift.Gameplay.Coffins.CoffinBench.Active.Core.Units(0), "still 2 planks");
        }

        /// <summary>Without the keep node nothing of the station is saved: Continue loads it empty.</summary>
        [UnityTest]
        public IEnumerator Continue_WithoutKeep_LoadsStationsEmpty()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Upgrades.SetLevel(Node(s, "Upgrade_CoffinBench"), 1);
            yield return null;
            var bench = GraveyardShift.Gameplay.Coffins.CoffinBench.Active;
            bench.RestoreCore(new[] { 2, 0 }, new[] { -1f });
            RunSaver.Save();
            var d = ReadSave();
            var saved = StationOf(d, "bench");
            Assert.IsNotNull(saved);
            Assert.IsTrue(saved.units.All(u => u == 0), "no keep node: no units saved");

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(0, GraveyardShift.Gameplay.Coffins.CoffinBench.Active.Core.Units(0), "the bench loads empty");
        }

        [UnityTest]
        public IEnumerator BrokenYardTree_StaysBrokenAfterContinue()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var trees = YardTrees().ToList();
            Assert.Greater(trees.Count, 0); // piece 4: one dead tree stands in the yard
            var ids = trees.Select(RunSaver.TreeId).ToList();
            Assert.IsTrue(ids.All(id => !string.IsNullOrEmpty(id)));
            Assert.AreEqual(ids.Count, ids.Distinct().Count(), "every yard tree has its own id: " + string.Join(", ", ids));

            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            var tree = trees[0];
            string id = RunSaver.TreeId(tree);
            for (int k = 0; k < 50 && tree.IsWorkable; k++) tree.ApplyWork(10f, 1f);
            Assert.IsTrue(tree.Broken);
            yield return Wait(1f);
            night.EndNight();
            CollectionAssert.AreEqual(new[] { id }, ReadSave().brokenTrees);

            RunRequest.Continue(ReadSave());
            yield return ClockOffTests.LoadScene();
            var after = YardTrees().ToDictionary(RunSaver.TreeId);
            Assert.IsTrue(after[id].Broken, "still broken");
            Assert.IsFalse(after[id].gameObject.activeSelf, "and gone from the yard");
            Assert.AreEqual(1, after.Values.Count(b => b.Broken), "the others stand");
            night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.IsFalse(WorkRegistry.Breakables.Contains(after[id]), "nobody can work it");
        }

        [UnityTest]
        public IEnumerator DirectLoad_IsAFreshRun()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            ulong first = s.Run.Seed;
            Assert.AreEqual(0, s.Clock.NightIndex);
            Assert.AreEqual(0d, s.Wallet.LifetimeEarned(Resource.Power));
            Assert.IsFalse(SaveStore.Exists, "opening the scene directly writes no save");
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
            yield return ReadTheReport(night);
            s.Wallet.Add(Resource.Power, 1000);
            s.Upgrades.TryPurchase(Node(s, "Upgrade_LongerNight"));
            RunSaver.Save();
            Assert.IsFalse(SaveStore.Exists, "a run without a request is never saved");

            yield return Wait(0.05f);
            yield return ClockOffTests.LoadScene();
            Assert.AreNotEqual(first, GameSession.Current.Run.Seed, "a random seed each time");
            Assert.AreEqual(0, GameSession.Current.Clock.NightIndex);
        }
    }
}
