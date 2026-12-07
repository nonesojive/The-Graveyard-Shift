using System;
using System.Collections.Generic;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Something you break for resources by holding the work button on it: dead trees and the wooden crosses
    /// on shallow graves (wood), later ore (metal). It wobbles as you hit it, then shrinks away and spills its
    /// drops as loot. Bare hands work on anything; otherwise the tool must match (ToolRules).
    /// Trees are scene decor and stay broken for the run (they come back with land expansions, later);
    /// grave crosses come back every night because the graves are new every night.
    /// </summary>
    public sealed class Breakable : MonoBehaviour, IWorkTarget
    {
        [SerializeField] WorkKind kind = WorkKind.Wood;
        [SerializeField] string label = "Dead Tree";
        [Tooltip("Seconds of work at speed 1 (bare hands are 0.5).")]
        [SerializeField, Min(0f)] float work = 5f;
        [SerializeField] LootDef[] drops = Array.Empty<LootDef>();
        [Tooltip("Optional: shown when this breaks (outside this object, which goes away), hidden again by Configure. " +
                 "The plain grave's cracked headstone is its broken headstone's stump (2026-11-27). No colliders.")]
        [SerializeField] GameObject brokenVisual;

        public static event Action<Breakable> Broke;

        const float BreakTime = 0.3f;

        public WorkKind Kind => kind;
        public string Label => label;
        public float Progress { get; private set; }
        public bool Broken { get; private set; }
        public bool IsWorkable => !Broken && !Gated && work > 0f && drops != null && drops.Length > 0 && isActiveAndEnabled;
        /// <summary>
        /// Night 0 (intro/onboarding): the director gates every yard Breakable but the tutorial tree, so the one broken
        /// tree is the only difference from a skipped run; it lifts the gate when Night 0 ends. Not saved.
        /// </summary>
        public bool Gated { get; set; }
        public IReadOnlyList<LootDef> Drops => drops;
        public float Work => work;
        /// <summary>
        /// A grave's marker (the wooden grave marker or a headstone; set by <see cref="Grave.Init"/>), not a tree or a
        /// node: Skeleton Miners leave headstones until no ore is left (MinionJobs.MarkersLast).
        /// </summary>
        public bool OnGrave { get; set; }
        public GameObject BrokenVisual => brokenVisual;
        /// <summary>The minion working this, so two don't pile onto one tree.</summary>
        public object ClaimedBy { get; set; }
        /// <summary>Roughly how far its colliders reach from its pivot (for minions standing next to it).</summary>
        public float Radius { get; private set; } = 0.5f;

        Vector3 _scale;
        float _wobble, _breakT = -1f;

        void Awake() => _scale = transform.localScale;

        void OnEnable()
        {
            if (!WorkRegistry.Breakables.Contains(this)) WorkRegistry.Breakables.Add(this);
            float r = 0.3f;
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (!c.enabled) continue;
                var e = c.bounds.extents;
                var o = c.bounds.center - transform.position;
                r = Mathf.Max(r, Mathf.Min(e.x, e.z) + new Vector2(o.x, o.z).magnitude);
            }
            Radius = r;
        }

        void OnDisable()
        {
            WorkRegistry.Breakables.Remove(this);
            ClaimedBy = null;
        }

        /// <summary>Set up from data (grave crosses read theirs from the GraveTypeDef).</summary>
        public void Configure(string displayName, WorkKind workKind, float seconds, params LootDef[] lootDrops)
        {
            label = displayName;
            kind = workKind;
            work = seconds;
            drops = lootDrops ?? Array.Empty<LootDef>();
            Progress = 0f;
            Broken = false;
            ClaimedBy = null;
            if (brokenVisual != null) brokenVisual.SetActive(false);
        }

        public bool ApplyWork(float seconds, float speed)
        {
            if (!IsWorkable || seconds <= 0f || speed <= 0f) return false;
            Progress = Mathf.Min(1f, Progress + seconds * speed / work);
            _wobble = 1f;
            if (Progress < 1f) return false;
            Break();
            return true;
        }

        void Break()
        {
            Broken = true;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            var from = transform.position + Vector3.up * 0.6f;
            for (int i = 0; i < drops.Length; i++)
            {
                if (drops[i] == null) continue;
                // Spread the drops around it (a golden-angle spiral; cosmetic, so no RNG stream needed).
                float angle = i * 2.39996f + transform.position.x;
                float dist = 0.9f + 0.25f * i;
                var landing = transform.position + new Vector3(Mathf.Cos(angle) * dist, 0.2f, Mathf.Sin(angle) * dist);
                LootPickup.Spawn(new LootItem(drops[i]), from, landing);
            }
            _breakT = 0f;
            if (brokenVisual != null) brokenVisual.SetActive(true);
            Broke?.Invoke(this);
        }

        /// <summary>
        /// Continue: a yard tree the run already felled. It ends as a broken one does (colliders off, gone from the
        /// yard), with no drops, no shrink and no <see cref="Broke"/> event.
        /// </summary>
        public void RestoreBroken()
        {
            Broken = true;
            Progress = 1f;
            ClaimedBy = null;
            _breakT = -1f;
            _wobble = 0f;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Brings a broken breakable back whole: <see cref="Configure"/> with its own data (what nightfall does to a fresh
        /// node), its colliders and size back, shown again. The late-game stress test's powers window uses it (fix round 1,
        /// Task 13: on the piece 4 map the crew has felled every tree by then); the game itself respawns nodes at nightfall.
        /// </summary>
        public void Regrow()
        {
            if (!Broken) return;
            Configure(label, kind, work, drops);
            _breakT = -1f;
            _wobble = 0f;
            transform.localScale = _scale;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = true;
            gameObject.SetActive(true);
        }

        void Update()
        {
            if (_breakT >= 0f)
            {
                _breakT += Time.deltaTime / BreakTime;
                transform.localScale = _scale * Mathf.Max(0f, 1f - _breakT);
                if (_breakT >= 1f)
                {
                    _breakT = -1f;
                    gameObject.SetActive(false);
                }
                return;
            }
            if (_wobble <= 0f) return;
            // A shake on every hit sells the punch.
            _wobble = Mathf.MoveTowards(_wobble, 0f, Time.deltaTime * 5f);
            float w = Mathf.Sin(Time.time * 45f) * 0.05f * _wobble;
            transform.localScale = new Vector3(_scale.x * (1f + w), _scale.y * (1f - w), _scale.z * (1f + w));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => Broke = null;
    }
}
