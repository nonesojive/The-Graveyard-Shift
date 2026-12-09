// Editor (the PlayMode stress test) and the bench build only: never in the shipping demo or full game.
#if UNITY_EDITOR || GS_BENCH
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Core.Powers;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Powers;
using GraveyardShift.Gameplay.Stations;
using UnityEngine;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// The late game, set up through the game's own seams (UpgradeService, NightController, IWorkTarget.ApplyWork):
    /// buy everything the edition sells, a long night, half the graves dug out and half the breakables broken so loot
    /// lies about. Shared by the late-game stress test (Tests/PlayMode/LateGameStressTests) and the browser bench
    /// (Dev/BrowserBench, GS_BENCH builds only). Nothing in the game itself calls it, and it is compiled only in the
    /// editor and in GS_BENCH builds.
    /// </summary>
    public static class LateGameSetup
    {
        /// <summary>What a setup did, for the reports.</summary>
        public sealed class Result
        {
            public int Bought;
            public long BuyMs;        // including the fence rebuilds districts trigger
            public long BeginNightMs; // generate, NavMesh bake, spawn
            public int Dug;
            public int Raised;        // late-crew minions raised after nightfall
            public int Broken;
        }

        /// <summary>
        /// A rich wallet, then buy whatever is buyable until nothing more is (the edition's cap applies). Promotions gate
        /// the web's rings (core-loop rebuild, 2026-12-04): when nothing more is buyable at a rank, the orders the next
        /// seal needs count as met (its marks), and buying goes on, up to the top rank. Then the map and crew the web no
        /// longer sells (<see cref="OpenMap"/>); the late crew is raised after nightfall (<see cref="RaiseLateCrew"/>).
        /// </summary>
        public static int BuyEverything(GameSession s, Result r = null)
        {
            foreach (Resource res in System.Enum.GetValues(typeof(Resource))) s.Wallet.Add(res, 1e12);
            var sw = Stopwatch.StartNew();
            int bought = 0;
            // Late game is past the onboarding: the centre (Your Apprenticeship, sold only in its lesson) is owned, and
            // the first seal needs it.
            var centre = s.Config.Apprenticeship;
            if (centre != null && s.Upgrades.LevelOf(centre) == 0) s.Upgrades.SetLevel(centre, 1);
            var promo = s.Promotions;
            while (true)
            {
                for (bool any = true; any;)
                {
                    any = false;
                    foreach (var u in s.Config.upgrades)
                        if (u != null && s.Upgrades.TryPurchase(u)) { any = true; bought++; }
                }
                if (promo == null || promo.Rank >= Promotions.TopRank) break;
                int next = promo.Rank + 1;
                if (promo.Marks >= Promotions.MarksNeeded(next)) break; // marks in hand and still stuck: the cap
                while (promo.Marks < Promotions.MarksNeeded(next)) promo.AddMark();
            }
            OpenMap(s);
            if (r != null) { r.Bought = bought; r.BuyMs = sw.ElapsedMilliseconds; }
            return bought;
        }

        /// <summary>The late-game crew's size per kind: the old nightly crew's counts at the top of the jam tree (Interns stopped at 3).</summary>
        public const int LateCrew = 5;

        /// <summary>Sawyers and Smiths in the late crew (each): a player may raise this many and more.</summary>
        public const int LateCrafters = 3;

        /// <summary>Late-crew raises per frame: spread over frames so the stress test's frame times stay honest.</summary>
        public const int RaisesPerFrame = 4;

        static readonly object CrewSource = new object();

        /// <summary>
        /// What the core-loop web (2026-12-04) no longer buys: every district open (each with its whole plotCount, as no
        /// node governs it). <see cref="BuyEverything"/> calls it. The late crew is not set here: minions only come from
        /// Raise Dead now, so <see cref="RaiseLateCrew"/> raises them after nightfall.
        /// </summary>
        public static void OpenMap(GameSession s)
        {
            var map = Object.FindFirstObjectByType<Districts.DistrictMap>();
            if (map != null) map.UnlockAll();
        }

        /// <summary>
        /// The late-game crew, raised after nightfall (piece 2, Task 7; the stats used to give it at nightfall): the old
        /// counts, <paramref name="crew"/> diggers, haulers, loggers, miners and carpenters (5 each) and interns capped
        /// at 3 (28 minions as before), plus <see cref="LateCrafters"/> sawyers and smiths (piece 3), who work the sawmill and the nail
        /// press (Task 10 cut them to one each over a nightfall spike; the fix wave found the spike was the NavMesh source
        /// collection and a streamed loop's teardown, not the crew, and put three of each back). Raised through <see cref="MinionSpawner.RaiseAt"/> (the test and tool seam: no
        /// climb-out, no grave used up, past the raise cap for this setup only), one beside each grave in turn, so the
        /// graves stay for the diggers to dig and the load matches the old crew. <c>RaiseUntilClockOff</c> is set so a
        /// duration end never thins the crew mid-measurement. At most <see cref="RaisesPerFrame"/> a frame. Call it once the
        /// graves are up (after <c>UntilNightStarted</c>); every call raises another crew.
        /// </summary>
        public static IEnumerator RaiseLateCrew(GameSession s, Result r = null, int crew = LateCrew)
        {
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();
            if (spawner == null) yield break;
            s.Stats.RemoveModifiersFromSource(CrewSource);
            s.Stats.AddModifier(new StatModifier(StatId.RaiseUntilClockOff, StatOp.Add, 1f, CrewSource));
            var roles = new[] { MinionRole.Digger, MinionRole.Hauler, MinionRole.Logger, MinionRole.Miner, MinionRole.Carpenter, MinionRole.Intern, MinionRole.Sawyer, MinionRole.Smith };
            int n = 0, thisFrame = 0;
            foreach (var role in roles)
            {
                int count = role == MinionRole.Intern ? Mathf.Min(crew, 3) : role == MinionRole.Sawyer || role == MinionRole.Smith ? Mathf.Min(crew, LateCrafters) : crew;
                for (int i = 0; i < count; i++)
                {
                    var graves = Grave.All;
                    var at = graves.Count > 0 ? graves[n % graves.Count].transform.position : Vector3.zero;
                    n++;
                    if (spawner.RaiseAt(role, at) != null && r != null) r.Raised++;
                    if (++thisFrame >= RaisesPerFrame) { thisFrame = 0; yield return null; }
                }
            }
        }

        /// <summary>What the powers phase (<see cref="UsePowers"/>) did, for the reports.</summary>
        public sealed class PowersReport
        {
            public int ToolCasts;       // spectral tool casts released at full charge
            public int ToolTargets;     // targets those casts queued
            public string PerCast = ""; // each spectral cast and the targets it took ("SpectralShovel 5, ...")
            public int Regrown;         // broken trees regrown for the axe before the window (fix round 1)
            public int RaiseCasts;      // Raise Dead casts released at full charge
            public int Raised;          // minions raised through Raise (the climb-out, the pit glow)
            public int GraspFrames;     // frames the Grasp was held
            public int GraspCatches;    // pieces the Grasp brought into the hands
            public int ExtraLoot;       // pieces set round the player so the Grasp has work
            public string Refused = ""; // why a cast did not begin, if one did not
            public override string ToString() =>
                $"spectral tool casts {ToolCasts} ({ToolTargets} targets: {PerCast}; {Regrown} trees regrown for the axe), raise casts {RaiseCasts} ({Raised} raised through Raise), " +
                $"Grasp held {GraspFrames} frames ({GraspCatches} caught, {ExtraLoot} pieces set round the player)" +
                (Refused.Length > 0 ? $", refused: {Refused}" : "");
        }

        static readonly object PowersSource = new object();
        static readonly Spell[] SpectralTools = { Spell.SpectralShovel, Spell.SpectralAxe, Spell.SpectralPick };

        /// <summary>
        /// The powers in use, the way a player uses them (final review I1, 2026-12-05: the 60 fps floor had never been
        /// measured with a power in use). After <paramref name="delayFrames"/> frames (a view's warm-up), for
        /// <paramref name="frames"/> frames: each owned spectral tool is taken out and cast at full charge on the fresh
        /// targets nearest the player (<see cref="Spellbook.BeginCharge"/> and <see cref="Spellbook.Release"/> with
        /// <see cref="Spellbook.AimOverride"/>, so its full MaxTargets of ghost tools fly), then Raise Dead is cast at full
        /// charge until the cap is reached (through <see cref="MinionSpawner.Raise"/>: the climb-out and the pit glows run),
        /// then the Grasp is held for the rest of the window (the stack tossed back out whenever it fills). The cap is the
        /// real one, counted over the bench crew already standing (<see cref="RaiseLateCrew"/> bypasses it), and the pool
        /// is made big enough to pay for all of it; both modifiers are removed at the end. The player's input adapter is
        /// switched off meanwhile (its idle <c>Pull(false)</c> would let go of the Grasp every frame) and put back after.
        /// Yields only null, so <c>LateGameStressTests.MeasureWith</c> can step it beside a measurement.
        /// </summary>
        public static IEnumerator UsePowers(GameSession s, int delayFrames, int frames, PowersReport rep, LootDef extraLoot = null)
        {
            for (int i = 0; i < delayFrames; i++) yield return null;
            var book = Object.FindFirstObjectByType<Spellbook>();
            var verbs = book != null ? book.GetComponent<PlayerVerbs>() : null;
            if (s == null || book == null || verbs == null) { rep.Refused = "no Spellbook on the player"; yield break; }
            var adapter = book.GetComponent<PlayerInputAdapter>();
            var carry = verbs.GetComponent<CarryStack>();
            var spawner = Object.FindFirstObjectByType<MinionSpawner>();
            bool adapterWas = adapter != null && adapter.enabled;
            if (adapter != null) adapter.enabled = false;
            s.Stats.RemoveModifiersFromSource(PowersSource);
            s.Stats.AddModifier(new StatModifier(StatId.ManaMax, StatOp.Add, 100000f, PowersSource));
            if (spawner != null) s.Stats.AddModifier(new StatModifier(StatId.RaiseCap, StatOp.Add, spawner.RaisedWorking, PowersSource));
            s.Mana.Refill();
            int f = 0;
            var refused = new System.Text.StringBuilder();
            var perCast = new System.Text.StringBuilder();
            // Fix round 1 (Task 13): on the piece 4 map the halving and the crew's loggers have felled every tree before the
            // window, so the axe had nothing. A small reserve of the broken trees nearest the player is regrown here, held
            // (gated) so the loggers leave it, and released just before the axe is cast.
            rep.Regrown = RegrowReserve(verbs.transform.position, AxeReserve);

            // 1. Each spectral tool, fully charged, on the fresh targets nearest the player.
            foreach (var spell in SpectralTools)
            {
                if (f >= frames) break;
                if (!PowerLevers.Owned(s.Stats, spell)) { refused.Append(spell).Append(" not owned; "); continue; }
                verbs.Select(SpectralToolRules.ToolOf(spell));
                book.Cooldowns.Reset();
                // The axe's reserve is ungated to aim, held again from the crew while the ring charges (run A: the loggers
                // claimed it during the charge and the cast took 0), and ungated for the last frame before the release.
                bool reserve = SpectralToolRules.ToolOf(spell) == Equip.Axe && s_reserve.Count > 0;
                if (reserve) GateReserve(false);
                bool aimed = BestCentre(book, spell, PowerLevers.Range(s.Stats, spell), verbs.transform.position, out var at);
                if (reserve) GateReserve(true);
                if (!aimed) { refused.Append(spell).Append(" no target (").Append(TargetCensus(spell)).Append("); "); continue; }
                book.AimOverride = at;
                if (!book.BeginCharge(spell)) { refused.Append(spell).Append(' ').Append(book.WhyNot).Append("; "); continue; }
                while (book.IsCharging && book.ChargeFraction < 1f && f < frames) { f++; yield return null; }
                if (reserve) { GateReserve(false); s_reserve.Clear(); f++; yield return null; } // one frame for the ring to take it in
                if (!book.IsCharging) continue;
                int taking = book.PreviewTargets.Count; // what this release takes (MaxTargets, mana and cap included)
                book.Release();
                rep.ToolCasts++;
                rep.ToolTargets += taking;
                if (perCast.Length > 0) perCast.Append(", ");
                perCast.Append(spell).Append(' ').Append(taking);
                f++; yield return null;
            }

            // 2. Raise Dead to the cap, the real climb-out.
            verbs.Select(Equip.Hands);
            int raiseUntil = frames * 2 / 3; // the last third of the window is the Grasp's
            for (int tries = 0; tries < 8 && f < raiseUntil && PowerLevers.Owned(s.Stats, Spell.RaiseDead); tries++)
            {
                if (book.CapRoom != null && book.CapRoom(Spell.RaiseDead) <= 0) break;
                book.Cooldowns.Reset();
                if (!BestCentre(book, Spell.RaiseDead, PowerLevers.Range(s.Stats, Spell.RaiseDead), verbs.transform.position, out var at)) { refused.Append("RaiseDead no grave; "); break; }
                book.AimOverride = at;
                if (!book.BeginCharge(Spell.RaiseDead)) { refused.Append("RaiseDead ").Append(book.WhyNot).Append("; "); break; }
                while (book.IsCharging && book.ChargeFraction < 1f && f < raiseUntil) { f++; yield return null; }
                if (!book.IsCharging) break;
                int before = spawner != null ? spawner.Active.Count : 0;
                book.Release();
                rep.RaiseCasts++;
                while (book.QueuedCount > 0 && f < frames) { f++; yield return null; }
                int now = spawner != null ? spawner.Active.Count : 0;
                rep.Raised += now - before;
                if (now == before) break; // nothing more rose
            }
            book.AimOverride = null;

            // 3. The Grasp, held for the rest of the window, with loot round the player to pull.
            if (extraLoot != null)
            {
                var feet = verbs.transform.position;
                for (int k = 0; k < 12; k++)
                {
                    float a = k * (Mathf.PI * 2f / 12f);
                    var to = feet + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (2f + (k % 3) * 0.6f);
                    if (UnityEngine.AI.NavMesh.SamplePosition(to, out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) to = hit.position;
                    LootPickup.Spawn(new LootItem(extraLoot), to + Vector3.up * 0.5f, to);
                    rep.ExtraLoot++;
                }
            }
            int caught0 = verbs.GraspCatches;
            while (f < frames)
            {
                if (carry != null && carry.IsFull)
                {
                    verbs.Pull(Time.deltaTime, false); // let go, throw the stack back out, and grasp again
                    while (carry.Count > 0 && verbs.Toss()) { }
                    book.Cooldowns.Reset();
                }
                else
                {
                    verbs.Pull(Time.deltaTime, true);
                    rep.GraspFrames++;
                }
                f++;
                yield return null;
            }
            verbs.Pull(Time.deltaTime, false);
            rep.GraspCatches = verbs.GraspCatches - caught0;
            rep.Refused = refused.ToString();
            rep.PerCast = perCast.ToString();
            GateReserve(false);
            s_reserve.Clear();
            s.Stats.RemoveModifiersFromSource(PowersSource);
            if (adapter != null) adapter.enabled = adapterWas;
        }

        static readonly List<Vector3> s_free = new List<Vector3>();

        /// <summary>How many broken trees the powers window regrows for the axe (about one full cast's worth).</summary>
        public const int AxeReserve = 6;
        static readonly List<Breakable> s_reserve = new List<Breakable>();

        /// <summary>
        /// Regrows the <paramref name="count"/> broken wood breakables (trees and forest nodes; not grave markers) nearest
        /// <paramref name="from"/> whose district is in the scene, through <see cref="Breakable.Regrow"/>, and gates them so
        /// no minion claims them before the axe's cast (<see cref="GateReserve"/>). Once per window (it searches inactive objects).
        /// </summary>
        static int RegrowReserve(Vector3 from, int count)
        {
            s_reserve.Clear();
            var broken = new List<Breakable>();
            foreach (var b in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (b == null || !b.Broken || b.OnGrave || ToolRules.ToolFor(b.Kind) != Equip.Axe || b.Drops == null || b.Drops.Count == 0) continue;
                var parent = b.transform.parent;
                if (parent != null && !parent.gameObject.activeInHierarchy) continue;
                broken.Add(b);
            }
            broken.Sort((a, b) => (a.transform.position - from).sqrMagnitude.CompareTo((b.transform.position - from).sqrMagnitude));
            for (int i = 0; i < broken.Count && s_reserve.Count < count; i++)
            {
                var b = broken[i];
                b.Regrow();
                b.Gated = true;
                s_reserve.Add(b);
            }
            return s_reserve.Count;
        }

        /// <summary>Gates (holds from the crew and the spells) or ungates the regrown reserve.</summary>
        static void GateReserve(bool gated)
        {
            for (int i = 0; i < s_reserve.Count; i++) if (s_reserve[i] != null) s_reserve[i].Gated = gated;
        }

        /// <summary>For a refusal: the breakables of the tool's kind, by state (why none was free).</summary>
        static string TargetCensus(Spell spell)
        {
            var tool = SpectralToolRules.ToolOf(spell);
            int total = 0, broken = 0, gated = 0, claimed = 0, inactive = 0, other = 0;
            var breakables = WorkRegistry.Breakables;
            for (int i = 0; i < breakables.Count; i++)
            {
                var b = breakables[i];
                if (b == null || ToolRules.ToolFor(b.Kind) != tool) continue;
                total++;
                if (b.Broken) broken++;
                else if (!b.isActiveAndEnabled) inactive++;
                else if (b.Gated) gated++;
                else if (b.ClaimedBy != null) claimed++;
                else other++;
            }
            return $"{total} of its kind registered: {broken} broken, {inactive} inactive, {gated} gated, {claimed} claimed, {other} other"; // loc-ok
        }

        /// <summary>
        /// Where to aim <paramref name="spell"/> so its full ring takes the most fresh targets: the free target with the
        /// most others the spell takes within <paramref name="radius"/>, the one nearest <paramref name="from"/> on a tie.
        /// Once per cast (not per frame); reuses one list.
        /// </summary>
        static bool BestCentre(Spellbook book, Spell spell, float radius, Vector3 from, out Vector3 at)
        {
            at = default;
            var effect = book.EffectOf(spell);
            if (effect == null) return false;
            s_free.Clear();
            var graves = Grave.All;
            for (int i = 0; i < graves.Count; i++)
            {
                var g = graves[i];
                if (g != null && g.ClaimedBy == null && effect.Accepts(g)) s_free.Add(g.transform.position);
            }
            var breakables = WorkRegistry.Breakables;
            for (int i = 0; i < breakables.Count; i++)
            {
                var b = breakables[i];
                if (b != null && b.ClaimedBy == null && effect.Accepts(b)) s_free.Add(b.transform.position);
            }
            if (s_free.Count == 0) return false;
            float r2 = radius * radius;
            int bestN = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < s_free.Count; i++)
            {
                int n = 0;
                for (int j = 0; j < s_free.Count; j++)
                {
                    var d = s_free[j] - s_free[i];
                    d.y = 0f;
                    if (d.sqrMagnitude <= r2) n++;
                }
                float far = (s_free[i] - from).sqrMagnitude;
                if (n > bestN || (n == bestN && far < bestD)) { bestN = n; bestD = far; at = s_free[i]; }
            }
            return true;
        }

        /// <summary>
        /// The late crew raised again once a new night has started (final review I1: since Raise Dead replaced the nightly
        /// crew, the second night's windows had no minions, so they were lighter than the baselines they are compared
        /// with). Waits for <see cref="NightController.IsNightStarted"/>, then <see cref="RaiseLateCrew"/>. Yields only null.
        /// </summary>
        public static IEnumerator RaiseLateCrewWhenStarted(NightController night, GameSession s, Result r = null)
        {
            while (night != null && !night.IsNightStarted) yield return null;
            var raise = RaiseLateCrew(s, r);
            while (raise.MoveNext()) yield return null;
        }

        /// <summary>A night so long that overtime never clears the graves during a run.</summary>
        public static void LongNight(GameSession s) =>
            s.Stats.AddModifier(new StatModifier(StatId.NightLength, StatOp.Add, 100000, s));

        /// <summary>
        /// Starts the night, raises the late crew (after the orientation hold), lets the summon wave finish (120 frames), digs out every other grave
        /// and breaks every other tree, cross and ore vein, then lets the loot land (60 frames).
        /// </summary>
        public static IEnumerator NightWithLoot(NightController night, Result r)
        {
            var sw = Stopwatch.StartNew();
            night.BeginNight();
            yield return night.UntilNightReady(); // nightfall is spread over frames (Task 4)
            r.BeginNightMs = sw.ElapsedMilliseconds; // to the night being ready, over several frames
            // The stair top's orientation countdown (3 s, 2026-11-27): the minions start with the timer, so wait it out
            // before the summon-wave wait below (the stress test and the Windows bench measure a working night).
            yield return night.UntilNightStarted();
            yield return RaiseLateCrew(GameSession.Current, r); // Raise Dead is the only spawn now: the late crew rises with the graves up
            // Frames and game time both: the stress test steps 1/30 s a frame (120 frames = 4 s), a player runs at
            // hundreds of fps, where 120 frames ended before the summon wave (graves aren't diggable until it is done).
            float t0 = Time.time;
            for (int i = 0; i < 120 || Time.time - t0 < 4f; i++) yield return null;
            BreakHalf(r);
            t0 = Time.time;
            for (int i = 0; i < 60 || Time.time - t0 < 2f; i++) yield return null;
        }

        /// <summary>Every other grave dug out, every other breakable broken.</summary>
        public static void BreakHalf(Result r)
        {
            int dug = 0, broken = 0;
            var graves = Grave.All.ToList();
            for (int i = 0; i < graves.Count; i += 2)
                if (graves[i] != null && graves[i].IsDiggable) { for (int k = 0; k < 50 && graves[i].IsDiggable; k++) graves[i].ApplyWork(10f, 1f); dug++; }
            var breakables = WorkRegistry.Breakables.ToList();
            for (int i = 0; i < breakables.Count; i += 2)
                if (breakables[i] != null) { for (int k = 0; k < 50 && breakables[i] != null && breakables[i].isActiveAndEnabled; k++) breakables[i].ApplyWork(10f, 1f); broken++; }
            r.Dug = dug;
            r.Broken = broken;
        }

        /// <summary>Asset names of the loot the feeders set down, one per station input (the ore's name is the sim's constant).</summary>
        public const string WoodAsset = "Loot_DeadBranch";
        public const string OreAsset = SimSmelterRules.OreAsset;
        public const string CharcoalAsset = "Loot_Charcoal";
        public const string IngotAsset = "Loot_IronIngot";
        public const string PlanksAsset = "Loot_PlankBundle";
        public const string NailsAsset = "Loot_NailBundle";

        /// <summary>The loot the feeders set on each station's intake, found once (<see cref="FindFeedLoot"/>).</summary>
        public sealed class FeedLoot
        {
            public LootDef Wood, Ore, Charcoal, Ingot, Planks, Nails;

            /// <summary>The loot that is made of <paramref name="m"/> (the station inputs only), or null.</summary>
            public LootDef For(MaterialKind m) => m switch
            {
                MaterialKind.Wood => Wood,
                MaterialKind.Ore => Ore,
                MaterialKind.Charcoal => Charcoal,
                MaterialKind.Ingot => Ingot,
                MaterialKind.Planks => Planks,
                MaterialKind.Nails => Nails,
                _ => null,
            };
        }

        static readonly HashSet<MaterialKind> s_warned = new HashSet<MaterialKind>();

        /// <summary>
        /// Finds the six loot assets the feeders use. A missing one is a dev warning here and again, once per material, when a
        /// station that needs it is fed: a feeder that quietly did nothing would let a stress run pass without the chain.
        /// </summary>
        public static FeedLoot FindFeedLoot()
        {
            s_warned.Clear();
            var f = new FeedLoot
            {
                Wood = FindLoot(WoodAsset), Ore = FindLoot(OreAsset), Charcoal = FindLoot(CharcoalAsset),
                Ingot = FindLoot(IngotAsset), Planks = FindLoot(PlanksAsset), Nails = FindLoot(NailsAsset),
            };
            foreach (var m in FeedMaterials) WarnIfMissing(f, m);
            return f;
        }

        static readonly MaterialKind[] FeedMaterials =
            { MaterialKind.Wood, MaterialKind.Ore, MaterialKind.Charcoal, MaterialKind.Ingot, MaterialKind.Planks, MaterialKind.Nails };

        static bool WarnIfMissing(FeedLoot loot, MaterialKind m)
        {
            if (loot != null && loot.For(m) != null) return false;
            if (s_warned.Add(m)) UnityEngine.Debug.LogWarning($"[LateGameSetup] no loot asset for {m}: the stations that take it are not fed with it"); // loc-ok
            return true;
        }

        /// <summary>
        /// Keeps every built station busy the way a player would (piece 3, Task 10): for each input of each built station
        /// that takes deliveries now (<see cref="Station.TakesDeliveries"/>: accepting, in overtime only with its keep node)
        /// with room for a whole item (<see cref="Station.RoomFor"/>), one item of that material is set on its intake: wood on the kiln and the
        /// sawmill, ore and charcoal on the smelter, an ingot on the nail press, planks and nails on the bench (the
        /// haulers feed them too, on top of this). The station draws it in, so jobs run and outputs drop for the haulers.
        /// Returns how many items it set down (0 when nothing was built or everything was full).
        /// </summary>
        public static int FeedStations(FeedLoot loot)
        {
            int fed = 0;
            var all = Station.All;
            for (int i = 0; i < all.Count; i++)
            {
                var st = all[i];
                // Only while it takes deliveries (accepting; in overtime only with its keep node), as carriers do: an item
                // set on a station that refuses it would lie there and be lost at dawn (final review, T10 Minor).
                if (st == null || !st.Built || st.Core == null || !st.TakesDeliveries) continue;
                var inputs = st.Core.Recipe.inputs;
                for (int k = 0; k < inputs.Length; k++)
                {
                    var m = inputs[k].material;
                    if (WarnIfMissing(loot, m)) continue;
                    var def = loot.For(m);
                    int units = (int)System.Math.Floor(def.materialUnits * inputs[k].unitsPerMaterialUnit + 1e-9);
                    if (units <= 0 || st.RoomFor(m) < units) continue;
                    var at = st.IntakeCentre + new Vector3((k - (inputs.Length - 1) * 0.5f) * 0.35f, 0f, 0f);
                    LootPickup.Spawn(new LootItem(def), at + Vector3.up * 0.5f, at);
                    fed++;
                }
            }
            return fed;
        }

        /// <summary>The ids of the built stations, for the reports ("kiln smelter ..."), and how many there are.</summary>
        public static string StationsBuilt(out int count)
        {
            var sb = new System.Text.StringBuilder();
            count = 0;
            var all = Station.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].Built) { if (count++ > 0) sb.Append(' '); sb.Append(all[i].Def.id); }
            return sb.ToString();
        }

        /// <summary>How many built stations have a job under way (a timed one's busy slot, a worked one's started craft): the stress run's "the chain is working" check.</summary>
        public static int StationsWorking()
        {
            int n = 0;
            var all = Station.All;
            for (int i = 0; i < all.Count; i++)
            {
                var st = all[i];
                if (st == null || !st.Built || st.Core == null) continue;
                for (int slot = 0; slot < st.Core.Slots; slot++)
                    if (st.Core.SlotProgress(slot) > 0f) { n++; break; }
            }
            return n;
        }

        /// <summary>
        /// A LootDef by asset name (Loot_IronOre, Loot_DeadBranch), or null: a loaded one, else (editor only) the asset
        /// itself, since a def no scene object points to is not loaded in Play mode. Players have no AssetDatabase.
        /// </summary>
        public static LootDef FindLoot(string assetName)
        {
            foreach (var d in Resources.FindObjectsOfTypeAll<LootDef>())
                if (d != null && d.name == assetName) return d;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<LootDef>($"Assets/_Game/Data/Loot/{assetName}.asset");
#else
            return null;
#endif
        }

        /// <summary>
        /// The three views the stress test measures on the piece 4 map (Task 13), all taken from the built scene and its
        /// <see cref="MapLayout"/> (fix round 1: hard-coded spots had put the road view inside the breakroom crypt;
        /// <c>SightLineTests.StressViews_StandClearOfColliders</c> checks none stands in a collider):
        /// <list type="bullet">
        /// <item><c>stairtop_west</c>: the yard from the crypt stairs' top (<c>StairTop</c>), looking west at the portal,
        /// the forecourt and the row beyond;</item>
        /// <item><c>north_terrace_at_the_row</c>: on the Waiting List's terrace, <see cref="TerraceInset"/> m in from its
        /// outline corner nearest the row lane (toward the outline's centre), at the terrace's floor, looking at the
        /// Mausoleums' landmark (the row: crypts near, the mausoleums' domes past the fog);</item>
        /// <item><c>production_road_east</c>: on the Hollow Grove cart track's road (the <c>Grove</c> stop: the thicket's own
        /// <c>Forest</c> stop runs down the spur since 2026-12-08), <see cref="RoadAhead"/> m east of the corner
        /// where it turns out of the depot and <see cref="RoadAside"/> m to its right (off the rails), looking along it
        /// toward the forest stop: the stations and their chimneys, the forests and mines, the mountain ridge.</item>
        /// </list>
        /// </summary>
        public static IReadOnlyList<(string name, Vector3 pos, Vector3 look)> Views()
        {
            var stairTop = GameObject.Find("StairTop").transform.position;
            var layout = Object.FindFirstObjectByType<DistrictMap>().Layout;
            return new (string, Vector3, Vector3)[]
            {
                ("stairtop_west", stairTop + Vector3.up * 0.1f, Vector3.left),
                TerraceView(layout),
                RoadView(layout),
            };
        }

        /// <summary>How far the terrace and road views stand from the layout points they are taken from (m).</summary>
        public const float TerraceInset = 4f, RoadAhead = 2f, RoadAside = 1f;

        static (string, Vector3, Vector3) TerraceView(MapLayout layout)
        {
            var terrace = layout.District("WaitingList");
            var row = layout.District("Mausoleums");
            var lane = layout.Site("RowLane");
            Vector2 centre = Vector2.zero;
            foreach (var v in terrace.outline) centre += v;
            centre /= terrace.outline.Count;
            var toward = new Vector2(lane.position.x, lane.position.z);
            Vector2 corner = terrace.outline[0];
            foreach (var v in terrace.outline) if ((v - toward).sqrMagnitude < (corner - toward).sqrMagnitude) corner = v;
            var at = corner + (centre - corner).normalized * TerraceInset;
            var pos = new Vector3(at.x, terrace.floorY + 0.1f, at.y);
            var look = row.landmark - pos;
            look.y = 0f;
            return ("north_terrace_at_the_row", pos, look.normalized);
        }

        static (string, Vector3, Vector3) RoadView(MapLayout layout)
        {
            // The Mine stop's track runs west along the road from the stop (track[0]) to its turn into the Production Yard
            // (the last point but one).
            var track = layout.Stop("Mine").track;
            var corner = track[track.Count - 2];
            var along = corner - track[0];
            along.y = 0f;
            var east = -along.normalized; // from the corner back toward the stop
            var right = Vector3.Cross(Vector3.up, east);
            var pos = corner + east * RoadAhead + right * RoadAside + Vector3.up * 0.1f;
            return ("production_road_east", pos, east);
        }
    }
}
#endif
