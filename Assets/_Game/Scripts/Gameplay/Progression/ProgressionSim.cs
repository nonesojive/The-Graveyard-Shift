using System;
using System.Collections.Generic;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Rng;
using GraveyardShift.Core.Smelting;
using GraveyardShift.Core.Stamina;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Smelting;

namespace GraveyardShift.Gameplay.Progression
{
    /// <summary>
    /// Headless progression bench: plays nights with the real content (grave tables, loot values, upgrades,
    /// wallet, grave roller, resource nodes, smelter rules) and a simple model of how fast people work and haul,
    /// then a greedy shopper spends everything each day. Used by the balance tests and the "Run Progression Sim" menu.
    ///
    /// <para><b>Targets</b> (rebuilt every night, like GraveyardGenerator does):</para>
    /// <list type="bullet">
    /// <item>graves: the yard's (nearest the portal first, at most <c>startYardPlotCap</c>; yard grave <i>i</i> is
    /// <c>firstGraveDistance + i * distancePerPlot</c> from the portal), then every open district's open plots
    /// (plot <i>k</i> is the district's <see cref="DistrictDef.portalDistance"/> + <c>k * distancePerPlot</c>, the
    /// same distance its nodes use), all nearest first;</item>
    /// <item>wood: the yard's dead trees still standing (<see cref="GameConfig.yardTrees"/>, written by
    /// YardDressing from the same numbers its scene Breakables get; felled ones stay felled for the run) and every
    /// open forest's <c>nodeCount</c> nodes, typed by <see cref="DistrictDef.nodes"/> weights;</item>
    /// <item>metal: every open mine's <c>nodeCount</c> nodes the same way (iron veins drop Loot_IronOre).</item>
    /// </list>
    /// Node work and drops are the <see cref="ResourceNodeDef"/>s DistrictKit configures the node prefabs'
    /// Breakables with; node distance is the district's <see cref="DistrictDef.portalDistance"/> (its middle), a
    /// yard tree's its own <see cref="YardTree.portalDistance"/>.
    ///
    /// <para><b>Workers</b> (one loop for all): whoever is free first takes their next target: the first one in
    /// nearest-first order they can finish before the timer (walk <c>walkBetweenGraves</c>, then work / speed),
    /// picks up what it drops, and walks to the portal and back (twice the furthest distance in the stack) when the
    /// stack is full. Speeds are power x swing:</para>
    /// <list type="bullet">
    /// <item>the player: graves first (DigSpeed x SwingSpeed); then trees once owning an axe (best of HandSpeed and
    /// AxeSpeed x AxeSwing) and ore once owning a pick (best of HandSpeed and PickSpeed x PickSwing), whichever is
    /// nearer. The player also punches the wooden cross off each grave they dig (at their wood speed);</item>
    /// <item>skeleton interns: graves first, then trees and ore, at InternWorkSpeed; they carry their own loot and
    /// make their own trips, like the player;</item>
    /// <item>diggers (graves), loggers (wood) and miners (metal) only do their own job and never carry; what they
    /// free lies where it fell until a zombie brings it in (below).</item>
    /// </list>
    ///
    /// <para><b>Hauling and overtime</b> (final fix wave): loot is paid only when it reaches the portal. The player's
    /// and interns' stacks land when they are set down (halfway through the haul trip); at the timer each walks what
    /// it still holds in. Zombies (<see cref="HaulLoose"/>) take the specialists' loot in the order it was freed, as
    /// much as fits on their heads, out and back at ZombieMoveSpeed, during the night and on into overtime, but only
    /// for the minions' grace (overtime redesign, 2026-11-21: <c>MinionOvertime</c>, base 10 s, Overtime Pay I-V add
    /// up to 130 s): no zombie sets out after it, one already out finishes its trip. Interns carry only their own
    /// stacks, which they start walking in before the timer, so the grace never cuts them off here. From the timer on
    /// the player hauls that loot too, once their own stack is in (one more hauler in <see cref="HaulLoose"/>, at
    /// MoveSpeed with their own capacity, until the cap), so after the grace only the player hauls.
    /// The night lasts until the player walks down (<see cref="ClockOff"/>: their own stack in, then while loot still
    /// lands at half the night's pace or better), capped at <see cref="Settings.overtimeCapSeconds"/>
    /// (<see cref="DefaultOvertimeCap"/>, real seconds); <see cref="NightResult.OvertimeSeconds"/> reports it, and
    /// <see cref="SimPacing"/> adds it to the night's minutes. Anything that has not landed by then is lost
    /// (<see cref="NightResult.LootLost"/>, <see cref="NightResult.PowerLost"/>), like loot left lying when the player
    /// walks down; with the Night Watchman's Ledger (<c>LootPersists</c>) what still lies on the ground (nobody had
    /// picked it up) is kept instead (<see cref="NightResult.LootKept"/>) and is loose loot from the start of the next
    /// night, at the same distance; what a carrier holds is still lost.</para>
    ///
    /// <para><b>Smelter</b> (once Build the Smelter is owned): ore and wood-only loot (Dead Branches, Splintered
    /// Crosses...) reach the hearth only when someone carries them there, during Running:</para>
    /// <list type="bullet">
    /// <item>the player's and interns' own ore and fuel go on the hearth when their stack is set down before the
    /// timer; a stack that lands in overtime is paid raw at the portal (the hearth takes nothing then);</item>
    /// <item>specialists' ore and fuel: without Stoker zombies take everything to the portal (DeliveryRules), so it
    /// is paid raw; with Stoker, a zombie's load that lands before the timer goes on the hearth, later ones raw.</item>
    /// </list>
    /// <para>Of the fuel that arrives, only as much as the night's ore needs is burned (in arrival order); the rest of
    /// the wood is paid. The night's arrivals (work time / efficiency, on the real clock) are fed to a real
    /// <see cref="SmelterCore"/> (8 ore and 8 fuel, 6 s / SmeltSpeed per crucible, all-or-nothing fuel) ticked over
    /// the night timer; each ingot pays its <see cref="GameConfig.smelterIngot"/> value. In <see cref="Smelt"/> ore only
    /// goes on the hearth while there is fuel for it and (without Banked Coals) it can still finish before the
    /// timer; ore and fuel that never went in are paid raw at the portal beside it (ore at its own value, wood its
    /// Wood), and the hearth's contents are lost at clock-off (kept with Banked Coals, <see cref="SmelterCore.EndNight"/>).</para>
    ///
    /// <para><b>Stamina</b> (2026-11-21, spec 2026-11-21-stamina-design): the player's work runs blow by blow through a
    /// real <see cref="StaminaCore"/> (<see cref="Exert"/>), limits from StaminaMax / StaminaCost / StaminaRegen, refilled
    /// at nightfall. Blows come at <see cref="PlayerVerbs.BaseStrokeRate"/> of the tool the job uses (bare hands 1.8,
    /// digging tool 1.25, axe 1.2, pick 1.05) x its swing stat, each doing 1 / rate seconds of full-speed work and costing
    /// a blow; exhausted blows come at 0.6 of the rate (and are free, regen with no rest delay, from 30% the normal
    /// rules). The walk out to a target and the haul trip there and back are rest (regen after the 0.75 s delay). The
    /// stamina clock is the sim's work time, so the wasted time in <see cref="Settings.efficiency"/> never counts as rest.
    /// <see cref="NightResult.ExhaustedSeconds"/> reports the night's exhausted work. Minions have no stamina; the player's
    /// overtime hauling is walking (free). Sprinting is not modelled (the sim walks at MoveSpeed).</para>
    ///
    /// <para><b>Known gaps:</b> no overtime smelting and no overtime work; interns never pick up what specialists leave
    /// lying, and the player only fetches it from the timer on (never while the timer runs), on round trips from the
    /// portal that count as "not their own" for the clock-off rule; zombies take loot in
    /// freed order, not nearest first, and a load's trip is set by its furthest piece; nobody carries another
    /// worker's ore to the hearth except Stoker zombies; the walk out to a target is a flat <c>walkBetweenGraves</c>,
    /// only the haul trip pays for distance, and distances are straight lines to a district's middle; the player's
    /// clock-off rule (<see cref="ClockOff"/>) counts pieces, not what they are worth; nobody
    /// but the player breaks crosses; the Grasp, Portal Pull/Hunger and walk boosts other than each worker's own walk
    /// stat are not modelled; stamina rests only on walks and haul trips (never in the efficiency's wasted time) and
    /// sprinting is not modelled. <see cref="Settings.efficiency"/> stands in for a real person's wasted time (looking
    /// around, missed pickups, the walk up the stairs) and slows every worker's clock, the zombies' included.</para>
    /// </summary>
    public sealed class ProgressionSim
    {
        [Serializable]
        public struct Settings
        {
            public int nights;
            public EditionKind edition; // Demo: shop only what the browser demo sells
            public ulong seed;
            public float efficiency;          // share of the night spent usefully (0-1)
            public float walkBetweenGraves;   // metres (also between trees and veins)
            public float firstGraveDistance;  // metres from the portal
            public float distancePerPlot;     // each further grave is this much further out
            public float minionWakeSeconds;   // skeletons climb out of the ground first
            public float overtimeCapSeconds;  // real seconds of overtime the player waits for the last haul, at most
            public float clockOffWindowSeconds; // the player looks this far ahead (real seconds) when deciding to walk down
            public float clockOffPace;          // ...and walks down when fewer pieces will land in it than this share of the night's pace
#if UNITY_EDITOR || GS_PLAYTEST
            /// <summary>
            /// Persona sim mode (playtest bots, 2026-11-21; ProgressionSimMenu.BatchPersonaSims): a different shopper. Null
            /// (the default) keeps the greedy shopper every balance test and record uses. Editor and GS_PLAYTEST only.
            /// </summary>
            public ShopPicker shopPicker;
#endif

            public static Settings Default => new()
            {
                nights = 10, seed = 1, efficiency = 0.7f, walkBetweenGraves = 3f,
                firstGraveDistance = 6f, distancePerPlot = 0.4f, minionWakeSeconds = 2.2f,
                overtimeCapSeconds = DefaultOvertimeCap,
                clockOffWindowSeconds = DefaultClockOffWindow, clockOffPace = DefaultClockOffPace,
            };
        }

        /// <summary>
        /// The longest overtime the sim's player waits for (real seconds after the timer). 75 s: on a 120 s late
        /// night that is the timer plus about one more minute of watching zombies walk, about as long as a player
        /// stands around before walking down. It lets one zombie round trip to the furthest district (74 m each way
        /// at 2.6 m/s: 57 s of work time, 81 s real at 70%) that leaves near the timer land, but not a backlog of them.
        /// </summary>
        public const float DefaultOvertimeCap = 75f;

        /// <summary>
        /// Persona sim mode (playtest bots): picks the next node to buy from this sim's tree and wallet, or null to stop
        /// for the day. <paramref name="daysWithoutPurchase"/>: days in a row that ended with nothing bought.
        /// </summary>
#if UNITY_EDITOR || GS_PLAYTEST
        public delegate UpgradeDef ShopPicker(ProgressionSim sim, int daysWithoutPurchase);
        int _dryDays;
#endif

        /// <summary>
        /// When the sim's player walks down in overtime (playtest fixes 2026-11-20, fix round 1; before it the player
        /// waited for the last haul up to the cap, and late nights spent 65-75 s watching zombies walk). The rule: once
        /// the player's own stack is in, they look <see cref="DefaultClockOffWindow"/> real seconds ahead and walk down
        /// as soon as fewer pieces of loot will land in that window than <see cref="DefaultClockOffPace"/> of the pace
        /// pieces landed at while the timer ran (pieces per second x the window). Waiting is worth it only while it
        /// pays about as fast as a whole night does, and a whole night (timer plus the 45 s day) runs at about half the
        /// pace of its timer; so a trickle of far zombie trips is left, like a real player who walks down rather than
        /// watch the last zombie cross the map. A gap of a whole window with nothing landing always ends it.
        /// </summary>
        public const float DefaultClockOffWindow = 15f;
        /// <summary>See <see cref="DefaultClockOffWindow"/>.</summary>
        public const float DefaultClockOffPace = 0.5f;

        public struct NightResult
        {
            public int Night;
            public int GravesDug;
            public int CrossesBroken;    // wooden crosses the player punched off the graves they dug (playtest fixes 2026-11-20)
            public ResourceSet Earned;
            public List<string> Bought;  // purchases made the day after this night
            public List<string> BoughtIds; // the same purchases' asset names (Upgrade_...), in order
            public ResourceSet Holding;  // after shopping
            public float NightSeconds;   // the night timer this night (before efficiency)
            public double LifetimePower; // the portal's lifetime Power after this night (the win counter)
            public int Owned;            // upgrade nodes owned after shopping
            public double WoodFromTrees; // Wood paid for tree drops (yard trees and forests; not burned as fuel)
            public double MetalFromOre;  // Metal paid for ore: raw ore at the portal plus smelted ingots
            public int IngotsSmelted;
            public int TreesFelled;      // yard trees and forest nodes
            public int OreMined;         // ore pieces freed from veins
            public float OvertimeSeconds; // real seconds after the timer until the last loot that is hauled lands (capped)
            public int LootLost;         // pieces freed but never hauled in time (still lying at the cap, or no hauler)
            public double PowerLost;     // the Power those pieces would have paid
            public int LootKept;         // pieces the Night Watchman's Ledger kept lying for the next night (not lost)
            public double PowerKept;     // the Power those pieces will pay once hauled
            public float ExhaustedSeconds; // real seconds the player spent swinging while exhausted (stamina, 2026-11-21)
        }

        readonly GameConfig _config;
        readonly Settings _settings;
        readonly bool[] _yardTreeFelled;
        readonly SmelterCore _smelter = new();
        // Loot the Ledger kept lying at clock-off: tomorrow night it is loose loot again from the start.
        readonly List<Loose> _carried = new();

        public StatSheet Stats { get; }

        // A swing stat (strokes x, 2026-11-18): work per second is power x swing. Older content without it: x1.
        float Swing(StatId id)
        {
            float v = Stats.Get(id);
            return v > 0f ? v : 1f;
        }
        public Wallet Wallet { get; }
        public UpgradeService Upgrades { get; }
        public List<NightResult> Results { get; } = new();

        public ProgressionSim(GameConfig config, Settings settings)
        {
            _config = config;
            _settings = settings;
            Stats = new StatSheet();
            foreach (var b in config.baseStats) Stats.SetBase(b.stat, b.value);
            Wallet = new Wallet();
            Upgrades = new UpgradeService(Stats, Wallet, EditionCap.For(settings.edition, config));
            // Your Apprenticeship (owner, 2026-11-22) is bought with Night 0's haul before Night 1, which the sim does not
            // play: it is owned from the start, as on every run's Night 1 (no stat effect, so pacing is unchanged).
            var apprenticeship = config.Apprenticeship;
            if (apprenticeship != null) Upgrades.SetLevel(apprenticeship, 1);
            _yardTreeFelled = new bool[config.yardTrees != null ? config.yardTrees.Length : 0];
        }

        public List<NightResult> Run()
        {
            var run = new RunRng(_settings.seed);
            var roller = new GraveLootRoller();
            // Day 0: there is nothing to buy with an empty purse, but let the shopper try anyway.
            Shop(null);
            for (int n = 1; n <= _settings.nights; n++)
            {
                var rng = run.ForNight(n);
                Wallet.BeginNight();
                float seconds = Stats.Get(StatId.NightLength);
                _night = default;
                int dug = PlayNight(rng, roller);
                var r = new NightResult
                {
                    Night = n, GravesDug = dug, Earned = Wallet.EarnedThisNight, NightSeconds = seconds,
                    WoodFromTrees = _night.wood, MetalFromOre = _night.metal, IngotsSmelted = _night.ingots,
                    TreesFelled = _night.trees, OreMined = _night.ore,
                    OvertimeSeconds = _night.overtime, LootLost = _night.lost, PowerLost = _night.powerLost,
                    CrossesBroken = _night.crosses, LootKept = _night.kept, PowerKept = _night.powerKept,
                    ExhaustedSeconds = _night.exhausted / Math.Max(0.01f, _settings.efficiency),
                };
                r.BoughtIds = new List<string>();
                r.Bought = Shop(r.BoughtIds);
                r.Holding = Wallet.Current;
                r.LifetimePower = Wallet.LifetimeEarned(Resource.Power);
                r.Owned = OwnedNodes();
                Results.Add(r);
            }
            return Results;
        }

        // ───────────────────────────── The night ─────────────────────────────

        enum Source { Grave, Tree, Vein }

        sealed class Target
        {
            public WorkKind kind;
            public GraveTypeDef grave;       // graves
            public float work;               // trees and veins: seconds at speed 1
            public IReadOnlyList<LootDef> drops;
            public float distance;           // metres from the portal
            public int yardTree = -1;        // index into GameConfig.yardTrees
        }

        sealed class Worker
        {
            public bool player;
            public float time, moveSpeed;
            public float graveSpeed, woodSpeed, metalSpeed; // 0 = doesn't do that job
            public float graveRate, woodRate, metalRate;    // the player's blows per second at each job (stamina)
            public int capacity, used, count;
            public float stackDistance; // furthest target in the current stack (trip length back to the portal)
            public bool carrier;        // the player and interns carry what they free; specialists leave it lying
            public bool done;           // nothing left it can finish before the timer
            // What the carrier holds: it is paid (or reaches the hearth) only when the stack is set down.
            public readonly List<(LootDef def, Source source)> held = new();
        }

        /// <summary>Loot a specialist left lying: only a zombie brings it in (to the hearth too, with Stoker).</summary>
        struct Loose
        {
            public float time;     // work seconds into the night when it was freed
            public float distance; // metres from the portal
            public LootDef def;
            public Source source;
        }

        struct Arrival
        {
            public float time;   // real seconds into the night
            public LootDef def;
            public int charges;
            public Source source;
        }

        struct NightTally { public double wood, metal, powerLost, powerKept; public int ingots, trees, ore, lost, crosses, kept; public float overtime, exhausted; }
        // The player's stamina (work-time clock) and a scratch copy for trying a target before taking it.
        readonly StaminaCore _stamina = new(), _probe = new();
        NightTally _night;
        // This night's timer and overtime limit, in work time (the sim's clock: real seconds x efficiency); minions stop
        // starting anything new at _minionStop (the timer + MinionOvertime: the overtime redesign, 2026-11-21).
        float _timer, _deadline, _minionStop;
        float _lastLanding; // work time the last hauled loot reached the portal or hearth
        readonly List<Arrival> _oreIn = new(), _fuelIn = new();
        readonly List<Loose> _loose = new();
        // Loot that lands after the timer: paid only if the player is still up there (ClockOff). pickup: when it left
        // the ground (float.MinValue for a stack already carried): if the player leaves before that, it is still lying.
        readonly List<(float time, LootDef def, Source source, bool mine, float pickup, float distance)> _late = new();
        // Specialists' loot no hauler took (HaulLoose): it still lies there at clock-off (lost, or kept with the Ledger).
        readonly List<Loose> _leftover = new();
        bool Ledger => Stats.GetInt(StatId.LootPersists) >= 1;
        int _onTime; // pieces that landed before the timer (the night's pace for ClockOff)

        bool SmelterOn => Stats.GetInt(StatId.SmelterBuilt) >= 1 && _config.smelterIngot != null;

        int PlayNight(RunRng rng, GraveLootRoller roller)
        {
            float night = Stats.Get(StatId.NightLength) * _settings.efficiency;
            _timer = night;
            _deadline = night + Math.Max(0f, _settings.overtimeCapSeconds) * _settings.efficiency;
            _minionStop = Math.Min(_deadline, night + Math.Max(0f, Stats.Get(StatId.MinionOvertime)) * _settings.efficiency);
            _lastLanding = 0f;
            _oreIn.Clear();
            _fuelIn.Clear();
            _loose.Clear();
            _late.Clear();
            _leftover.Clear();
            _onTime = 0;
            // Nightfall refills the player's stamina (older content without the stamina bases: the core's defaults).
            if (Stats.Get(StatId.StaminaMax) > 0f)
                _stamina.SetLimits(Stats.Get(StatId.StaminaMax), Stats.Get(StatId.StaminaCost), Stats.Get(StatId.StaminaRegen));
            _stamina.Refill();
            // What the Ledger kept last night lies where it was, loose from the start of tonight.
            _loose.AddRange(_carried);
            _carried.Clear();

            // The night's graves, typed like GraveyardGenerator does: the yard's (nearest the portal first, at most
            // startYardPlotCap), then every open district's open plots (further out).
            int plots = Math.Min(Math.Max(0, Stats.GetInt(StatId.PlotCount)), _config.startYardPlotCap);
            int tier = Stats.GetInt(StatId.GraveTier);
            var eligible = new List<GraveTypeDef>();
            foreach (var t in _config.graveTypes)
                if (t != null && t.tier <= tier && t.spawnWeight > 0f) eligible.Add(t);
            var graveTypes = new List<GraveTypeDef>();
            var graveDistances = new List<float>();
            if (eligible.Count > 0)
                for (int g = 0; g < plots; g++)
                {
                    graveTypes.Add(WeightedPicker.Pick(eligible, t => t.spawnWeight, rng.Map));
                    graveDistances.Add(_settings.firstGraveDistance + g * _settings.distancePerPlot);
                }

            var wood = new List<Target>();
            var metal = new List<Target>();
            if (_config.yardTrees != null)
                for (int i = 0; i < _config.yardTrees.Length; i++)
                {
                    var y = _config.yardTrees[i];
                    if (_yardTreeFelled[i] || y.work <= 0f || y.drops == null || y.drops.Length == 0) continue;
                    wood.Add(new Target { kind = WorkKind.Wood, work = y.work, drops = y.drops, distance = y.portalDistance, yardTree = i });
                }

            // Districts' nodes draw from their own stream, so they never move the graves' rolls.
            var nodeRng = rng.Stream("sim-nodes");
            var districts = new DistrictProgress(Upgrades, _config.upgrades);
            var seen = new HashSet<DistrictDef>();
            var types = new List<GraveTypeEntry>();
            foreach (var node in _config.upgrades)
            {
                var d = node != null ? node.district : null;
                if (d == null || !seen.Add(d) || !districts.IsUnlocked(d)) continue;
                DistrictProgress.Eligible(d, tier + districts.TierBonus(d), types);
                if (types.Count > 0)
                    for (int g = 0, open = districts.OpenPlots(d); g < open; g++)
                    {
                        graveTypes.Add(WeightedPicker.Pick(types, e => e.weight, rng.Map).type);
                        // A district's plots sit round its middle (DistrictPlots: nearest the centre first).
                        graveDistances.Add(d.portalDistance + g * _settings.distancePerPlot);
                    }
                if (d.nodes == null || d.nodes.Length == 0) continue;
                for (int k = 0; k < d.nodeCount; k++)
                {
                    var def = WeightedPicker.Pick(d.nodes, e => e.node != null ? e.weight : 0f, nodeRng).node;
                    if (def == null || def.drops == null || def.drops.Length == 0) break;
                    var t = new Target { kind = def.workKind, work = def.work, drops = def.drops, distance = d.portalDistance };
                    if (def.workKind == WorkKind.Metal) metal.Add(t);
                    else if (def.workKind == WorkKind.Wood) wood.Add(t);
                }
            }
            // Nearest first (stable, so equal distances keep their order).
            StableSortByDistance(wood);
            StableSortByDistance(metal);

            var graves = new List<Target>(graveTypes.Count);
            for (int g = 0; g < graveTypes.Count; g++)
                graves.Add(new Target { kind = WorkKind.Grave, grave = graveTypes[g], distance = graveDistances[g] });
            StableSortByDistance(graves);

            var workers = Workers();
            var loot = new List<LootDef>();
            int dug = 0;
            while (true)
            {
                // The worker who is free first takes their next target.
                Worker w = null;
                foreach (var x in workers) if (!x.done && (w == null || x.time < w.time)) w = x;
                if (w == null) break;

                var list = Choose(w, graves, wood, metal, night, out int index, out float finish);
                if (list == null) { w.done = true; continue; }
                var target = list[index];
                list.RemoveAt(index);
                // The player does it for real on their own stamina (the same blows Choose tried on a copy).
                if (w.player)
                {
                    float speed = list == graves ? w.graveSpeed : list == wood ? w.woodSpeed : w.metalSpeed;
                    float rate = list == graves ? w.graveRate : list == wood ? w.woodRate : w.metalRate;
                    finish = Finish(w, WorkOf(target), speed, rate, _stamina, true);
                }
                w.time = finish;

                loot.Clear();
                var source = Source.Grave;
                if (target.kind == WorkKind.Grave)
                {
                    dug++;
                    roller.Roll(target.grave, rng.Loot, loot);
                    // The player (not the skeletons) also punches the grave's wooden cross apart, if it has one.
                    var type = target.grave;
                    if (w.player && type.markerLoot != null && type.markerWork > 0f)
                    {
                        float hands = Stats.Get(StatId.HandSpeed);
                        float punchSpeed = Math.Max(hands, w.woodSpeed);
                        float punchRate = w.woodSpeed > hands ? w.woodRate : HandRate;
                        _probe.CopyFrom(_stamina);
                        float punch = Exert(_probe, 0f, type.markerWork / Math.Max(0.01f, punchSpeed), punchRate, false);
                        if (w.time + punch <= night)
                        {
                            w.time += Exert(_stamina, 0f, type.markerWork / Math.Max(0.01f, punchSpeed), punchRate, true);
                            loot.Add(type.markerLoot);
                            _night.crosses++;
                        }
                    }
                }
                else
                {
                    loot.AddRange(target.drops);
                    if (target.kind == WorkKind.Wood) { source = Source.Tree; _night.trees++; }
                    else source = Source.Vein;
                    if (target.yardTree >= 0) _yardTreeFelled[target.yardTree] = true;
                }

                foreach (var def in loot)
                {
                    if (def == null) continue;
                    var item = new LootItem(def);
                    if (!CarryRules.CanFit(w.used, w.count, w.capacity, item.Slots)) Deposit(w);
                    w.used += item.Slots;
                    w.count++;
                    w.stackDistance = Math.Max(w.stackDistance, target.distance);
                    Receive(def, w, target.distance, source);
                    if (CarryRules.IsFull(w.used, w.count, w.capacity)) Deposit(w);
                }
            }

            // The player and interns walk what they still hold to the portal (in overtime if it lands after the timer).
            foreach (var w in workers)
                if (w.carrier && w.count > 0) Deposit(w);
            HaulLoose(workers[0]);
            float leave = ClockOff();
            if (SmelterOn) Smelt();
            float overtime = Math.Min(Math.Max(0f, leave - _timer), _deadline - _timer);
            _night.overtime = overtime / Math.Max(0.01f, _settings.efficiency);
            return dug;
        }

        List<Worker> Workers()
        {
            float hands = Stats.Get(StatId.HandSpeed);
            // Blows per second (stamina): the tool in hand's base stroke rate x its swing stat; bare hands x1.
            bool axe = Stats.GetInt(StatId.AxeTier) > 0 && Stats.Get(StatId.AxeSpeed) * Swing(StatId.AxeSwing) > hands;
            bool pick = Stats.GetInt(StatId.PickTier) > 0 && Stats.Get(StatId.PickSpeed) * Swing(StatId.PickSwing) > hands;
            var workers = new List<Worker>
            {
                new()
                {
                    player = true,
                    graveSpeed = Stats.Get(StatId.DigSpeed) * Swing(StatId.SwingSpeed),
                    woodSpeed = Stats.GetInt(StatId.AxeTier) > 0 ? Math.Max(hands, Stats.Get(StatId.AxeSpeed) * Swing(StatId.AxeSwing)) : 0f,
                    metalSpeed = Stats.GetInt(StatId.PickTier) > 0 ? Math.Max(hands, Stats.Get(StatId.PickSpeed) * Swing(StatId.PickSwing)) : 0f,
                    graveRate = Stats.GetInt(StatId.ToolTier) > 0 ? PlayerVerbs.BaseStrokeRate(Equip.Digger) * Swing(StatId.SwingSpeed) : HandRate,
                    woodRate = axe ? PlayerVerbs.BaseStrokeRate(Equip.Axe) * Swing(StatId.AxeSwing) : HandRate,
                    metalRate = pick ? PlayerVerbs.BaseStrokeRate(Equip.Pick) * Swing(StatId.PickSwing) : HandRate,
                    moveSpeed = Stats.Get(StatId.MoveSpeed), capacity = Math.Max(1, Stats.GetInt(StatId.CarryCapacity)),
                    carrier = true,
                },
            };
            for (int i = 0, n = Stats.GetInt(StatId.MinionInterns); i < n; i++)
            {
                float s = Stats.Get(StatId.InternWorkSpeed);
                workers.Add(new Worker
                {
                    time = _settings.minionWakeSeconds, graveSpeed = s, woodSpeed = s, metalSpeed = s,
                    moveSpeed = Stats.Get(StatId.InternMoveSpeed),
                    capacity = Math.Max(1, Stats.GetInt(StatId.InternCarryCapacity)), carrier = true,
                });
            }
            void Specialists(StatId count, StatId move, float graveSpeed, float woodSpeed, float metalSpeed)
            {
                for (int i = 0, n = Stats.GetInt(count); i < n; i++)
                    workers.Add(new Worker
                    {
                        time = _settings.minionWakeSeconds, graveSpeed = graveSpeed, woodSpeed = woodSpeed, metalSpeed = metalSpeed,
                        moveSpeed = Stats.Get(move), capacity = 1,
                    });
            }
            Specialists(StatId.MinionDiggers, StatId.MinionMoveSpeed, Stats.Get(StatId.MinionDigSpeed), 0f, 0f);
            Specialists(StatId.MinionLoggers, StatId.LoggerMoveSpeed, 0f, Stats.Get(StatId.LoggerChopSpeed), 0f);
            Specialists(StatId.MinionMiners, StatId.MinerMoveSpeed, 0f, 0f, Stats.Get(StatId.MinerSwingSpeed));
            return workers;
        }

        /// <summary>
        /// Graves first (nearest first, the first one the worker can finish in time); else the nearer of the next
        /// tree and the next vein it can finish. Returns the list the target is in, or null when nothing fits.
        /// </summary>
        List<Target> Choose(Worker w, List<Target> graves, List<Target> wood, List<Target> metal, float night,
            out int index, out float finish)
        {
            index = FirstFit(w, graves, w.graveSpeed, w.graveRate, night, out finish);
            if (index >= 0) return graves;
            int a = FirstFit(w, wood, w.woodSpeed, w.woodRate, night, out float fa);
            int b = FirstFit(w, metal, w.metalSpeed, w.metalRate, night, out float fb);
            if (a >= 0 && (b < 0 || wood[a].distance <= metal[b].distance)) { index = a; finish = fa; return wood; }
            if (b >= 0) { index = b; finish = fb; return metal; }
            index = -1;
            return null;
        }

        int FirstFit(Worker w, List<Target> list, float speed, float rate, float night, out float finish)
        {
            finish = 0f;
            if (speed <= 0f || w.moveSpeed <= 0f) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                // The player tries it on a copy of their stamina; minions have none.
                float f = Finish(w, WorkOf(list[i]), speed, rate, _probe, false);
                if (f <= night) { finish = f; return i; }
            }
            return -1;
        }

        static float WorkOf(Target t) => t.kind == WorkKind.Grave ? t.grave.digTime : t.work;

        /// <summary>Bare hands' blows per second (<see cref="PlayerVerbs.BaseStrokeRate"/>, hands x1).</summary>
        static float HandRate => PlayerVerbs.BaseStrokeRate(Equip.Hands);

        /// <summary>
        /// When a worker who is free at <c>w.time</c> finishes a target: the walk out, then the work. For the player
        /// the walk is rest and the work runs blow by blow on <paramref name="core"/> (the real stamina, or
        /// <see cref="_probe"/>, which is first copied from it); minions work at full speed.
        /// </summary>
        float Finish(Worker w, float work, float speed, float rate, StaminaCore core, bool real)
        {
            float walk = _settings.walkBetweenGraves / w.moveSpeed;
            float full = work / Math.Max(0.01f, speed);
            if (!w.player) return w.time + walk + full;
            if (!real) core.CopyFrom(_stamina);
            return w.time + walk + Exert(core, walk, full, rate, real);
        }

        /// <summary>
        /// The player's work on their stamina (spec 2026-11-21-stamina-design): rest for <paramref name="rest"/> seconds,
        /// then <paramref name="fullSeconds"/> of full-speed work as blows of 1 / <paramref name="rate"/> seconds each
        /// (the last one partial). Each blow comes 1 / (rate x StrokeFactor) after the one before (0.6 when exhausted)
        /// and costs a blow. Returns the work's elapsed time (without the rest); <paramref name="track"/> adds the
        /// exhausted part to the night's tally.
        /// </summary>
        float Exert(StaminaCore core, float rest, float fullSeconds, float rate, bool track)
        {
            if (rest > 0f) core.Tick(rest);
            if (fullSeconds <= 0f) return 0f;
            if (rate <= 0f) return fullSeconds;
            float chunk = 1f / rate, left = fullSeconds, elapsed = 0f;
            while (left > 1e-5f)
            {
                float step = Math.Min(chunk, left);
                bool exhausted = core.Exhausted;
                float dt = step / core.StrokeFactor;
                core.Tick(dt);
                core.SpendBlow();
                if (exhausted && track) _night.exhausted += dt;
                elapsed += dt;
                left -= step;
            }
            return elapsed;
        }

        static void StableSortByDistance(List<Target> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                var t = list[i];
                int j = i - 1;
                while (j >= 0 && list[j].distance > t.distance) { list[j + 1] = list[j]; j--; }
                list[j + 1] = t;
            }
        }

        /// <summary>
        /// A carrier walks its stack to the portal and back; the stack lands halfway through the trip (<see cref="Land"/>:
        /// paid, on the hearth beside the portal, or lost past the overtime cap). Specialists carry nothing, so for
        /// them this only empties the count.
        /// </summary>
        void Deposit(Worker w)
        {
            if (w.carrier)
            {
                float arrive = w.time + w.stackDistance / w.moveSpeed;
                foreach (var (def, source) in w.held) Land(def, source, arrive, true, w.player, float.MinValue, w.stackDistance);
                w.held.Clear();
                float trip = 2f * w.stackDistance / w.moveSpeed;
                w.time += trip;
                if (w.player) _stamina.Tick(trip); // the haul trip is rest
            }
            w.used = 0;
            w.count = 0;
            w.stackDistance = 0f;
        }

        /// <summary>
        /// What happens to a freed piece of loot: a carrier holds it until its stack is set down (<see cref="Deposit"/>);
        /// a specialist leaves it lying for the zombies (<see cref="HaulLoose"/>). Nothing is paid until it lands.
        /// </summary>
        void Receive(LootDef def, Worker w, float distance, Source source)
        {
            var role = SmelterIntake.Classify(def, out _);
            if (role == SmeltRole.Ore && source == Source.Vein) _night.ore++;
            if (w.carrier) w.held.Add((def, source));
            else _loose.Add(new Loose { time = w.time, distance = distance, def = def, source = source });
        }

        /// <summary>
        /// A piece reaches the portal (or the hearth beside it) at <paramref name="arrive"/> work seconds. Past the
        /// overtime cap it is lost, like loot left lying when the player walks down. Ore and fuel go on the hearth
        /// while it accepts (Running, smelter built, and the carrier sets loot down there); otherwise they are paid raw.
        /// </summary>
        void Land(LootDef def, Source source, float arrive, bool toHearth, bool mine = false, float pickup = float.MinValue, float distance = 0f)
        {
            // After the timer (or past the cap): paid only if the player is still up there; ClockOff decides.
            if (arrive > _timer) { _late.Add((arrive, def, source, mine, pickup, distance)); return; }
            _onTime++;
            if (arrive > _lastLanding) _lastLanding = arrive;
            if (toHearth && SmelterOn && arrive <= _timer && SmelterIntake.Classify(def, out _) != SmeltRole.None)
                ToHearth(def, arrive, source);
            else Pay(def, source);
        }

        /// <summary>
        /// Overtime: the player waits for their own stack, then walks down by the rule in <see cref="DefaultClockOffWindow"/>.
        /// What lands by then is paid (raw: the hearth takes nothing in overtime); the rest is lost. Returns the work time
        /// the player walks down (the timer if nothing lands after it).
        /// </summary>
        float ClockOff()
        {
            _late.Sort((a, b) => a.time.CompareTo(b.time));
            float eff = Math.Max(0.01f, _settings.efficiency);
            float window = Math.Max(0f, _settings.clockOffWindowSeconds) * eff;
            float pace = _onTime / Math.Max(0.01f, _timer); // pieces per work second while the timer ran
            float need = Math.Max(0f, _settings.clockOffPace) * pace * window;
            float leave = _timer;
            foreach (var l in _late) if (l.mine && l.time > leave && l.time <= _deadline) leave = l.time;
            int i = 0;
            for (; i < _late.Count && _late[i].time <= leave; i++) Pay(_late[i].def, _late[i].source);
            while (i < _late.Count && _late[i].time <= _deadline)
            {
                int coming = 0;
                for (int j = i; j < _late.Count && _late[j].time <= leave + window && _late[j].time <= _deadline; j++) coming++;
                if (window <= 0f ? false : (coming == 0 || coming < need)) break;
                leave = _late[i].time;
                for (; i < _late.Count && _late[i].time <= leave; i++) Pay(_late[i].def, _late[i].source);
            }
            // The rest never lands while the player is up there. With the Ledger, what still lay on the ground when they
            // walked down (nobody had picked it up yet) is kept for tomorrow; what was in a carrier's arms is lost.
            for (; i < _late.Count; i++)
            {
                var l = _late[i];
                if (l.pickup > leave) Strand(l.def, l.source, l.distance);
                else Lose(l.def);
            }
            _late.Clear();
            // Specialists' loot nobody fetched lies where it fell.
            foreach (var l in _leftover) Strand(l.def, l.source, l.distance);
            _leftover.Clear();
            if (leave > _lastLanding) _lastLanding = leave;
            return leave;
        }

        void Lose(LootDef def)
        {
            _night.lost++;
            _night.powerLost += LootValue.Evaluate(new LootItem(def), Stats).power;
        }

        /// <summary>Loot still lying at clock-off: lost, or with the Ledger kept for tomorrow night.</summary>
        void Strand(LootDef def, Source source, float distance)
        {
            if (!Ledger) { Lose(def); return; }
            _night.kept++;
            _night.powerKept += LootValue.Evaluate(new LootItem(def), Stats).power;
            _carried.Add(new Loose { time = 0f, distance = distance, def = def, source = source });
        }

        void ToHearth(LootDef def, float workTime, Source source)
        {
            var role = SmelterIntake.Classify(def, out int charges);
            // Work time is compressed by efficiency; the smelter runs on the real night clock.
            var a = new Arrival { time = workTime / Math.Max(0.01f, _settings.efficiency), def = def, charges = charges, source = source };
            (role == SmeltRole.Ore ? _oreIn : _fuelIn).Add(a);
        }

        /// <summary>
        /// Loot the specialists left lying, and what the Ledger kept from last night. Zombies bring it in (DeliveryRules:
        /// everything to the portal; with Stoker, ore and fuel to the hearth while it accepts) from when they wake until
        /// the minions' grace ends (<see cref="_minionStop"/>, the overtime redesign 2026-11-21): no zombie sets out after
        /// it, one already out finishes its trip. From the timer on the player joins in once their own stack is in
        /// (<c>player.time</c>), at MoveSpeed with their own capacity, until the overtime cap. Whoever is free first
        /// takes the pieces in the order they were freed, as much as fits, and walks out and back (twice the furthest
        /// distance). A piece no hauler can bring back before the cap stays lying (<see cref="_leftover"/>: lost at
        /// clock-off, or kept with the Ledger). What the player brings in after the timer is paid only if the clock-off
        /// rule keeps them up there (it is not "their own" stack for <see cref="ClockOff"/>).
        /// </summary>
        void HaulLoose(Worker player)
        {
            int zombies = Math.Max(0, Stats.GetInt(StatId.MinionHaulers));
            bool stoker = Stats.GetInt(StatId.SmelterStoker) >= 1;
            float zombieSpeed = Stats.Get(StatId.ZombieMoveSpeed);
            if (zombieSpeed <= 0f) zombies = 0;
            bool playerHauls = player != null && player.moveSpeed > 0f;
            int haulers = zombies + (playerHauls ? 1 : 0);
            if (haulers == 0 || _loose.Count == 0)
            {
                _leftover.AddRange(_loose);
                _loose.Clear();
                return;
            }
            _loose.Sort((a, b) => a.time.CompareTo(b.time));
            var free = new float[haulers];
            var stop = new float[haulers];
            var speed = new float[haulers];
            var capacity = new int[haulers];
            for (int i = 0; i < zombies; i++)
            {
                free[i] = _settings.minionWakeSeconds;
                stop[i] = _minionStop;
                speed[i] = zombieSpeed;
                capacity[i] = Math.Max(1, Stats.GetInt(StatId.MinionCarryCapacity));
            }
            if (playerHauls)
            {
                int p = zombies;
                free[p] = Math.Max(player.time, _timer); // while the timer runs the player works their own targets
                stop[p] = _deadline;
                speed[p] = player.moveSpeed;
                capacity[p] = Math.Max(1, player.capacity);
            }
            var load = new List<Loose>();
            var done = new bool[haulers];
            int next = 0;
            while (next < _loose.Count)
            {
                // The hauler who can set out first (a hauler past its stop is done).
                int h = -1;
                float bestStart = float.MaxValue;
                for (int i = 0; i < haulers; i++)
                {
                    if (done[i]) continue;
                    float s = Math.Max(free[i], _loose[next].time);
                    if (s >= stop[i]) { done[i] = true; continue; }
                    if (s < bestStart) { bestStart = s; h = i; }
                }
                if (h < 0) break;
                float start = bestStart;
                int used = 0, count = 0;
                float far = 0f;
                load.Clear();
                while (next < _loose.Count && _loose[next].time <= start)
                {
                    var l = _loose[next];
                    // Too far for this hauler to bring back before the cap: it goes with what it has; with nothing yet,
                    // it stops if a faster hauler could still make it (the player outwalks a zombie), else it is left lying.
                    if (start + 2f * l.distance / speed[h] > _deadline)
                    {
                        if (load.Count > 0) break;
                        bool someone = false;
                        for (int i = 0; i < haulers && !someone; i++)
                            if (i != h && !done[i] && Math.Max(free[i], l.time) + 2f * l.distance / speed[i] <= _deadline) someone = true;
                        if (someone) { done[h] = true; break; }
                        _leftover.Add(l); next++; continue;
                    }
                    int slots = new LootItem(l.def).Slots;
                    if (!CarryRules.CanFit(used, count, capacity[h], slots)) break;
                    used += slots; count++;
                    far = Math.Max(far, l.distance);
                    load.Add(l);
                    next++;
                    if (CarryRules.IsFull(used, count, capacity[h])) break;
                }
                if (load.Count == 0) continue;
                float arrive = start + 2f * far / speed[h];
                free[h] = arrive;
                bool zombie = h < zombies;
                foreach (var l in load) Land(l.def, l.source, arrive, zombie && stoker, false, start + far / speed[h], l.distance);
            }
            for (; next < _loose.Count; next++) _leftover.Add(_loose[next]); // nobody set out for it: it still lies there
            _loose.Clear();
        }

        void Pay(LootDef def, Source source)
        {
            var value = LootValue.Evaluate(new LootItem(def), Stats);
            Wallet.Add(value);
            if (source == Source.Tree) _night.wood += value.wood;
            if (SmelterIntake.Classify(def, out _) == SmeltRole.Ore) _night.metal += value.metal;
        }

        /// <summary>The night's ore and fuel through a real SmelterCore over the night timer (see the class summary).</summary>
        void Smelt()
        {
            float seconds = Stats.Get(StatId.NightLength);
            float speed = Stats.Get(StatId.SmeltSpeed);
            if (speed <= 0f) speed = 1f;
            int crucibles = Math.Max(1, Stats.GetInt(StatId.SmelterCrucibles));
            bool keep = Stats.GetInt(StatId.SmelterKeep) >= 1;
            float smeltSeconds = SmelterCore.BaseSmeltSeconds / speed;

            _oreIn.Sort((x, y) => x.time.CompareTo(y.time));
            _fuelIn.Sort((x, y) => x.time.CompareTo(y.time));

            // Keep only as much wood for fuel as the ore that can be smelted tonight needs (in arrival order).
            int canSmelt = (int)(seconds / smeltSeconds) * crucibles;
            int need = Math.Min(_oreIn.Count + _smelter.Ore, canSmelt) - _smelter.Fuel;
            var fuel = new List<Arrival>();
            foreach (var f in _fuelIn)
            {
                if (need > 0) { fuel.Add(f); need -= f.charges; }
                else Pay(f.def, f.source);
            }

            _smelter.Accepting = true;
            const float step = 0.25f;
            int oi = 0, fi = 0, oreWaiting = 0;
            var fuelWaiting = new Queue<Arrival>();
            int fuelWaitingCharges = 0;
            for (float t = 0f; t < seconds; t += step)
            {
                while (oi < _oreIn.Count && _oreIn[oi].time <= t) { oreWaiting++; oi++; }
                while (fi < fuel.Count && fuel[fi].time <= t) { fuelWaiting.Enqueue(fuel[fi]); fuelWaitingCharges += fuel[fi].charges; fi++; }

                // Fuel the ore on (or waiting for) the hearth; a load that doesn't fit waits whole.
                while (fuelWaiting.Count > 0 && _smelter.Fuel < _smelter.Ore + oreWaiting && _smelter.TryAddFuel(fuelWaiting.Peek().charges))
                    fuelWaitingCharges -= fuelWaiting.Dequeue().charges;
                // Ore goes on while there is fuel for it and (without Banked Coals) it can still finish tonight.
                while (oreWaiting > 0 && _smelter.Ore < _smelter.Fuel + fuelWaitingCharges
                       && (keep || (_smelter.Ore + _smelter.Smelting + 1) * smeltSeconds / crucibles <= seconds - t)
                       && _smelter.TryAddOre())
                    oreWaiting--;

                int done = _smelter.Tick(Math.Min(step, seconds - t), speed, crucibles);
                for (int i = 0; i < done; i++)
                {
                    var value = LootValue.Evaluate(new LootItem(_config.smelterIngot), Stats);
                    Wallet.Add(value);
                    _night.metal += value.metal;
                    _night.ingots++;
                }
            }

            // Whatever never went in is hauled to the portal in overtime: raw ore, and the wood as Wood.
            // Ore goes on in arrival order, so what is left is the last oreWaiting arrivals plus those after the timer;
            // each is paid at its own def's value.
            for (int i = oi - oreWaiting; i < _oreIn.Count; i++) Pay(_oreIn[i].def, _oreIn[i].source);
            foreach (var f in fuelWaiting) Pay(f.def, f.source);
            for (; fi < fuel.Count; fi++) Pay(fuel[fi].def, fuel[fi].source);

            _smelter.Accepting = false;
            _smelter.EndNight(keep);
        }

        // ───────────────────────────── The day ─────────────────────────────

        /// <summary>Greedy: buy the cheapest affordable upgrade (by share of what you hold) until nothing fits.</summary>
        List<string> Shop(List<string> ids)
        {
            var bought = new List<string>();
#if UNITY_EDITOR || GS_PLAYTEST
            if (_settings.shopPicker != null) return ShopAsPersona(ids, bought);
#endif
            for (int guard = 0; guard < 50; guard++)
            {
                UpgradeDef best = null;
                double bestShare = double.MaxValue;
                foreach (var def in _config.upgrades)
                {
                    if (def == null || Upgrades.Check(def) != PurchaseCheck.Ok) continue;
                    double share = Upgrades.NextCost(def) / Math.Max(1, Wallet.Get(def.costResource));
                    if (share < bestShare) { bestShare = share; best = def; }
                }
                if (best == null) break;
                int level = Upgrades.LevelOf(best) + 1;
                double cost = Upgrades.NextCost(best);
                Upgrades.TryPurchase(best);
                bought.Add($"{best.NameForLevel(level)} ({cost} {best.costResource})");
                ids?.Add(best.name);
            }
            return bought;
        }

#if UNITY_EDITOR || GS_PLAYTEST
        // Persona sim mode: the picker chooses; a refused or missing pick ends the day's shopping.
        List<string> ShopAsPersona(List<string> ids, List<string> bought)
        {
            for (int guard = 0; guard < 50; guard++)
            {
                var pick = _settings.shopPicker(this, _dryDays);
                if (pick == null || Upgrades.Check(pick) != PurchaseCheck.Ok) break;
                int level = Upgrades.LevelOf(pick) + 1;
                double cost = Upgrades.NextCost(pick);
                if (!Upgrades.TryPurchase(pick)) break;
                bought.Add($"{pick.NameForLevel(level)} ({cost} {pick.costResource})");
                ids?.Add(pick.name);
            }
            _dryDays = bought.Count > 0 ? 0 : _dryDays + 1;
            return bought;
        }
#endif

        int OwnedNodes()
        {
            int owned = 0;
            foreach (var def in _config.upgrades)
                if (def != null && Upgrades.LevelOf(def) > 0) owned++;
            return owned;
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Progression sim, seed {_settings.seed}, efficiency {_settings.efficiency:P0}");
            foreach (var r in Results)
            {
                sb.Append($"Night {r.Night,2}: dug {r.GravesDug,2}  earned {r.Earned.ToGainString(),-32}");
                sb.Append(r.Bought.Count > 0 ? $" bought {string.Join(", ", r.Bought)}" : " bought nothing");
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
