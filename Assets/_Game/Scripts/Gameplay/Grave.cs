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
    /// A diggable plot: a real pit under the ground (its Opening cuts the ground away, see GroundCutout), filled
    /// with dirt and topped by a mound. Digging sinks the mound and lowers the dirt in the pit. The loot is rolled
    /// on the first dig and laid on the pit floor, so the dirt going down uncovers it; once the grave is dug out
    /// it can be picked up where it lies (owner, 2026-11-17).
    /// Anyone (player, minion, test) digs through <see cref="ApplyDig"/>.
    /// </summary>
    public sealed class Grave : MonoBehaviour, IWorkTarget
    {
        static readonly List<Grave> s_all = new();
        static readonly List<LootDef> s_rolled = new();
        static readonly List<LootShape> s_shapes = new();
        static readonly List<LootPlacement> s_placed = new();
        public static IReadOnlyList<Grave> All => s_all;

        /// <summary>Raised when a grave finishes and spills its loot.</summary>
        public static event Action<Grave> Opened;

        [SerializeField] Transform mound;
        [Tooltip("Shown once the grave is dug out (e.g. an open hole). Hidden until then.")]
        [SerializeField] GameObject dugVisual;
        [Tooltip("Hidden once the grave is dug out (the mound, or a headstone the dug visual replaces).")]
        [SerializeField] GameObject[] hideWhenDug = Array.Empty<GameObject>();
        [Tooltip("A breakable marker (the wooden grave marker on shallow graves), set up from the type's marker data.")]
        [SerializeField] Breakable marker;
        [Tooltip("Structures only: where the loot is thrown when the door breaks (the doorstep).")]
        [SerializeField] Transform threshold;
        [Tooltip("Structures only: the green burst and the rubble that fly when the door breaks.")]
        [SerializeField] ParticleSystem breakGlow;
        [SerializeField] ParticleSystem breakRubble;

        /// <summary>The HUD's name for the shallow grave's breakable marker (owner, 2026-11-27: "wooden grave marker", not "cross").</summary>
        public const string MarkerLabel = "Wooden Grave Marker";
        /// <summary>The HUD's name for a plain or family plot's breakable stone headstone (2026-11-27).</summary>
        public const string HeadstoneLabel = "Headstone";
        /// <summary>The breakable marker on this grave (the wooden grave marker or the headstone), or null.</summary>
        public Breakable Marker => marker;
        [Tooltip("Centre of the grave's floor, where the loot lies (its scale is the plot's). The root if unset.")]
        [SerializeField] Transform lootAnchor;
        [Tooltip("The dirt still in the pit: its top drops from ground level to the pit floor as the grave is dug.")]
        [SerializeField] Transform dirtFill;
        [Tooltip("How far the pit floor is below the ground (the fill's lowest point).")]
        [SerializeField] float pitDepth = 0.6f;
        [Tooltip("Inside of the pit: width (x) and length (y), sized by the builder so the type's loot fits (GraveLayout).")]
        [SerializeField] Vector2 pitSize = new(0.62f, 1.54f);

        readonly List<LootPickup> _buried = new();
        const float RevealedAt = 0.85f; // progress at which the dirt is down to the floor
        float _fillTop; // the fill's local Y with no digging done

        /// <summary>How much dirt is left in the pit: 1 = level with the ground, 0 = down to the floor.</summary>
        public Vector2 PitSize => pitSize;
        public float PitDepth => pitDepth;

        public float DirtLevel => 1f - Mathf.Clamp01(Progress / RevealedAt);

        public GraveTypeDef Type { get; private set; }
        public GraveState State { get; private set; }
        public float Progress { get; private set; }
        /// <summary>Set by a minion that is walking to / digging this grave.</summary>
        public object ClaimedBy { get; set; }
        public bool IsDiggable => State != GraveState.Empty && isActiveAndEnabled; // disabled while summoned in / banished

        // IWorkTarget: the player digs graves through the same seam as breaking things.
        // A structure (crypt, mausoleum) is Metal work: the pick or bare hands break its door, a shovel does nothing.
        public bool IsStructure => Type != null && Type.structure;
        public WorkKind Kind => IsStructure ? WorkKind.Metal : WorkKind.Grave;
        public string Label => Type != null ? Type.displayName : "Grave";
        public bool IsWorkable => IsDiggable;
        public bool ApplyWork(float seconds, float speed) => ApplyDig(seconds, speed);

        /// <summary>Seconds of work at speed 1 to finish this grave: the dig, or a structure's door.</summary>
        float WorkNeeded => IsStructure ? Mathf.Max(0.1f, Type.breakWork) : Type.digTime;

        RngStream _lootRng;
        IReadOnlyList<LootDef> _fixedLoot; // Night 0's grave: laid as is, nothing rolled
        Vector3 _moundBaseScale = Vector3.one, _moundBasePos;
        bool _restCaptured; // the mound's and the fill's undug pose, read once
        Renderer[] _moundRenderers; // switched off once the mound is flat (never drawn at zero height)
        bool _moundShown = true;
        float _wobble;
        const float MoundGoneAt = 0.4f; // progress at which the heap above the grave is flat

        public void Init(GraveTypeDef type, RngStream lootRng, Transform moundTransform = null)
        {
            Type = type;
            _lootRng = lootRng;
            _fixedLoot = null;
            if (moundTransform != null) mound = moundTransform;
            if (moundTransform != null || !_restCaptured)
            {
                if (mound != null)
                {
                    _moundBaseScale = mound.localScale; _moundBasePos = mound.localPosition;
                    _moundRenderers = mound.GetComponentsInChildren<Renderer>(true);
                    _moundShown = false; // UpdateMound below switches them on
                }
                if (dirtFill != null) _fillTop = dirtFill.localPosition.y;
                _restCaptured = true;
            }
            ReleaseBuried();
            State = GraveState.Untouched;
            Progress = 0f;
            UpdateFill();
            UpdateMound();
            ClaimedBy = null;
            SetDugLook(false);
            if (marker != null && type.markerLoot != null && type.markerWork > 0f)
            {
                // The shallow grave's wooden marker (Wood) or, since 2026-11-27, a plain or family plot's stone headstone
                // (Metal: hands or a pick; owner: "use a pick on stone gravestones, and they drop a single power").
                marker.Configure(string.IsNullOrEmpty(type.markerLabel) ? MarkerLabel : type.markerLabel,
                    type.markerKind, type.markerWork, type.markerLoot);
                marker.OnGrave = true;
            }
        }

        /// <summary>
        /// Night 0's grave (intro/onboarding): the first dig lays exactly <paramref name="loot"/> instead of rolling, so
        /// no <see cref="GraveLootRoller"/> runs and no pity moves. Call after <see cref="Init"/> (which clears it).
        /// </summary>
        public void SetFixedLoot(IReadOnlyList<LootDef> loot) => _fixedLoot = loot;

        void SetDugLook(bool dug)
        {
            if (dugVisual != null) dugVisual.SetActive(dug);
            foreach (var go in hideWhenDug)
                if (go != null) go.SetActive(!dug);
        }

        /// <returns>True on the call that finishes the grave (or, for a structure, breaks its door).</returns>
        public bool ApplyDig(float seconds, float digSpeed)
        {
            if (!IsDiggable || Type == null || seconds <= 0f || digSpeed <= 0f) return false;
            if (State == GraveState.Untouched) Bury();
            State = GraveState.Digging;
            Progress = Mathf.Min(1f, Progress + seconds * digSpeed / WorkNeeded);
            _wobble = 1f;
            UpdateFill();
            UpdateMound();
            if (Progress < 1f) return false;
            Open();
            return true;
        }

        /// <summary>
        /// The heap over the grave flattens over the first part of the dig and sinks with the dirt in the pit (it is
        /// wider than the hole, so while it stands it covers it); a shovel-hit wobble on top.
        /// </summary>
        void UpdateMound()
        {
            if (mound == null) return;
            float sink = Mathf.Clamp01(1f - Progress / MoundGoneAt);
            // Playtest 2026-11-21 ("after the first 3 digs ... just a black"): a mound squashed to zero height has no
            // inverse transform, so its normals and outline hull degenerate and it drew a near-black oval over the pit
            // as it sank with the fill. Once flat its renderers are switched off instead (its colliders, if any, stay).
            bool standing = sink > 0f;
            if (_moundShown != standing)
            {
                _moundShown = standing;
                if (_moundRenderers != null)
                    foreach (var r in _moundRenderers) if (r != null) r.enabled = standing;
            }
            if (!standing) return;
            float w = Mathf.Sin(Time.time * 40f) * 0.08f * _wobble;
            mound.localScale = new Vector3(
                _moundBaseScale.x * (1f + w),
                _moundBaseScale.y * sink * (1f - w),
                _moundBaseScale.z * (1f + w));
            float drop = dirtFill != null ? dirtFill.localPosition.y - _fillTop : 0f;
            mound.localPosition = _moundBasePos + Vector3.up * drop;
        }

        /// <summary>The dirt in the pit goes down as the grave is dug, uncovering the loot lying on the floor.</summary>
        void UpdateFill()
        {
            if (dirtFill == null) return;
            var p = dirtFill.localPosition;
            p.y = Mathf.Lerp(-pitDepth + 0.01f, _fillTop, DirtLevel);
            dirtFill.localPosition = p;
        }

        /// <summary>
        /// First dig: roll what the grave holds and lay it in the bottom, under the dirt. Rolled here rather than
        /// at generation so graves nobody digs don't move the goods pity.
        /// </summary>
        void Bury()
        {
            // One set of remains, maybe some grave goods. The session's roller keeps the goods pity per grave
            // type; outside Play mode (review captures) a throwaway roller is used.
            s_rolled.Clear();
            if (_fixedLoot != null)
            {
                foreach (var def in _fixedLoot) if (def != null) s_rolled.Add(def);
            }
            else
            {
                var roller = GameSession.Current != null && GameSession.Current.LootRoller != null
                    ? GameSession.Current.LootRoller : new GraveLootRoller();
                roller.Roll(Type, _lootRng, s_rolled);
            }
            // Remains lengthwise, goods on the floor around them, one on top if the floor is full (GraveLayout).
            var anchor = lootAnchor != null ? lootAnchor : transform;
            if (IsStructure)
            {
                // Inside the building, out of sight, a little apart (no pit to pack): thrown out when the door breaks.
                for (int i = 0; i < s_rolled.Count; i++)
                    _buried.Add(LootPickup.SpawnBuried(new LootItem(s_rolled[i]), anchor.position + LootLanding.Offset(i), anchor.rotation));
                return;
            }
            s_shapes.Clear();
            foreach (var def in s_rolled) s_shapes.Add(GraveLayout.Measure(def));
            // Night 0's fixed grave keeps its coin off the bone (the first E is "pick up the bone"); rolled graves unchanged.
            GraveLayout.Pack(pitSize, pitDepth, s_shapes, s_placed, out _, besideBody: _fixedLoot != null);
            for (int i = 0; i < s_rolled.Count; i++)
            {
                var p = s_placed[i];
                var rot = anchor.rotation * Quaternion.Euler(0f, p.Yaw, 0f);
                _buried.Add(LootPickup.SpawnBuried(new LootItem(s_rolled[i]), anchor.TransformPoint(p.Position), rot));
            }
        }

        /// <summary>
        /// Raise Dead (piece 2): the dead climbed out. The grave is left open and empty: dug look, no loot (it was the
        /// minion), no <see cref="Opened"/> event (it wasn't dug, so no dig is counted). Empty, it can't be dug or raised
        /// again that night.
        /// </summary>
        public void EmptyOut()
        {
            if (State == GraveState.Empty) return;
            foreach (var p in _buried) LootPickup.Release(p);
            _buried.Clear();
            Progress = 1f;
            State = GraveState.Empty;
            ClaimedBy = null;
            UpdateFill();
            UpdateMound();
            SetDugLook(true);
        }

        void Open()
        {
            State = GraveState.Empty;
            ClaimedBy = null;
            SetDugLook(true);
            if (IsStructure) BreakDoor();
            else foreach (var p in _buried) p.Unbury();
            _buried.Clear();
            Opened?.Invoke(this);
        }

        /// <summary>
        /// A structure's door goes: a green burst and rubble at the doorway, and everything inside is thrown out to the
        /// threshold (LootLanding keeps each landing clear of the others).
        /// </summary>
        void BreakDoor()
        {
            var at = threshold != null ? threshold.position : transform.position;
            if (breakGlow != null) { breakGlow.transform.position = at + Vector3.up; breakGlow.Emit(28); }
            if (breakRubble != null) { breakRubble.transform.position = at + Vector3.up * 0.8f; breakRubble.Emit(16); }
            for (int i = 0; i < _buried.Count; i++)
            {
                var p = _buried[i];
                p.Unbury();
                p.Launch(null, at + LootLanding.Offset(i), 1.3f, 0.6f);
            }
        }

        /// <summary>
        /// The grave is going away (owner, 2026-11-18): loose loot lying in its open pit, its own or anything tossed
        /// in, pops up out of the hole and lands on the ground where the grave was, so the closing pit doesn't swallow
        /// it. Loot still buried under the dirt of a half-dug grave goes with it, as before.
        /// </summary>
        /// <summary>True if <paramref name="world"/> (flat) is over this grave's pit, grown by <paramref name="margin"/>.</summary>
        public bool PitContains(Vector3 world, float margin)
        {
            if (IsStructure) return false; // a building has no pit: the doorstep where its loot spills is open ground
            var anchor = lootAnchor != null ? lootAnchor : transform;
            var local = Quaternion.Inverse(transform.rotation) * (world - anchor.position);
            return Mathf.Abs(local.x) <= pitSize.x * 0.5f + margin && Mathf.Abs(local.z) <= pitSize.y * 0.5f + margin;
        }

        /// <summary>
        /// True if <paramref name="world"/> (flat) is on this grave's whole footprint: the pit with its stone rim and
        /// headstone round it, and the dug-out pile's side (+X). Works while the grave is summoning in (scaled to zero):
        /// it reads the pit's place from the unscaled offsets. Used to keep the Ledger's kept loot off new graves.
        /// </summary>
        public bool FootprintContains(Vector3 world, float margin = 0f)
        {
            if (IsStructure)
            {
                // The building itself (the footprint less the apron at the door and the lanes), not the doorstep.
                var l = Quaternion.Inverse(transform.rotation) * (world - transform.position);
                float bx = pitSize.x * 0.5f - StructureLane + margin;
                return Mathf.Abs(l.x) <= bx && l.z >= -pitSize.y * 0.5f + StructureApron - margin && l.z <= pitSize.y * 0.5f + margin;
            }
            var centre = transform.position;
            if (lootAnchor != null)
                centre = lootAnchor.parent == transform
                    ? transform.position + transform.rotation * lootAnchor.localPosition
                    : lootAnchor.position;
            var local = Quaternion.Inverse(transform.rotation) * (world - centre);
            float hx = pitSize.x * 0.5f + FootprintRim + margin, hz = pitSize.y * 0.5f + FootprintEnds + margin;
            float maxX = hx + FootprintPile; // the dug pile lies on the +X side
            return local.x >= -hx && local.x <= maxX && Mathf.Abs(local.z) <= hz;
        }

        // Whole footprints (CLAUDE.md Economy, standard sizes): the rim adds up to 0.4 m a side across the pit and
        // 0.5 m at the ends (the headstone); the dug-out pile adds about 1.15 m on +X.
        const float FootprintRim = 0.45f, FootprintEnds = 0.55f, FootprintPile = 1.15f;
        public const float FootprintPileSide = FootprintPile;
        /// <summary>A structure's footprint (pitSize) is the building plus a 1.2 m apron on its door side (-Z) and a 0.2 m lane at each side.</summary>
        public const float StructureApron = 1.2f, StructureLane = 0.2f;

        /// <summary>
        /// Where a worker stands to work this grave: the doorstep (Threshold) of a structure, whose door is too far from its
        /// pivot to reach; the pivot otherwise.
        /// </summary>
        public Vector3 WorkPoint => IsStructure && threshold != null ? threshold.position : transform.position;

        /// <summary>
        /// <see cref="FootprintContains"/>'s frame, for a caller that tests many points (LootLanding's nightfall batch):
        /// the footprint's centre, the inverse rotation and the half extents before the margin (pit half + rim, + ends).
        /// The same values, in the same order, as FootprintContains computes them.
        /// </summary>
        public void FootprintFrame(out Vector3 centre, out Quaternion inverse, out float halfX, out float halfZ)
        {
            if (IsStructure)
            {
                // The building only (see FootprintContains): the footprint less the apron at the door and the lanes.
                centre = transform.position + transform.rotation * new Vector3(0f, 0f, StructureApron * 0.5f);
                inverse = Quaternion.Inverse(transform.rotation);
                halfX = pitSize.x * 0.5f - StructureLane;
                halfZ = (pitSize.y - StructureApron) * 0.5f;
                return;
            }
            centre = transform.position;
            if (lootAnchor != null)
                centre = lootAnchor.parent == transform
                    ? transform.position + transform.rotation * lootAnchor.localPosition
                    : lootAnchor.position;
            inverse = Quaternion.Inverse(transform.rotation);
            halfX = pitSize.x * 0.5f + FootprintRim;
            halfZ = pitSize.y * 0.5f + FootprintEnds;
        }

        public int PopLootOut()
        {
            var anchor = lootAnchor != null ? lootAnchor : transform;
            var inv = Quaternion.Inverse(transform.rotation);
            float groundY = transform.position.y;
            float hx = pitSize.x * 0.5f + 0.15f, hz = pitSize.y * 0.5f + 0.15f;
            int n = 0;
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                if (p == null || !p.IsCollectable) continue;
                var pos = p.transform.position;
                if (pos.y > groundY - 0.15f) continue; // on the ground, not down in the pit
                var local = inv * (pos - anchor.position);
                if (Mathf.Abs(local.x) > hx || Mathf.Abs(local.z) > hz) continue;
                // Spread out a little (hashed, no RNG stream) so a full grave doesn't land in one pile.
                float a = (n * 2.39996f) + transform.position.x * 1.7f;
                float r = 0.25f + 0.2f * (n % 3);
                var land = new Vector3(pos.x + Mathf.Cos(a) * r, groundY + 0.05f, pos.z + Mathf.Sin(a) * r);
                p.Launch(null, land, 1.3f, 0.6f);
                n++;
            }
            return n;
        }

        /// <summary>Loot still under the dirt goes with the grave (banished at overtime, cleared at night end).</summary>
        void ReleaseBuried()
        {
            foreach (var p in _buried) LootPickup.Release(p);
            _buried.Clear();
        }

        void Update()
        {
            if (mound == null || !mound.gameObject.activeInHierarchy) return;
            _wobble = Mathf.MoveTowards(_wobble, 0f, Time.deltaTime * 6f);
            UpdateMound();
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable()
        {
            s_all.Remove(this);
            // GraveSummon also disables the component while it plays: a grave being summoned has nothing buried
            // yet, and one sinking away takes its half-dug loot with it.
            // Skipped during scene teardown: pooling objects then would leak them into the next scene.
            if (State != GraveState.Empty && gameObject.scene.isLoaded) ReleaseBuried();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            s_all.Clear();
            Opened = null;
        }
    }
}
