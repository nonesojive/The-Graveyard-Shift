using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Save;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// Night 0 in the real scene (intro/onboarding Task 5): a New Shift that asked for the onboarding plays an
    /// uncounted, untimed night with one fixed shallow grave (a bone and a coin), no report or mailman after it, the
    /// wallet zeroed at clock-off, and an invisible wall at the stair top the director can lock. With no request the
    /// scene starts as today.
    /// </summary>
    public class OnboardingSceneTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            ForgetLoot();
            _folder = Path.Combine(Path.GetTempPath(), "gs_onboarding_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            SaveStore.PathOverride = _folder;
            RunRequest.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RunRequest.Clear();
            SaveStore.PathOverride = null;
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); } catch (IOException) { }
            ForgetLoot();
        }

        static void ForgetLoot()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null); // its pool outlives the last test's scene
        }

        // ───────────────────────────── helpers ─────────────────────────────

        /// <summary>A New Shift with the onboarding, straight into the Graveyard scene, until Night 0 has fallen.</summary>
        static IEnumerator LoadNightZero()
        {
            RunRequest.StartNew(seed: 7, onboard: true);
            yield return ClockOffTests.LoadScene();
            var night = Object.FindFirstObjectByType<NightController>();
            Assert.IsTrue(night.IsOnboardingNight, "an onboarding run starts Night 0 at once");
            yield return night.UntilNightReady();
        }

        static NightController Night => Object.FindFirstObjectByType<NightController>();

        /// <summary>Waits for the summons, then digs every grave out; returns the loot that came out of them.</summary>
        static IEnumerator DigAll(List<LootPickup> into)
        {
            for (float t = 0f; t < 6f && Grave.All.Count == 0; t += Time.deltaTime) yield return null;
            var graves = Object.FindFirstObjectByType<GraveyardGenerator>().Spawned.ToList();
            for (float t = 0f; t < 6f && graves.Any(g => g != null && !g.IsDiggable && g.State != GraveState.Empty); t += Time.deltaTime)
                yield return null;
            var before = new HashSet<LootPickup>(LootPickup.Loose);
            foreach (var g in graves)
                for (int k = 0; k < 50 && g.IsDiggable; k++) g.ApplyDig(10f, 1f);
            into.AddRange(LootPickup.Loose.Where(p => !before.Contains(p)));
        }

        static string PityLine(GameSession s) =>
            string.Join(";", s.LootRoller.CapturePity().Select(e => e.type.name + "=" + e.chance));

        static void PlayerOnTheLawn()
        {
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var top = GameObject.Find("StairTop").transform.position;
            player.Teleport(top + new Vector3(4f, 0.1f, 4f), Quaternion.identity);
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        // ───────────────────────────── tests ─────────────────────────────

        [UnityTest]
        public IEnumerator NightZero_HasOneShallowGrave_BoneAndCoin()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            string pity = PityLine(s);
            var spawned = Object.FindFirstObjectByType<GraveyardGenerator>().Spawned;
            Assert.AreEqual(1, spawned.Count, "one grave");
            var grave = spawned[0];
            Assert.AreEqual("Grave_Shallow", grave.Type.name);
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            var plot = gen.YardPlotPositions(s.Config)[GraveyardGenerator.OnboardingPlot];
            Assert.Less(Vector2.Distance(Flat(grave.transform.position), Flat(plot)), 0.05f, "on the onboarding plot");

            var got = new List<LootPickup>();
            yield return DigAll(got);
            CollectionAssert.AreEquivalent(new[] { "Loot_Bones", "Loot_Coin" }, got.Select(p => p.Item.Def.name).ToArray(),
                "exactly a bone and a coin lie in the pit");
            // Final review 5: the coin lies beside the bone, not on it (the first E is "pick up the bone").
            var boneAt = got.First(p => p.Item.Def.name == "Loot_Bones").transform.position;
            var coinAt = got.First(p => p.Item.Def.name == "Loot_Coin").transform.position;
            Assert.Greater(Vector2.Distance(Flat(boneAt), Flat(coinAt)), 0.15f, "the coin lies beside the bone");
            Assert.AreEqual(pity, PityLine(s), "the dig did not move the goods pity");
        }

        /// <summary>The fixed plot is the opened yard plot nearest the walk from the stair top to the portal.</summary>
        [UnityTest]
        public IEnumerator OnboardingPlot_IsNearestTheStairsToPortalWalk()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var gen = Object.FindFirstObjectByType<GraveyardGenerator>();
            var plots = gen.YardPlotPositions(s.Config);
            Assert.AreEqual(s.Config.startYardPlotCap, plots.Count);
            Vector2 a = Flat(GameObject.Find("StairTop").transform.position), b = Flat(Portal.Active.transform.position);
            int best = 0;
            for (int i = 1; i < plots.Count; i++)
                if (DistanceToSegment(Flat(plots[i]), a, b) < DistanceToSegment(Flat(plots[best]), a, b)) best = i;
            Assert.AreEqual(best, GraveyardGenerator.OnboardingPlot,
                $"plot {best} is nearest the walk ({DistanceToSegment(Flat(plots[best]), a, b):F2} m off it)");
        }

        [UnityTest]
        public IEnumerator OnboardingTree_IsTheNearestYardSapling()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            var night = Night;
            var tree = night.OnboardingTree;
            Assert.IsNotNull(tree, "the tutorial tree was resolved");
            var decor = GameObject.Find("Graveyard/Decor").transform;
            Assert.IsTrue(tree.transform.IsChildOf(decor), "a yard tree (saved broken by RunSaver.TreeId)");
            Assert.AreEqual(2, tree.Drops.Count, "a sapling: two Dead Branches");
            Assert.IsTrue(tree.Drops.All(d => d != null && d.name == "Loot_DeadBranch"));
            var plot = Flat(Object.FindFirstObjectByType<GraveyardGenerator>().YardPlotPositions(s.Config)[GraveyardGenerator.OnboardingPlot]);
            foreach (var b in decor.GetComponentsInChildren<Breakable>(true))
                if (b.Drops.Count == 2 && b != tree)
                    Assert.GreaterOrEqual(Vector2.Distance(Flat(b.transform.position), plot), Vector2.Distance(Flat(tree.transform.position), plot),
                        $"{b.name} is nearer the grave");
        }

        [UnityTest]
        public IEnumerator NightZero_IsUntimed()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            PlayerOnTheLawn();
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase);
            Assert.IsTrue(s.Clock.TimerHeld);
            float remaining = s.Clock.Remaining;
            Time.captureDeltaTime = 0.5f;
            float t0 = Time.time;
            while (Time.time - t0 < 200f) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase, "200 s later Night 0 is still running");
            Assert.AreEqual(remaining, s.Clock.Remaining, "and its timer never moved");
        }

        [UnityTest]
        public IEnumerator NightZero_CountsAsNoNight()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            var night = Night;
            PlayerOnTheLawn();
            Assert.AreEqual(0, s.Clock.NightIndex, "Night 0 is not Night 1");
            int ended = 0;
            night.OnboardingNightEnded += () => ended++;
            night.EndNight();
            Assert.AreEqual(1, ended);
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "straight to the Day");
            Assert.AreEqual(0, s.Clock.NightIndex);
            Assert.IsFalse(night.IsOnboardingNight);
            Assert.IsTrue(s.TutorialDone);
            yield return null;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            // Linda's Gary lines are up (Meet Gary): the stairs line waits until she has vanished (final review 1;
            // ShopLockedWhileLindaIsDownstairs checks it shows after). The next night is numbered 1.
            Assert.AreEqual(OnboardingStep.MeetGary, Director.Flow.Current);
            Assert.IsNull(hud.PromptLine(s, s.Clock.Phase), "no stairs line during Meet Gary");
            Assert.AreEqual("Climb the crypt stairs to start Night 1", hud.DayPromptLine(s.Clock.NightIndex + 1));

            // The next night is Night 1, on Night 1's own streams (as a skipped run).
            night.BeginNight();
            Assert.AreEqual(1, s.Clock.NightIndex);
            Assert.AreEqual(s.Run.ForNight(1).Seed, s.NightRng.Seed);
            Assert.IsFalse(night.IsOnboardingNight);
            yield return night.UntilNightReady();
            Assert.Greater(Object.FindFirstObjectByType<GraveyardGenerator>().Spawned.Count, 1, "Night 1 lays out the yard as usual");
        }

        [UnityTest]
        public IEnumerator NightZero_HasNoMailmanOrReport()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            var night = Night;
            PlayerOnTheLawn();
            int reports = 0;
            night.ReportReady += _ => reports++;
            night.EndNight();
            yield return null;
            yield return null;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.IsNull(Object.FindFirstObjectByType<Mailman>(), "no mailman after Night 0");
            Assert.IsNull(night.LastIssue, "no newsletter");
            Assert.AreEqual(0, reports, "ReportReady was not raised");
            Assert.AreEqual(0, night.LastReport.Night, "no report was written");
            Assert.IsFalse(night.ReportOpen);
            Assert.IsFalse(night.MailmanWaiting);
        }

        [UnityTest]
        public IEnumerator NightZero_ZeroesTheWallet()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            var night = Night;
            PlayerOnTheLawn();
            var got = new List<LootPickup>();
            yield return DigAll(got);
            Assert.AreEqual(2, got.Count);
            var portal = Portal.Active;
            for (int i = 0; i < got.Count; i++) got[i].transform.position = portal.BaseCentre + new Vector3(i * 0.4f - 0.2f, 0.1f, 0f);
            Assert.AreEqual(2, portal.FlushOffered(), "both are on the base");
            Assert.Greater(s.Wallet.Get(Resource.Power) + s.Wallet.Get(Resource.Metal) + s.Wallet.Get(Resource.Wood), 0.0, "the deposit paid");

            night.EndNight();
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                Assert.AreEqual(0.0, s.Wallet.Get((Resource)i), $"{(Resource)i} held is zero");
                Assert.AreEqual(0.0, s.Wallet.LifetimeEarned((Resource)i), $"{(Resource)i} lifetime is zero");
                Assert.AreEqual(0.0, s.Wallet.EarnedThisNight[(Resource)i], $"{(Resource)i} tonight is zero");
            }
            // The save is the Day before Night 1, a normal (not skip-rewritten) save.
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var d));
            Assert.AreEqual(1, d.nextNight);
            Assert.IsTrue(d.tutorialDone);
            Assert.IsTrue(d.walletLifetime.All(v => v == 0.0));
            Assert.IsTrue(d.walletCurrent.All(v => v == 0.0));
        }

        [UnityTest]
        public IEnumerator StairsLocked_BlocksTheWayDownAndRaisesRefused()
        {
            yield return LoadNightZero();
            var s = GameSession.Current;
            var night = Night;
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var input = player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false; // the test walks the player itself
            var wall = GameObject.Find("OnboardingStairWall");
            Assert.IsNotNull(wall, "the scene has the stair wall");
            var box = wall.GetComponent<BoxCollider>();
            Assert.IsNotNull(box);
            Assert.IsFalse(wall.transform.IsChildOf(GameObject.Find("Graveyard").transform), "not under the NavMesh-baked yard root");
            // Task 6: the director locks the stairs as Night 0 starts.
            Assert.IsTrue(night.StairsLocked, "the director locked the stairs at Night 0's start");
            Assert.IsTrue(box.enabled);

            int refused = 0;
            float firstAt = float.NaN;
            night.StairsRefused += () => { refused++; if (float.IsNaN(firstAt)) firstAt = Time.time; };

            // Walk at it from the stair top: the wall holds, the night goes on. A fixed frame time and timings measured
            // from the first refusal (the cooldown is 4 s of game time; real frame times made this flaky in Task 5).
            Time.captureDeltaTime = 1f / 30f;
            var top = GameObject.Find("StairTop").transform;
            player.Teleport(top.position + Vector3.up * 0.05f, Quaternion.Euler(0f, 180f, 0f));
            for (float t = 0f; t < 1.5f; t += Time.deltaTime) { player.SetMoveInput(Vector2.up, false); yield return null; }
            Assert.Greater(player.transform.position.y, -0.5f, "still on the surface: the wall stopped the player");
            Assert.AreEqual(1, refused, "refused once on reaching the wall");
            while (Time.time - firstAt < 3.6f) { player.SetMoveInput(Vector2.up, false); yield return null; }
            Assert.AreEqual(1, refused, "not again within 4 s");
            while (Time.time - firstAt < 4.4f) { player.SetMoveInput(Vector2.up, false); yield return null; }
            Assert.AreEqual(2, refused, "again after 4 s");
            player.SetMoveInput(Vector2.zero, false);
            Time.captureDeltaTime = 0f;

            // Even at the stair foot (teleported past it), a locked stair does not end Night 0.
            var foot = GameObject.Find("StairFootZone").transform;
            player.Teleport(foot.position, Quaternion.identity);
            yield return null;
            yield return null;
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase, "the locked stairs do not end the night");

            night.StairsLocked = false;
            Assert.IsFalse(box.enabled);
            yield return null;
            yield return null;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "unlocked, the stair foot ends Night 0");
        }

        [UnityTest]
        public IEnumerator NoRequest_StartsAsToday()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Night;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "the Day before Night 1");
            Assert.AreEqual(0, s.Clock.NightIndex);
            Assert.IsFalse(night.IsOnboardingNight);
            Assert.AreEqual(0, Object.FindFirstObjectByType<GraveyardGenerator>().Spawned.Count);
            night.StairsLocked = true;
            Assert.IsFalse(night.StairsLocked, "never locked outside the onboarding");
            Assert.IsFalse(GameObject.Find("OnboardingStairWall").GetComponent<BoxCollider>().enabled);
            Assert.IsNull(night.OnboardingTree);
            night.BeginNight();
            Assert.AreEqual(1, s.Clock.NightIndex);
            yield return night.UntilNightReady();
            Assert.Greater(Object.FindFirstObjectByType<GraveyardGenerator>().Spawned.Count, 1);
        }

        // ═════════════════════ Task 6: the director runs Night 0 ═════════════════════

        /// <summary>Records what the director asks Linda to say (Task 7 builds the real bubble and box).</summary>
        sealed class FakeSpeaker : IOnboardingSpeaker
        {
            public readonly List<string> Said = new();
            public readonly List<string> SaidOnce = new();
            public DialogueLine Current;
            public System.Action<string> PendingName;
            public string NameToGive = "Ada";

            public void Say(DialogueLine line, string name) { Said.Add(line.Id); Current = line; }
            public void SayOnce(DialogueLine line, string name) => SaidOnce.Add(line.Id);
            public bool WaitingForE => Current.Id != null && Current.WaitsForE;
            public void AskName(System.Action<string> onConfirmed) { Current = default; PendingName = onConfirmed; }

            /// <summary>The player confirms the name sticker.</summary>
            public void ConfirmName()
            {
                var cb = PendingName;
                PendingName = null;
                Assert.IsNotNull(cb, "the name sticker is up");
                cb(NameToGive);
            }
        }

        static OnboardingDirector Director => Object.FindFirstObjectByType<OnboardingDirector>();
        static FirstPersonMotor Player => Object.FindFirstObjectByType<FirstPersonMotor>();
        static PlayerVerbs Verbs => Player.GetComponent<PlayerVerbs>();
        static Grave TheGrave => Object.FindFirstObjectByType<GraveyardGenerator>().Spawned[0];

        /// <summary>Night 0 with the director restarted on a recording speaker; the player's input adapter is off.</summary>
        static IEnumerator Directed(FakeSpeaker fake, List<OnboardingStep> steps = null)
        {
            yield return LoadNightZero();
            var d = Director;
            Assert.IsNotNull(d, "the scene has the OnboardingDirector");
            Assert.IsNotNull(d.Linda, "the director has a Linda");
            var input = Player.GetComponent<PlayerInputAdapter>();
            if (input != null) input.enabled = false;
            d.Init(fake, d.Linda);
            Assert.IsTrue(d.Active, "the director runs Night 0");
            Assert.AreEqual(OnboardingStep.Arrival, d.Flow.Current);
            if (steps != null) d.Flow.StepChanged += (_, to) => steps.Add(to);
            yield return null; // her teleport happens in the next frame
            // The summon-in finishes (the grave and its cross are disabled while it plays).
            for (float t = 0f; t < 6f && Grave.All.Count == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, Grave.All.Count, "the grave is in");
        }

        /// <summary>Arrival and Terms: E through the lines, the name sticker confirmed.</summary>
        static IEnumerator ReadArrival(OnboardingDirector d, FakeSpeaker fake)
        {
            Assert.AreEqual(OnboardingLines.NameStickerAfter, fake.Current.Id, "she opens with the nametag line");
            Assert.IsTrue(d.WaitingForE);
            d.Advance();
            fake.ConfirmName();
            yield return null;
            Assert.AreEqual(OnboardingStep.Terms, d.Flow.Current);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(d.WaitingForE, "a terms line waits for E");
                d.Advance();
                yield return null;
            }
            Assert.AreEqual(OnboardingStep.WalkOver, d.Flow.Current);
        }

        static void Face(Vector3 from, Vector3 at)
        {
            var flat = at - from;
            flat.y = 0f;
            Player.Teleport(from, Quaternion.LookRotation(flat.sqrMagnitude > 1e-4f ? flat : Vector3.forward));
            Player.Camera.transform.LookAt(at);
        }

        static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, new Vector3(1f, 0f, 1f).normalized, new Vector3(-1f, 0f, -1f).normalized };

        /// <summary>Stands beside <paramref name="target"/> with the crosshair on it (a Work(0) probe checks the aim).</summary>
        static bool AimAt(IWorkTarget target, Vector3 centre)
        {
            foreach (var side in Sides)
            foreach (float dist in new[] { 1.4f, 1.9f })
            foreach (float h in new[] { 0.15f, 0.4f, 0.7f, 1.0f, 1.3f })
            {
                Face(new Vector3(centre.x, 0.05f, centre.z) + side * dist, centre + Vector3.up * h);
                Verbs.Work(0f);
                if (ReferenceEquals(Verbs.Target, target)) return true;
            }
            return false;
        }

        /// <summary>Works <paramref name="target"/> through with the player's verbs (Work), aimed like a player would.</summary>
        static IEnumerator WorkThrough(IWorkTarget target, Vector3 centre, string what)
        {
            for (int i = 0; i < 80 && target.IsWorkable; i++)
            {
                Assert.IsTrue(AimAt(target, centre), $"the crosshair finds {what}");
                Verbs.Work(0.6f);
                yield return null;
            }
            Assert.IsFalse(target.IsWorkable, $"{what} was worked through");
        }

        /// <summary>Picks <paramref name="p"/> up with E (PlayerVerbs.PickUp), aimed at it.</summary>
        static IEnumerator PickUp(LootPickup p, string what)
        {
            for (float t = 0f; t < 3f && !p.IsCollectable; t += Time.deltaTime) yield return null; // still landing
            var carry = Night.PlayerStack;
            // E takes the loot nearest the crosshair: stand on the far side of p from any loot beside it, so p is nearer.
            var at = p.transform.position;
            var other = LootPickup.Loose.Where(q => q != p && q.IsCollectable && Vector2.Distance(Flat(q.transform.position), Flat(at)) < 2.5f)
                .OrderBy(q => Vector2.Distance(Flat(q.transform.position), Flat(at))).FirstOrDefault();
            var sides = new List<Vector3>();
            // Night 0's grave lays the coin beside the bone (final review 5), never on it: nothing to slide aside.
            if (other != null)
            {
                var away = at - other.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude > 1e-4f) sides.Add(away.normalized);
            }
            sides.AddRange(Sides);
            int before = carry.Count;
            foreach (var side in sides)
            {
                Face(new Vector3(at.x, 0.05f, at.z) + side * 1.1f, at + Vector3.up * 0.15f);
                Verbs.PickUp();
                if (carry.Carried.Contains(p)) break;
            }
            Assert.IsTrue(carry.Carried.Contains(p), $"picked up {what}");
            Assert.AreEqual(before + 1, carry.Count, $"only {what} was picked up");
            yield return null;
        }

        /// <summary>Sets the player's whole stack down on the portal's base and waits until the portal has it.</summary>
        static IEnumerator SetDownOnTheBase()
        {
            var carry = Night.PlayerStack;
            var items = carry.Carried.ToList();
            carry.SetDownAround(Portal.Active.transform.position, 0.8f);
            Assert.Greater(items.Count, 0, "something to set down");
            for (float t = 0f; t < 3f && items.Any(p => p.gameObject.activeInHierarchy && !p.IsOffered); t += Time.deltaTime)
                yield return null;
            Assert.IsFalse(items.Any(p => p.gameObject.activeInHierarchy && !p.IsOffered), "the portal took the whole load");
            yield return null;
            yield return null;
        }

        static LootPickup LooseOf(string def, Vector3 near, float within = 30f) =>
            LootPickup.Loose.Where(p => p != null && p.Item.Def != null && p.Item.Def.name == def &&
                                       Vector2.Distance(Flat(p.transform.position), Flat(near)) <= within && !Portal.Active.IsOnBase(p.transform.position))
                .OrderBy(p => Vector2.Distance(Flat(p.transform.position), Flat(near))).FirstOrDefault();

        static List<LootPickup> FlyingOrLooseOf(string def) =>
            LootPickup.Loose.Concat(LootPickup.Flying).Where(p => p != null && p.Item.Def != null && p.Item.Def.name == def).ToList();

        /// <summary>Digs the grave out with the player's verbs; returns the bone and the coin.</summary>
        static IEnumerator Dig(Grave grave, List<LootPickup> into)
        {
            yield return WorkThrough(grave, grave.transform.position, "the grave");
            for (int i = 0; i < 3; i++) yield return null;
            into.Add(LooseOf("Loot_Bones", grave.transform.position, 4f));
            into.Add(LooseOf("Loot_Coin", grave.transform.position, 4f));
            Assert.IsTrue(into.All(p => p != null), "a bone and a coin lie in the opened grave");
        }

        static Breakable CrossOf(Grave g) => g.GetComponentsInChildren<Breakable>(true).First();

        static IEnumerator BreakAndCollect(Breakable b, string what, string dropDef, int expect, List<LootPickup> into)
        {
            var before = new HashSet<LootPickup>(FlyingOrLooseOf(dropDef));
            yield return WorkThrough(b, b.transform.position, what);
            for (float t = 0f; t < 2f && LootPickup.FlyingCount > 0; t += Time.deltaTime) yield return null;
            var got = FlyingOrLooseOf(dropDef).Where(p => !before.Contains(p)).ToList();
            Assert.AreEqual(expect, got.Count, $"{what} dropped {expect} {dropDef}");
            into.AddRange(got);
        }

        /// <summary>Lets the Dawn countdown run out (fixed frame time, so it takes a few frames of real time).</summary>
        static IEnumerator UntilOvertime()
        {
            var s = GameSession.Current;
            Time.captureDeltaTime = 0.1f;
            for (int i = 0; i < 200 && s.Clock.Phase != NightPhase.Overtime; i++) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase, "Dawn's countdown ran out");
            yield return null;
        }

        static IEnumerator DownTheStairs()
        {
            Player.Teleport(GameObject.Find("StairFootZone").transform.position, Quaternion.identity);
            yield return null;
            yield return null;
        }

        static IEnumerator ReadGary(OnboardingDirector d)
        {
            Assert.AreEqual(OnboardingStep.MeetGary, d.Flow.Current);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(d.WaitingForE, "Gary's lines wait for E");
                d.Advance();
                yield return null;
            }
        }

        static Zone ShopZone => GameObject.Find("ShopZone").GetComponent<Zone>();

        [UnityTest]
        public IEnumerator Onboarding_RunsStartToFinish_ToTheNight1Day()
        {
            var fake = new FakeSpeaker();
            var steps = new List<OnboardingStep>();
            yield return Directed(fake, steps);
            var s = GameSession.Current;
            var d = Director;
            var night = Night;
            var grave = TheGrave;
            Assert.IsTrue(night.StairsLocked);
            Assert.IsTrue(d.Linda.gameObject.activeSelf, "Linda is there at the stair top");
            Assert.Less(Vector3.Distance(d.Linda.position, GameObject.Find("StairTop").transform.position), 5f);

            yield return ReadArrival(d, fake);
            Assert.AreEqual("Ada", s.PlayerName, "the sticker's name is the run's");
            for (int i = 0; i < 3; i++) yield return null;
            Assert.Less(Vector2.Distance(Flat(d.Linda.position), Flat(grave.transform.position)), 4f, "she teleported beside the grave");
            Assert.AreEqual(OnboardingLines.Objective(OnboardingStep.WalkOver), d.Objective);

            // Walk over: within 3 m of the grave.
            Player.Teleport(grave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            yield return null;
            Assert.AreEqual(OnboardingStep.Dig, d.Flow.Current);

            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return null;
            Assert.AreEqual(OnboardingStep.PickUpBone, d.Flow.Current);
            yield return PickUp(dug[0], "the bone");
            yield return null;
            Assert.AreEqual(OnboardingStep.DepositBone, d.Flow.Current);
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.DepositCoin, d.Flow.Current);
            yield return PickUp(dug[1], "the coin");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.BreakCross, d.Flow.Current);

            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            yield return null;
            Assert.AreEqual(OnboardingStep.BreakTree, d.Flow.Current);
            var tree = night.OnboardingTree;
            yield return BreakAndCollect(tree, "the tree", "Loot_DeadBranch", 2, wood);
            yield return null;
            Assert.AreEqual(OnboardingStep.DepositWood, d.Flow.Current);
            yield return PickUp(wood[0], "the splintered cross");
            yield return PickUp(wood[1], "a branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current);
            Assert.IsFalse(s.Clock.TimerHeld, "Dawn started the countdown");
            Assert.LessOrEqual(s.Clock.Remaining, 5f);

            yield return UntilOvertime();
            Assert.AreEqual(OnboardingStep.CleanUp, d.Flow.Current);
            Assert.AreEqual(0, night.PlayerStack.Count);
            yield return PickUp(wood[2], "the last branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.ClockOff, d.Flow.Current);
            Assert.IsFalse(night.StairsLocked, "Clock off opens the stairs");
            for (int i = 0; i < 3; i++) yield return null;
            // Task 7 ruling: she teleports away once her clock-off line has typed and held, not before.
            Assert.IsTrue(d.Linda.gameObject.activeSelf, "she stays while her clock-off line types and holds");
            Assert.AreEqual("linda.clockoff.01", fake.Current.Id);
            float hold = fake.Current.Text.Length / OnboardingDirector.CharsPerSecond + OnboardingDirector.LineHold;
            Time.captureDeltaTime = 0.1f;
            float leaveT0 = Time.time;
            while (Time.time - leaveT0 < hold - 0.6f) yield return null;
            Assert.IsTrue(d.Linda.gameObject.activeSelf, "still there just before the hold ends");
            while (Time.time - leaveT0 < hold + 0.5f) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.IsFalse(d.Linda.gameObject.activeSelf, "she teleported away after her line");

            yield return DownTheStairs();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.AreEqual(OnboardingStep.MeetGary, d.Flow.Current);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(d.Linda.gameObject.activeSelf, "she is beside the counter");
            yield return ReadGary(d);

            CollectionAssert.AreEqual(new[]
            {
                OnboardingStep.Terms, OnboardingStep.WalkOver, OnboardingStep.Dig, OnboardingStep.PickUpBone,
                OnboardingStep.DepositBone, OnboardingStep.DepositCoin, OnboardingStep.BreakCross, OnboardingStep.BreakTree,
                OnboardingStep.DepositWood, OnboardingStep.Dawn, OnboardingStep.CleanUp, OnboardingStep.ClockOff,
                OnboardingStep.MeetGary, OnboardingStep.Done,
            }, steps, "all 14 steps, in order");
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "the Day before Night 1");
            Assert.AreEqual(0, s.Clock.NightIndex);
            Assert.IsTrue(s.TutorialDone);
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                Assert.AreEqual(0.0, s.Wallet.Get((Resource)i), $"{(Resource)i} is zero");
                Assert.AreEqual(0.0, s.Wallet.LifetimeEarned((Resource)i), $"{(Resource)i} lifetime is zero");
            }
            Assert.IsFalse(d.Active, "the director is done");
            Assert.IsNull(d.Objective);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsFalse(d.Linda.gameObject.activeSelf, "Linda is gone");
            CollectionAssert.Contains(fake.Said, "linda.meetgary.03");
        }

        /// <summary>Waits until the portal has swallowed these and handed them back to the shared pool.</summary>
        static IEnumerator UntilPooled(List<LootPickup> items, string what)
        {
            for (float t = 0f; t < 6f && items.Any(p => p.gameObject.activeInHierarchy); t += Time.deltaTime) yield return null;
            Assert.IsFalse(items.Any(p => p.gameObject.activeInHierarchy), $"{what} were paid and pooled");
        }

        /// <summary>
        /// Review fix 1: at a player's pace the portal has paid the bone and coin (their objects back in the pool) before
        /// the cross is punched, so the cross and branches come out of reused objects. Wood must still complete, and
        /// Linda's spare branch (dropped after the first load has been pooled) reuses one of them too.
        /// </summary>
        [UnityTest]
        public IEnumerator NaturalPace_ReusedPoolObjects_StillTrackTheWood()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var s = GameSession.Current;
            var d = Director;
            var night = Night;
            var grave = TheGrave;
            yield return ReadArrival(d, fake);
            Player.Teleport(grave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return PickUp(dug[0], "the bone");
            yield return PickUp(dug[1], "the coin");
            yield return SetDownOnTheBase();
            yield return UntilPooled(dug, "the bone and the coin");
            Assert.AreEqual(OnboardingStep.BreakCross, d.Flow.Current);

            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            Assert.IsTrue(dug.Contains(wood[0]), "the cross came out of a pooled bone or coin object (what this test is for)");
            yield return null;
            Assert.AreEqual(OnboardingStep.BreakTree, d.Flow.Current);
            yield return BreakAndCollect(night.OnboardingTree, "the tree", "Loot_DeadBranch", 2, wood);
            Assert.AreEqual(OnboardingStep.DepositWood, d.Flow.Current);
            Assert.IsTrue(wood[0].Guided, "the reused object shows the cross's focus cue (its own slot, not the coin's)");
            Assert.AreEqual(1, wood.Skip(1).Count(p => p.Guided), "one branch is the target");
            yield return PickUp(wood[0], "the splintered cross");
            yield return PickUp(wood[1], "a branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current, "the wood step completed with reused objects");

            // The first load is pooled, then the second branch goes in before the countdown ends: Linda's spare comes
            // out of the pool.
            var firstLoad = new List<LootPickup> { wood[0], wood[1] };
            yield return UntilPooled(firstLoad, "the cross and the first branch");
            Assert.AreEqual(NightPhase.Running, s.Clock.Phase, "still counting down");
            yield return PickUp(wood[2], "the second branch");
            yield return SetDownOnTheBase();
            CollectionAssert.Contains(fake.Said, OnboardingLines.Keen.Id);
            yield return UntilOvertime();
            Assert.AreEqual(OnboardingStep.CleanUp, d.Flow.Current);
            var spare = LooseOf("Loot_DeadBranch", grave.transform.position, 8f);
            Assert.IsNotNull(spare, "Linda's branch lies near the grave");
            Assert.IsTrue(firstLoad.Contains(spare) || dug.Contains(spare), "her branch reused a pooled object");
            Assert.IsTrue(spare.Guided, "the clean-up target has the focus cue");
            yield return PickUp(spare, "Linda's branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.ClockOff, d.Flow.Current);
            yield return DownTheStairs();
            yield return ReadGary(d);
            Assert.AreEqual(OnboardingStep.Done, d.Flow.Current);
            Assert.IsTrue(s.TutorialDone);
        }

        /// <summary>Review fix 2: a second Init (Task 7 swapping in the real speaker) keeps the step and what was done.</summary>
        [UnityTest]
        public IEnumerator SecondInit_MidDig_KeepsTheStepAndProgress()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var d = Director;
            var grave = TheGrave;
            yield return ReadArrival(d, fake);
            Player.Teleport(grave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            yield return null;
            Assert.AreEqual(OnboardingStep.Dig, d.Flow.Current);
            // Done before the swap: the cross is broken and the grave half dug.
            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            Assert.IsTrue(AimAt(grave, grave.transform.position), "aimed at the grave");
            Verbs.Work(1f);
            float progress = grave.Progress;
            Assert.Greater(progress, 0f);

            var flow = d.Flow;
            var second = new FakeSpeaker();
            d.Init(second, d.Linda);
            Assert.AreSame(flow, d.Flow, "the same run, not a restart");
            Assert.AreEqual(OnboardingStep.Dig, d.Flow.Current, "still at Dig");
            Assert.IsTrue(d.Flow.IsDone(OnboardingStep.BreakCross), "the cross broken before the swap still counts");
            Assert.AreEqual("linda.dig.01", second.Current.Id, "the new speaker picks up the line that is up");
            Assert.AreEqual(progress, grave.Progress);
            yield return null;

            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return null;
            Assert.AreEqual(OnboardingStep.PickUpBone, d.Flow.Current, "the grave opened after the swap is seen");
            yield return PickUp(dug[0], "the bone");
            yield return null;
            Assert.AreEqual(OnboardingStep.DepositBone, d.Flow.Current);
            CollectionAssert.Contains(second.Said, "linda.pickupbone.01", "the new speaker gets the lines from now on");
        }

        [UnityTest]
        public IEnumerator OutOfOrder_CrossFirst_StillFinishes()
        {
            var fake = new FakeSpeaker();
            var steps = new List<OnboardingStep>();
            yield return Directed(fake, steps);
            var s = GameSession.Current;
            var d = Director;
            var night = Night;
            var grave = TheGrave;

            // The cross is punched before anything else (during the arrival lines, before the dig).
            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            Player.Teleport(GameObject.Find("StairTop").transform.position + new Vector3(0f, 0.05f, 0.5f), Quaternion.identity); // back to where she talks
            yield return null;
            yield return ReadArrival(d, fake);
            Player.Teleport(grave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return PickUp(dug[0], "the bone");
            yield return PickUp(dug[1], "the coin");
            yield return SetDownOnTheBase();
            yield return null;
            Assert.AreEqual(OnboardingStep.BreakTree, d.Flow.Current, "the cross is done already: straight to the tree");
            yield return BreakAndCollect(night.OnboardingTree, "the tree", "Loot_DeadBranch", 2, wood);
            yield return PickUp(wood[0], "the splintered cross");
            yield return PickUp(wood[1], "a branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current);
            yield return UntilOvertime();
            yield return PickUp(wood[2], "the last branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.ClockOff, d.Flow.Current);
            yield return DownTheStairs();
            yield return ReadGary(d);
            Assert.AreEqual(OnboardingStep.Done, d.Flow.Current);
            Assert.IsFalse(d.Active);
            CollectionAssert.DoesNotContain(steps, OnboardingStep.BreakCross, "done early, skipped when reached");
            CollectionAssert.DoesNotContain(steps, OnboardingStep.DepositCoin, "bone and coin went in together: the coin step is skipped");
            Assert.IsTrue(s.TutorialDone);
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
        }

        [UnityTest]
        public IEnumerator BothBranchesEarly_LindaDropsOne_CleanUpStillHasWork()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var s = GameSession.Current;
            var d = Director;
            var night = Night;
            var grave = TheGrave;
            yield return ReadArrival(d, fake);
            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return PickUp(dug[0], "the bone");
            yield return PickUp(dug[1], "the coin");
            yield return SetDownOnTheBase();
            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            yield return BreakAndCollect(night.OnboardingTree, "the tree", "Loot_DeadBranch", 2, wood);
            // Everything in one load: the cross and both branches.
            yield return PickUp(wood[0], "the splintered cross");
            yield return PickUp(wood[1], "a branch");
            yield return PickUp(wood[2], "the other branch");
            yield return SetDownOnTheBase();
            CollectionAssert.Contains(fake.Said, OnboardingLines.Keen.Id, "Linda: Oh, keen. I'll drop one myself.");
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current);
            yield return UntilOvertime();
            Assert.AreEqual(OnboardingStep.CleanUp, d.Flow.Current, "clean up still has work");
            var spare = LooseOf("Loot_DeadBranch", grave.transform.position, 8f);
            Assert.IsNotNull(spare, "a Dead Branch lies loose near the grave at Dawn");
            Assert.IsFalse(HaulLeft.Count().Nothing);
            yield return PickUp(spare, "Linda's branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.ClockOff, d.Flow.Current);
        }

        [UnityTest]
        public IEnumerator LostBone_IsRespawnedAtItsMarker()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var d = Director;
            var grave = TheGrave;
            yield return ReadArrival(d, fake);
            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            var home = grave.transform.position;

            // Tossed 30 m away: back near the grave within 3 s.
            var bone = dug[0];
            bone.transform.position = home + new Vector3(30f, 0.2f, 0f);
            Time.captureDeltaTime = 1f / 30f;
            float t0 = Time.time;
            LootPickup back = null;
            while (Time.time - t0 < 3f && (back = LooseOf("Loot_Bones", home, 4f)) == null) yield return null;
            Assert.IsNotNull(back, "the bone is back by the grave within 3 s");
            Assert.AreEqual(1, FlyingOrLooseOf("Loot_Bones").Count, "and only one bone is in the yard");

            // Below the map: the same.
            back.transform.position = home + new Vector3(0f, -10f, 0f);
            t0 = Time.time;
            LootPickup again = null;
            while (Time.time - t0 < 3f && ((again = LooseOf("Loot_Bones", home, 4f)) == null || again.transform.position.y < -1f)) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.IsNotNull(again, "back from below the map within 3 s");
            Assert.Greater(again.transform.position.y, -1f);
            Assert.AreEqual(OnboardingStep.PickUpBone, d.Flow.Current, "and the step still waits for it");
            yield return PickUp(again, "the recovered bone");
            yield return null;
            Assert.AreEqual(OnboardingStep.DepositBone, d.Flow.Current);
        }

        [UnityTest]
        public IEnumerator StairsBeforeClockOff_SaysNotYetOnce()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var d = Director;
            var player = Player;
            Time.captureDeltaTime = 1f / 30f;
            player.Teleport(GameObject.Find("StairTop").transform.position + Vector3.up * 0.05f, Quaternion.Euler(0f, 180f, 0f));
            for (float t = 0f; t < 2f; t += Time.deltaTime) { player.SetMoveInput(Vector2.up, false); yield return null; }
            player.SetMoveInput(Vector2.zero, false);
            Time.captureDeltaTime = 0f;
            CollectionAssert.AreEqual(new[] { OnboardingLines.NotYet.Id }, fake.SaidOnce, "\"Not yet, hon.\" once");
            Assert.AreEqual(OnboardingStep.Arrival, d.Flow.Current, "the step is unchanged");
            Assert.AreEqual(NightPhase.Running, GameSession.Current.Clock.Phase);
        }

        [UnityTest]
        public IEnumerator Objective_ShowsInTheTopPrompt()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var s = GameSession.Current;
            var d = Director;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNull(hud.PromptLine(s, s.Clock.Phase), "no prompt during the arrival lines");
            yield return ReadArrival(d, fake);
            Player.Teleport(TheGrave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            yield return null;
            Assert.AreEqual(OnboardingStep.Dig, d.Flow.Current);
            Assert.AreEqual(OnboardingLines.Objective(OnboardingStep.Dig), hud.PromptLine(s, s.Clock.Phase));
            Assert.AreSame(d.Objective, d.Objective, "cached");
        }

        /// <summary>Controller ruling: no timer on screen during Night 0 until Dawn's countdown starts.</summary>
        [UnityTest]
        public IEnumerator NightZero_HidesTheTimerUntilDawn()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var s = GameSession.Current;
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsFalse(hud.ShowsNightTitle(s), "no Night 0 title or frozen timer");
            s.Clock.StartCountdown(5f); // what Dawn does
            Assert.IsTrue(hud.ShowsNightTitle(s), "the countdown shows");
        }

        /// <summary>Controller ruling: in Night 0 only the grave's cross and the tutorial tree can be worked; after it, all.</summary>
        [UnityTest]
        public IEnumerator NightZero_OnlyTheCrossAndTheTreeAreWorkable()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var night = Night;
            yield return null;
            var tree = night.OnboardingTree;
            var cross = CrossOf(TheGrave);
            Assert.IsTrue(cross.IsWorkable, "the grave's cross");
            Assert.IsTrue(tree.IsWorkable, "the tutorial tree");
            var others = GameObject.Find("Graveyard/Decor").GetComponentsInChildren<Breakable>().Where(b => b != tree && !b.Broken).ToList();
            Assert.Greater(others.Count, 0);
            foreach (var b in others) Assert.IsFalse(b.IsWorkable, $"{b.name} is not workable in Night 0");
            // Aimed at another tree, the player's verbs find nothing to work.
            Assert.IsFalse(AimAt(others[0], others[0].transform.position), "the crosshair does not take another tree");

            night.EndNight();
            yield return null;
            foreach (var b in others) Assert.IsTrue(b.IsWorkable, $"{b.name} is workable again after Night 0");
        }

        [UnityTest]
        public IEnumerator ShopLockedWhileLindaIsDownstairs()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var s = GameSession.Current;
            var d = Director;
            var night = Night;
            night.EndNight(); // straight to the Day: the director goes to Meet Gary
            for (int i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(OnboardingStep.MeetGary, d.Flow.Current);
            Assert.IsTrue(d.Linda.gameObject.activeSelf);
            // Final review 1: no "Climb the crypt stairs" while her Gary lines are up (it would skip her last line).
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            var spawn = GameObject.Find("PlayerSpawn").transform;
            Player.Teleport(spawn.position, spawn.rotation);
            yield return null;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            Assert.IsNull(hud.PromptLine(s, s.Clock.Phase), "no Day prompt during Meet Gary");
            Assert.IsFalse(ShopZone.Contains(d.Linda.position + Vector3.up * 0.9f), "Linda stands outside the shop zone");
            Assert.Less(Vector3.Distance(d.Linda.position, ShopZone.transform.position), 6f, "beside the counter");

            var z = ShopZone.transform.position;
            Player.Teleport(new Vector3(z.x, z.y - 1.15f, z.z), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsFalse(night.CanShop, "the shop is locked while she is downstairs");
            yield return ReadGary(d);
            yield return null;
            Assert.IsTrue(night.CanShop, "she vanished: the counter is open");
            Assert.AreEqual(OnboardingStep.Done, d.Flow.Current);
            Player.Teleport(spawn.position, spawn.rotation);
            yield return null;
            Assert.AreEqual(hud.DayPromptLine(1), hud.PromptLine(s, s.Clock.Phase), "the Day prompt once she has vanished");
        }

        [UnityTest]
        public IEnumerator Director_AllocatesNothingPerFrame()
        {
            var fake = new FakeSpeaker();
            yield return Directed(fake);
            var d = Director;
            yield return ReadArrival(d, fake);
            Player.Teleport(TheGrave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(OnboardingStep.Dig, d.Flow.Current);
            var markers = Object.FindObjectsByType<OnboardingMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(markers.Length, 0);
            Assert.IsTrue(markers.Any(m => m.Showing), "a marker is up over the grave");
            for (int i = 0; i < 10; i++) { d.Tick(1f / 60f); foreach (var m in markers) m.Tick(1f / 60f); }
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                d.Tick(1f / 60f);
                for (int k = 0; k < markers.Length; k++) markers[k].Tick(1f / 60f);
            }
            Assert.AreEqual(0, System.GC.GetAllocatedBytesForCurrentThread() - before, "the director and markers allocate nothing per frame");
        }

        // ═════════════════════ Task 11: Gary and the player's name ═════════════════════

        static UnityEngine.UIElements.Label Greeting(UpgradeTreeView tree) =>
            UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(tree.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement, "GaryGreeting");

        /// <summary>Gary greets the first time the shop opens in a run, until it closes; then never again, saved.</summary>
        [UnityTest]
        public IEnumerator GaryGreets_OncePerRun_OnBothPaths()
        {
            // The skip path (no onboarding) and the onboarding path land on the same Day: a fresh run has not been greeted.
            for (int path = 0; path < 2; path++)
            {
                if (path == 1) { RunRequest.StartNew(seed: 7, onboard: true); }
                yield return ClockOffTests.LoadScene();
                var s = GameSession.Current;
                s.PlayerName = "Sam";
                s.GaryGreeted = false;
                var tree = Object.FindFirstObjectByType<UpgradeTreeView>();
                Assert.IsNotNull(tree);
                tree.Open(); // no frame in between: the HUD closes a tree it did not ask for
                var line = Greeting(tree);
                Assert.IsNotNull(line, $"path {path}: the first visit shows the greeting");
                Assert.AreEqual("Ah. Sam. Linda's new one.", line.text);
                Assert.IsFalse(s.GaryGreeted, "still shown until the shop closes");
                tree.Close();
                Assert.IsTrue(s.GaryGreeted, "closing the shop marks it greeted");
                tree.Open();
                Assert.IsNull(Greeting(tree), $"path {path}: never again");
                tree.Close();
                RunRequest.Clear();
            }
        }

        // ═════════════════════ Task 12: Skip and the onboarding start Night 1 the same ═════════════════════

        /// <summary>Night 0 played through all 14 steps with the player's verbs, ending on the Day before Night 1.</summary>
        static IEnumerator PlayOnboardingToTheDay(FakeSpeaker fake)
        {
            yield return Directed(fake);
            var d = Director;
            var night = Night;
            var grave = TheGrave;
            yield return ReadArrival(d, fake);
            for (int i = 0; i < 3; i++) yield return null;
            Player.Teleport(grave.transform.position + new Vector3(2.5f, 0.05f, 0f), Quaternion.identity);
            yield return null;
            yield return null;
            var dug = new List<LootPickup>();
            yield return Dig(grave, dug);
            yield return null;
            yield return PickUp(dug[0], "the bone");
            yield return null;
            yield return SetDownOnTheBase();
            yield return PickUp(dug[1], "the coin");
            yield return SetDownOnTheBase();
            var wood = new List<LootPickup>();
            yield return BreakAndCollect(CrossOf(grave), "the cross", "Loot_SplinteredCross", 1, wood);
            yield return null;
            yield return BreakAndCollect(night.OnboardingTree, "the tree", "Loot_DeadBranch", 2, wood);
            yield return null;
            yield return PickUp(wood[0], "the splintered cross");
            yield return PickUp(wood[1], "a branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.Dawn, d.Flow.Current);
            yield return UntilOvertime();
            yield return PickUp(wood[2], "the last branch");
            yield return SetDownOnTheBase();
            Assert.AreEqual(OnboardingStep.ClockOff, d.Flow.Current);
            float hold = fake.Current.Text.Length / OnboardingDirector.CharsPerSecond + OnboardingDirector.LineHold;
            Time.captureDeltaTime = 0.1f;
            float t0 = Time.time;
            while (Time.time - t0 < hold + 0.5f) yield return null;
            Time.captureDeltaTime = 0f;
            yield return DownTheStairs();
            for (int i = 0; i < 3; i++) yield return null;
            yield return ReadGary(d);
            Assert.AreEqual(OnboardingStep.Done, d.Flow.Current, "every step done");
            Assert.IsFalse(d.Active);
        }

        static string NodesLine(GameSession s) =>
            string.Join(";", s.Config.upgrades.Where(u => u != null && s.Upgrades.LevelOf(u) > 0).Select(u => u.Id + "=" + s.Upgrades.LevelOf(u)));

        static string WalletLine(GameSession s)
        {
            var w = s.Wallet;
            return $"{w.Get(Resource.Power)}/{w.Get(Resource.Metal)}/{w.Get(Resource.Wood)} life " +
                   $"{w.LifetimeEarned(Resource.Power)}/{w.LifetimeEarned(Resource.Metal)}/{w.LifetimeEarned(Resource.Wood)}";
        }

        /// <summary>The run's state on the Day before Night 1, as lines (the save's capture plus the clock).</summary>
        static List<string> DayState(GameSession s, NightController night)
        {
            var save = RunSaver.Capture(s, night);
            return new List<string>
            {
                $"phase {s.Clock.Phase}", $"nightIndex {s.Clock.NightIndex}", $"nextNight {save.nextNight}",
                $"seed {save.seed}", $"edition {save.edition}", $"tutorialDone {save.tutorialDone}",
                $"wallet {WalletLine(s)}", $"nodes {NodesLine(s)}", $"pity {PityLine(s)}",
                $"kept {save.kept.Count}", $"smelter {save.smelter.ore}/{save.smelter.fuel}/{save.smelter.crucibles.Length}",
                $"lastTip {save.lastTip}", $"minionsLastNight {save.minionsLastNight}", $"garyGreeted {save.garyGreeted}",
                $"brokenTrees {string.Join(",", save.brokenTrees)}", $"playerName {save.playerName}",
            };
        }

        /// <summary>
        /// Plan Task 12: a New Shift that skips the onboarding and one that plays Night 0 through all 14 steps land on the
        /// same Day before Night 1 (wallet, owned nodes, night index, pity) and play the same Night 1 (layout, dug loot).
        /// The only allowed differences are the broken OnboardingTree and the player's name.
        /// </summary>
        [UnityTest]
        public IEnumerator SkipAndOnboarding_StartNight1Identically()
        {
            // A: New + Skip.
            RunRequest.StartNew(seed: 7, onboard: false);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Night;
            Assert.IsFalse(night.IsOnboardingNight, "a skipped run has no Night 0");
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            var dayA = DayState(s, night);
            var fpA = new List<string>();
            yield return SaveSceneTests.Fingerprint(night, fpA);

            // B: New + the onboarding, every step played.
            var fake = new FakeSpeaker();
            yield return PlayOnboardingToTheDay(fake);
            s = GameSession.Current;
            night = Night;
            var tree = night.OnboardingTree;
            Assert.IsNotNull(tree);
            Assert.IsTrue(tree.Broken, "the onboarding broke its tree");
            string treeId = RunSaver.TreeId(tree);
            var treeLine = $"breakable {tree.Label} ({tree.transform.position.x:F2},{tree.transform.position.y:F2},{tree.transform.position.z:F2})";
            var dayB = DayState(s, night);
            var fpB = new List<string>();
            yield return SaveSceneTests.Fingerprint(night, fpB);

            // The Day before Night 1: everything but the broken tree and the name.
            var dayDiff = new List<string>();
            for (int i = 0; i < dayA.Count; i++)
            {
                if (dayA[i] == dayB[i]) continue;
                if (dayA[i] == "brokenTrees " && dayB[i] == "brokenTrees " + treeId) continue;
                if (dayA[i].StartsWith("playerName ") && dayB[i] == "playerName " + fake.NameToGive) continue;
                dayDiff.Add($"skip: {dayA[i]}  |  onboarding: {dayB[i]}");
            }
            Assert.IsEmpty(dayDiff, "the Day before Night 1 differs:\n" + string.Join("\n", dayDiff));

            // Night 1: the same layout and dug loot; the skip run still has the onboarding's tree standing.
            Assert.Greater(fpA.Count(l => l.StartsWith("grave ")), 1, "Night 1 lays out the yard");
            var onlyA = fpA.Except(fpB).ToList();
            var onlyB = fpB.Except(fpA).ToList();
            CollectionAssert.AreEqual(new[] { treeLine }, onlyA,
                "only the skip run's Night 1 has: \n" + string.Join("\n", onlyA) + "\n\nonly the onboarding's has:\n" + string.Join("\n", onlyB));
            Assert.IsEmpty(onlyB, "only the onboarding's Night 1 has:\n" + string.Join("\n", onlyB));
            var expectB = fpA.Where(l => l != treeLine).ToList();
            CollectionAssert.AreEqual(expectB, fpB, "Night 1 in the same order, less the tree:\nskip:\n" + string.Join("\n", fpA) + "\n\nonboarding:\n" + string.Join("\n", fpB));
        }

        /// <summary>
        /// Final review 2 (Review Focus 1, end to end): a New Shift with the onboarding, the name confirmed, then the
        /// player leaves mid-Night 0 (Return to Menu writes nothing mid-night) and the title's Continue reloads the
        /// slot: the Day before Night 1, no onboarding night, tutorial done, the typed name, and the same Night 1 as a
        /// Skip run.
        /// </summary>
        [UnityTest]
        public IEnumerator QuitMidNightZero_Continue_KeepsTheName_AndPlaysTheSkipNight1()
        {
            // A: New + Skip, its Night 1.
            RunRequest.StartNew(seed: 7, onboard: false);
            yield return ClockOffTests.LoadScene();
            var fpSkip = new List<string>();
            yield return SaveSceneTests.Fingerprint(Night, fpSkip);

            // B: New + the onboarding, the name confirmed, then left mid-Night 0.
            var fake = new FakeSpeaker { NameToGive = "Ada Lovelace" };
            yield return Directed(fake);
            yield return ReadArrival(Director, fake);
            Assert.AreEqual("Ada Lovelace", GameSession.Current.PlayerName);
            Assert.AreNotEqual(NightPhase.Day, GameSession.Current.Clock.Phase, "still mid-Night 0");
            Assert.AreEqual(LoadResult.Ok, SaveStore.TryRead(out var saved), "a readable save is there");
            Assert.AreEqual("Ada Lovelace", saved.playerName, "confirming the name rewrote the save");
            Assert.IsTrue(saved.tutorialDone, "still a Skip save");
            Assert.AreEqual(1, saved.nextNight);
            Assert.IsTrue(RunSaver.Matches(saved));

            // The title's Continue.
            RunRequest.Continue(saved);
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            var night = Night;
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase, "Continue lands in the Day");
            Assert.IsFalse(night.IsOnboardingNight, "not an onboarding night");
            Assert.IsTrue(s.TutorialDone, "the tutorial counts as done");
            Assert.AreEqual(0, s.Clock.NightIndex, "Night 1 is next");
            Assert.AreEqual("Ada Lovelace", s.PlayerName, "the name as entered");
            var fpContinue = new List<string>();
            yield return SaveSceneTests.Fingerprint(night, fpContinue);
            CollectionAssert.AreEqual(fpSkip, fpContinue,
                "Night 1 after Continue:\n" + string.Join("\n", fpContinue) + "\n\nSkip:\n" + string.Join("\n", fpSkip));
        }

        [Test]
        public void WinLine_UsesTheName()
        {
            Assert.AreEqual("The Necromancer's army rises. Congratulations on your promotion, Sam. You are now also dead.", GreyboxHud.WinLine("Sam"));
            StringAssert.Contains("Intern #4471", GreyboxHud.WinLine(null));
        }

        [UnityTest]
        public IEnumerator WinSection_NamesThePlayer()
        {
            yield return ClockOffTests.LoadScene();
            var s = GameSession.Current;
            s.PlayerName = "Sam";
            s.Wallet.Add(Resource.Power, s.Config.winPowerThreshold + 1);
            Assert.IsTrue(s.HasWon);
            var extras = GreyboxHud.ReportExtras(s);
            Assert.IsTrue(extras.Exists(x => x.Heading == "Special Announcement" && x.Body.Contains("promotion, Sam.")));
        }
    }
}
