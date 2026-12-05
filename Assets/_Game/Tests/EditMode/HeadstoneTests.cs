using GraveyardShift.Core.Economy;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Owner's playtest (2026-11-27): "Should be able to use a pick on stone gravestones, and they drop a single power."
    /// Plain and family-plot headstones are breakable markers of kind Metal (hands or a pick), dropping Headstone Chips
    /// (remains, 1 slot, 1 Power); about three Old Pick blows, noticeably longer by hand. The shallow grave keeps its
    /// wooden marker.
    /// </summary>
    public class HeadstoneTests
    {
        static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(a, $"{path} missing: run Graveyard Shift/Create Default Content");
            return a;
        }

        static GraveTypeDef Type(string name) => Load<GraveTypeDef>($"Assets/_Game/Data/Graves/{name}.asset");

        [Test]
        public void StoneGraves_HaveAMetalHeadstone_ThatDropsHeadstoneChips()
        {
            var chips = Load<LootDef>("Assets/_Game/Data/Loot/Loot_StoneChips.asset");
            Assert.AreEqual("Headstone Chips", chips.displayName);
            Assert.AreEqual(LootKind.Remains, chips.kind);
            Assert.AreEqual(1, chips.slots);
            Assert.AreEqual(1, chips.yields.Length, "one yield");
            Assert.AreEqual(Resource.Power, chips.yields[0].resource);
            Assert.AreEqual(1.0, chips.yields[0].amount, 1e-9, "a single Power");
            Assert.IsNotNull(chips.prefab, "the chips have a model");

            foreach (var name in new[] { "Grave_Plain", "Grave_FamilyPlot" })
            {
                var t = Type(name);
                Assert.AreSame(chips, t.markerLoot, $"{name}: its headstone drops the chips");
                Assert.AreEqual(WorkKind.Metal, t.markerKind, $"{name}: stone, worked by hands or a pick");
                Assert.AreEqual(Grave.HeadstoneLabel, t.markerLabel, $"{name}: the HUD says Headstone");
                Assert.Greater(t.markerWork, 0f);
            }
            var shallow = Type("Grave_Shallow");
            Assert.AreEqual(WorkKind.Wood, shallow.markerKind, "the shallow grave keeps its wooden marker");
            Assert.AreEqual(Load<LootDef>("Assets/_Game/Data/Loot/Loot_SplinteredCross.asset"), shallow.markerLoot);
        }

        [Test]
        public void Headstone_TakesThreeOldPickBlows_AndLongerByHand()
        {
            float work = Type("Grave_Plain").markerWork;
            Assert.IsTrue(ToolRules.CanWork(Equip.Pick, WorkKind.Metal), "a pick works it");
            Assert.IsTrue(ToolRules.CanWork(Equip.Hands, WorkKind.Metal), "so do bare hands");
            Assert.IsFalse(ToolRules.CanWork(Equip.Axe, WorkKind.Metal), "an axe doesn't");
            Assert.IsFalse(ToolRules.CanWork(Equip.Digger, WorkKind.Metal), "nor a shovel");

            // The Old Pick: PickSpeed base 0.5 + 0.5 a tier. A blow does 1 / BaseStrokeRate s of work at that power.
            float oldPick = 1.0f, hands = 0.5f;
            int pickBlows = Mathf.CeilToInt(work / (oldPick / PlayerVerbs.BaseStrokeRate(Equip.Pick)) - 1e-4f);
            int handBlows = Mathf.CeilToInt(work / (hands / PlayerVerbs.BaseStrokeRate(Equip.Hands)) - 1e-4f);
            Assert.AreEqual(3, pickBlows, "about three Old Pick blows");
            float pickSeconds = pickBlows / PlayerVerbs.BaseStrokeRate(Equip.Pick);
            float handSeconds = handBlows / PlayerVerbs.BaseStrokeRate(Equip.Hands);
            Assert.That(pickSeconds, Is.InRange(2f, 3.2f), "two to three seconds with the Old Pick");
            Assert.Greater(handSeconds, pickSeconds * 1.8f, $"noticeably longer by hand ({handSeconds:0.0} s, {handBlows} punches)");
        }

        /// <summary>
        /// The built grave sets: the headstone is the grave's marker with its own collider (aiming at it works the
        /// stone, not the grave), breaking it drops the chips and leaves the grave diggable; digging the grave leaves the
        /// headstone standing and still breakable. The plain grave's cracked stone is what is left once it breaks.
        /// </summary>
        [TestCase("Grave_Plain", "PF_GraveSet_Plain", true)]
        [TestCase("Grave_FamilyPlot", "PF_GraveSet_FamilyPlot", false)]
        public void GraveSet_HeadstoneBreaks_GraveStillDigs(string typeName, string prefabName, bool hasStump)
        {
            LootPickup.ReleaseAllLoose();
            var type = Type(typeName);
            var prefab = Load<GameObject>($"Assets/_Game/Art/Prefabs/Game/{prefabName}.prefab");
            var go = Object.Instantiate(prefab);
            try
            {
                var grave = go.GetComponent<Grave>();
                grave.Init(type, new Core.Rng.RngStream(7));
                var stone = grave.Marker;
                Assert.IsNotNull(stone, "the headstone is the grave's marker");
                Assert.AreEqual("Headstone", stone.name);
                Assert.AreEqual(WorkKind.Metal, stone.Kind);
                Assert.AreEqual("Headstone", stone.Label);
                Assert.IsTrue(stone.OnGrave);
                Assert.IsNotNull(stone.GetComponent<Collider>(), "its own collider: aiming at it works the stone");
                Assert.AreSame(stone, stone.GetComponent<Collider>().GetComponentInParent<IWorkTarget>() as Breakable,
                    "the work raycast resolves the headstone, not the grave");
                Assert.AreEqual(hasStump, stone.BrokenVisual != null);
                if (hasStump) Assert.IsFalse(stone.BrokenVisual.activeSelf, "the stump is hidden until it breaks");

                // Dig the grave out first: the headstone still stands and still breaks.
                Assert.IsTrue(grave.ApplyDig(100f, 1f), "the grave digs out");
                Assert.IsTrue(stone.gameObject.activeInHierarchy, "the headstone stands beside the open grave");
                Assert.IsTrue(stone.IsWorkable);
                Assert.IsTrue(stone.ApplyWork(type.markerWork, 1f), "it breaks");
                bool chips = false;
                foreach (var p in Object.FindObjectsByType<LootPickup>(FindObjectsSortMode.None))
                    if (p.gameObject.activeInHierarchy && p.Item.Def == type.markerLoot) chips = true;
                Assert.IsTrue(chips, "it drops Headstone Chips");
                Assert.IsFalse(stone.IsWorkable, "broken");
                if (hasStump) Assert.IsTrue(stone.BrokenVisual.activeSelf, "the cracked stump is left");

                // The next night's grave: a fresh one, its stone whole again (Configure resets it).
                grave.Init(type, new Core.Rng.RngStream(8));
                Assert.IsFalse(stone.Broken);
                if (hasStump) Assert.IsFalse(stone.BrokenVisual.activeSelf);
            }
            finally
            {
                LootPickup.ReleaseAllLoose();
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Breaking the headstone first leaves the grave untouched and diggable.</summary>
        [Test]
        public void BreakingTheHeadstoneFirst_LeavesTheGraveDiggable()
        {
            LootPickup.ReleaseAllLoose();
            var type = Type("Grave_Plain");
            var go = Object.Instantiate(Load<GameObject>("Assets/_Game/Art/Prefabs/Game/PF_GraveSet_Plain.prefab"));
            try
            {
                var grave = go.GetComponent<Grave>();
                grave.Init(type, new Core.Rng.RngStream(7));
                Assert.IsTrue(grave.Marker.ApplyWork(type.markerWork, 1f));
                Assert.IsTrue(grave.IsDiggable, "the grave can still be dug");
                Assert.AreEqual(0f, grave.Progress);
                Assert.IsTrue(grave.ApplyDig(100f, 1f));
            }
            finally
            {
                LootPickup.ReleaseAllLoose();
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MinersAndInterns_LeaveHeadstonesForLast_LoggersDoNot()
        {
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Miner), "miners keep to the ore first");
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Intern), "interns dig, fell and mine first (review fix 2026-11-27)");
            Assert.IsFalse(MinionJobs.MarkersLast(MinionRole.Logger));
            Assert.IsTrue(MinionJobs.Works(MinionRole.Miner, WorkKind.Metal), "a headstone is a miner's kind of work");
            Assert.IsTrue(MinionJobs.Works(MinionRole.Intern, WorkKind.Metal), "and an intern's");
            Assert.IsFalse(MinionJobs.Works(MinionRole.Digger, WorkKind.Metal), "not a digger's");
        }

        [Ignore("core loop rebuilt; pacing sim rebuilt later")]
        [Test]
        public void Sim_PlayerBreaksHeadstones_OnceStoneGravesSpawn()
        {
            var config = Load<GameConfig>("Assets/_Game/Data/GameConfig.asset");
            var s = ProgressionSim.Settings.Default;
            s.seed = 5;
            s.nights = 3;
            ProgressionSim Run(bool pick)
            {
                var sim = new ProgressionSim(config, s);
                foreach (var u in config.upgrades)
                    if (u != null && (u.name == "Upgrade_NewGraveTypes" || u.name == "Upgrade_NewGraveTypes_2" || (pick && u.name == "Upgrade_Pickaxe")))
                        sim.Upgrades.SetLevel(u, 1);
                sim.Run();
                return sim;
            }
            int Stones(ProgressionSim sim) { int n = 0; foreach (var r in sim.Results) n += r.HeadstonesBroken; return n; }
            Assert.Greater(Stones(Run(true)), 0, "with plain graves and family plots in the yard and an Old Pick, the player breaks headstones");
            Assert.AreEqual(0, Stones(Run(false)), "by hand (eleven punches for 1 Power) the sim's player leaves them");
        }
    }
}
