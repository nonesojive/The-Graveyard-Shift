using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>The daily shift order and the promotion rank in the real run (Task 7): rolled each Day from night 2, paid at clock-off.</summary>
    public class ShiftOrderSceneTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "gs_order_scene_" + System.Guid.NewGuid().ToString("N"));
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

        /// <summary>Plays one whole night from the Day and clocks off; returns with the Report phase showing.</summary>
        static IEnumerator PlayNight(NightController night)
        {
            night.BeginNight();
            yield return night.UntilNightReady();
            night.EndNight();
        }

        static string Describe(ShiftOrder o)
        {
            if (o == null) return "none";
            var sb = new System.Text.StringBuilder();
            sb.Append(o.Rank).Append(':').Append(o.Bonus);
            foreach (var l in o.Lines) sb.Append('|').Append(l.material).Append('=').Append(l.wanted);
            return sb.ToString();
        }

        [UnityTest]
        public IEnumerator NoOrderOnNights0And1_OrderFromNight2()
        {
            RunRequest.StartNew(77UL);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.IsNotNull(s.Promotions, "the session owns the promotion ladder");
            Assert.AreSame(s.Promotions, s.Upgrades.Promotions, "the upgrade service reads the same ladder");
            Assert.IsNull(s.Order, "no order on Night 0 (the day before Night 1)");

            night.BeginNight();
            yield return night.UntilNightReady();
            Assert.IsNull(s.Order, "no order on Night 1");
            night.EndNight();
            Assert.IsNull(night.LastReport.OrderLines, "Night 1's report has no order");
            Assert.IsFalse(night.LastReport.OrderMet);
            night.ContinueToDay();

            Assert.IsNotNull(s.Order, "the Day before Night 2 rolls an order");
            Assert.Greater(s.Order.Lines.Length, 0);
            Assert.AreEqual(s.Promotions.Rank, s.Order.Rank);
        }

        [UnityTest]
        public IEnumerator MetOrder_PaysTheBonus_AndAMark()
        {
            RunRequest.StartNew(78UL);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            yield return PlayNight(night);
            night.ContinueToDay();
            Assert.IsNotNull(s.Order);

            night.BeginNight();
            yield return night.UntilNightReady();
            var order = s.Order;
            foreach (var l in order.Lines) order.Deliver(l.material, l.wanted);
            Assert.IsTrue(order.Met);
            double expected = order.Payout();
            Assert.Greater(expected, 0.0);
            double before = s.Wallet.Get(Resource.Power);
            int marks = s.Promotions.Marks;

            night.EndNight();

            Assert.AreEqual(before + expected, s.Wallet.Get(Resource.Power), 1e-6, "the bonus is paid in Power");
            Assert.AreEqual(marks + 1, s.Promotions.Marks, "a met order earns a promotion mark");
            Assert.IsTrue(night.LastReport.OrderMet);
            Assert.AreEqual(expected, night.LastReport.OrderPayout, 1e-6);
            Assert.AreEqual(order.Lines.Length, night.LastReport.OrderLines.Length);
        }

        [UnityTest]
        public IEnumerator MissedOrder_PaysNothing()
        {
            RunRequest.StartNew(79UL);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            yield return PlayNight(night);
            night.ContinueToDay();
            Assert.IsNotNull(s.Order);

            night.BeginNight();
            yield return night.UntilNightReady();
            double before = s.Wallet.Get(Resource.Power);
            int marks = s.Promotions.Marks;

            night.EndNight();

            Assert.AreEqual(before, s.Wallet.Get(Resource.Power), 1e-6, "a missed order pays nothing");
            Assert.AreEqual(marks, s.Promotions.Marks, "and earns no mark");
            Assert.IsFalse(night.LastReport.OrderMet);
            Assert.AreEqual(0.0, night.LastReport.OrderPayout);
            Assert.Greater(night.LastReport.OrderLines.Length, 0, "the report still lists what was asked");
        }

        [UnityTest]
        public IEnumerator SameSeed_SameOrders()
        {
            var first = new List<string>();
            var second = new List<string>();
            for (int run = 0; run < 2; run++)
            {
                RunRequest.StartNew(4242UL);
                yield return ClockOffTests.LoadScene();
                var s = GameSession.Current;
                var night = Object.FindFirstObjectByType<NightController>();
                var into = run == 0 ? first : second;
                yield return PlayNight(night); // night 1
                for (int n = 2; n <= 4; n++)
                {
                    night.ContinueToDay();
                    into.Add(Describe(s.Order));
                    yield return PlayNight(night);
                }
            }
            Assert.AreEqual(3, first.Count);
            CollectionAssert.AreEqual(first, second, "the same seed rolls the same orders on nights 2-4");
            Assert.AreNotEqual("none", first[0]);
        }

        [UnityTest]
        public IEnumerator Continue_RestoresRankMarksAndTheOrder()
        {
            RunRequest.StartNew(91UL);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            yield return PlayNight(night);
            night.ContinueToDay();
            s.Promotions.Restore(2, 1);
            RunSaver.Save();
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(2, d.rank);
            Assert.AreEqual(1, d.marks);
            Assert.AreEqual(s.Order.Lines.Length, d.order.Length);
            Assert.AreEqual(s.Order.Rank, d.orderRank, "the order's own rank is saved");

            // Values the roller can never produce, so a re-roll on load cannot pass for a restore.
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out d));
            for (int i = 0; i < d.order.Length; i++) { d.order[i].wanted = 999 + i; d.order[i].delivered = 3 + i; }
            d.orderBonus = 12345;
            d.orderRank = 1; // differs from the rank held (2)
            Assert.IsTrue(SaveStore.Write(d));
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out d));

            RunRequest.Continue(d);
            yield return ClockOffTests.LoadScene();
            var s2 = GameSession.Current;
            Assert.AreEqual(2, s2.Promotions.Rank);
            Assert.AreEqual(1, s2.Promotions.Marks);
            Assert.IsNotNull(s2.Order);
            Assert.AreEqual(d.order.Length, s2.Order.Lines.Length);
            for (int i = 0; i < d.order.Length; i++)
            {
                Assert.AreEqual((MaterialKind)d.order[i].material, s2.Order.Lines[i].material);
                Assert.AreEqual(999.0 + i, s2.Order.Lines[i].wanted, "wanted comes from the save");
                Assert.AreEqual(3.0 + i, s2.Order.Lines[i].delivered, "delivered is handed in again");
            }
            Assert.AreEqual(12345.0, s2.Order.Bonus, "the bonus comes from the save");
            Assert.AreEqual(1, s2.Order.Rank, "the order keeps the rank it was rolled at, not the rank held");
        }

        // ───────────────────────── the portal takes everything (Task 8) ─────────────────────────

        static LootDef Def(string file)
        {
            var d = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{file}.asset");
            Assert.IsNotNull(d, file + " missing: run Create Default Content");
            return d;
        }

        /// <summary>A night running with the player out of the way; the order (if any) is set by the caller.</summary>
        static IEnumerator RunningNight()
        {
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            var player = Object.FindFirstObjectByType<GraveyardShift.Gameplay.Player.FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        /// <summary>Sets one item on the portal's base and waits for it to be swallowed; returns what the deposit event gained.</summary>
        static IEnumerator SetOnBase(LootDef def, int coffins, System.Action<ResourceSet> gained)
        {
            bool done = false;
            ResourceSet got = default;
            System.Action<ResourceSet, int, CarryStack> h = (g, c, w) => { got = g; done = true; };
            Portal.Deposited += h;
            var at = Portal.Active.BaseCentre;
            var p = LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
            if (coffins > 0) p.Coffins = coffins;
            for (float t = 0f; t < 15f && !done; t += Time.deltaTime) yield return null;
            Portal.Deposited -= h;
            Assert.IsTrue(done, def.name + " was swallowed");
            gained(got);
        }

        [UnityTest]
        public IEnumerator PortalTakesWood_CountsOnTheOrder_NotTheWallet()
        {
            RunRequest.StartNew(81UL);
            yield return RunningNight();
            var s = GameSession.Current;
            s.Order = new ShiftOrder(1, 50, new OrderLine(MaterialKind.Wood, 6));
            double wood = s.Wallet.Get(Resource.Wood), metal = s.Wallet.Get(Resource.Metal), power = s.Wallet.Get(Resource.Power);

            ResourceSet gained = default;
            yield return SetOnBase(Def("Loot_DeadBranch"), 0, g => gained = g);

            Assert.AreEqual(2.0, s.Order.Lines[0].delivered, 1e-9, "a Dead Branch is 2 Wood on the order");
            Assert.IsTrue(gained.IsZero, "the deposit event carries nothing for a material");
            Assert.AreEqual(wood, s.Wallet.Get(Resource.Wood), "no Wood in the wallet");
            Assert.AreEqual(metal, s.Wallet.Get(Resource.Metal));
            Assert.AreEqual(power, s.Wallet.Get(Resource.Power));
        }

        [UnityTest]
        public IEnumerator PortalTakesAnIngot_FillsAMetalLine()
        {
            RunRequest.StartNew(82UL);
            yield return RunningNight();
            var s = GameSession.Current;
            s.Order = new ShiftOrder(1, 50, new OrderLine(MaterialKind.Metal, 5));
            double metal = s.Wallet.Get(Resource.Metal);

            yield return SetOnBase(Def("Loot_IronIngot"), 0, g => { });

            Assert.AreEqual(1.0, s.Order.Lines[0].delivered, 1e-9, "an ingot stands in for one Metal");
            Assert.AreEqual(metal, s.Wallet.Get(Resource.Metal), "no Metal in the wallet");
        }

        [UnityTest]
        public IEnumerator MaterialWithNoOrder_CountsNowhere_AndPaysNothing()
        {
            RunRequest.StartNew(83UL);
            yield return RunningNight();
            var s = GameSession.Current;
            Assert.IsNull(s.Order, "Night 1 has no order");
            double wood = s.Wallet.Get(Resource.Wood);

            yield return SetOnBase(Def("Loot_DeadBranch"), 0, g => { });

            Assert.AreEqual(wood, s.Wallet.Get(Resource.Wood));
        }

        [UnityTest]
        public IEnumerator CrateShipsTheContract_AndCountsOnACoffinLine()
        {
            RunRequest.StartNew(84UL);
            yield return RunningNight();
            var s = GameSession.Current;
            s.Order = new ShiftOrder(1, 50, new OrderLine(MaterialKind.Coffin, 10));
            double power = s.Wallet.Get(Resource.Power);

            ResourceSet gained = default;
            yield return SetOnBase(s.Config.coffinCrate, 8, g => gained = g);

            Assert.AreEqual(8L, s.Contract, "the contract still counts");
            Assert.AreEqual(8.0, s.Order.Lines[0].delivered, 1e-9, "and so does the order");
            Assert.IsTrue(gained.IsZero);
            Assert.AreEqual(power, s.Wallet.Get(Resource.Power));
        }

        [UnityTest]
        public IEnumerator RemainsStillPayPower()
        {
            RunRequest.StartNew(85UL);
            yield return RunningNight();
            var s = GameSession.Current;
            s.Order = new ShiftOrder(1, 50, new OrderLine(MaterialKind.Wood, 6));
            var bones = Def("Loot_FullSkeleton");
            double expected = GraveyardShift.Gameplay.Progression.LootValue.Evaluate(new LootItem(bones), s.Stats)[Resource.Power];
            Assert.Greater(expected, 0.0);
            double power = s.Wallet.Get(Resource.Power);

            ResourceSet gained = default;
            yield return SetOnBase(bones, 0, g => gained = g);

            Assert.AreEqual(power + expected, s.Wallet.Get(Resource.Power), 1e-6);
            Assert.AreEqual(expected, gained[Resource.Power], 1e-6);
            Assert.AreEqual(0.0, s.Order.Lines[0].delivered, "remains count on no line");
        }
    }
}
