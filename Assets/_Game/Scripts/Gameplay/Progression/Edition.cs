using System.Collections.Generic;
using GraveyardShift.Data;

namespace GraveyardShift.Gameplay.Progression
{
    public enum EditionKind
    {
        Full = 0, // the Windows build: the whole tree
        Demo = 1, // the browser build: fully playable, the upgrade tree capped (owner, 2026-11-19)
    }

    /// <summary>
    /// Which release this is. The browser (WebGL) build is the demo unless GS_FULL is defined; GS_DEMO forces the demo
    /// anywhere (try it in the editor). Settable so tests and the editor's play button can pick either.
    /// </summary>
    public static class Edition
    {
        public static EditionKind Default =>
#if GS_DEMO || (UNITY_WEBGL && !GS_FULL)
            EditionKind.Demo;
#else
            EditionKind.Full;
#endif

        public static EditionKind Current { get; set; } = Default;
        public static bool IsDemo => Current == EditionKind.Demo;

#if UNITY_EDITOR
        public const string PlayAsDemoPref = "GraveyardShift.PlayAsDemo";

        // Graveyard Shift/Release/Play As Browser Demo: the editor's play button plays the demo.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PickInEditor() =>
            Current = UnityEditor.EditorPrefs.GetBool(PlayAsDemoPref, false) ? EditionKind.Demo : Default;
#endif
    }

    /// <summary>
    /// The demo's cap on the upgrade tree: a node is in the demo if it is no deeper than maxDepth steps from the seal
    /// and, if it belongs to a district, that district is one of the demo's. Capping the tree caps everything that
    /// grows with it: open districts, graves, loot on the ground and minions. Nodes past the cap still show on the
    /// tree (as "full game") so the player sees what the full version adds.
    /// </summary>
    public sealed class EditionCap
    {
        readonly int _maxDepth;
        readonly HashSet<DistrictDef> _districts;
        readonly Dictionary<UpgradeDef, int> _depth = new();

        public EditionCap(int maxDepth, IEnumerable<DistrictDef> districts)
        {
            _maxDepth = maxDepth;
            _districts = new HashSet<DistrictDef>();
            if (districts != null)
                foreach (var d in districts) if (d != null) _districts.Add(d);
        }

        /// <summary>The demo cap from the config, or null (no cap) for the full edition.</summary>
        public static EditionCap For(EditionKind kind, GameConfig config) =>
            kind == EditionKind.Demo && config != null ? new EditionCap(config.demoMaxDepth, config.demoDistricts) : null;

        public bool Allows(UpgradeDef def)
        {
            if (def == null) return false;
            if (def.district != null && !_districts.Contains(def.district)) return false;
            return Depth(def) <= _maxDepth;
        }

        /// <summary>Steps from the seal: a node with no prerequisites is 1, otherwise one more than its deepest one.</summary>
        public int Depth(UpgradeDef def) => Depth(def, new HashSet<UpgradeDef>());

        int Depth(UpgradeDef def, HashSet<UpgradeDef> visiting)
        {
            if (_depth.TryGetValue(def, out var d)) return d;
            if (!visiting.Add(def)) return 1; // a cycle in the data; treat it as shallow rather than recurse forever
            int deepest = 0;
            if (def.prerequisites != null)
                foreach (var p in def.prerequisites)
                    if (p.upgrade != null) deepest = System.Math.Max(deepest, Depth(p.upgrade, visiting));
            visiting.Remove(def);
            return _depth[def] = deepest + 1;
        }
    }
}
