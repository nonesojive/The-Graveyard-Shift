using System.Collections.Generic;
using System.Text;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Onboarding;
using GraveyardShift.Core.Orders;
using GraveyardShift.Core.Save;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Districts;
using GraveyardShift.Gameplay.Progression;
using GraveyardShift.Gameplay.Stations;
using UnityEngine;

namespace GraveyardShift.Gameplay.Save
{
    /// <summary>
    /// The live run to and from <see cref="SaveData"/>. Captured only once a night is over (Day, or the Report just
    /// after EndNight), so the save always holds the start of the next night to play. Restored in two steps:
    /// <see cref="ApplySession"/> in GameSession.Awake (seed, wallet, nodes, pity, clock, play time) and
    /// <see cref="ApplyScene"/> in NightController.Start after it enters the Day (yard trees, kept loot, smelter,
    /// districts, the newsletter's memory). A continued run then plays the same next night as one that never stopped:
    /// every night's RNG is re-derived from the run seed and the night index, and everything else a night reads is here.
    /// </summary>
    public static class RunSaver
    {
        /// <summary>The yard's fixed set dressing: its Breakables are the yard trees, which stay broken for the run.</summary>
        const string DecorPath = "Graveyard/YardCore/Decor";

        /// <summary>A save this build can continue: written by the same edition (demo and full saves never mix).</summary>
        public static bool Matches(SaveData d) => d != null && d.edition == Edition.Current.ToString();

        /// <summary>Whether the clock is at a night boundary, where a capture means "the next night to play".</summary>
        static bool AtNightBoundary(NightClock c) => c != null && (c.Phase == NightPhase.Day || c.Phase == NightPhase.Report);

        /// <summary>
        /// The run as it stands between nights. Only valid in the Day (or the Report straight after EndNight, which is
        /// the same state with the paper still to read): mid-night state is never captured.
        /// </summary>
        public static SaveData Capture(GameSession s, NightController n)
        {
            var d = new SaveData
            {
                edition = Edition.Current.ToString(),
                Seed = s.Run.Seed,
                nextNight = s.Clock.NightIndex + 1,
                playSeconds = s.PlaySeconds,
                tutorialDone = s.TutorialDone,
                playerName = s.PlayerName,
                garyGreeted = s.GaryGreeted,
                contract = s.Contract,
                rank = s.Promotions.Rank,
                marks = s.Promotions.Marks,
                walletCurrent = new double[ResourceSet.Count],
                walletLifetime = new double[ResourceSet.Count],
            };
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                d.walletCurrent[i] = s.Wallet.Get((Resource)i);
                d.walletLifetime[i] = s.Wallet.LifetimeEarned((Resource)i);
            }

            // The order for the next night to play, only while it is still ahead (the Day). In the Report the order on the
            // session is tonight's, already settled; the next Day rolls the same next order again from the seed.
            var order = s.Order;
            if (order != null && s.Clock.Phase == NightPhase.Day)
            {
                d.orderBonus = order.Bonus;
                d.orderRank = order.Rank;
                d.order = new OrderLineSave[order.Lines.Length];
                for (int i = 0; i < d.order.Length; i++)
                    d.order[i] = new OrderLineSave { material = (int)order.Lines[i].material, wanted = order.Lines[i].wanted, delivered = order.Lines[i].delivered };
            }

            foreach (var u in s.Config.upgrades)
            {
                if (u == null) continue;
                int level = s.Upgrades.LevelOf(u);
                if (level > 0) d.nodes.Add(new OwnedNode { id = u.Id, level = level });
            }

            foreach (var (type, chance) in s.LootRoller.CapturePity())
                if (type != null) d.pity.Add(new PityEntry { graveType = type.name, chance = chance });

            var decor = GameObject.Find(DecorPath);
            if (decor != null)
                foreach (var b in decor.GetComponentsInChildren<Breakable>(true))
                    if (b.Broken) d.brokenTrees.Add(TreeId(b));

            foreach (var p in LootPickup.Kept)
            {
                if (p == null || p.Item.Def == null) continue;
                var at = p.transform.position;
                d.kept.Add(new KeptItem { loot = p.Item.Def.name, x = at.x, y = at.y, z = at.z, still = p.KeptStill, coffins = p.Coffins });
            }

            // The depot's stock (piece 4, Task 10): it survives dawn.
            if (Carts.Depot.Active != null) d.depot = Carts.Depot.Active.Capture();

            // Every station, by id. Its stock and half-made jobs are saved only while its keep node is owned (without it
            // dawn has emptied the station already, so it is saved empty).
            var stations = new List<StationSave>(Station.All.Count);
            foreach (var st in Station.All)
            {
                if (st == null || st.Def == null || string.IsNullOrEmpty(st.Def.id)) continue;
                var save = new StationSave { id = st.Def.id };
                if (st.Keeps(s)) (save.units, save.progress) = st.CaptureCore();
                stations.Add(save);
            }
            d.stations = stations.ToArray();

            d.promptsUsed = new List<string>(s.PromptsUsed);
            if (n != null)
            {
                d.lastTip = n.LastTip;
                d.hiredTypes = n.HiredTypes; // the minion types the paper has welcomed, keyed on 1 << (int)MinionRole
                d.benchAnnounced = n.BenchAnnounced;
            }
            else d.lastTip = -1;
            // Night 0 is not over: a save written now (the New-at-once one) must read as a Skip run, so quitting
            // mid-Night 0 and pressing Continue lands on the same Night 1 a Skip would.
            if (s.Onboarding && !s.TutorialDone) MakeSkipSave(d, s.Config.Apprenticeship);
            return d;
        }

        /// <summary>
        /// Rewrites a capture as the run that skipped the tutorial: done, nothing earned, night 1 next, and nothing
        /// bought but Your Apprenticeship (<paramref name="apprenticeship"/>; a Skip run owns it from the start, owner
        /// 2026-11-22), so a quit any time before the onboarding's end continues as a Skip run. The player name, Gary's
        /// greeting, seed and edition stay as captured.
        /// </summary>
        public static void MakeSkipSave(SaveData d, UpgradeDef apprenticeship = null)
        {
            d.tutorialDone = true;
            d.nextNight = 1;
            d.contract = 0;
            d.benchAnnounced = false;
            d.hiredTypes = 0;
            d.promptsUsed.Clear();
            d.rank = 0;
            d.marks = 0;
            d.order = new OrderLineSave[0];
            d.orderBonus = 0;
            d.orderRank = 0;
            d.walletCurrent = new double[ResourceSet.Count];
            d.walletLifetime = new double[ResourceSet.Count];
            d.nodes.Clear();
            if (apprenticeship != null) d.nodes.Add(new OwnedNode { id = apprenticeship.Id, level = 1 });
        }

        /// <summary>
        /// Capture and write the slot. A no-op mid-night (Generate, Running, Overtime: quitting then writes nothing),
        /// except during an unfinished Night 0, whose capture is always a Skip save (<see cref="MakeSkipSave"/>: the
        /// director saves the typed name that way), and for a run opened without the title. A write failure is logged
        /// by SaveStore and never blocks play.
        /// </summary>
        public static void Save()
        {
            var s = GameSession.Current;
            if (s == null || !s.SavesEnabled || s.Clock == null) return;
            if (!AtNightBoundary(s.Clock) && !(s.Onboarding && !s.TutorialDone)) return;
            var n = Object.FindFirstObjectByType<NightController>();
            SaveStore.Write(Capture(s, n));
            Audio.GameAudio.Play(Core.Audio.SoundId.GameSaved, default, 0.6f);
        }

        /// <summary>
        /// GameSession.Awake (the clock still Idle): the seed is already set from the save; here the wallet, owned nodes
        /// (levels set directly: no money spent, no Purchased event, so no district sync and no save), the goods pity,
        /// the night index and play time.
        /// </summary>
        public static void ApplySession(GameSession s, SaveData d)
        {
            if (s == null || d == null) return;
            ResourceSet current = default, lifetime = default;
            for (int i = 0; i < ResourceSet.Count; i++)
            {
                if (d.walletCurrent != null && i < d.walletCurrent.Length) current[(Resource)i] = d.walletCurrent[i];
                if (d.walletLifetime != null && i < d.walletLifetime.Length) lifetime[(Resource)i] = d.walletLifetime[i];
            }
            s.Wallet.Restore(current, lifetime);

            if (d.nodes != null && d.nodes.Count > 0)
            {
                var levels = new Dictionary<string, int>(d.nodes.Count);
                foreach (var o in d.nodes) if (o != null && !string.IsNullOrEmpty(o.id)) levels[o.id] = o.level;
                // In the config's upgrade order, so the stat sheet's modifiers are added in the order a fresh session would.
                foreach (var u in s.Config.upgrades)
                    if (u != null && levels.TryGetValue(u.Id, out int level) && level > 0) s.Upgrades.SetLevel(u, level);
            }

            if (d.pity != null && d.pity.Count > 0)
            {
                var types = GraveTypesByName(s.Config);
                foreach (var e in d.pity)
                {
                    if (e == null || string.IsNullOrEmpty(e.graveType)) continue;
                    if (types.TryGetValue(e.graveType, out var t)) s.LootRoller.RestorePity(t, e.chance);
                    else Debug.LogWarning($"[RunSaver] no grave type '{e.graveType}' for its saved pity");
                }
            }

            // The rank last: the levels above are set directly, so a seal restored there promoted nothing.
            s.Promotions.Restore(d.rank, d.marks);

            s.Clock.RestoreNightIndex(d.nextNight - 1);
            s.PlaySeconds = d.playSeconds;
            s.TutorialDone = d.tutorialDone;
            s.PlayerName = PlayerName.Sanitize(d.playerName);
            s.GaryGreeted = d.garyGreeted;
            s.RestoreContract(d.contract);
            // The first-use prompts already used (an older save has none: an empty list).
            s.PromptsUsed.Clear();
            if (d.promptsUsed != null)
                foreach (var key in d.promptsUsed) s.MarkPromptUsed(key);
        }

        /// <summary>
        /// NightController.Start, in the Day, before the player can move: felled yard trees, the Ledger's kept loot
        /// (exactly where it lay; nightfall resettles it as for a run that never stopped), the stations' stock, open
        /// districts and the newsletter's memory.
        /// </summary>
        public static void ApplyScene(SaveData d)
        {
            var s = GameSession.Current;
            if (s == null || d == null) return;

            // The saved order replaces the one the Day just rolled (the same one, unless the rules changed). A save with
            // none (written in the Report, or before Night 2) keeps what the Day rolled.
            if (d.order != null && d.order.Length > 0)
            {
                var lines = new OrderLine[d.order.Length];
                for (int i = 0; i < lines.Length; i++)
                    lines[i] = new OrderLine((MaterialKind)d.order[i].material, d.order[i].wanted);
                var order = new ShiftOrder(d.orderRank, d.orderBonus, lines);
                // ShiftOrder has no way to set a line's delivered amount: hand the saved amount in again.
                for (int i = 0; i < lines.Length; i++)
                    if (d.order[i].delivered > 0) order.Deliver(lines[i].material, d.order[i].delivered);
                s.Order = order;
            }

            if (d.brokenTrees != null && d.brokenTrees.Count > 0)
            {
                var broken = new HashSet<string>(d.brokenTrees);
                var decor = GameObject.Find(DecorPath);
                if (decor != null)
                    foreach (var b in decor.GetComponentsInChildren<Breakable>(true))
                        if (!b.Broken && broken.Contains(TreeId(b))) b.RestoreBroken();
            }

            if (d.kept != null && d.kept.Count > 0)
            {
                var loot = LootByName();
                foreach (var k in d.kept)
                {
                    if (k == null || string.IsNullOrEmpty(k.loot)) continue;
                    if (loot.TryGetValue(k.loot, out var def)) LootPickup.SpawnKept(new LootItem(def), new Vector3(k.x, k.y, k.z), k.still, k.CoffinCount);
                    else Debug.LogWarning($"[RunSaver] no loot '{k.loot}' for a kept piece");
                }
            }

            // The depot's stock (a save without the field: an empty depot).
            if (Carts.Depot.Active != null)
            {
                var byName = LootByName();
                Carts.Depot.Active.Restore(d.depot, n => byName.TryGetValue(n, out var def) ? def : null);
            }

            // Every station gets its saved stock and jobs back by id; a station the save has no entry for (an older
            // save) loads empty, and an id no station answers to is ignored.
            RestoreStations(d.stations, Station.Find);

            // Owned unlock nodes open their districts (restoring the levels fired no Purchased, so no sync ran yet).
            Object.FindFirstObjectByType<DistrictMap>()?.SyncWith(s.Districts);

            var n = Object.FindFirstObjectByType<NightController>();
            if (n != null) n.RestoreMemory(d.lastTip, d.hiredTypes, d.benchAnnounced);
        }

        /// <summary>Puts each saved station entry back on the station <paramref name="find"/> returns for its id; an entry with no id or no such station is skipped.</summary>
        public static void RestoreStations(StationSave[] saves, System.Func<string, Station> find)
        {
            if (saves == null) return;
            foreach (var save in saves)
            {
                if (save == null || string.IsNullOrEmpty(save.id)) continue;
                find(save.id)?.RestoreCore(save.units, save.progress);
            }
        }

        /// <summary>
        /// A yard tree's id: its path under the Decor root with each step's sibling index (the trees share one name,
        /// "Tree"). Stable because the scene is generated; a rebuilt scene that moves the dressing invalidates it.
        /// </summary>
        public static string TreeId(Breakable b)
        {
            if (b == null) return null;
            var decor = GameObject.Find(DecorPath);
            var root = decor != null ? decor.transform : null;
            var sb = new StringBuilder();
            for (var t = b.transform; t != null && t != root; t = t.parent)
            {
                sb.Insert(0, t.name + "#" + t.GetSiblingIndex() + (sb.Length > 0 ? "/" : ""));
            }
            return "Decor/" + sb;
        }

        static Dictionary<string, GraveTypeDef> GraveTypesByName(GameConfig config)
        {
            var map = new Dictionary<string, GraveTypeDef>();
            // District grave types may not be in the config's list: every loaded one (the scene references them all).
            foreach (var t in Resources.FindObjectsOfTypeAll<GraveTypeDef>()) if (t != null) map[t.name] = t;
            if (config != null && config.graveTypes != null)
                foreach (var t in config.graveTypes) if (t != null) map[t.name] = t;
            return map;
        }

        /// <summary>Every loaded LootDef by asset name (the scene and its config reference every one the game uses).</summary>
        static Dictionary<string, LootDef> LootByName()
        {
            var map = new Dictionary<string, LootDef>();
            foreach (var l in Resources.FindObjectsOfTypeAll<LootDef>()) if (l != null) map[l.name] = l;
            return map;
        }
    }
}
