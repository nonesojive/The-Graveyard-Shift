using System.Collections;
using System.Collections.Generic;
using System.IO;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Rng;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The real scene, played: clock off → the mailman is summoned in the middle of the workshop with the
    /// newsletter → walk up to him, take it → close it → he portals away and the day begins. Also where he
    /// stands (on the way in, clear of the counter and the stairs) and the paper's layout on small and large screens.
    /// </summary>
    public class ClockOffTests
    {
        const string Scene = "Assets/_Game/Scenes/Graveyard.unity";

        internal static IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("Graveyard");
#endif
            yield return null; // Start(): the day begins in the workshop
        }

        [UnityTest]
        public IEnumerator Mailman_DeliversTheNewsletter_ThenPortalsAway()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);

            night.BeginNight();

            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            yield return null;
            night.EndNight();
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase);
            Assert.IsNotNull(night.LastIssue, "the newsletter was written");
            Assert.IsFalse(night.ReportOpen, "the report waits for you to take it from the mailman");
            Assert.IsTrue(night.MailmanWaiting);
            var mailman = Object.FindFirstObjectByType<Mailman>();
            Assert.IsNotNull(mailman, "the mailman was summoned");

            // Too far away to take it; then walk up to him.
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 6f), Quaternion.identity);
            yield return null;
            Assert.IsFalse(night.CanTakeReport);
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsTrue(night.CanTakeReport);
            Assert.IsTrue(night.TakeReport());
            Assert.IsTrue(night.ReportOpen);
            Assert.AreEqual(NightPhase.Report, s.Clock.Phase, "the day waits until you've read it");

            night.CloseReport();
            Assert.IsFalse(night.ReportOpen);
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            // He portals away: gone once the banish effect (about 0.7 s) has played.
            float t = 0f;
            while (mailman != null && t < 3f) { t += Time.deltaTime; yield return null; }
            Assert.IsTrue(mailman == null, "the mailman portalled away");
        }

        /// <summary>
        /// Playtest (2026-11-20): beside the doorway he was easy to run past. He stands on the walk from the doorway
        /// to the counter, on the floor, clear of the shop zone and the stair foot, in no prop, with a lane past him.
        /// </summary>
        [UnityTest]
        public IEnumerator MailmanStandsOnTheWayIn()
        {
            yield return LoadScene();
            var spot = GameObject.Find("MailmanSpot").transform;
            var shop = GameObject.Find("ShopZone").GetComponent<Zone>();
            var foot = GameObject.Find("StairFootZone").GetComponent<Zone>();
            var counter = GameObject.Find("Counter").transform;
            Vector2 p = Flat(spot.position), door = Flat(foot.transform.position), desk = Flat(counter.position);

            float off = DistanceToSegment(p, door, desk);
            Assert.LessOrEqual(off, 1.5f, $"he stands on the way from the doorway to the counter ({off:F2} m off it)");
            Assert.Greater(Vector2.Distance(p, door), 3f, "well inside the room, not at the doorway");
            Assert.GreaterOrEqual(DistanceToZone(p, shop), 1.2f, "clear of the counter's shop zone");
            Assert.GreaterOrEqual(DistanceToZone(p, foot), 1.2f, "clear of the stair foot");

            Assert.IsTrue(Physics.Raycast(spot.position + Vector3.up, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore),
                "there is floor under him");
            Assert.Less(Mathf.Abs(hit.point.y - spot.position.y), 0.1f, $"he stands on the floor (floor {hit.point.y:F2}, spot {spot.position.y:F2})");
            Assert.Greater(Vector3.Dot(spot.forward, (foot.transform.position - spot.position).normalized), 0.9f, "he faces the doorway");

            var player = Object.FindFirstObjectByType<FirstPersonMotor>().gameObject;
            bool Blocked(Vector3 at)
            {
                foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.6f, 0.45f, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(player.transform)) return true;
                return false;
            }
            Assert.IsFalse(Blocked(spot.position), "no collider where he stands");
            Assert.IsFalse(Blocked(spot.position + Vector3.left * 1.1f), "a lane past him on the west side");

            // Props without colliders (KayKit dressing): nothing between ankle and head height within 0.6 m.
            var workshop = GameObject.Find("Workshop").transform;
            foreach (var r in workshop.GetComponentsInChildren<Renderer>())
            {
                // The draw-call pass (StaticMerge) draws the static props through merged meshes whose bounds cover an
                // area; the props themselves keep their (disabled) renderers, which are what this checks.
                if (r.transform.parent != null && r.transform.parent.name == "Merged") continue;
                var b = r.bounds;
                if (b.max.y < spot.position.y + 0.15f || b.min.y > spot.position.y + 1.9f) continue; // floor, ceiling, torches
                float dx = Mathf.Max(0f, Mathf.Max(b.min.x - p.x, p.x - b.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(b.min.z - p.y, p.y - b.max.z));
                Assert.GreaterOrEqual(Mathf.Sqrt(dx * dx + dz * dz), 0.6f, $"{r.name} is in his way");
            }
        }

        /// <summary>Taking the report opens the paper; its "File it away" button closes it and starts the day.</summary>
        [UnityTest]
        public IEnumerator Report_IsAPaper_AndFileItAwayClosesIt()
        {
            yield return LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            Assert.IsNotNull(paper, "the scene has the paper report");

            night.BeginNight();

            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            yield return null;
            night.EndNight();
            var mailman = Object.FindFirstObjectByType<Mailman>();
            player.Teleport(mailman.transform.position + new Vector3(0f, 0.05f, 1.5f), Quaternion.Euler(0f, 180f, 0f));
            yield return null;
            Assert.IsTrue(night.TakeReport());
            yield return null; // the HUD opens the paper
            yield return null; // and it is laid out
            Assert.IsTrue(paper.IsOpen, "the paper is open while the report is");
            Assert.AreEqual("THE DAILY GRIND", paper.Title.text);
            Assert.IsNotNull(paper.FileButton);
            // A pointer at the button reaches it: nothing on top of it (the stamp, the shadow, the closed upgrade tree on
            // the same panel) takes the click.
            Assert.AreSame(paper.FileButton, paper.FileButton.panel.Pick(paper.FileButton.worldBound.center),
                "a click on File it away lands on the button");

            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = paper.FileButton;
                paper.FileButton.SendEvent(e);
            }
            yield return null;
            Assert.IsFalse(night.ReportOpen, "File it away closes the report");
            Assert.AreEqual(NightPhase.Day, s.Clock.Phase);
            yield return null;
            Assert.IsFalse(paper.IsOpen, "and the paper goes with it");
        }

        /// <summary>
        /// The paper at 1280x720, 1920x1080 and 2560x1440 with the longest issue (HR Corner and both notices): the page
        /// fits the screen, the masthead and one-line labels are not clipped, nothing overflows sideways, the button shows.
        /// </summary>
        [UnityTest]
        public IEnumerator Report_FitsTheScreen_720pTo1440p()
        {
            yield return LoadScene();
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            foreach (var size in Sizes)
            {
                using var shot = new PaperShot(paper, size.x, size.y);
                yield return shot.Show(LongIssue(out var extras), extras);
                CheckFits(paper, size);
            }
        }

        /// <summary>Intro Task 11: the longest name (16 W) on the longest paper still fits every screen size.</summary>
        [UnityTest]
        public IEnumerator LongestName_FitsTheReport()
        {
            yield return LoadScene();
            var paper = Object.FindFirstObjectByType<ReportPaper>();
            string name = new string('W', 16);
            foreach (var size in Sizes)
            {
                using var shot = new PaperShot(paper, size.x, size.y);
                var issue = LongIssue(out var extras, name);
                Assert.IsTrue(issue.Sections.Exists(x => x.Body.Contains(name)), "the long paper carries the name");
                yield return shot.Show(issue, extras);
                CheckFits(paper, size);
            }
        }

        /// <summary>
        /// Overtime tells you what is left to haul (final fix wave, 2026-11-20: the sim's player clocks off when the last
        /// hauls trickle in; a real player had nothing to go on): loot lying about and loot on the way (carried), then
        /// "nothing left" once it is all in. Information only: the phase stays Overtime until you walk down.
        /// </summary>
        [UnityTest]
        public IEnumerator Overtime_HudSaysWhatIsLeftToHaul()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null); // its pool outlives the last test's scene (SmelterSceneTests.ForgetLoot)
            yield return LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var hud = Object.FindFirstObjectByType<GreyboxHud>();
            Assert.IsNotNull(hud);
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var carry = player.GetComponentInChildren<CarryStack>();
            Assert.IsNotNull(carry, "the player's stack");

            night.BeginNight();

            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            yield return null;
            s.Clock.Tick(s.Clock.Remaining + 1f);
            yield return null;
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase);
            LootPickup.ReleaseAllLoose();
            Assert.AreEqual(GraveyardShift.Core.Localization.Loc.Get("hud.haul.none"), hud.OvertimeLine());

#if UNITY_EDITOR
            var bones = UnityEditor.AssetDatabase.LoadAssetAtPath<Data.LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
#else
            Data.LootDef bones = null;
            Assert.Ignore("needs the editor's AssetDatabase");
#endif
            var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            LootPickup Lie(Vector3 at)
            {
                var p = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(bones), at, Quaternion.identity);
                p.Unbury();
                return p;
            }
            Lie(lawn);
            Lie(lawn + Vector3.right);
            var carried = Lie(player.transform.position);
            Assert.IsTrue(carry.TryAdd(carried));
            Assert.AreEqual(GraveyardShift.Core.Localization.Loc.Format("hud.haul.counts", ("lying", 2), ("coming", 1)), hud.OvertimeLine());
            Assert.AreSame(hud.OvertimeLine(), hud.OvertimeLine(), "the same string while nothing changes (no per-frame allocation)");

            // Loot on the portal's base is the portal's already: not counted.
            LootPickup.ReleaseAllLoose();
            Lie(Portal.Active.BaseCentre);
            carry.DropAll();
            Assert.AreEqual(GraveyardShift.Core.Localization.Loc.Get("hud.haul.none"), hud.OvertimeLine());
            yield return null;
            Assert.AreEqual(NightPhase.Overtime, s.Clock.Phase, "the line changes no rule");
        }

        /// <summary>
        /// Post-playtest fix (2026-11-21): "Dropped on the stairs" is the player's own stack only (it used to add every
        /// minion's head), and "Left in the yard at dawn" counts loose loot off the base plus minion loads that never
        /// land, valued with LootValue. Loot on the base is paid, so it is in neither; the wallet reconciles.
        /// </summary>
        [UnityTest]
        public IEnumerator Report_SplitsDroppedOnTheStairsFromLeftInTheYard()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
            yield return LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            var player = Object.FindFirstObjectByType<FirstPersonMotor>();
            var carry = player.GetComponentInChildren<CarryStack>();
            Assert.AreSame(carry, night.PlayerStack, "the report counts the player's own stack");

#if UNITY_EDITOR
            var bones = UnityEditor.AssetDatabase.LoadAssetAtPath<Data.LootDef>("Assets/_Game/Data/Loot/Loot_Bones.asset");
            var branch = UnityEditor.AssetDatabase.LoadAssetAtPath<Data.LootDef>("Assets/_Game/Data/Loot/Loot_DeadBranch.asset");
#else
            Data.LootDef bones = null, branch = null;
            Assert.Ignore("needs the editor's AssetDatabase");
#endif
            Assert.IsNotNull(bones);
            Assert.IsNotNull(branch);
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            yield return null;
            LootPickup.ReleaseAllLoose();
            var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            LootPickup Lie(Data.LootDef def, Vector3 at)
            {
                var p = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(def), at, Quaternion.identity);
                p.Unbury();
                return p;
            }

            // The player carries two bones down; a stand-in minion carries a bone and a branch; two lie on the lawn;
            // one is on the portal's base (paid, so in neither count).
            Assert.IsTrue(carry.TryAdd(Lie(bones, player.transform.position)));
            Assert.IsTrue(carry.TryAdd(Lie(bones, player.transform.position)));
            var minion = new GameObject("StandInMinion").AddComponent<CarryStack>();
            minion.SetFixedCapacity(4);
            minion.AutoCollect = false;
            minion.transform.position = lawn + new Vector3(0f, 0f, 6f);
            Assert.IsTrue(minion.TryAdd(Lie(bones, minion.transform.position)));
            Assert.IsTrue(minion.TryAdd(Lie(branch, minion.transform.position)));
            Lie(bones, lawn);
            Lie(branch, lawn + Vector3.right);
            Lie(bones, Portal.Active.BaseCentre);
            // A branch still in the air when the player clocks off never lands (fix round 1): left in the yard too.
            var flying = LootPickup.Spawn(new Gameplay.Progression.LootItem(branch), lawn + new Vector3(4f, 1.5f, 0f), lawn + new Vector3(5f, 0f, 0f));
            Assert.AreEqual(1, LootPickup.FlyingCount, "the branch is in the air");

            var before = s.Wallet.Current;
            var stats = s.Stats;
            var expected = Gameplay.Progression.LootValue.Evaluate(new Gameplay.Progression.LootItem(bones), stats);
            var branchValue = Gameplay.Progression.LootValue.Evaluate(new Gameplay.Progression.LootItem(branch), stats);
            var leftValue = expected + expected + branchValue + branchValue + branchValue;

            night.EndNight();
            var r = night.LastReport;
            Assert.AreEqual(2, r.ItemsLost, "dropped on the stairs: the player's two bones, not the minion's load");
            Assert.AreEqual(5, r.ItemsLeft, "left in the yard: two on the lawn, the minion's two and the branch in the air");
            Assert.IsFalse(flying.gameObject.activeSelf, "the branch in the air was cleared (pooled)");
            Assert.AreEqual(leftValue.power, r.LeftValue.power, 1e-6);
            // Power only (final fix wave, core loop): the portal never pays Metal or Wood, so they are not counted as lost.
            Assert.AreEqual(0.0, r.LeftValue.metal, "no Metal in the value");
            Assert.AreEqual(0.0, r.LeftValue.wood, "no Wood in the value");
            Assert.AreEqual(before.power + expected.power, s.Wallet.Current.power, 1e-6, "the bone on the base was paid");
            Assert.AreEqual(0, LootPickup.Loose.Count, "and the yard is cleared");
            var summary = night.LastIssue.Sections.Find(x => x.Heading == "Shift Summary").Body;
            StringAssert.Contains("Dropped on the stairs: 2", summary);
            StringAssert.Contains("Left in the yard at dawn: 5\n", summary);
            StringAssert.Contains("Worth about: ", summary);
            int worthAt = summary.IndexOf("Worth about: ", System.StringComparison.Ordinal);
            string worthRow = summary.Substring(worthAt, summary.IndexOf('\n', worthAt) - worthAt);
            StringAssert.EndsWith(" Power", worthRow, "the value names Power only");
            Assert.IsTrue(night.LastIssue.Sections.Exists(x => x.Heading == "Tip Of The Night"), "the real paper carries a tip");
            Object.Destroy(minion.gameObject);
        }

        /// <summary>
        /// Final fix wave (Coffin Contract): a crate of eight lying in the yard at clock-off is worth nothing, so the paper
        /// names its coffins ("Coffins left in the yard: 8") and the report counts them.
        /// </summary>
        [UnityTest]
        public IEnumerator Report_CountsCoffinsInACrateLeftInTheYard()
        {
            var reset = typeof(LootPickup).GetMethod("ResetStatics", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(reset, "LootPickup.ResetStatics was renamed or removed");
            reset.Invoke(null, null);
            yield return LoadScene();
            var s = GameSession.Current;
            var night = Object.FindFirstObjectByType<NightController>();
            night.BeginNight();
            yield return night.UntilNightReady();
            yield return null;
            LootPickup.ReleaseAllLoose();
            var crateDef = s.Config.coffinCrate;
            Assert.IsNotNull(crateDef, "the config has a coffin crate");
            var lawn = GameObject.Find("StairTop").transform.position + new Vector3(-5f, 0f, 3f);
            var crate = LootPickup.SpawnBuried(new Gameplay.Progression.LootItem(crateDef), lawn, Quaternion.identity);
            crate.Unbury();
            crate.Coffins = 8;

            night.EndNight();
            var r = night.LastReport;
            Assert.AreEqual(1, r.ItemsLeft, "the crate is left in the yard");
            Assert.IsTrue(r.LeftValue.IsZero, "and worth nothing");
            Assert.AreEqual(8, r.CoffinsLeft, "its eight coffins are counted");
            var summary = night.LastIssue.Sections.Find(x => x.Heading == "Shift Summary").Body;
            StringAssert.Contains("Left in the yard at dawn: 1\n", summary);
            StringAssert.Contains("Coffins left in the yard: 8\n", summary);
        }

        internal static readonly Vector2Int[] Sizes ={ new(1280, 720), new(1920, 1080), new(2560, 1440) };

        internal static void CheckFits(ReportPaper paper, Vector2Int size)
        {
            var root = paper.GetComponent<UIDocument>().rootVisualElement.worldBound;
            var sheet = paper.Sheet.worldBound;
            Assert.Greater(sheet.width, 100f, $"{size}: the paper is laid out");
            Assert.IsTrue(root.Contains(sheet.min) && root.Contains(sheet.max), $"{size}: the paper {sheet} fits the screen {root}");
            var button = paper.FileButton.worldBound;
            Assert.Greater(button.height, 10f, $"{size}: the button is laid out");
            Assert.IsTrue(sheet.Contains(button.min) && sheet.Contains(button.max), $"{size}: the button {button} is on the page {sheet}");

            var scroll = paper.Scroll;
            Assert.LessOrEqual(scroll.contentContainer.layout.width, scroll.contentViewport.layout.width + 1f, $"{size}: nothing overflows sideways");
            // The stamp sits wholly on the sheet and on screen, and leaves the masthead title clear.
            var stamp = paper.Sheet.parent.Q("Stamp");
            Assert.IsNotNull(stamp, "the paper has its stamp");
            var sb = stamp.worldBound;
            Assert.IsTrue(root.Contains(sb.min) && root.Contains(sb.max), $"{size}: the stamp {sb} is on screen {root}");
            Assert.IsTrue(sheet.Contains(sb.min) && sheet.Contains(sb.max), $"{size}: the stamp {sb} is on the page {sheet}");
            var title = paper.Title;
            float titleRight = title.worldBound.center.x +
                               title.MeasureTextSize(title.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x * 0.5f;
            Assert.Greater(sb.xMin, titleRight, $"{size}: the stamp ({sb.xMin:F0}) covers the end of the title ({titleRight:F0})");

            // The Tip of the Night's box (when the issue has one) sits wholly inside the scrolling body, sideways.
            var tipBox = paper.Sheet.Q("TipBox");
            if (tipBox != null)
            {
                var tb = tipBox.worldBound;
                var view = scroll.contentViewport.worldBound;
                Assert.Greater(tb.height, 20f, $"{size}: the tip box is laid out");
                Assert.IsTrue(tb.xMin >= view.xMin - 1f && tb.xMax <= view.xMax + 1f, $"{size}: the tip box {tb} is inside the page body {view}");
            }

            // Every label on the page and on the stamp (the stamp hangs off the sheet's parent).
            paper.Sheet.parent.Query<Label>().ForEach(l =>
            {
                if (string.IsNullOrEmpty(l.text)) return;
                if (l.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
                {
                    var want = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Assert.LessOrEqual(want.x, l.contentRect.width + 1f, $"{size}: \"{l.text}\" is clipped ({want.x:F0} > {l.contentRect.width:F0})");
                }
                else
                {
                    // Wrapped text gets the height its lines need (a wrapped ledger figure once spilled over the next row).
                    // (a hair of slack: a label sized to its own text re-measures as two lines at some scales)
                    var want = l.MeasureTextSize(l.text, l.contentRect.width + 0.5f, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined);
                    Assert.LessOrEqual(want.y, l.contentRect.height + 1f, $"{size}: \"{l.text}\" spills out of its box ({want.y:F0} > {l.contentRect.height:F0})");
                }
            });
        }

        /// <summary>The longest order the roller makes: three lines (rank 5), wide amounts.</summary>
        internal static GraveyardShift.Core.Orders.ShiftOrder LongOrder => new(5, 999,
            new GraveyardShift.Core.Orders.OrderLine(GraveyardShift.Core.Orders.MaterialKind.Wood, 1200),
            new GraveyardShift.Core.Orders.OrderLine(GraveyardShift.Core.Orders.MaterialKind.Ingot, 800),
            new GraveyardShift.Core.Orders.OrderLine(GraveyardShift.Core.Orders.MaterialKind.Coffin, 12));

        /// <summary>The longest paper the game prints: a night with HR Corner, plus the end-of-demo and win notices.</summary>
        internal static NewsletterIssue LongIssue(out List<NewsletterSection> extras, string playerName = null)
        {
            var ctx = new NewsletterContext
            {
                // Both loss lines in the ledger, the value with all three resources (post-playtest fix, 2026-11-21).
                Report = new NightReport(3, new ResourceSet(42, 3, 2), 6, 9, 4, 12, new ResourceSet(1250, 35, 18), coffinsShipped: 128,
                    orderMet: true, orderPayout: 1234567, orderLines: LongOrder.Lines,
                    // Every minion type raised tonight: the longest crew line (Employee of the Night).
                    raisedByType: new[] { 12, 10, 8, 9, 6, 5 }),
                // Task 10: the front page's order (the widest, every material) and last night's result row in the ledger.
                NextOrder = LongOrder,
                Holding = new ResourceSet(57, 4, 6),
                PlayerName = playerName,
                // The contract rows (Task 8): the ledger grows by two lines once the bench is built.
                BenchBuilt = true, Contract = 6969, ContractTarget = 6969,
            };
            NewsletterIssue issue = null;
            for (ulong seed = 1; seed < 200; seed++)
            {
                issue = NewsletterWriter.Write(ctx, new RunRng(seed).ForNight(3).Events);
                // With a name given, the paper that prints both name lines (HR form and Employee of the Night).
                bool hr = issue.Sections.Exists(x => x.Heading == "HR Corner" && (playerName == null || x.Body.StartsWith("RE: ")));
                bool emp = playerName == null || issue.Sections.Exists(x => x.Heading == "Employee Of The Night" && x.Body.Contains(playerName));
                if (hr && emp) break;
            }
            // The longest tip too (post-playtest pass, 2026-11-21): the fit test covers it at every size.
            int tip = issue.Sections.FindIndex(x => x.Heading == "Tip Of The Night");
            Assert.GreaterOrEqual(tip, 0, "every paper carries a tip");
            issue.Sections[tip] = new NewsletterSection("Tip Of The Night", NewsletterTips.Longest.Text);
            // The Necromancer's bulk-order message (the bench night) if it is longer than what was drawn.
            int word = issue.Sections.FindIndex(x => x.Heading == "A Word From The Necromancer");
            if (word >= 0 && ContractCopy.BenchNightMessage.Length > issue.Sections[word].Body.Length)
                issue.Sections[word] = new NewsletterSection("A Word From The Necromancer", ContractCopy.BenchNightMessage);
            extras = new List<NewsletterSection>
            {
                new("End Of The Demo", "You've bought everything the Necromancer sells in the browser. The full graveyard (all thirteen " +
                    "districts, the deeper tools and the rest of the staff) is in the full game for Windows. " +
                    "You can keep digging here as long as you like."),
                new("Special Announcement", GreyboxHud.WinLine(playerName)),
            };
            return issue;
        }

        internal static Texture2D RenderCamera(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            var tex = Read(rt);
            Object.Destroy(rt);
            return tex;
        }

        static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>The paper's panel drawn into a RenderTexture of one screen size (and put back afterwards).</summary>
        internal sealed class PaperShot : System.IDisposable
        {
            readonly ReportPaper _paper;
            readonly UIDocument _doc;
            readonly PanelSettings _original, _settings;
            readonly RenderTexture _rt;

            public PaperShot(ReportPaper paper, int w, int h)
            {
                _paper = paper;
                _doc = paper.GetComponent<UIDocument>();
                _original = _doc.panelSettings;
                _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                _settings = Object.Instantiate(_original);
                _settings.targetTexture = _rt;
                _settings.clearColor = true;
                _settings.colorClearValue = Color.clear;
                _doc.panelSettings = _settings;
            }

            public IEnumerator Show(NewsletterIssue issue, List<NewsletterSection> extras)
            {
                _paper.Open(issue, extras, null);
                yield return Wait();
            }

            public IEnumerator Wait()
            {
                for (int i = 0; i < 4; i++) yield return null;
            }

            /// <summary>The paper over a render of the camera at the same size.</summary>
            public Texture2D Composite(Camera cam)
            {
                var back = RenderCamera(cam, _rt.width, _rt.height);
                var ui = Read(_rt);
                var b = back.GetPixels32();
                var u = ui.GetPixels32();
                for (int i = 0; i < b.Length; i++)
                {
                    float a = u[i].a / 255f;
                    // The panel draws straight alpha over a cleared target; lay it over the scene.
                    b[i] = new Color32(
                        (byte)Mathf.Clamp(u[i].r * a + b[i].r * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].g * a + b[i].g * (1f - a), 0, 255),
                        (byte)Mathf.Clamp(u[i].b * a + b[i].b * (1f - a), 0, 255), 255);
                }
                back.SetPixels32(b);
                back.Apply();
                Object.Destroy(ui);
                return back;
            }

            public void Dispose()
            {
                _paper.Close();
                _doc.panelSettings = _original;
                Object.Destroy(_settings);
                _rt.Release();
                Object.Destroy(_rt);
            }
        }

        static Vector2 Flat(Vector3 v) => new(v.x, v.z);

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static float DistanceToZone(Vector2 p, Zone zone)
        {
            // In the zone's own frame, as Zone.Contains measures (the workshop is turned -90 degrees with the yard core
            // since the piece 4 map, so its zones are no longer aligned with the world axes).
            var local = zone.transform.InverseTransformPoint(new Vector3(p.x, zone.transform.position.y, p.y));
            var half = new Vector2(zone.Size.x, zone.Size.z) * 0.5f;
            float dx = Mathf.Max(0f, Mathf.Abs(local.x) - half.x);
            float dz = Mathf.Max(0f, Mathf.Abs(local.z) - half.y);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
