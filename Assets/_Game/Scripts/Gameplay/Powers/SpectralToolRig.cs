using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// The three spectral tools' home on the player (Task 5): registers one <see cref="SpectralToolEffect"/> per tool with the
    /// <see cref="Spellbook"/>, owns the pool of <see cref="GhostTool"/>s, and clears them all when the night ends.
    /// The pool is built at <c>Start</c> (a few of each kind) and grows only when every ghost of that kind is busy, so a cast
    /// after warm-up instantiates nothing. It holds no static state (every ghost belongs to this rig and goes with the scene).
    /// Wired by <c>GreyboxSetup</c>.
    /// </summary>
    public sealed class SpectralToolRig : MonoBehaviour
    {
        static readonly Spell[] Kinds = { Spell.SpectralShovel, Spell.SpectralAxe, Spell.SpectralPick };

        [SerializeField] Spellbook spellbook;
        [SerializeField] PlayerViewModel viewModel;
        [SerializeField] StrikeEffects strikes;
        [Tooltip("Longest the pool warm-up may spend in one frame, in milliseconds (at least one ghost is built a frame while any are missing).")]
        [SerializeField, Min(0.5f)] float warmBudgetMs = 4f;

        readonly List<GhostTool> _tools = new();
        readonly List<GameObject> _owned = new();
        readonly SpectralToolEffect[] _effects = new SpectralToolEffect[3];
        SpectralToolKit _kit;
        NightClock _clock;
        bool _started;

        /// <summary>Every ghost tool built so far, busy or not.</summary>
        public IReadOnlyList<GhostTool> Tools => _tools;
        public int PoolSize => _tools.Count;
        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _tools.Count; i++) if (_tools[i].IsBusy) n++;
                return n;
            }
        }

        void Awake()
        {
            if (spellbook == null) spellbook = GetComponent<Spellbook>();
            if (viewModel == null) viewModel = GetComponentInChildren<PlayerViewModel>(true);
            if (strikes == null) strikes = GetComponent<StrikeEffects>();
            // Registered in Awake, so a test or another system may still replace one afterwards.
            for (int i = 0; i < Kinds.Length; i++)
            {
                _effects[i] = new SpectralToolEffect(this, Kinds[i]);
                if (spellbook != null) spellbook.Register(Kinds[i], _effects[i]);
            }
        }

        void Start()
        {
            _kit = new SpectralToolKit
            {
                Glow = spellbook != null ? spellbook.GlowMaterial : null,
                Hot = spellbook != null ? spellbook.HotMaterial : null,
                Rune = spellbook != null ? spellbook.RuneTexture : null,
                Dirt = CopyOf(strikes != null ? strikes.Dirt : null),
                Chips = CopyOf(strikes != null ? strikes.Chips : null),
                Sparks = CopyOf(strikes != null ? strikes.Sparks : null),
                ShovelModel = viewModel != null ? viewModel.ToolModel(Equip.Digger) : null,
                AxeModel = viewModel != null ? viewModel.ToolModel(Equip.Axe) : null,
                PickModel = viewModel != null ? viewModel.ToolModel(Equip.Pick) : null,
            };
            _started = true;

            var s = GameSession.Current;
            if (s != null && s.Clock != null)
            {
                _clock = s.Clock;
                _clock.PhaseChanged += OnPhaseChanged;
            }
        }

        void OnDestroy()
        {
            if (_clock != null) _clock.PhaseChanged -= OnPhaseChanged;
            for (int i = 0; i < _owned.Count; i++) if (_owned[i] != null) Destroy(_owned[i]);
            _owned.Clear();
            _tools.Clear();
        }

        ParticleSystem CopyOf(ParticleSystem src)
        {
            if (src == null) return null;
            var copy = Instantiate(src);
            copy.name = "Spectral_" + src.name;
            copy.gameObject.layer = 0;
            copy.transform.SetParent(null, true);
            _owned.Add(copy.gameObject);
            return copy;
        }

        /// <summary>
        /// How many ghost tools the owned kinds still lack to take a full cast (<see cref="PowerLevers.MaxTargets"/> each).
        /// Zero once the pool is warm. A kind that is not owned needs none.
        /// </summary>
        public int PoolShortfall
        {
            get
            {
                var s = GameSession.Current;
                if (s == null || s.Stats == null) return 0;
                int missing = 0;
                for (int i = 0; i < Kinds.Length; i++) missing += Mathf.Max(0, Want(s, Kinds[i]) - Have(Kinds[i]));
                return missing;
            }
        }

        /// <summary>Twice the max targets: jobs often outlast the cooldown, so a second full cast overlaps the first one's working ghosts.</summary>
        public const int PoolPerTarget = 2;

        static int Want(GameSession s, Spell spell) => PowerLevers.Owned(s.Stats, spell) ? PowerLevers.MaxTargets(s.Stats, spell) * PoolPerTarget : 0;

        int Have(Spell spell)
        {
            int n = 0;
            for (int i = 0; i < _tools.Count; i++) if (_tools[i].Spell == spell) n++;
            return n;
        }

        /// <summary>
        /// Warm-up, spread over frames (one frame would be heavy: a ghost is a model copy, two quads, three particle systems and
        /// four materials). Each frame builds ghosts, within <c>warmBudgetMs</c>, for any owned kind that has fewer than its
        /// max-target count. That covers Start, a max-targets node bought by day (the next frame) and the nightfall frames, so
        /// the pool is full before <see cref="NightController.IsNightReady"/> in play, and no cast within its cap builds anything.
        /// </summary>
        void Update()
        {
            if (!_started) return;
            var s = GameSession.Current;
            if (s == null || s.Stats == null) return;
            double end = Time.realtimeSinceStartupAsDouble + warmBudgetMs * 0.001;
            do
            {
                Spell? need = null;
                for (int i = 0; i < Kinds.Length && need == null; i++)
                    if (Have(Kinds[i]) < Want(s, Kinds[i])) need = Kinds[i];
                if (need == null) return;
                Build(need.Value);
            }
            while (Time.realtimeSinceStartupAsDouble < end);
        }

        GhostTool Build(Spell spell)
        {
            var look = spellbook != null ? spellbook.Look(spell) : null;
            if (look == null)
            {
                look = ScriptableObject.CreateInstance<SpellLook>();
                look.ApplyDefaults(spell);
            }
            var tool = GhostTool.Create(null, _kit, spell, look);
            _tools.Add(tool);
            _owned.Add(tool.gameObject);
            return tool;
        }

        /// <summary>Sends a free ghost tool of this kind to the target (the pool grows by one only when every one is busy). Returns it, or null when the target cannot be worked.</summary>
        public GhostTool Launch(Spell spell, Object target, Vector3 viewFrom)
        {
            if (!_started || !(target is IWorkTarget work)) return null;
            GhostTool tool = null;
            for (int i = 0; i < _tools.Count; i++)
            {
                var t = _tools[i];
                if (!t.IsBusy && t.Spell == spell) { tool = t; break; }
            }
            if (tool == null)
            {
                // Safety net only: the warm-up keeps a ghost per max target ready. Reached by a cast while earlier ghosts of
                // the kind are still working, or before the warm-up caught up with a purchase.
                Debug.LogWarning("SpectralToolRig: ghost tool pool for " + spell + " ran dry, building one mid-night"); // loc-ok
                tool = Build(spell);
            }
            tool.Begin(work, viewFrom);
            return tool;
        }

        /// <summary>Clock-off: every ghost tool goes back to the pool at once and every claim is released.</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _tools.Count; i++) _tools[i].Clear();
        }

        void OnPhaseChanged(NightPhase from, NightPhase to)
        {
            if (to != NightPhase.Running && to != NightPhase.Overtime) ClearAll();
        }
    }
}
