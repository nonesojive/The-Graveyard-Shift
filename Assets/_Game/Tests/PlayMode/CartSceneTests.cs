using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Core.Carts;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Carts;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Stations;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The ghost minecarts in the real scene (piece 4, Task 10): a stop's cart takes the loot set in its bin, runs its track
    /// and tips: grave carts onto the portal's base (paid as the portal swallows it), forest and mine carts onto the depot
    /// (haulers take its stock on to the stations) or, before the Production Yard opens, at the east drop (paid at once).
    /// Clock-off pays the grave carts and stocks the depot; the depot's stock stays overnight; a hauler uses a stop only
    /// when it is the shorter walk; a locked stop takes nothing and its rails are grey. Districts are opened as a purchase
    /// opens them (the Open node owned, then <see cref="DistrictMap.SyncWith"/>), before nightfall bakes the NavMesh.
    /// </summary>
    public class CartSceneTests
    {
        const string LootDir = "Assets/_Game/Data/Loot";

        [SetUp]
        public void SetUp() { ForgetLoot(); }

        [TearDown]
        public void TearDown() { ForgetLoot(); }

        static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed: update this reset");
            reset.Invoke(null, null);
        }

        static LootDef Loot(string name)
        {
#if UNITY_EDITOR
            var def = UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"{LootDir}/{name}.asset");
            Assert.IsNotNull(def, name);
            return def;
#else
            Assert.Ignore("needs the editor's AssetDatabase");
            return null;
#endif
        }

        /// <summary>Owns each Open node and syncs the map, as a purchase does.</summary>
        static void OpenDistricts(params string[] nodes)
        {
            var s = GameSession.Current;
            foreach (var name in nodes)
            {
                UpgradeDef node = null;
                foreach (var u in s.Config.upgrades) if (u != null && u.name == name) node = u;
                Assert.IsNotNull(node, $"{name} is in the config");
                s.Upgrades.SetLevel(node, 1);
            }
            var map = Object.FindFirstObjectByType<DistrictMap>();
            Assert.IsNotNull(map, "the scene has a DistrictMap");
            map.SyncWith(s.Districts);
        }

        static void Add(StatId id, float v)
        {
            var s = GameSession.Current;
            s.Stats.AddModifier(new StatModifier(id, StatOp.Add, v, s));
        }

        /// <summary>The scene, the named districts open, a long night running (the orientation hold over).</summary>
        static IEnumerator Night(params string[] openNodes)
        {
            yield return ClockOffTests.LoadScene();
            if (openNodes.Length > 0) OpenDistricts(openNodes);
            Add(StatId.NightLength, 1000);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            GameSession.Current.Clock.EndOrientation();
            yield return null;
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
        }

        static CartStop Stop(string id)
        {
            foreach (var st in CartStop.All) if (st != null && st.Id == id) return st;
            Assert.Fail($"no cart stop {id} in the scene");
            return null;
        }

        static Vector3 Ground(Vector3 near)
        {
            Assert.IsTrue(NavMesh.SamplePosition(near, out var hit, 2f, NavMesh.AllAreas), $"walkable ground near {near}");
            return hit.position;
        }

        /// <summary>Resting loose loot exactly at <paramref name="at"/> (no flight, no landing nudge).</summary>
        static LootPickup Lie(LootDef def, Vector3 at)
        {
            var p = LootPickup.SpawnBuried(new LootItem(def), at, Quaternion.identity);
            p.Unbury();
            return p;
        }

        /// <summary>Lays <paramref name="n"/> pieces in a stop's bin, spread within 0.8 m of its centre.</summary>
        static void FillBin(CartStop st, LootDef def, int n)
        {
            var c = Ground(st.BinCentre);
            for (int i = 0; i < n; i++)
            {
                float a = i * 2.39996f, r = 0.15f + 0.6f * ((i * 0.618f) % 1f);
                Lie(def, c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
        }

        static double Power => GameSession.Current.Wallet.Get(Resource.Power);

        static double ValueOf(LootDef def) => LootValue.Evaluate(new LootItem(def), GameSession.Current.Stats)[Resource.Power];

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        static double Delivered(ShiftOrder order, MaterialKind kind)
        {
            double d = 0;
            foreach (var l in order.Lines) if (l.material == kind) d += l.delivered;
            return d;
        }

        /// <summary>Where things are, for a failure message.</summary>
        static string Where(MinionBrain hauler, CartStop stop)
        {
            var kiln = Station.Find("kiln");
            var head = hauler.GetComponent<CarryStack>();
            int inBin = 0;
            foreach (var p in LootPickup.Loose) if (p != null && stop.InBin(p.transform.position)) inBin++;
            return $"depot presented {Depot.Active.Presented.Count}, stock {Depot.Active.Stock}; hauler at {hauler.transform.position} carrying {head.Count}, " +
                   $"agent dest {hauler.GetComponent<NavMeshAgent>().destination}; {stop.Id} cart {stop.Cart.Core.State} load {stop.Cart.Load.Count}, bin {inBin}; " +
                   $"loose {LootPickup.Loose.Count}; kiln at {kiln.IntakeCentre} built {kiln.Built} takes {kiln.TakesDeliveries} room {kiln.RoomFor(MaterialKind.Wood)}";
        }

        static bool KilnHasWood()
        {
            var kiln = Station.Find("kiln");
            if (kiln == null || kiln.Core == null) return false;
            int k = kiln.Core.InputFor(MaterialKind.Wood);
            return (k >= 0 && kiln.Core.Units(k) > 0) || kiln.Core.Busy > 0 || kiln.Core.JobsToCome > 0;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator GraveCart_FillsRunsTipsIntoThePortal_AndIsPaid()
        {
            yield return Night("Upgrade_OpenPottersField");
            var s = GameSession.Current;
            s.Order = null;
            var stop = Stop("NorthGraves");
            Assert.IsTrue(stop.Open, "the north graves' stop is open with the Potter's Field");
            Assert.IsTrue(stop.Accepting, "its cart waits at the stop");
            var bones = Loot("Loot_Bones");
            double before = Power, value = 12 * ValueOf(bones);
            Assert.Greater(value, 0, "bones pay Power");
            FillBin(stop, bones, 12);
            yield return null;
            yield return null;
            Assert.AreNotEqual(CartState.Waiting, stop.Cart.Core.State, "a full cart (12 slots) leaves at once");
            Assert.AreEqual(12, stop.Cart.Load.Count, "the bin's bones are in the cart");
            float budget = stop.Cart.Core.TrackLength / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 5f;
            float t = 0f;
            while (Power < before + value - 1e-6 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(before + value, Power, 1e-6, $"the wallet rose by the bones' value within {budget:0.0} s (waited {t:0.0} s)");
        }

        /// <summary>
        /// Map rework, piece 1: the north stop stands on the sunken Potter's Field's floor beside the ramp foot; its cart
        /// climbs the ramp, never floating above or sinking into the ground under it, and reaches the portal.
        /// </summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator NorthCart_FromTheSunkenField_ReachesThePortal() =>
            CartKeepsToTheGround("NorthGraves", "Upgrade_OpenPottersField", -1f, at => at.z > 14f);

        /// <summary>Map rework, piece 7: the Production Yard's portal cart climbs the curved ramp and leaves by the dock and the gate.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator ProductionCart_UpTheCurvedRamp_ReachesThePortal() =>
            CartKeepsToTheGround("Production", "Upgrade_OpenProductionYard", -2f, at => at.z < -4f);

        IEnumerator CartKeepsToTheGround(string id, string node, float floor, System.Func<Vector3, bool> checkedAt)
        {
            yield return Night(node);
            var s = GameSession.Current;
            s.Order = null;
            var stop = Stop(id);
            Assert.AreEqual(floor, stop.transform.position.y, 0.05f, "the stop stands on the sunken floor");
            var bones = Loot("Loot_Bones");
            double before = Power, value = 12 * ValueOf(bones);
            FillBin(stop, bones, 12);
            yield return null;
            yield return null;
            Assert.AreNotEqual(CartState.Waiting, stop.Cart.Core.State, "a full cart leaves at once");
            float budget = 1.5f * stop.Cart.Core.TrackLength / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 5f;
            float t = 0f, worst = 0f;
            var cart = stop.Cart.transform;
            string worstAt = "";
            while (Power < before + value - 1e-6 && t < budget)
            {
                // In the field and on its ramp (north of the yard's fence at z 15); at the portal end every grave cart
                // has always run through the base's 0.3 m slab, which is not this piece's.
                if (stop.Cart.Core.State != CartState.Tipping && checkedAt(cart.position))
                {
                    var at = cart.position;
                    float ground = float.NegativeInfinity;
                    foreach (var h in Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
                        if (!h.collider.transform.IsChildOf(cart) && h.collider.GetComponentInParent<LootPickup>() == null) ground = Mathf.Max(ground, h.point.y);
                    if (!float.IsNegativeInfinity(ground))
                    {
                        float off = at.y - ground;
                        if (Mathf.Abs(off) > Mathf.Abs(worst)) { worst = off; worstAt = at.ToString(); }
                    }
                }
                t += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(before + value, Power, 1e-6, $"the cart reached the portal within {budget:0.0} s (waited {t:0.0} s)");
            Assert.That(worst, Is.InRange(-0.05f, 0.2f), $"the cart kept to the ground under it (worst {worst:0.00} m at {worstAt})");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ForestCart_ReachesTheDepot_AndAHaulerTakesTheWoodToTheKiln()
        {
            yield return ClockOffTests.LoadScene();
            OpenDistricts("Upgrade_OpenDeadwoodThicket", "Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow");
            Add(StatId.KilnBuilt, 1);
            Add(StatId.SmelterStoker, 1);
            Add(StatId.NightLength, 1000);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            var s = GameSession.Current;
            s.Clock.EndOrientation();
            // Charcoal wanted, Wood not: the kiln is where the wood is needed (without a use for charcoal it goes to the portal).
            s.Order = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Charcoal, 4));
            yield return Wait(1.8f); // the station's summon
            Assert.IsTrue(CartStop.ProductionYardOpen, "the Production Yard is open");
            Assert.IsNotNull(Depot.Active, "a depot in the scene");
            Assert.IsTrue(Station.Find("kiln").Built, "the kiln is built");

            var stop = Stop("Forest");
            Assert.IsTrue(stop.Open, "the forest stop is open with the Deadwood Thicket");
            Assert.AreSame(stop.Track, stop.ActiveTrack, "with the Production Yard open it runs to the depot");
            FillBin(stop, Loot("Loot_DeadBranch"), 12);

            float budget = stop.Track.Count > 1 ? Core.Map.Outline.Length(stop.Track) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 5f : 30f;
            float t = 0f;
            while (Depot.Active.Stock + Depot.Active.Presented.Count < 12 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(12, Depot.Active.Stock + Depot.Active.Presented.Count, $"the 12 branches reached the depot within {budget:0.0} s");

            var pad = GameObject.Find("DepotPad").transform.position;
            var crew = RaisedCrew.RiseNear(MinionRole.Hauler, 1, Ground(pad + new Vector3(0f, 0f, -5f)));
            Assert.AreEqual(1, crew.Count, "a hauler");
            t = 0f;
            while (!KilnHasWood() && t < 90f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(KilnHasWood(), $"a hauler took the depot's wood to the kiln within 90 s ({Where(crew[0], stop)})");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator DepotWood_FillsAShortOrderLineFirst()
        {
            yield return ClockOffTests.LoadScene();
            OpenDistricts("Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow");
            Add(StatId.KilnBuilt, 1);
            Add(StatId.SmelterStoker, 1);
            Add(StatId.NightLength, 1000);
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            var s = GameSession.Current;
            s.Clock.EndOrientation();
            // A short Wood line (4 units, two branches) and a long Charcoal line, so the kiln wants every piece of wood too:
            // its 8 units of room would take all four branches. The order-first rule sends the Wood line its two first;
            // only the surplus goes to the kiln. Without the rule the kiln takes all of it and the Wood line stays empty.
            var order = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Wood, 4), new OrderLine(MaterialKind.Charcoal, 20));
            s.Order = order;
            yield return Wait(1.8f);
            var branch = Loot("Loot_DeadBranch");
            Assert.AreEqual(8, Station.Find("kiln").RoomFor(MaterialKind.Wood), "the kiln has room for all 8 Wood units");
            for (int i = 0; i < 4; i++) Depot.Active.Add(new LootItem(branch));
            yield return null;
            Assert.AreEqual(4, Depot.Active.Presented.Count, "the depot puts its stock out on the pad");

            var pad = GameObject.Find("DepotPad").transform.position;
            Assert.AreEqual(2, RaisedCrew.RiseNear(MinionRole.Hauler, 2, Ground(pad + new Vector3(0f, 0f, -5f))).Count, "two haulers");
            float t = 0f;
            bool kilnFed = false;
            while ((Delivered(order, MaterialKind.Wood) < 4 || !kilnFed) && t < 150f)
            {
                kilnFed |= KilnHasWood();
                t += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(4, Delivered(order, MaterialKind.Wood), 1e-6, $"the short Wood line got its 4 units from the depot first (waited {t:0} s)");
            Assert.IsTrue(kilnFed, $"the surplus wood reached the kiln (waited {t:0} s)");
        }

        /// <summary>Map rework, piece 3: the Grove's own cart runs out of its gate, along the road and into the Production Yard's road gate.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator GroveCart_ReachesTheDepot() => CartReachesTheDepot("Grove", "Upgrade_OpenHollowGrove");

        /// <summary>Map rework, piece 4: the quarry's own cart does the same.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator QuarryCart_ReachesTheDepot() => CartReachesTheDepot("Quarry", "Upgrade_OpenOpenQuarry");

        /// <summary>Map rework, piece 5: the mine's cart comes out of the cavern and all the way down the road.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator MineCart_ReachesTheDepot() => CartReachesTheDepot("Mine", "Upgrade_OpenOldMineEntrance");

        /// <summary>Map rework, piece 6: the coffin cart carries crates from Workshop Row to the portal, and they count for the contract.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator WorkshopCart_ShipsItsCrates()
        {
            yield return Night("Upgrade_OpenWorkshopRow");
            var s = GameSession.Current;
            var stop = Stop("Workshop");
            Assert.IsTrue(stop.Open, "the workshop stop is open with the row");
            long before = s.Contract;
            FillBin(stop, Loot("Loot_CoffinCrate"), 4); // 3 slots each: a full cart
            float budget = Core.Map.Outline.Length(stop.Track) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 12f;
            float t = 0f;
            while (s.Contract < before + 4 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(before + 4, s.Contract, $"four coffins shipped within {budget:0.0} s");
        }

        /// <summary>Map rework, piece 12: the garden's cart, down through the Drowned Acre and the Potter's Field, keeping to the field's ground (the raised gates' landings stand a hand proud of every cart's track).</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator GardenCart_ReachesThePortal() => CartKeepsToTheGround("Garden", "Upgrade_OpenOssuaryGarden", 3f, at => at.z > 14f && at.x > -64f);

        /// <summary>Map rework, piece 13: the acre's own cart, level through its gate and the field, then up the field's ramp.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator AcreCart_ReachesThePortal() => CartKeepsToTheGround("Acre", "Upgrade_OpenDrownedAcre", -1f, at => at.z > 14f);

        /// <summary>Map rework, piece 11: the lane's cart runs down the street and round the room kept for the portal's tomb.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator RowCart_ReachesThePortal()
        {
            yield return Night("Upgrade_OpenCrypts");
            var s = GameSession.Current;
            var stop = Stop("Row");
            Assert.IsTrue(stop.Open, "the lane's stop is open with the crypts");
            long before = s.Contract;
            FillBin(stop, Loot("Loot_CoffinCrate"), 4);
            float budget = Core.Map.Outline.Length(stop.Track) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 12f;
            float t = 0f;
            while (s.Contract < before + 4 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(before + 4, s.Contract, $"its load reached the portal within {budget:0.0} s");
        }

        /// <summary>Map rework, piece 10: the Family Terraces' cart runs through the Chapel Ruin and the South Field to the portal.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator TerracesCart_ReachesThePortal()
        {
            yield return Night("Upgrade_OpenSouthField", "Upgrade_OpenChapelRuin", "Upgrade_OpenFamilyTerraces");
            var s = GameSession.Current;
            var stop = Stop("Terraces");
            Assert.IsTrue(stop.Open, "the terraces' stop is open with them");
            long before = s.Contract;
            FillBin(stop, Loot("Loot_CoffinCrate"), 4); // a full cart, easy to count at the portal
            float budget = Core.Map.Outline.Length(stop.Track) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 12f;
            float t = 0f;
            while (s.Contract < before + 4 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(before + 4, s.Contract, $"its load reached the portal within {budget:0.0} s");
        }

        /// <summary>Review, 2026-12-09: what rides a portal cart counts for the order, so the next nails feed the bench instead of following it.</summary>
        [UnityTest, Timeout(180000)]
        public IEnumerator NailsOnTheCart_FillTheOrder_TheNextGoToTheBench()
        {
            yield return Night("Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow");
            var s = GameSession.Current;
            Add(StatId.CoffinBenchBuilt, 1);
            Add(StatId.BenchSupply, 1);
            s.Order = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Nails, 4), new OrderLine(MaterialKind.Coffin, 1)); // one bundle, and a coffin (so more nails are wanted at the bench)
            yield return Wait(1.8f); // the bench's summon
            var stop = Stop("Workshop");
            var nails = Loot("Loot_NailBundle");
            FillBin(stop, nails, 1);
            yield return Wait(0.3f);
            Assert.AreEqual(1, stop.Cart.Load.Count, "a bundle rides the cart");
            var at = Ground(new Vector3(91f, 0f, -17f));
            Lie(nails, at);
            RaisedCrew.RiseNear(MinionRole.Hauler, 1, at + Vector3.back * 2f);
            var bench = Station.Find("bench").Core;
            float t = 0f;
            while (bench.Units(bench.InputFor(MaterialKind.Nails)) == 0 && t < 15f) { t += Time.deltaTime; yield return null; }
            Assert.Greater(bench.Units(bench.InputFor(MaterialKind.Nails)), 0, "the second bundle went to the bench");
        }

        IEnumerator CartReachesTheDepot(string stopId, string openNode)
        {
            yield return Night(openNode, "Upgrade_OpenProductionYard");
            var s = GameSession.Current;
            s.Order = null;
            var stop = Stop(stopId);
            Assert.IsTrue(stop.Open, stopId + "'s stop is open");
            Assert.AreSame(stop.Track, stop.ActiveTrack, "it runs to the depot");
            FillBin(stop, Loot("Loot_DeadBranch"), 12);
            float budget = Core.Map.Outline.Length(stop.Track) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 5f;
            float t = 0f;
            while (Depot.Active.Stock + Depot.Active.Presented.Count < 12 && t < budget) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(12, Depot.Active.Stock + Depot.Active.Presented.Count, $"the 12 branches reached the depot within {budget:0.0} s");
            // The pad's loot lies clear of where the carts tip (they would stand in it): all 12 spots fill.
            t = 0f;
            while (Depot.Active.Presented.Count < 12 && t < 10f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(12, Depot.Active.Presented.Count, "the pad's 12 spots are full");
            foreach (var p in Depot.Active.Presented)
                Assert.GreaterOrEqual(Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), new Vector2(stop.TipPoint.x, stop.TipPoint.z)), 1.2f, $"the loot at {p.transform.position} is clear of the cart's tip at {stop.TipPoint}");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ForestCart_BeforeProductionYard_PaysAtTheEastDrop()
        {
            yield return Night("Upgrade_OpenDeadwoodThicket");
            var s = GameSession.Current;
            var order = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Wood, 1000));
            s.Order = order;
            Assert.IsFalse(CartStop.ProductionYardOpen, "the Production Yard is still locked");
            var stop = Stop("Forest");
            Assert.IsTrue(stop.Open, "the forest stop is open");
            Assert.AreSame(stop.EarlyTrack, stop.ActiveTrack, "before the Production Yard it runs the early branch");
            var drop = stop.TipPoint;
            Assert.Less(Vector2.Distance(new Vector2(drop.x, drop.z), new Vector2(21.5f, 9.5f)), 3f, "it tips at the east drop");

            var branch = Loot("Loot_DeadBranch");
            FillBin(stop, branch, 12);
            int deposits = 0;
            System.Action<ResourceSet, int, CarryStack> count = (_, n, _) => deposits += n;
            Portal.Deposited += count;
            try
            {
                float budget = Core.Map.Outline.Length(stop.EarlyTrack) / Mathf.Max(GhostCart.MinSpeed, s.Stats.Get(StatId.CartSpeed)) + 5f;
                float t = 0f;
                while (deposits < 12 && t < budget) { t += Time.deltaTime; yield return null; }
                Assert.AreEqual(12, deposits, $"all 12 branches were paid at the east drop within {budget:0.0} s");
                Assert.AreEqual(12 * branch.materialUnits, Delivered(order, MaterialKind.Wood), 1e-6, "their Wood counts on the order");
                Assert.AreEqual(0, Depot.Active != null ? Depot.Active.Stock : 0, "nothing went to the depot");
            }
            finally { Portal.Deposited -= count; }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ClockOff_PaysGraveCartsAndStocksTheDepot()
        {
            yield return Night("Upgrade_OpenPottersField", "Upgrade_OpenDeadwoodThicket", "Upgrade_OpenProductionYard");
            var s = GameSession.Current;
            s.Order = null;
            var north = Stop("NorthGraves");
            var forest = Stop("Forest");
            var bones = Loot("Loot_Bones");
            var branch = Loot("Loot_DeadBranch");
            FillBin(north, bones, 12);
            FillBin(forest, branch, 12);
            float t = 0f;
            while ((north.Cart.Core.Position < 5f || forest.Cart.Core.Position < 5f) && t < 10f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(CartState.Outbound, north.Cart.Core.State, "the grave cart is mid-track");
            Assert.AreEqual(CartState.Outbound, forest.Cart.Core.State, "the forest cart is mid-track");
            // Two more pieces resting in the north bin, waiting for the cart to come back.
            FillBin(north, bones, 2);

            double paid = 0;
            int deposits = 0;
            System.Action<ResourceSet, int, CarryStack> count = (g, n, _) => { deposits += n; paid += g[Resource.Power]; };
            Portal.Deposited += count;
            try
            {
                Object.FindFirstObjectByType<NightController>().EndNight();
            }
            finally { Portal.Deposited -= count; }
            Assert.AreEqual(14, deposits, "clock-off paid the grave cart's 12 bones and the 2 in its bin");
            Assert.AreEqual(14 * ValueOf(bones), paid, 1e-6, "at their value");
            Assert.AreEqual(12, Depot.Active.Stock, "the forest cart's load went to the depot");
            foreach (var st in CartStop.All)
            {
                Assert.AreEqual(CartState.Waiting, st.Cart.Core.State, $"{st.Id}'s cart is back at its stop");
                Assert.AreEqual(0f, st.Cart.Core.Position, 1e-4f, $"{st.Id}'s cart is at the start of its track");
                Assert.AreEqual(0, st.Cart.Load.Count, $"{st.Id}'s cart is empty");
            }
        }

        /// <summary>
        /// Final review I3: the depot's stock is kept for the stations, so an idle hauler with the order met leaves it on the
        /// pad (it used to carry it to the portal as spare material). Once a line wants it again, the same hauler takes it.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator IdleHauler_WithTheOrderMet_LeavesTheDepotStock()
        {
            yield return Night("Upgrade_OpenProductionYard", "Upgrade_OpenWorkshopRow");
            var s = GameSession.Current;
            var met = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Wood, 1));
            met.Deliver(MaterialKind.Wood, 1);
            Assert.IsTrue(met.Met, "the order is met");
            s.Order = met;
            var branch = Loot("Loot_DeadBranch");
            for (int i = 0; i < 4; i++) Depot.Active.Add(new LootItem(branch));
            yield return null;
            Assert.AreEqual(4, Depot.Active.Presented.Count, "the depot puts its stock out on the pad");

            var pad = GameObject.Find("DepotPad").transform.position;
            var crew = RaisedCrew.RiseNear(MinionRole.Hauler, 1, Ground(pad + new Vector3(0f, 0f, -5f)));
            Assert.AreEqual(1, crew.Count, "a hauler");
            var head = crew[0].GetComponent<CarryStack>();
            yield return Wait(20f);
            Assert.AreEqual(4, Depot.Active.Presented.Count + Depot.Active.Stock, "nothing left the depot");
            foreach (var p in Depot.Active.Presented) Assert.IsTrue(p != null && p.OnDepot, "every piece is still on the pad");
            Assert.AreEqual(0, head.Count, "the hauler carries nothing");

            // A short Wood line: now the depot's wood is wanted, and the hauler takes it.
            var order = new ShiftOrder(s.Promotions.Rank, 0, new OrderLine(MaterialKind.Wood, 1000));
            s.Order = order;
            float t = 0f;
            while (head.Count == 0 && Delivered(order, MaterialKind.Wood) <= 0 && t < 60f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(head.Count > 0 || Delivered(order, MaterialKind.Wood) > 0, $"with a short Wood line the hauler took depot wood within 60 s (waited {t:0} s)");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator Depot_KeepsItsStockOvernight()
        {
            yield return Night("Upgrade_OpenProductionYard");
            var branch = Loot("Loot_DeadBranch");
            for (int i = 0; i < 15; i++) Depot.Active.Add(new LootItem(branch));
            yield return null;
            Assert.AreEqual(Depot.PresentMax, Depot.Active.Presented.Count, "the depot shows at most 12 on its pad");
            Assert.AreEqual(3, Depot.Active.Stock, "the rest waits in stock");
            foreach (var p in Depot.Active.Presented) Assert.IsTrue(p.OnDepot, "shown pieces are marked as the depot's");

            Object.FindFirstObjectByType<NightController>().EndNight();
            yield return null;
            yield return null;
            Assert.AreEqual(0, Depot.Active.Presented.Count, "nothing is shown by day");
            Assert.AreEqual(15, Depot.Active.Stock, "the shown pieces went back into stock at clock-off and survive the dawn");

            var saved = Depot.Active.Capture();
            Assert.AreEqual(15, saved.Count, "the save lists every piece");
            Depot.Active.Restore(new List<string>(), _ => null);
            Assert.AreEqual(0, Depot.Active.Stock, "a save without depot stock loads an empty depot");
            Depot.Active.Restore(saved, n => n == branch.name ? branch : null);
            Assert.AreEqual(15, Depot.Active.Stock, "the stock comes back from the save");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Hauler_UsesAStop_OnlyWhenItIsTheShorterWalk()
        {
            yield return Night("Upgrade_OpenPottersField");
            var s = GameSession.Current;
            s.Order = null;
            var stop = Stop("NorthGraves");
            var bones = Loot("Loot_Bones");

            // Near the stop, 40 m from the portal: the bone goes into the cart's bin.
            var bin = Ground(stop.BinCentre);
            var hauler = RaisedCrew.RiseNear(MinionRole.Hauler, 1, Ground(bin + new Vector3(3f, 0f, -2f)));
            Assert.AreEqual(1, hauler.Count, "a hauler near the stop");
            Lie(bones, Ground(bin + new Vector3(4f, 0f, -3f)));
            float t = 0f;
            while (stop.Cart.Load.Count == 0 && t < 40f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(1, stop.Cart.Load.Count, $"the hauler set the bone in the nearby cart's bin (waited {t:0} s)");
            hauler[0].EndDuration(); // it sinks away: only the second hauler is about now
            yield return null;

            // Beside the portal: the portal is the shorter walk, the cart is not used.
            int loadBefore = stop.Cart.Load.Count;
            var portal = Portal.Active.BaseCentre;
            var near = RaisedCrew.RiseNear(MinionRole.Hauler, 1, Ground(portal + new Vector3(4f, 0f, 3f)));
            Assert.AreEqual(1, near.Count, "a hauler near the portal");
            Lie(bones, Ground(portal + new Vector3(5f, 0f, 4f)));
            // Only the second hauler's own deposits count: the cart's part load may tip into the portal meanwhile.
            var nearStack = near[0].GetComponent<CarryStack>();
            int deposits = 0;
            System.Action<ResourceSet, int, CarryStack> count = (_, n, who) => { if (ReferenceEquals(who, nearStack)) deposits += n; };
            Portal.Deposited += count;
            try
            {
                t = 0f;
                while (deposits == 0 && t < 40f) { t += Time.deltaTime; yield return null; }
                Assert.AreEqual(1, deposits, $"the hauler took the bone to the portal (waited {t:0} s)");
                Assert.LessOrEqual(stop.Cart.Load.Count, loadBefore, "the far cart was not used");
            }
            finally { Portal.Deposited -= count; }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator LockedStop_TakesNothing_AndItsTrackIsGrey()
        {
            yield return Night();
            var stop = Stop("NorthGraves");
            Assert.IsFalse(stop.Open, "no grave district is open: the north stop is locked");
            Assert.IsFalse(stop.Accepting, "a locked stop accepts nothing");
            Assert.IsNotEmpty(stop.Rails, "it has rails");
            foreach (var r in stop.Rails) Assert.AreSame(stop.LockedRailMaterial, r.sharedMaterial, "a locked stop's rails are grey");

            var bone = Lie(Loot("Loot_Bones"), Ground(stop.BinCentre));
            yield return Wait(1.5f);
            Assert.AreEqual(0, stop.Cart.Load.Count, "the locked cart took nothing");
            Assert.AreEqual(CartState.Waiting, stop.Cart.Core.State, "it stays at its stop");
            Assert.IsTrue(bone.IsCollectable, "the bone still lies there");

            OpenDistricts("Upgrade_OpenPottersField");
            foreach (var r in stop.Rails) Assert.AreSame(stop.OpenRailMaterial, r.sharedMaterial, "open, its rails are metal again");
            yield return null;
            yield return null;
            Assert.AreEqual(1, stop.Cart.Load.Count, "open, the cart takes what lies in its bin");
        }
    }
}
