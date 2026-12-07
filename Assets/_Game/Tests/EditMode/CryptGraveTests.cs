using System.Collections.Generic;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Progression;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Task 3 of the map rebuild: Crypt and Mausoleum graves are structures. A structure is a grave whose work kind is
    /// Metal (the pick, or bare hands), whose stone door breaks after <c>breakWork</c> seconds of work, with the loot rolled
    /// on the first blow and kept inside until the door goes.
    /// </summary>
    public class CryptGraveTests
    {
        const string Dir = "Assets/_Game/Data/Graves/";
        GameObject _go, _door, _broken, _threshold;
        GraveTypeDef _type;
        LootDef _bones, _coin;
        int _opened;

        void CountOpened(Grave g) => _opened++;

        static GraveTypeDef Asset(string name)
        {
            var a = AssetDatabase.LoadAssetAtPath<GraveTypeDef>($"{Dir}{name}.asset");
            Assert.IsNotNull(a, $"{name} missing: run Graveyard Shift/Create Default Content");
            return a;
        }

        [SetUp]
        public void SetUp()
        {
            LootPickup.ReleaseAllLoose();
            _opened = 0;
            Grave.Opened += CountOpened;
            _bones = ScriptableObject.CreateInstance<LootDef>();
            _bones.kind = LootKind.Remains;
            _coin = ScriptableObject.CreateInstance<LootDef>();
            _type = ScriptableObject.CreateInstance<GraveTypeDef>();
            _type.structure = true;
            _type.breakWork = 6f;
            _type.goodsRolls = 0;
            _type.remainsTable = new[] { new LootEntry { loot = _bones, weight = 1f } };
            _go = new GameObject("Crypt");
            _door = new GameObject("Door");
            _door.transform.SetParent(_go.transform, false);
            _broken = new GameObject("DoorBroken");
            _broken.transform.SetParent(_go.transform, false);
            _broken.SetActive(false);
            _threshold = new GameObject("Threshold");
            _threshold.transform.SetParent(_go.transform, false);
            _threshold.transform.localPosition = new Vector3(0f, 0f, -2f);
            var grave = _go.AddComponent<Grave>();
            var so = new SerializedObject(grave);
            so.FindProperty("dugVisual").objectReferenceValue = _broken;
            so.FindProperty("threshold").objectReferenceValue = _threshold.transform;
            var hide = so.FindProperty("hideWhenDug");
            hide.arraySize = 1;
            hide.GetArrayElementAtIndex(0).objectReferenceValue = _door;
            so.ApplyModifiedPropertiesWithoutUndo();
            grave.Init(_type, new RngStream(42));
        }

        [TearDown]
        public void TearDown()
        {
            Grave.Opened -= CountOpened;
            LootPickup.ReleaseAllLoose();
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_type);
            Object.DestroyImmediate(_bones);
            Object.DestroyImmediate(_coin);
        }

        static LootPickup[] InWorld() =>
            Object.FindObjectsByType<LootPickup>(FindObjectsSortMode.None).Where(p => p.gameObject.activeInHierarchy).ToArray();

        [Test]
        public void CryptAndMausoleum_AreStructures_WithTheSpecValues()
        {
            var crypt = Asset("Grave_Crypt");
            var maus = Asset("Grave_Mausoleum");
            Assert.AreEqual(3, crypt.tier);
            Assert.AreEqual(4, maus.tier);
            Assert.IsTrue(crypt.structure && maus.structure);
            Assert.AreEqual(6f, crypt.breakWork);
            Assert.AreEqual(14f, maus.breakWork);
            Assert.AreEqual(1, crypt.remainsRolls);
            Assert.AreEqual(3, maus.remainsRolls);
            Assert.AreEqual(2, crypt.goodsRolls);
            Assert.AreEqual(0.5f, crypt.goodsChance, 1e-6f);
            Assert.AreEqual(4, maus.goodsRolls);
            Assert.AreEqual(0.6f, maus.goodsChance, 1e-6f);
            Assert.IsNull(crypt.markerLoot, "a structure has no marker");
            Assert.IsNull(maus.markerLoot, "a structure has no marker");
            Assert.AreEqual(Footprints.Of(Footprint.Crypt), crypt.pitSize);
            Assert.AreEqual(Footprints.Of(Footprint.Mausoleum), maus.pitSize);
            Assert.IsNotEmpty(crypt.remainsTable);
            Assert.IsNotEmpty(maus.goodsTable);
            foreach (var plain in new[] { "Grave_Shallow", "Grave_Plain", "Grave_FamilyPlot" })
            {
                var t = Asset(plain);
                Assert.IsFalse(t.structure, plain);
                Assert.AreEqual(1, t.remainsRolls, plain);
            }
        }

        [Test]
        public void AStructureGrave_IsMetalWork_ThePickWorksIt_TheShovelDoesNot()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.AreEqual(WorkKind.Metal, grave.Kind);
            Assert.IsTrue(ToolRules.CanWork(Equip.Pick, grave.Kind));
            Assert.IsTrue(ToolRules.CanWork(Equip.Hands, grave.Kind));
            Assert.IsFalse(ToolRules.CanWork(Equip.Digger, grave.Kind));
            Assert.IsTrue(grave.IsWorkable, "an untouched structure can be worked");
            _type.structure = false;
            Assert.AreEqual(WorkKind.Grave, grave.Kind, "an ordinary grave is still digging");
        }

        [Test]
        public void Crypt_Breaks_After6SecondsOfWorkAtSpeed1()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.IsFalse(grave.ApplyWork(5.9f, 1f));
            Assert.AreEqual(GraveState.Digging, grave.State);
            Assert.IsTrue(_door.activeSelf && !_broken.activeSelf, "the door stands until it breaks");
            Assert.AreEqual(1, InWorld().Length, "the loot is rolled on the first blow and kept inside");
            Assert.AreEqual(0, LootPickup.Loose.Count);
            Assert.IsFalse(InWorld()[0].IsCollectable);
            Assert.AreEqual(0, _opened);

            Assert.IsTrue(grave.ApplyWork(0.2f, 1f));
            Assert.AreEqual(GraveState.Empty, grave.State);
            Assert.IsFalse(_door.activeSelf);
            Assert.IsTrue(_broken.activeSelf);
            Assert.AreEqual(1, _opened);
            Assert.AreEqual(1, InWorld().Length, "the loot is thrown out, not lost");
            Assert.IsFalse(grave.IsDiggable, "a broken door is done");
        }

        [Test]
        public void TwiceTheSpeed_BreaksInHalfTheTime()
        {
            var grave = _go.GetComponent<Grave>();
            Assert.IsFalse(grave.ApplyWork(2.9f, 2f));
            Assert.IsTrue(grave.ApplyWork(0.2f, 2f));
        }

        [Test]
        public void Mausoleum_RollsThreeRemains()
        {
            var maus = Asset("Grave_Mausoleum");
            var roller = new GraveLootRoller();
            var rng = new RngStream(1234);
            var into = new List<LootDef>();
            for (int i = 0; i < 50; i++)
            {
                into.Clear();
                roller.Roll(maus, rng, into);
                Assert.AreEqual(3, into.Count(d => d.kind == LootKind.Remains), $"roll {i}");
            }
            var crypt = Asset("Grave_Crypt");
            for (int i = 0; i < 50; i++)
            {
                into.Clear();
                roller.Roll(crypt, rng, into);
                Assert.AreEqual(1, into.Count(d => d.kind == LootKind.Remains), $"crypt roll {i}");
            }
        }

        [Test]
        public void RaiseDead_OpensACryptWithNoLoot_AndItIsWholeNextNight()
        {
            var grave = _go.GetComponent<Grave>();
            grave.ApplyWork(1f, 1f); // the loot is rolled and inside
            Assert.AreEqual(1, InWorld().Length);
            grave.EmptyOut();
            Assert.AreEqual(GraveState.Empty, grave.State);
            Assert.IsFalse(_door.activeSelf);
            Assert.IsTrue(_broken.activeSelf, "the broken door shows");
            Assert.AreEqual(0, _opened, "no dig is counted");
            Assert.AreEqual(0, InWorld().Length + LootPickup.Loose.Count, "nothing spills");

            grave.Init(_type, new RngStream(43));
            Assert.AreEqual(GraveState.Untouched, grave.State);
            Assert.IsTrue(_door.activeSelf, "the door is whole again");
            Assert.IsFalse(_broken.activeSelf);
            Assert.IsTrue(grave.IsDiggable);
        }

        [Test]
        public void Digger_SkipsStructures_InternAndMinerTakeThem()
        {
            Assert.IsFalse(MinionJobs.Works(MinionRole.Digger, WorkKind.Metal));
            Assert.IsTrue(MinionJobs.Works(MinionRole.Intern, WorkKind.Metal));
            Assert.IsTrue(MinionJobs.Works(MinionRole.Miner, WorkKind.Metal));
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Miner), "a miner takes a structure after the ore");
            Assert.IsTrue(MinionJobs.MarkersLast(MinionRole.Intern));
        }

        [Test]
        public void SpilledLoot_AtTheThreshold_IsKeptByTheLedger_AndNotNudged_AndLandsNearIt()
        {
            // The footprint (3 x 4) is bigger than the building: the doorstep at z -1.5 is inside it, but a structure has no pit.
            var grave = _go.GetComponent<Grave>();
            var so = new SerializedObject(grave);
            so.FindProperty("pitSize").vector2Value = new Vector2(3f, 4f);
            so.ApplyModifiedPropertiesWithoutUndo();
            _threshold.transform.localPosition = new Vector3(0f, 0f, -1.5f);
            var at = _threshold.transform.position;
            Assert.IsFalse(grave.PitContains(at, 0.15f), "a building has no pit");
            Assert.IsFalse(grave.FootprintContains(at), "the doorstep is outside the building's own footprint");

            var rest = LootPickup.SpawnBuried(new LootItem(_bones), at, Quaternion.identity);
            rest.Unbury();
            Assert.IsTrue(rest.IsCollectable);
            Assert.IsTrue(LeftBehind.Keeps(rest), "the Ledger keeps loot lying at the doorstep");
            LootPickup.ReleaseAllLoose();
            Assert.AreEqual(at, LootLanding.Nudge(at, null), "a landing at the doorstep is not pushed off");

            grave.ApplyWork(100f, 1f);
            var spilled = InWorld();
            Assert.AreEqual(1, spilled.Length);
            foreach (var p in spilled)
                Assert.LessOrEqual(Vector3.Distance(p.LandingPoint, at), 1.5f, "the spill lands at the Threshold");
        }

        [TestCase("PF_GraveSet_Crypt")]
        [TestCase("PF_GraveSet_Mausoleum")]
        public void AMinion_WorksAStructure_FromItsThreshold_WithinReachOfTheDoor(string prefabName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Art/Prefabs/Game/{prefabName}.prefab");
            var go = Object.Instantiate(prefab);
            try
            {
                var grave = go.GetComponent<Grave>();
                grave.Init(Asset(prefabName == "PF_GraveSet_Crypt" ? "Grave_Crypt" : "Grave_Mausoleum"), new RngStream(3));
                var threshold = go.transform.Find("Threshold");
                Assert.AreEqual(threshold.position, MinionBrain.WorkPointOf(grave), "the work point is the doorstep, not the pivot");
                var door = go.transform.Find("Door").GetComponent<Collider>();
                var near = door.ClosestPoint(threshold.position);
                float flat = Vector2.Distance(new Vector2(near.x, near.z), new Vector2(threshold.position.x, threshold.position.z));
                Assert.LessOrEqual(flat, 1.7f, "the doorstep is within a minion's dig reach of the door");
                Assert.Greater(Vector3.Distance(go.transform.position, threshold.position), 1.7f * 0.5f);
                Assert.IsFalse(grave.FootprintContains(threshold.position), "the doorstep is outside the building");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void NearestFreeTarget_DiggerSkipsAStructure_InternAndMinerTakeIt()
        {
            _go.transform.position = new Vector3(10f, 0f, 0f);
            var grave = _go.GetComponent<Grave>();
            // Edit mode never runs OnEnable, so register the grave the way it would.
            var all = (List<Grave>)typeof(Grave).GetField("s_all", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            all.Add(grave);
            var find = typeof(MinionBrain).GetMethod("NearestFreeTarget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            IWorkTarget Find(MinionRole role)
            {
                var m = new GameObject("Minion");
                try
                {
                    var brain = m.AddComponent<MinionBrain>();
                    var so = new SerializedObject(brain);
                    so.FindProperty("role").intValue = (int)role;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    return (IWorkTarget)find.Invoke(brain, null);
                }
                finally { Object.DestroyImmediate(m); }
            }
            Assert.IsNull(Find(MinionRole.Digger), "a digger skips a structure");
            Assert.AreSame(grave, Find(MinionRole.Intern), "an intern takes it when nothing else is free");
            Assert.AreSame(grave, Find(MinionRole.Miner), "so does a miner");
            all.Remove(grave);
        }

        [TestCase("PF_GraveSet_Crypt", Footprint.Crypt)]
        [TestCase("PF_GraveSet_Mausoleum", Footprint.Mausoleum)]
        public void TheBuiltSet_HasADoor_ABrokenDoor_AndAThreshold(string prefabName, Footprint footprint)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Art/Prefabs/Game/{prefabName}.prefab");
            Assert.IsNotNull(prefab, $"{prefabName} missing: run the scene build");
            var go = Object.Instantiate(prefab);
            try
            {
                var grave = go.GetComponent<Grave>();
                Assert.IsNotNull(grave);
                Assert.IsNull(grave.Marker, "a structure has no marker");
                var door = go.transform.Find("Door");
                Assert.IsNotNull(door);
                var col = door.GetComponent<Collider>();
                Assert.IsNotNull(col, "the pick has a door face to hit");
                Assert.AreSame(grave, col.GetComponentInParent<Grave>(), "a blow on the door works the grave");
                Assert.IsNull(col.GetComponentInParent<Breakable>(), "no Breakable stands between the door and the grave");
                var broken = go.transform.Find("DoorBroken");
                Assert.IsNotNull(broken);
                Assert.IsFalse(broken.gameObject.activeSelf);
                Assert.IsNotNull(go.transform.Find("Threshold"));
                var size = Footprints.Of(footprint);
                var b = new Bounds(go.transform.position, Vector3.zero);
                bool any = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                Assert.IsTrue(any);
                Assert.LessOrEqual(b.size.x, size.x + 0.01f, "inside the footprint, across");
                Assert.LessOrEqual(b.size.z, size.y + 0.01f, "inside the footprint, along");
                Assert.Greater(b.size.x, size.x * 0.6f, "and filling most of it");

                grave.Init(Asset(footprint == Footprint.Crypt ? "Grave_Crypt" : "Grave_Mausoleum"), new RngStream(5));
                Assert.IsTrue(door.gameObject.activeSelf);
                Assert.IsTrue(grave.ApplyWork(100f, 1f), "it breaks");
                Assert.IsFalse(door.gameObject.activeSelf);
                Assert.IsTrue(broken.gameObject.activeSelf);
            }
            finally
            {
                LootPickup.ReleaseAllLoose();
                Object.DestroyImmediate(go);
            }
        }
    }
}
