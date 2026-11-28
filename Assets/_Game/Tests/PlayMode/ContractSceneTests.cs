using System.Collections;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>The Coffin Contract in the real scene (Task 2): crates ship their count, pay nothing, and carry it through the pool, the Ledger and the save.</summary>
    public class ContractSceneTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_contract_scene_" + System.Guid.NewGuid().ToString("N"));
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

        static LootDef Crate(GameSession s)
        {
            Assert.IsNotNull(s.Config.coffinCrate, "GameConfig.coffinCrate is assigned (run Create Default Content)");
            return s.Config.coffinCrate;
        }

        static void PlayerOnTheLawn()
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        [UnityTest]
        public IEnumerator CrateOnTheBase_ShipsItsCount_PaysNothing()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();

            int shipped = 0, deposits = 0;
            GameSession.CoffinsShipped += n => shipped += n;
            Portal.Deposited += (g, c, w) => { deposits++; Assert.IsTrue(g.IsZero, "a crate pays nothing"); };
            var before = (s.Wallet.Get(Resource.Power), s.Wallet.Get(Resource.Metal), s.Wallet.Get(Resource.Wood));
            var lifetime = s.Wallet.LifetimeEarned(Resource.Power) + s.Wallet.LifetimeEarned(Resource.Metal) + s.Wallet.LifetimeEarned(Resource.Wood);

            var at = Portal.Active.BaseCentre;
            var crate = LootPickup.Spawn(new LootItem(Crate(s)), at + Vector3.up * 0.5f, at);
            crate.Coffins = 8;
            for (float t = 0f; t < 12f && s.Contract == 0; t += Time.deltaTime) yield return null;

            Assert.AreEqual(8L, s.Contract);
            Assert.AreEqual(8, shipped);
            Assert.AreEqual(1, deposits, "the deposit still fires");
            Assert.AreEqual(before, (s.Wallet.Get(Resource.Power), s.Wallet.Get(Resource.Metal), s.Wallet.Get(Resource.Wood)), "the wallet is unchanged");
            Assert.AreEqual(lifetime, s.Wallet.LifetimeEarned(Resource.Power) + s.Wallet.LifetimeEarned(Resource.Metal) + s.Wallet.LifetimeEarned(Resource.Wood));
        }

        [UnityTest]
        public IEnumerator PowerAlone_DoesNotWin()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Wallet.Add(Resource.Power, 1_000_000);
            Assert.IsFalse(s.HasWon, "Power alone no longer wins");
            s.AddCoffins(0);
            s.AddCoffins(-3);
            Assert.AreEqual(0L, s.Contract, "zero and negative shipments are ignored");
            s.AddCoffins(s.Config.contractTarget);
            Assert.IsTrue(s.HasWon);
        }

        [UnityTest]
        public IEnumerator PooledCrate_ComesBackAsOne()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var at = GameObject.Find("StairTop").transform.position + new Vector3(4f, 0f, 4f);
            var a = LootPickup.Spawn(new LootItem(Crate(s)), at, at);
            a.Coffins = 8;
            Assert.AreEqual(8, a.Coffins);
            LootPickup.Release(a);
            var b = LootPickup.Spawn(new LootItem(Crate(s)), at, at);
            Assert.AreSame(a, b, "the pool hands the same pickup back");
            Assert.AreEqual(1, b.Coffins);
            LootPickup.Release(b);
        }

        [UnityTest]
        public IEnumerator LedgerKeepsACrateOfEight()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.Upgrades.SetLevel(s.Config.upgrades.First(u => u != null && u.name == "Upgrade_NightWatchmansLedger"), 1);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            PlayerOnTheLawn();
            var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            var crate = LootPickup.SpawnBuried(new LootItem(Crate(s)), lawn, Quaternion.identity);
            crate.Unbury();
            crate.Coffins = 8;
            night.EndNight();
            Assert.AreEqual(1, LootPickup.Kept.Count);
            Assert.AreEqual(8, LootPickup.Kept[0].Coffins);

            night.ContinueToDay();
            night.BeginNight();
            yield return night.UntilNightReady();
            var back = LootPickup.Loose.FirstOrDefault(p => p.Item.Def == Crate(s));
            Assert.IsNotNull(back, "the crate is back in the yard");
            Assert.AreEqual(8, back.Coffins);
        }

        [UnityTest]
        public IEnumerator Continue_KeepsContractAndKeptCrate()
        {
            RunRequest.StartNew();
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.AddCoffins(123);
            var at = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            LootPickup.SpawnKept(new LootItem(Crate(s)), at, false, 8);
            RunSaver.Save();
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(123L, d.contract);
            Assert.AreEqual(8, d.kept.Single().coffins);

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            Assert.AreEqual(123L, GameSession.Current.Contract);
            Assert.AreEqual(1, LootPickup.Kept.Count);
            Assert.AreEqual(8, LootPickup.Kept[0].Coffins);
            Assert.AreEqual("Loot_CoffinCrate", LootPickup.Kept[0].Item.Def.name);
        }
    }
}
