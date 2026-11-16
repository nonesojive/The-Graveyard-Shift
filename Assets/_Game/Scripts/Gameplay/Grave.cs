using System;
using System.Collections.Generic;
using GraveyardShift.Core.Rng;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    public enum GraveState
    {
        Untouched = 0,
        Digging = 1,
        Empty = 2,
    }

    /// <summary>
    /// A diggable plot. Digging is faked: the mound shrinks with progress, then loot pops out.
    /// Anyone (player, minion, test) digs through <see cref="ApplyDig"/>.
    /// </summary>
    public sealed class Grave : MonoBehaviour, IWorkTarget
    {
        static readonly List<Grave> s_all = new();
        static readonly List<LootDef> s_rolled = new();
        public static IReadOnlyList<Grave> All => s_all;

        /// <summary>Raised when a grave finishes and spills its loot.</summary>
        public static event Action<Grave> Opened;

        [SerializeField] Transform mound;
        [Tooltip("Shown once the grave is dug out (e.g. an open hole). Hidden until then.")]
        [SerializeField] GameObject dugVisual;
        [Tooltip("Hidden once the grave is dug out (the mound, or a headstone the dug visual replaces).")]
        [SerializeField] GameObject[] hideWhenDug = Array.Empty<GameObject>();
        [Tooltip("A breakable marker (the wooden cross on shallow graves), set up from the type's marker data.")]
        [SerializeField] Breakable marker;

        public GraveTypeDef Type { get; private set; }
        public GraveState State { get; private set; }
        public float Progress { get; private set; }
        /// <summary>Set by a minion that is walking to / digging this grave.</summary>
        public object ClaimedBy { get; set; }
        public bool IsDiggable => State != GraveState.Empty && isActiveAndEnabled; // disabled while summoned in / banished

        // IWorkTarget: the player digs graves through the same seam as breaking things.
        public WorkKind Kind => WorkKind.Grave;
        public string Label => Type != null ? Type.displayName : "Grave";
        public bool IsWorkable => IsDiggable;
        public bool ApplyWork(float seconds, float speed) => ApplyDig(seconds, speed);

        RngStream _lootRng;
        Vector3 _moundBaseScale = Vector3.one;
        float _wobble;

        public void Init(GraveTypeDef type, RngStream lootRng, Transform moundTransform = null)
        {
            Type = type;
            _lootRng = lootRng;
            if (moundTransform != null) mound = moundTransform;
            if (mound != null) _moundBaseScale = mound.localScale;
            State = GraveState.Untouched;
            Progress = 0f;
            ClaimedBy = null;
            SetDugLook(false);
            if (marker != null && type.markerLoot != null && type.markerWork > 0f)
                marker.Configure("Wooden Cross", WorkKind.Wood, type.markerWork, type.markerLoot);
        }

        void SetDugLook(bool dug)
        {
            if (dugVisual != null) dugVisual.SetActive(dug);
            foreach (var go in hideWhenDug)
                if (go != null) go.SetActive(!dug);
        }

        /// <returns>True on the call that finishes the grave.</returns>
        public bool ApplyDig(float seconds, float digSpeed)
        {
            if (!IsDiggable || Type == null || seconds <= 0f || digSpeed <= 0f) return false;
            State = GraveState.Digging;
            Progress = Mathf.Min(1f, Progress + seconds * digSpeed / Type.digTime);
            _wobble = 1f;
            if (Progress < 1f) return false;
            Open();
            return true;
        }

        void Open()
        {
            State = GraveState.Empty;
            ClaimedBy = null;
            SetDugLook(true);

            // One set of remains, maybe some grave goods. The session's roller keeps the goods pity per grave
            // type; outside Play mode (review captures) a throwaway roller is used.
            s_rolled.Clear();
            var roller = GameSession.Current != null && GameSession.Current.LootRoller != null
                ? GameSession.Current.LootRoller : new GraveLootRoller();
            roller.Roll(Type, _lootRng, s_rolled);
            foreach (var def in s_rolled)
            {
                var item = new LootItem(def);
                float angle = _lootRng.Range(0f, Mathf.PI * 2f);
                float dist = _lootRng.Range(0.9f, 1.6f);
                var landing = transform.position + new Vector3(Mathf.Cos(angle) * dist, 0.2f, Mathf.Sin(angle) * dist);
                LootPickup.Spawn(item, transform.position + Vector3.up * 0.4f, landing);
            }

            Opened?.Invoke(this);
        }

        void Update()
        {
            if (mound == null || !mound.gameObject.activeInHierarchy) return;
            // Mound sinks with progress; a quick wobble on every dig tick sells the shovel hit.
            _wobble = Mathf.MoveTowards(_wobble, 0f, Time.deltaTime * 6f);
            float sink = Mathf.Lerp(1f, 0.1f, Progress);
            float w = Mathf.Sin(Time.time * 40f) * 0.08f * _wobble;
            mound.localScale = new Vector3(
                _moundBaseScale.x * (1f + w),
                _moundBaseScale.y * sink * (1f - w),
                _moundBaseScale.z * (1f + w));
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_all.Clear();
            Opened = null;
        }
    }
}
