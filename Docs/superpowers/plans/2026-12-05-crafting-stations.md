# The crafting stations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Five data-driven crafting stations (charcoal kiln, smelter, sawmill, nail press, coffin bench) on one shared station system, fed by raised haulers, worked by raised crafters, with orders able to ask for every product.

**Architecture:** A plain-C# `StationCore` runs any `StationRecipe` (timed or worked, stock counted in units). A `StationDef` ScriptableObject carries the recipe plus its stats and output item; one `Station` MonoBehaviour hosts any def in the scene (capture from its intake spot, draw-in, output pop, claims and work spots, build and summon, status, dawn, save). `Smelter` and `CoffinBench` become `Station` subclasses that keep only their own extras (hot ingots, crate coffin counts, their looks). Routing (`DeliveryRules`, `HaulPriority`, `MinionBrain`) reads every station through `Station.All`.

**Tech Stack:** Unity 6000.3.8f1, C#, NUnit EditMode/PlayMode tests, UI-free (HUD lines through the existing IMGUI `GreyboxHud`).

**Spec:** `Docs/superpowers/specs/2026-12-05-crafting-stations-design.md` (read it first; it is the authority). Context: `Docs/superpowers/specs/2026-12-04-core-loop-web-design.md`, CLAUDE.md sections "The Smelter", "The Coffin Contract", "The powers".

## Global Constraints

- Work only in the worktree `C:\Users\jiveg\Desktop\Game Projects\GameOff2026Jam-Shift\The Graveyard Shift\.claude\worktrees\core-loop`, branch `core-loop`. **Do not commit, stash, reset or switch branches** (skip every "Commit" step; the owner commits when asked).
- Every batch Unity run goes through `Tools/unity-batch.sh <minutes> <Unity args...>`, with `UNITY_MCP_DISABLE_BATCH=1`, never `-nographics`. Limits: EditMode suite 20, a few PlayMode fixtures 20, whole PlayMode suite 60, `-executeMethod` 15. Exit 124 = a hang: find it, never raise the limit. Every `[UnityTest]` that waits in a loop has its own timeout.
- Run commands (from the worktree; results and logs in the plan's workspace `.superpowers/sdd/2026-12-05-crafting-stations/`):
  - EditMode: `UNITY_MCP_DISABLE_BATCH=1 Tools/unity-batch.sh 20 "/c/Program Files/Unity/Hub/Editor/6000.3.8f1/Editor/Unity.exe" -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode -testFilter "<regex>" -testResults "$PWD/.superpowers/sdd/2026-12-05-crafting-stations/results-<name>.xml" -logFile "$PWD/.superpowers/sdd/2026-12-05-crafting-stations/log-<name>.txt"`
  - PlayMode: same with `-testPlatform PlayMode` (limit 20 for a few fixtures, 60 for the suite).
  - Scene build: `... 15 ... -batchmode -projectPath "$PWD" -executeMethod GraveyardShift.EditorTools.GreyboxSetup.BatchBuildScene -quit -logFile ...` (use the existing batch entry the scene build already has; check `GreyboxSetup` for its name).
- `StatId`, `MinionRole`, `TreeArea`, `MaterialKind`, `NightPhase`, `Resource` enums are **append-only**.
- Player-facing text lives in `Assets/StreamingAssets/Localization/en.csv` (`key,text,context`, every row has a context note); code holds keys only (`Loc.Get/Format/Plural`). Rebuild the pseudo language after any `en.csv` change: `-executeMethod GraveyardShift.EditorTools.LocalizationTools.BuildPseudo -quit`. Dev-only log text ends its line with `// loc-ok`.
- No `UnityEngine.Random` in gameplay; no LINQ, `FindObjectsByType` or string building in per-frame paths (HUD lines cached and rebuilt on change).
- Never rewrite a `.cs` file through PowerShell 5.1 `Get-Content -Raw`. Use the Edit/Write tools.
- No new realtime lights; no new asset imports or AssetForge runs (greybox from prefabs already in the project and toon primitives on palette materials).
- The first 12 yard plots never change; `YardPlotsArePinned`'s list changes only on purpose, with the cells that went named in the task report.
- Recipe values (spec, first cut):
  - kiln: timed, 1 Wood unit → 1 Charcoal item (1 unit);
  - smelter: timed, 1 Ore + 1 fuel unit → 1 Ingot; **1 Charcoal unit = 2 fuel units**; charcoal is the only fuel;
  - sawmill: worked, 2 Wood units → 1 plank bundle carrying **3** Planks units;
  - nail press: worked, 1 Ingot → 1 nail bundle carrying **4** Nails units;
  - bench: worked, **4 Planks + 4 Nails** → 1 crate (holding `CoffinsPerCraft` coffins, as today).
- Order stand-in amounts (spec): plank = ⅔ Wood, charcoal = 1 Wood, nail = ¼ Ingot (¼ Metal), ingot = 1 Metal; coffins stand in for nothing.
- Overtime rule for **every** station: accepts input in overtime only if its keep node is owned; timed stations start no new job in overtime; worked stations keep being worked; dawn loses stock and jobs under way unless the keep node is owned.
- The order comes first: an item that itself fills a still-short order line goes to the portal, never into a station.

## Review Focus

1. **Overtime at each station, keep owned vs not:** a toss or hauler delivery in overtime is taken only with the keep node; without it the item lands on the ground and carriers take it to the portal. (Task 3 test `Overtime_AcceptsOnlyWithItsKeepNode`.)
2. **A full station:** an item whose units don't fit stays lying on the intake, is not re-picked by carriers (`Holds`) and nobody ping-pongs it. (Task 3 test `FullIntake_RefusesWholeItem_AndCarriersLeaveIt`.)
3. **A short order line vs a supply node:** with Workshop Supply owned and the order short of Planks, a hauler carrying planks walks them to the portal, not the bench. (Task 7 test `Routing_ShortOrderLine_BeatsTheStation`.)
4. **Leftover units across dawn and Continue:** a 3-plank bundle into a 4-plank bench with the keep node owned leaves units that survive dawn and a save/Continue. (Task 9 test `Continue_KeepsLeftoverUnits_WithTheKeepNode`.)
5. **A crafter with nothing to do:** a raised Sawyer whose sawmill is unbuilt or empty waits beside its spot in Running and goes off duty in overtime once the sawmill is unworkable. (Task 8 test `Sawyer_WaitsThenGoesOffDuty_WhenTheSawmillIsUnworkable`.)

---

### Task 1: The station rules in plain C#, and the order stand-in amounts

**Files:**
- Create: `Assets/_Game/Scripts/Core/Stations/StationRecipe.cs`, `Assets/_Game/Scripts/Core/Stations/StationCore.cs`, `Assets/_Game/Scripts/Core/Stations/StationRecipes.cs`
- Modify: `Assets/_Game/Scripts/Core/Orders/Material.cs`
- Test: `Assets/_Game/Tests/EditMode/StationCoreTests.cs`, `Assets/_Game/Tests/EditMode/MaterialsTests.cs` (create, or extend the existing orders tests file if one covers `Materials`)

**Interfaces:**
- Produces:
  - `enum StationMode { Timed, Worked }`
  - `struct StationInput { MaterialKind material; int capacity; int perJob; int unitsPerMaterialUnit; }` (`unitsPerMaterialUnit` 1 except charcoal at the smelter, 2)
  - `sealed class StationRecipe { string id; StationMode mode; StationInput[] inputs; MaterialKind output; float jobSeconds; int maxSlots; }`
  - `static class StationRecipes { StationRecipe Kiln, Smelter, Sawmill, NailPress, Bench; StationRecipe[] All; }` with the Global Constraints values; capacities: kiln Wood 8; smelter Ore 8, fuel 8 units; sawmill Wood 8; nail press Ingot 4; bench Planks 12, Nails 12; job seconds: kiln 5, smelter 6, sawmill 6, nail press 6, bench 10; maxSlots 4.
  - `sealed class StationCore(StationRecipe recipe)`: `bool Accepting {get;set;}`, `bool StartsJobs {get;set;} = true`, `int Units(int input)`, `int Room(int input)` (0 while not accepting), `int InputFor(MaterialKind m)` (-1 if none), `bool TryAdd(MaterialKind m, double materialUnits)` (converts with `unitsPerMaterialUnit`, rounds down, all or nothing), `int Slots {get;set;}` (clamped 1..maxSlots), `int Busy`, `int JobsToCome`, `float SlotProgress(int slot)`, timed: `int Tick(float dt, float speed)`, worked: `bool CanWork(int slot)`, `int Work(int slot, float seconds, float speed)` (returns jobs finished), `void EndNight(bool keep)`, `(int[] units, float[] progress) Capture()`, `void Restore(int[] units, float[] progress)`.
  - `Materials.StandIn(MaterialKind item, MaterialKind line)` → line units one unit of `item` fills (0 if it can't); `Materials.CountsFor` keeps its signature and uses it; `Materials.StepUnits` is removed; `Materials.BuildableToday` becomes every kind but `None`.
- Consumes: nothing new.

- [ ] **Step 1: Write the failing tests.** Port every case of `SmelterTests` and `CoffinCoreTests` that is about the rules (not the scene) onto `StationCore` with the new recipes, plus:

```csharp
[Test] public void Smelter_OneCharcoalIsTwoSmelts() {
    var c = new StationCore(StationRecipes.Smelter) { Accepting = true };
    Assert.IsTrue(c.TryAdd(MaterialKind.Ore, 2)); Assert.IsTrue(c.TryAdd(MaterialKind.Charcoal, 1));
    Assert.AreEqual(2, c.Units(c.InputFor(MaterialKind.Charcoal)));
    int made = 0; for (int i = 0; i < 20; i++) made += c.Tick(1f, 1f);
    Assert.AreEqual(2, made); }
[Test] public void Smelter_TakesNoWood() => Assert.AreEqual(-1, new StationCore(StationRecipes.Smelter).InputFor(MaterialKind.Wood));
[Test] public void Bench_KeepsLeftoverUnits() {
    var c = new StationCore(StationRecipes.Bench) { Accepting = true };
    c.TryAdd(MaterialKind.Planks, 3); c.TryAdd(MaterialKind.Planks, 3); c.TryAdd(MaterialKind.Nails, 4);
    Assert.AreEqual(1, c.Work(0, 10f, 1f));
    Assert.AreEqual(2, c.Units(c.InputFor(MaterialKind.Planks))); }
[Test] public void TryAdd_RefusesWholeItemThatDoesNotFit() { /* sawmill at 7/8 wood: a 2-unit branch is refused, units stay 7 */ }
[Test] public void Timed_StartsNothingWhenStartsJobsIsFalse_ButFinishesTheJobUnderWay() { }
[Test] public void Worked_AdvancesOnlyWhenWorked() { /* Tick does nothing for a Worked recipe */ }
[Test] public void EndNight_WithoutKeep_LosesStockAndJobs_WithKeep_KeepsBoth() { }
[Test] public void CaptureRestore_RoundTripsUnitsAndProgress() { }
```

and in `MaterialsTests`: `StandIn(Planks, Wood)` ≈ 2/3, `StandIn(Charcoal, Wood)` = 1, `StandIn(Nails, Ingot)` = 0.25, `StandIn(Nails, Metal)` = 0.25, `StandIn(Ingot, Metal)` = 1, `StandIn(Coffin, x)` = 0 for every other `x`, `BuildableToday` contains Planks, Charcoal and Nails.

- [ ] **Step 2: Run them to see them fail.** EditMode, `-testFilter "StationCoreTests|MaterialsTests"`. Expected: compile errors (types missing).
- [ ] **Step 3: Implement** the types above. `StationCore` holds a fixed `float[maxSlots]` (no allocation in `Tick`/`Work`); a job takes its inputs when it starts. Leave `SmelterCore` and `CoffinCore` in place for now (Task 4 and 5 remove their scene use; Task 11 deletes them).
- [ ] **Step 4: Run them to see them pass,** then run the whole EditMode suite (limit 20): any failure in `OrderRoller`/order tests from `StepUnits` going away or `BuildableToday` growing is fixed here (tests that pinned the old 1:1 amounts are updated to the spec's amounts).
- [ ] **Step 5: Commit** (skip: the owner commits).

---

### Task 2: Station content: the def asset type, five station defs, three new loot items

**Files:**
- Create: `Assets/_Game/Scripts/Data/StationDef.cs`, `Assets/_Game/Editor/StationContent.cs`
- Modify: `Assets/_Game/Editor/GreyboxSetup.cs` (call `StationContent.Create` from `CreateDefaultContent`; the material/units mapping near line 811 for the new loot), `Assets/_Game/Scripts/Data/GameConfig.cs` (`StationDef[] stations`), `Assets/_Game/Scripts/Core/Stats/StatId.cs`, `en.csv`
- Test: `Assets/_Game/Tests/EditMode/StationContentTests.cs`

**Interfaces:**
- Produces:
  - `StationDef : ScriptableObject { string id; string nameKey; StationMode mode; StationInputDef[] inputs; LootDef outputItem; float jobSeconds; int maxSlots; StatId builtStat, keepStat, speedStat, slotsStat, feederStat; StationRecipe ToRecipe(); }` with ids `kiln`, `smelter`, `sawmill`, `nailpress`, `bench`; `ToRecipe()` returns values equal to `StationRecipes.*`.
  - Stats appended from 120 (bases in `GameConfig`): `KilnBuilt` 120, `KilnKeep` 121, `KilnSpeed` 122 (base 1), `KilnSlots` 123 (base 1), `SawmillBuilt` 124, `SawmillKeep` 125, `SawmillSpeed` 126 (base 1), `SawmillSpots` 127 (base 1), `NailPressBuilt` 128, `NailPressKeep` 129, `NailPressSpeed` 130 (base 1), `NailPressSpots` 131 (base 1), `RaiseSawyers` 132, `SawyerMoveSpeed` 133 (base 3), `SawyerWorkSpeed` 134 (base 0.5), `RaiseSmiths` 135, `SmithMoveSpeed` 136 (base 3), `SmithWorkSpeed` 137 (base 0.5). The smelter's and bench's defs use their existing stats (`SmelterBuilt`, `SmelterKeep`, `SmeltSpeed`, `SmelterCrucibles`, `SmelterStoker`; `CoffinBenchBuilt`, `CoffinKeep`, `CraftSpeed`, `CoffinSpots`, `BenchSupply`). Feeder: kiln and smelter `SmelterStoker`; sawmill, nail press and bench `BenchSupply`.
  - Loot: `Loot_Charcoal` (Goods, 1 slot, material Charcoal, units 1), `Loot_PlankBundle` (Goods, 2 slots, material Planks, units 3), `Loot_NailBundle` (Goods, 1 slot, material Nails, units 4); none yields Power; greybox wrapper prefabs `PF_LootSet_Charcoal`, `PF_LootSet_Planks`, `PF_LootSet_Nails` built in `YardDressing.BuildGamePrefabs` from project prefabs or toon primitives with the loot rim cue (`_RimColor`) support.
  - Names in `en.csv`: `station.kiln.name` "Charcoal Kiln", `station.smelter.name` "Smelter", `station.sawmill.name` "Sawmill", `station.nailpress.name` "Nail Press", `station.bench.name` "Coffin Bench", loot display names "Charcoal", "Bundle of Planks", "Keg of Nails".
- Consumes: Task 1's `StationRecipe`, `StationRecipes`.

- [ ] **Step 1: Write the failing tests:** `EveryStationDef_MatchesItsRecipe` (each def's `ToRecipe()` equals `StationRecipes` by id, field by field); `EveryStationDef_HasAnOutputWithItsMaterial` (`outputItem.material == recipe.output`; bench's output is `config.coffinCrate`); `NewLoot_CarriesItsUnits` (3 planks, 4 nails, 1 charcoal); `EveryLootPrefab_SupportsTheRimCue` still passes for the new prefabs (existing test, run it).
- [ ] **Step 2: Run to see them fail** (EditMode, `-testFilter "StationContentTests|GraveDigTests"`).
- [ ] **Step 3: Implement** the def type, the content writer (rewrites the five assets in `Data/Stations/` every build, like the other default content), the stats and bases, the loot and prefabs, the rows. Run the scene build (`-executeMethod`, limit 15) so the assets exist; rebuild the pseudo language.
- [ ] **Step 4: Run to see them pass,** and `LocKeyTests`.
- [ ] **Step 5: Commit** (skip).

---

### Task 3: The `Station` component (both modes), proven on the kiln

**Files:**
- Create: `Assets/_Game/Scripts/Gameplay/Stations/Station.cs`, `Assets/_Game/Scripts/Gameplay/Stations/StationIntake.cs`, `Assets/_Game/Editor/StationSetup.cs` (pad + greybox body + anchors for a generic station; builds the kiln)
- Modify: `Assets/_Game/Scripts/Gameplay/SceneStatics.cs` (`Station.ResetStatics`), `NightController.cs` (dawn: every station's `EndNight` after `Portal.FlushOffered`, in `Station.All` order), `GreyboxSetup.cs` (scene build calls `StationSetup.BuildKiln` before `SmelterSetup.Build`), `LootLanding.cs` and `PlayerVerbs.cs` (the smelter-only hearth checks become "any built station's intake"), `en.csv`
- Test: `Assets/_Game/Tests/PlayMode/StationSceneTests.cs`

**Interfaces:**
- Produces:
  - `class Station : MonoBehaviour, IWorkTarget` (worked mode only reports workable) with: `static IReadOnlyList<Station> All`; `static Station Find(string id)`; `StationDef Def`; `StationCore Core`; `bool Built`; `Vector3 IntakeCentre`, `float IntakeRadius`, `Vector3 OutputPoint`; `bool OnIntake(Vector3 p)`; `bool Holds(LootPickup p)`; `bool TakesDeliveries` (built, accepting, and in overtime only with keep); `int RoomFor(MaterialKind m)`; `bool TossLandsOnIntake(LootDef def, Vector3 aimed, Collider lookedAt, Vector3 from)` and `Vector3 IntakeLanding(LootPickup self)` (the smelter's forgiving set-down, generalised: porch-side snap with serialized `tossSnapMargin` 1.0 and `porchBack` 0.7); worked mode: `int ClaimSpot(object who)`, `void ReleaseSpot(object who)`, `Transform WorkSpot(int i)`, `bool ApplyWork(object who, float seconds, float speed)` (applies the def's speed stat once, as `CoffinBench` does with `CraftSpeed`); `string Status()` and `string NeedsLine()` (cached, `Loc` keys); `void EndNight()`; `(int[] units, float[] progress) CaptureCore()`, `void RestoreCore(int[] units, float[] progress)`.
  - Virtual hooks for subclasses: `protected virtual void OnOutput(LootPickup p)`, `protected virtual void SetHot(bool hot)`, `protected virtual void OnBuiltChanged(bool built)`.
  - `StationIntake.Classify(LootDef def) → MaterialKind` (the def's `material`, `None` for remains and for an empty units count).
- Consumes: Task 1 core, Task 2 defs and stats.

Behaviour (carried over from the smelter and bench, see spec "What carries over"): pad under the yard's `Decor` from night 1 with a collider covering the body; body hidden until built; bought by day it summons at nightfall (`GraveSummon`, 0.35 s), bought by night at once; capture resting loose loot on the intake whose material the def takes and that fits whole; draw-in animation then `LootPickup.Release`; outputs spawn at `OutputPoint` on a golden-angle spread (≤ 0.22 m), never on the intake, the portal base or a grave; accepting = Running, or Overtime with keep; timed jobs start only in Running and not while the night is orienting; dawn per the keep node. Only while Running or Overtime does a timed station glow.

**Kiln pad** (my call for the first one; Task 6 places the other two): north-east beside the smelter's pad, west of it, clear of the lantern avenue (posts at x ±2.6), the portal clearance and the grave at (6.6, 10); if no spot clears the 12 open plots, take a pinned cell beyond 12 and say which.

- [ ] **Step 1: Write the failing PlayMode tests** (built scene, kiln built through its stat):
  - `Kiln_TakesWoodOnItsIntake_AndMakesCharcoal` (a 2-unit branch set down → two Charcoal pickups appear near `OutputPoint` within 12 s at speed 1);
  - `FullIntake_RefusesWholeItem_AndCarriersLeaveIt` (7/8 wood + a 2-unit branch stays lying; `Holds` true; a raised hauler's nearest-free-loot skips it);
  - `Overtime_AcceptsOnlyWithItsKeepNode` (skip to overtime: without `KilnKeep` a set-down branch stays loose and a toss lands on the ground; with it, it is taken and kept at dawn);
  - `BuiltByDay_SummonsAtNightfall` and `PlotsIdenticalBeforeAndAfterBuilding` (the smelter's tests, for the kiln);
  - `KilnPad_IsReachableFromThePortal` (NavMesh path from the deposit point to the intake).
- [ ] **Step 2: Run to see them fail** (PlayMode, `-testFilter StationSceneTests`, limit 20).
- [ ] **Step 3: Implement** `Station`, `StationIntake`, `StationSetup.BuildKiln` (greybox: a squat stone dome from palette toon primitives with a dark mouth and an emissive palette copy for the glow, a chimney with the smelter's smoke settings, no light), the dawn hook, the generalised hearth checks in `LootLanding`/`PlayerVerbs` (they read `Station.All`), copy rows (`station.status.*`, `station.needs.*`). Rebuild the scene.
- [ ] **Step 4: Run to see them pass,** then `SmelterSceneTests` and `CoffinBenchSceneTests` (unchanged code, must still pass).
- [ ] **Step 5: Commit** (skip).

---

### Task 4: The smelter on the station system, burning charcoal

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Smelting/Smelter.cs` (becomes `Smelter : Station`: keeps `Active`, the hot ingot, mouth glow, smoke, embers and its art anchors; drops its own capture, rules and status), `Editor/SmelterSetup.cs` (wire the `StationDef`), `Scripts/Gameplay/Smelting/SmelterIntake.cs` (delete; callers move to `StationIntake`), every caller in Scripts/Editor/Tests that reads `Smelter.Core.Ore/Fuel/...` or `SmelterIntake`, `HaulLeft.cs`, `LeftBehind.cs`, `TipStateBuilder.cs`, `GreyboxHud.cs` (smelter line from `Station.Status()`; keep `GreyboxHud.SmelterLineWidth` and the `HudPolishTests` fit check against the new longest line)
- Test: `Assets/_Game/Tests/PlayMode/SmelterSceneTests.cs` (updated), `Assets/_Game/Tests/EditMode/SmelterTests.cs` (delete; its rules moved to `StationCoreTests` in Task 1)

**Interfaces:**
- Consumes: `Station` (Task 3), `StationDef` id `smelter`.
- Produces: `Smelter.Active` unchanged; `Smelter.Core` is now the `StationCore`.

- [ ] **Step 1: Update the tests first:** every smelter scene test that feeds wood now feeds `Loot_Charcoal` (one charcoal = two smelts, so counts change accordingly), plus `Smelter_RefusesWood` (a branch set on the hearth stays lying, `Holds` false, carriers take it elsewhere) and `Smelter_OneCharcoalSmeltsTwoOre`.
- [ ] **Step 2: Run to see them fail** (PlayMode, `-testFilter SmelterSceneTests`).
- [ ] **Step 3: Implement** the migration. The carried-over list in the spec is the contract: capture radius 1.4, porch-side toss snap, `IngotsLandOffTheGraves`, the hot ingot, glow only at night, Banked Coals.
- [ ] **Step 4: Run to see them pass,** then the EditMode suite and `HaulerStuckTests|LootCueTests|HudPolishTests`.
- [ ] **Step 5: Commit** (skip).

---

### Task 5: The coffin bench on the station system, taking planks and nails

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Coffins/CoffinBench.cs` (becomes `CoffinBench : Station`: keeps `Active`, the coffins-taking-shape look, sawdust, the crate's `Coffins` count from `CoffinsPerCraft` in `OnOutput`, its label and needs copy through `Loc`), `Editor/CoffinBenchSetup.cs`, `CoffinIntake.cs` (delete), `ContractCopy.cs` (bench status and needs lines in planks/nails), every caller of `CoffinBench.Core.Wood/Ingots/...`, `RunSaver.cs` only as far as compiling (Task 9 rewrites it)
- Test: `Assets/_Game/Tests/PlayMode/CoffinBenchSceneTests.cs`, `CarpenterSceneTests.cs`, `ContractSceneTests.cs` (updated), `Assets/_Game/Tests/EditMode/CoffinCoreTests.cs` (delete; moved in Task 1)

**Interfaces:**
- Consumes: `Station`, def id `bench`.
- Produces: `CoffinBench.Active` unchanged; claims and work spots now `Station`'s.

The one behaviour change (spec, "One rule unifies"): with Lumber Stockpile owned the bench accepts in overtime; without it, as today, nothing.

- [ ] **Step 1: Update the tests:** feeds become plank and nail bundles; add `Bench_AcceptsInOvertime_OnlyWithLumberStockpile`, `Bench_RefusesWoodAndIngots`, `Bench_ThreePlankBundleLeavesTwoPlanksAfterACraft`.
- [ ] **Step 2: Run to see them fail** (`-testFilter "CoffinBenchSceneTests|CarpenterSceneTests|ContractSceneTests"`).
- [ ] **Step 3: Implement** the migration (the bench's carried-over list in the spec is the contract).
- [ ] **Step 4: Run to see them pass,** plus the EditMode suite.
- [ ] **Step 5: Commit** (skip).

---

### Task 6: The sawmill and the nail press in the scene

**Files:**
- Modify: `Assets/_Game/Editor/StationSetup.cs` (`BuildSawmill`, `BuildNailPress`: pads, greybox bodies from project prefabs (a table with a blade disc for the sawmill; an anvil-like block with a lever for the press; palette materials), two work spots each, intake and output anchors, a VFX burst per output (sawdust; sparks) from `NecroVfx`), `GreyboxSetup.cs` (scene build calls them), `Tests/EditMode/...YardPlotsArePinned` list if a pad takes a pinned cell
- Test: `Assets/_Game/Tests/PlayMode/StationSceneTests.cs` (extend)

**Interfaces:**
- Consumes: `Station` (worked mode), defs `sawmill`, `nailpress`.
- Produces: `Station.Find("sawmill")`, `Station.Find("nailpress")` in the built scene.

HUD: within 4 m of any built station the HUD shows its `Status()` line, and aimed at an unworkable worked station its `NeedsLine()` (the bench's pattern, now in `GreyboxHud` for every station; cached, rebuilt when its key changes); `HudPolishTests` checks the longest status line of each station fits its rect.

Pads: the sawmill and the nail press go near the bench in the yard's south, clear of the crypt passages (x = ±9.5 at the south side), the lantern avenue and the bench's own pad; reachable from the portal.

- [ ] **Step 1: Write the failing tests:** `Sawmill_WorkedByHand_TurnsTwoWoodIntoAPlankBundle` (player verbs work it with any tool until a `Loot_PlankBundle` lands), `NailPress_WorkedByHand_TurnsAnIngotIntoANailBundle`, `EveryStationPad_IsReachableFromThePortal` (all five), `PlotsIdenticalBeforeAndAfterBuildingEveryStation`, `NoStationOutput_LandsOnAGraveOrTheBase` (ten outputs each).
- [ ] **Step 2: Run to see them fail.**
- [ ] **Step 3: Implement,** rebuild the scene.
- [ ] **Step 4: Run to see them pass,** plus `DistrictPassageSceneTests` and `SmelterSceneTests.EveryMinionSpawnsConnectedToTheYard`.
- [ ] **Step 5: Commit** (skip).

---

### Task 7: Routing and haul priority across the whole chain

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/DeliveryRules.cs` (rewrite), `HaulPriority.cs` (rewrite `FeedsAShortLine` from the recipe graph), `MinionBrain.cs` (one `MoveToStation` state replaces `MoveToSmelter` and `MoveToBenchSupply`; plans against `Station.All`), `CarryStack.cs` (`CollectNearby` skips any station's `Holds`)
- Test: `Assets/_Game/Tests/EditMode/MinionJobTests.cs` (routing cases rewritten), `Assets/_Game/Tests/PlayMode/StationSceneTests.cs` (hauler feeds)

**Interfaces:**
- Produces:
  - `DeliveryRules.Plan(IReadOnlyList<MaterialKind> load, IReadOnlyList<double> units, ShiftOrder order, StationView[] stations) → int[]` where each entry is a station index or `-1` (portal); `struct StationView { string id; bool open; MaterialKind[] takes; int[] room; double fuelShortForOre; }` built per plan from `Station.All` (no allocation per frame: the brain reuses buffers).
  - Rules, in order, per item: (1) if the item fills a still-short order line (`HaulPriority.StillShort > 0` counting what carriers hold) → portal; (2) ore → smelter while it has ore room; (3) wood → kiln only while the smelter's fuel is short of its ore (charcoal on hand + charcoal the kiln will make + charcoal on carriers, against ore on the hearth, in fuel units), else → sawmill while its wood room covers the item's units, else portal; (4) charcoal → smelter while fuel room; (5) ingot → nail press while room; (6) planks and nails → bench while room; (7) everything else, and crates, → portal. A station is open only if built, `TakesDeliveries`, and its feeder node is owned (Stoker: kiln and smelter; Bench Supply/Workshop Supply: sawmill, press, bench). Stops are visited nearest-first along the way, then the portal.
  - `HaulPriority.Of(LootKind kind, MaterialKind m, ShiftOrder order, bool anyRemainsFree, double alreadyCarriedFor, StationView[] stations)`: rank 0 if `m` fills a short line, or if an open station takes `m` on the way to a material a short line wants (walk `StationRecipes` outputs: wood→kiln→charcoal→smelter→ingot→press→nails→bench→coffin; wood→sawmill→planks→bench); else as today.
- Consumes: Tasks 3-6.

- [ ] **Step 1: Write the failing tests** (EditMode, pure): `Routing_ShortOrderLine_BeatsTheStation` (order short 6 Planks, bench open with room: a plank bundle → portal); `Routing_WoodGoesToTheKilnOnlyWhileTheSmelterIsShortOfFuel`; `Routing_SpareWoodGoesToTheSawmill_ThenThePortal`; `Routing_ChargesAreCountedPerItem_InAMixedLoad`; `Routing_ClosedStationOrNoFeederNode_GoesToThePortal`; `Priority_WoodFeedsAShortCoffinLine_ThroughSawmillAndBench`; `Priority_NoOrder_AsBefore`. PlayMode: `StokerHaulerFeedsTheKilnAndTheSmelter`, `WorkshopSupplyHaulerFeedsTheSawmillPressAndBench`.
- [ ] **Step 2: Run to see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run to see them pass,** plus `RaiseDeadSceneTests|HaulerStuckTests|SmelterSceneTests|CoffinBenchSceneTests`.
- [ ] **Step 5: Commit** (skip).

---

### Task 8: Crafters: the Sawyer, the Smith, and the Intern at the stations

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Minions/MinionJobs.cs` (`MinionRole.Sawyer = 6`, `Smith = 7`; `StationFor(MinionRole) → string` carpenter `bench`, sawyer `sawmill`, smith `nailpress`, intern any, others none; `WorksThroughOvertime` adds both; their count/walk/work stats `RaiseSawyers`/`SawyerMoveSpeed`/`SawyerWorkSpeed`, `RaiseSmiths`/`SmithMoveSpeed`/`SmithWorkSpeed`), `MinionBrain.cs` (the carpenter path becomes the crafter path for any worked station; the Intern takes a station only when no grave, tree or ore is free for it, like `MarkersLast`; a loaded Intern routes like a hauler when feeder nodes are owned), `Core/Powers/MinionTypes.cs` (cycle includes the new types once owned), `MinionSpawner.cs` and `Editor/MinionSetup.cs` (Sawyer: plain skeleton with a saw or the axe prefab; Smith: plain skeleton with the hammer; reuse `PF_Minion` and the existing Hold layer), `en.csv` (type names)
- Test: `Assets/_Game/Tests/EditMode/MinionJobTests.cs`, `MinionTypesTests.cs`, `Assets/_Game/Tests/PlayMode/CrafterSceneTests.cs` (create; `CarpenterSceneTests` keeps its cases)

**Interfaces:**
- Consumes: `Station` claims (Task 3), routing (Task 7).
- Produces: `MinionRole.Sawyer`, `MinionRole.Smith`, `MinionJobs.StationFor`.

- [ ] **Step 1: Write the failing tests:** EditMode `Sawyer_WorksOnlyTheSawmill`, `Smith_WorksOnlyTheNailPress`, `Intern_CraftsOnlyWhenNothingElseIsFree`, `Types_CycleIncludesSawyerAndSmithOnceOwned`; PlayMode `RaisedSawyer_ClaimsASpot_AndMakesPlanks`, `RaisedSmith_MakesNails`, `Sawyer_WaitsThenGoesOffDuty_WhenTheSawmillIsUnworkable`, `Intern_DigsBeforeItCrafts`.
- [ ] **Step 2: Run to see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run to see them pass,** plus `CarpenterSceneTests|RaiseDeadSceneTests|MinionAnimTests`.
- [ ] **Step 5: Commit** (skip).

---

### Task 9: The web nodes, the copy and the save

**Files:**
- Modify: `Assets/_Game/Editor/CoreLoopContent.cs` (Production and Raise Dead nodes), `Assets/_Game/Scripts/Core/Save/SaveData.cs` (replace `smelter` and `bench` with `StationSave[] stations`; `StationSave { string id; int[] units; float[] progress; }`), `Scripts/Gameplay/Save/RunSaver.cs` (capture every station; units and progress only when its keep node is owned; restore by id; unknown ids ignored), `Editor/TreeIcons.cs` (icons `Kiln`, `Sawmill`, `NailPress`, `Sawyer`, `Smith` from the greybox bodies / minion builds), `en.csv` (node cards; Bench Supply's card renamed "Workshop Supply", key unchanged id `Upgrade_BenchSupply`)
- Test: `Assets/_Game/Tests/EditMode/UpgradeContentTests.cs`, `SaveTests.cs`, `PowerStatTests.cs`; `Assets/_Game/Tests/PlayMode/SaveSceneTests.cs`

**Interfaces:**
- Consumes: stats (Task 2), roles (Task 8).
- Produces: nodes (single-buy, Power, the piece-1 `One`/`C`/`Raised` helpers): `BuildKiln` (diamond, rank 1), Kiln speed chain ×3 (`KilnSpeed` +35%), `KilnSlots` +1 ×1, `KilnKeep` ×1; `BuildSmelter` now also needs `BuildKiln`; `BuildSawmill` (diamond, rank 2), Sawmill speed ×3 (`SawmillSpeed` +30%), `SawmillSpots` +1 ×1, `SawmillKeep` ×1; `BuildNailPress` (diamond, rank 3, needs `BuildSmelter`), press speed ×3, `NailPressSpots` +1, `NailPressKeep`; `CoffinBench` (rank 3) now needs `BuildSawmill` and `BuildNailPress` (and no longer only the smelter); `Raised("SkeletonSawyer", ..., StatId.RaiseSawyers, 2, ...)` needing the sawmill and Raise Dead, `Raised("SkeletonSmith", ..., StatId.RaiseSmiths, 3, ...)` needing the press; the Intern's needs add both types and the first two nodes of each of their chains; Stoker needs `BuildKiln` (not `buildSmelter`); Bench Supply needs `BuildSawmill`. Prices: the builder's first cut in the piece-1 style.

- [ ] **Step 1: Write the failing tests:** `Smelter_NeedsTheKiln`, `Bench_NeedsTheSawmillAndThePress`, `Stoker_NeedsTheKiln`, `WorkshopSupply_NeedsTheSawmill`, `EveryStationStat_IsWrittenByANode` (extend `PowerStatTests`' "every stat has a writer" to stats 120-137), `Intern_NeedsSawyerAndSmith`; the layout tests (`TreeWebLayoutTests`, `UpgradeContentTests` no overlap/crossings/reachable) pass with the new count; `SaveTests.Stations_RoundTrip` and `SaveTests.UnknownStationId_IsIgnored`; PlayMode `Continue_KeepsLeftoverUnits_WithTheKeepNode` (bench with Lumber Stockpile: 2 planks left, save, Continue, still 2) and `Continue_WithoutKeep_LoadsStationsEmpty`.
- [ ] **Step 2: Run to see them fail.**
- [ ] **Step 3: Implement,** rebuild the scene (the web and the icons), rebuild the pseudo language.
- [ ] **Step 4: Run to see them pass,** plus `LocKeyTests|TextFitTests|UpgradeTreeWebViewTests`.
- [ ] **Step 5: Commit** (skip).

---

### Task 10: The whole chain, perf and shots

**Files:**
- Modify: `Assets/_Game/Scripts/Gameplay/Progression/LateGameSetup.cs` (build and feed every station: wood on the kiln and sawmill, ore and charcoal on the smelter, an ingot on the press, planks and nails on the bench, every 1.5 s while each has room; raise a Sawyer and a Smith with the crew), `Gameplay/Dev/WindowsBench.cs` (same), `Gameplay/Progression/ProgressionSim.cs` (its smelter and bench model switched off: no smelting or crafting in the sim; note it in its summary; its tests stay `[Ignore]`d), `Tests/PlayMode/Playtest/PlaytestPolicies.cs` and the marketing states only as far as compiling
- Create: `Assets/_Game/Tests/PlayMode/StationChainSceneTests.cs`, `Assets/_Game/Tests/PlayMode/StationShotTests.cs` (Explicit)
- Test: the above, `LateGameStressTests`

**Interfaces:** consumes everything above.

- [ ] **Step 1: Write the failing test** `WholeChain_WoodAndOreIn_ACrateShipped` (every station built, Stoker and Workshop Supply owned, raised haulers, a Carpenter, a Sawyer and a Smith; wood and ore laid on the ground near the portal; no order; within a bounded time (its own timeout) `Contract` rises by at least 1), and `Orders_RollPlanksCharcoalAndNails` (over 50 seeds, rank 3 pools produce each of the three).
- [ ] **Step 2: Run to see it fail.**
- [ ] **Step 3: Implement** the setup changes and the sim switch-off; shots `Review/stations/{kiln,smelter,sawmill,nailpress,bench}_{idle,working,output}.png` (git-ignored).
- [ ] **Step 4: Run to see it pass;** then `LateGameStress_EverythingUnlocked` (Explicit; PlayMode, limit 20, quiet machine, Unity at High priority): the editor lock (p99 and max ≤ 16.67 ms per view) still passes with every station working; record the numbers in the task report. Then the whole EditMode suite (20) and the whole PlayMode suite (60).
- [ ] **Step 5: Commit** (skip).

---

### Task 11: Clean-up and the agent guide

**Files:**
- Delete: `Scripts/Core/Smelting/SmelterCore.cs`, `Scripts/Core/Coffins/CoffinCore.cs` (and their `.meta`) once nothing references them
- Modify: `CLAUDE.md` (a new section "The crafting stations": the chain, the shared system and its files, the overtime rule, routing order, crafters, pads, stats 120-137, roles 6-7, tests; trim "The Smelter" and "The Coffin Contract" where they now describe old rules (wood fuel, wood + ingots, the bench taking nothing in overtime) and point to the new section)
- Test: the whole EditMode and PlayMode suites

- [ ] **Step 1: Delete** the old cores; grep that nothing references `SmelterCore`, `CoffinCore`, `SmelterIntake`, `CoffinIntake`, `SmeltRole`, `BenchRole`, `DeliveryStop.Bench`.
- [ ] **Step 2: Run** the whole EditMode suite (20) and PlayMode suite (60). Expected: 0 failed.
- [ ] **Step 3: Write the CLAUDE.md section** in the file's plain style.
- [ ] **Step 4: Commit** (skip).
