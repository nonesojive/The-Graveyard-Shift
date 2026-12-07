using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// The gate in a district's fence (concept <c>Docs/concepts/map-rework/12-locked-district-gate.png</c>, owner 2026-12-07).
    /// Always shown (<see cref="FrameName"/>): two capped stone pillars either side of the 5 m gap, a hanging lantern on an
    /// iron arm and a green banner on each, a block arch over them with a glowing eye on the keystone. Two iron leaves (bars
    /// with spear tips under the arch) hinge at the pillars' inner faces. While locked: glowing green chains cross the leaves
    /// in an X anchored to the pillars, a round seal (stone ring, a turning green swirl, four studs) hangs at the crossing,
    /// a rune circle glows on the ground in front with a glow line down to it, and a collider fills the gap. Opening hides
    /// the chains, seal and rune, removes the collider and swings the leaves 100 degrees INTO the district (local -Z).
    /// The root sits on the ground at the middle of the gap; local +X runs along the fence and local +Z points OUT of the
    /// district (the layout's <c>gateYaw</c>); the locked dressing stands on the +Z face.
    /// Parts are code-built from primitives and combined into one mesh per material and part, shared by every gate (the
    /// geometry is the same in local space); a gate built in edit mode keeps its children and reuses them when it wakes.
    /// </summary>
    public sealed class DistrictGate : MonoBehaviour
    {
        /// <summary>The gap the fence leaves (the same 5 m as <c>OutlineFences.GateWidth</c>).</summary>
        public const float Width = 5f;
        /// <summary>Each pillar's square shaft. The pillars stand over the gap's ends and cover the fence blocker's 0.3 m overhang.</summary>
        public const float PillarWidth = 0.95f;
        /// <summary>The clear walkway between the pillars' inner faces (the leaves hinge there).</summary>
        public const float ClearWidth = 4.4f;
        public const float OpenAngle = 100f;
        public const float SwingSeconds = 0.8f;
        public const string FrameName = "Frame", ChainsName = "Chains", SealName = "Seal", RuneName = "Rune";
        public const string LeafLeftName = "LeafLeft", LeafRightName = "LeafRight", BlockerName = "Blocker";
        const float ColliderThickness = 0.8f, ColliderHeight = 4.5f, SwirlDegreesPerSecond = 55f;
        const float PillarX = ClearWidth * 0.5f + PillarWidth * 0.5f, PillarTop = 3.35f;
        const float ArchCentreY = 2.25f, ArchInner = ClearWidth * 0.5f, ArchRise = 1.35f, ArchDepth = 0.5f, ArchBlock = 0.74f;
        // FaceZ: the chains and seal sit just in front of the pillars' faces (0.475), so the chains run onto them (critics, round 3).
        const float SealY = 1.8f, FaceZ = 0.56f, SealRadius = 1.15f, ChainEndX = PillarX - PillarWidth * 0.5f + 0.14f; // on the face's inner edge, clear of the lantern
        const float LanternScale = 1.3f, ArmY = 3.05f, BannerWidth = 0.5f, BannerLength = 1.05f;

        /// <summary>The look: materials and prefabs the scene build wires (null parts fall back to tinted greybox).</summary>
        [Serializable]
        public sealed class Look
        {
            public Material stone, trim, iron, glow, swirl, rune, eye, banner, halo, wash;
            public GameObject lanternPrefab, bannerPrefab;
        }

        [SerializeField] Look look = new();
        [Tooltip("Optional green burst played when the gate opens with animation (NecroVfx.GateBurst, wired by the scene build).")]
        [SerializeField] ParticleSystem openBurst;
        [SerializeField] Color chainColor = new(0.55f, 1f, 0.35f);

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly string[] OwnNames = { FrameName, LeafLeftName, LeafRightName, ChainsName, SealName, RuneName, BlockerName };
        static readonly Dictionary<string, Mesh> s_meshes = new();
        static Mesh s_cube, s_cylinder, s_quad;

        Transform _frame, _leafL, _leafR, _chains, _seal, _rune, _swirl, _eye;
        // The keystone eye blinks every few seconds (owner's survey, 2026-12-07): squashed shut and open again.
        const float BlinkClose = 0.07f, BlinkOpen = 0.11f, BlinkMin = 2.5f, BlinkMax = 7f, RuneSize = 2.8f;
        float _nextBlink = -1f, _blinkT = -1f;
        BoxCollider _blocker;
        bool _built;
        [SerializeField, HideInInspector] bool _open;
        float _angle, _target, _runeFade;
        const float RuneFadeSeconds = 0.9f;

        /// <summary>True when the leaves stand open (the chains, seal and rune are gone, nothing blocks the gap).</summary>
        public bool IsOpen => _open;

        /// <summary>The leaves' current swing in degrees (0 closed, <see cref="OpenAngle"/> open).</summary>
        public float Angle => _angle;

        void Awake()
        {
            Build();
            _target = _angle = _open ? OpenAngle : 0f;
            ApplyAngle();
            SetDressing(!_open);
            _blocker.enabled = !_open;
            enabled = Application.isPlaying; // the swirl turns and the eye blinks
        }

        // Keeps the ground rune on level ground once the scene's colliders are up (a raised gate stands over a ramp).
        void Start() => FitRuneToGround();

        /// <summary>
        /// The rune circle lies flat, centred under the gate (owner's survey, 2026-12-07). Where the ground outside falls
        /// away (the ramp below a raised district) its outer rim would hang in the air, so the circle slides inward, into
        /// the district, until its rim is over ground level with the gate (at most 1.4 m). Rays ignore triggers; nothing
        /// hit (no ground built) leaves it as built.
        /// </summary>
        public void FitRuneToGround()
        {
            if (_rune == null) return;
            var circle = _rune.Find("Circle");
            if (circle == null || !GroundAt(0f, out float y0) || Mathf.Abs(y0) > 0.06f) return;
            float rim = RuneSize * 0.5f;
            for (float z = 0f; z >= -1.4f; z -= 0.1f)
            {
                if (GroundAt(z + rim, out float yRim) && Mathf.Abs(yRim) <= 0.06f && GroundAt(z - rim, out float yBack) && Mathf.Abs(yBack) <= 0.06f)
                {
                    circle.localPosition = new Vector3(0f, 0.04f, z);
                    return;
                }
            }
        }

        /// <summary>The ground's height in the gate's space at <paramref name="z"/> out along the centre line (rays ignore triggers).</summary>
        bool GroundAt(float z, out float y)
        {
            var from = transform.TransformPoint(new Vector3(0f, 1.2f, z));
            if (Physics.Raycast(from, -transform.up, out var hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                y = transform.InverseTransformPoint(hit.point).y;
                return true;
            }
            y = 0f;
            return false;
        }

        /// <summary>Sets the look and rebuilds the parts with it (the scene build calls this; a new gate in play gets the map's look).</summary>
        public void SetLook(Look value)
        {
            look = value ?? new Look();
            Rebuild();
        }

        /// <summary>Drops the built parts (never the open burst or anything else added beside them) and builds them again.</summary>
        public void Rebuild()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (Array.IndexOf(OwnNames, c.name) >= 0) Drop(c);
            }
            _built = false;
            Build(force: true);
            _angle = _target = _open ? OpenAngle : 0f;
            ApplyAngle();
            SetDressing(!_open);
            _blocker.enabled = !_open;
        }

        public void SetOpen(bool open, bool animate)
        {
            Build();
            bool changed = _open != open;
            _open = open;
            _target = open ? OpenAngle : 0f;
            _blocker.enabled = !open;
            if (!open || !animate || !Application.isPlaying)
            {
                _angle = _target;
                ApplyAngle();
                SetDressing(!open);
                enabled = Application.isPlaying;
                return;
            }
            // Opening with animation: the chains and the seal go at once (with the burst), the rune fades, the leaves swing in.
            SetDressing(false);
            _rune.gameObject.SetActive(true);
            _runeFade = RuneFadeSeconds;
            enabled = true;
            if (changed && openBurst != null) openBurst.Play();
        }

        void Update()
        {
            Blink();
            if (!_open)
            {
                if (_swirl != null) _swirl.Rotate(0f, 0f, SwirlDegreesPerSecond * Time.deltaTime, Space.Self);
                return;
            }
            if (Mathf.Approximately(_angle, _target) && _runeFade <= 0f) return;
            _angle = Mathf.MoveTowards(_angle, _target, OpenAngle / SwingSeconds * Time.deltaTime);
            ApplyAngle();
            if (_runeFade > 0f)
            {
                _runeFade -= Time.deltaTime;
                float k = Mathf.Clamp01(_runeFade / RuneFadeSeconds);
                _rune.localScale = new Vector3(1f, 1f, 1f) * (0.4f + 0.6f * k);
                if (_runeFade <= 0f) { _rune.gameObject.SetActive(false); _rune.localScale = Vector3.one; }
            }
        }

        /// <summary>True while the eye is shut or opening (tests).</summary>
        public bool Blinking => _blinkT >= 0f;

        /// <summary>Shuts the eye now (tests and the open burst can call it).</summary>
        public void BlinkNow() { if (_eye != null) _blinkT = 0f; }

        void Blink()
        {
            if (_eye == null) return;
            float now = Time.time;
            if (_nextBlink < 0f) _nextBlink = now + Interval(0);
            if (_blinkT < 0f && now >= _nextBlink) _blinkT = 0f;
            if (_blinkT < 0f) return;
            _blinkT += Time.deltaTime;
            float k = _blinkT < BlinkClose ? _blinkT / BlinkClose : 1f - (_blinkT - BlinkClose) / BlinkOpen; // 0 open .. 1 shut
            var s = _eye.localScale;
            if (_blinkT >= BlinkClose + BlinkOpen)
            {
                _blinkT = -1f;
                _eye.localScale = new Vector3(s.x, s.x, s.z);
                _nextBlink = now + Interval(Mathf.FloorToInt(now));
                return;
            }
            _eye.localScale = new Vector3(s.x, s.x * Mathf.Lerp(1f, 0.06f, Mathf.Clamp01(k)), s.z);
        }

        // A few seconds between blinks, different per gate and per blink (hashed: no RNG stream).
        float Interval(int salt)
        {
            var p = transform.position;
            uint h = (uint)(Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663 ^ salt * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return Mathf.Lerp(BlinkMin, BlinkMax, (h & 0xffff) / 65535f);
        }

        void ApplyAngle()
        {
            // Both leaves swing toward local -Z, into the district.
            _leafL.localRotation = Quaternion.Euler(0f, _angle, 0f);
            _leafR.localRotation = Quaternion.Euler(0f, -_angle, 0f);
        }

        void SetDressing(bool shown)
        {
            _chains.gameObject.SetActive(shown);
            _seal.gameObject.SetActive(shown);
            _rune.gameObject.SetActive(shown);
        }

        // ───────────────────────────── building ─────────────────────────────

        void Build(bool force = false)
        {
            if (_built && !force) return;
            _built = true;
            _frame = transform.Find(FrameName);
            _leafL = transform.Find(LeafLeftName);
            _leafR = transform.Find(LeafRightName);
            _chains = transform.Find(ChainsName);
            _seal = transform.Find(SealName);
            _rune = transform.Find(RuneName);
            var blocker = transform.Find(BlockerName);
            if (_frame != null && _leafL != null && _leafR != null && _chains != null && _seal != null && _rune != null
                && blocker != null && blocker.TryGetComponent(out _blocker))
            {
                _swirl = _seal.Find("Swirl");
                _eye = _frame.Find("Eye");
                return;
            }
            // An older gate (or a half-built one): drop its parts, keep anything else (the open burst).
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (Array.IndexOf(OwnNames, c.name) >= 0) Drop(c);
            }

            var stone = new Color(0.3f, 0.29f, 0.4f);
            var trim = new Color(0.42f, 0.4f, 0.52f);
            var iron = new Color(0.12f, 0.11f, 0.15f);

            _frame = Group(FrameName, transform, Vector3.zero);
            Part(_frame, "Stone", Shared("frame.stone", FrameStone), look.stone, stone);
            Part(_frame, "Trim", Shared("frame.trim", FrameTrim), look.trim, trim);
            Part(_frame, "Iron", Shared("frame.iron", FrameIron), look.iron, iron);
            var eye = Quad(_frame, "Eye", new Vector3(0f, ArchCentreY + ArchRise + ArchBlock * 0.5f + 0.06f, (ArchDepth + 0.2f) * 0.5f + 0.02f), 0.86f, look.eye ?? look.rune, true);
            Hang(_frame);

            _leafL = Group(LeafLeftName, transform, new Vector3(-ArchInner, 0f, 0f));
            Part(_leafL, "Bars", Shared("leaf.left", () => Leaf(+1f)), look.iron, iron);
            _leafR = Group(LeafRightName, transform, new Vector3(ArchInner, 0f, 0f));
            Part(_leafR, "Bars", Shared("leaf.right", () => Leaf(-1f)), look.iron, iron);

            _chains = Group(ChainsName, transform, Vector3.zero);
            var links = Shared("chains", Chains);
            // A few named Link children (one renderer: the combined chain) keep the old "Chains/Link" contract for tests.
            Part(_chains, "Link", links, look.glow, chainColor, glow: true);

            _seal = Group(SealName, transform, new Vector3(0f, SealY, FaceZ + 0.12f));
            Part(_seal, "Ring", Shared("seal.ring", SealRing), look.stone, stone);
            Part(_seal, "Studs", Shared("seal.studs", SealStuds), look.glow, chainColor, glow: true);
            var swirl = Quad(_seal, "Swirl", new Vector3(0f, 0f, 0.13f), SealRadius * 1.5f, look.swirl, true);
            if (look.halo != null) Quad(_seal, "Halo", new Vector3(0f, 0f, -0.16f), SealRadius * 3.4f, look.halo, true);
            _swirl = swirl.transform;

            _rune = Group(RuneName, transform, Vector3.zero);
            var ground = Quad(_rune, "Circle", new Vector3(0f, 0.04f, 0f), RuneSize, look.rune, false); // centred under the gate
            ground.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float drop = SealY - SealRadius;
            var line = Quad(_rune, "Line", new Vector3(0f, drop * 0.5f + 0.02f, FaceZ + 0.2f), 1f, look.glow, true);
            line.transform.localScale = new Vector3(0.08f, drop, 1f);
            if (look.glow == null) GlowTint(line.GetComponent<Renderer>());

            _blocker = new GameObject(BlockerName).AddComponent<BoxCollider>();
            _blocker.transform.SetParent(transform, false);
            _blocker.transform.localPosition = new Vector3(0f, ColliderHeight * 0.5f, 0f);
            _blocker.size = new Vector3(ClearWidth, ColliderHeight, ColliderThickness);
            _eye = eye.transform;
        }

        static Transform Group(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        void Part(Transform parent, string name, Mesh mesh, Material mat, Color fallback, bool glow = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = glow ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            if (mat != null) { r.sharedMaterial = mat; return; }
            r.sharedMaterial = DefaultMaterial();
            Greybox.Tint(r, fallback);
            if (glow) GlowTint(r);
        }

        GameObject Quad(Transform parent, string name, Vector3 at, float size, Material mat, bool facingOut)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            // A Quad faces -Z (its visible side); turned round it faces +Z, out of the district.
            if (facingOut) go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = Primitive(ref s_quad, PrimitiveType.Quad);
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (mat != null) r.sharedMaterial = mat;
            else { r.sharedMaterial = DefaultMaterial(); Greybox.Tint(r, chainColor); GlowTint(r); }
            return go;
        }

        /// <summary>A hanging lantern on an iron arm on each pillar's outer face, and a banner under it.</summary>
        void Hang(Transform frame)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * PillarX;
                float face = PillarWidth * 0.5f;
                if (look.lanternPrefab != null)
                {
                    var l = Instantiate(look.lanternPrefab, frame);
                    l.name = "Lantern";
                    l.transform.localScale = Vector3.one * LanternScale;
                    l.transform.localPosition = new Vector3(x, ArmY - 0.78f * LanternScale, face + 0.44f);
                    l.transform.localRotation = Quaternion.identity;
                    StripColliders(l);
                }
                if (look.wash != null)
                {
                    // A warm pool of light on the pillar's face round the lantern (a GlowDecal: no light).
                    var w = Quad(frame, "LanternWash", new Vector3(x, ArmY - 0.45f, face + 0.015f), 1.6f, look.wash, true);
                    w.transform.localScale = new Vector3(1.25f, 1.9f, 1f);
                }
                if (look.bannerPrefab != null)
                {
                    var b = Instantiate(look.bannerPrefab, frame);
                    b.name = "Banner";
                    // KayKit banners face -Z: turned round they face out of the district.
                    b.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    b.transform.localPosition = new Vector3(x, 0f, 0f);
                    StripColliders(b);
                    // A narrow cloth (about half the pillar's face) hung under the lantern, not a sleeve round the shaft.
                    var box = LocalBounds(b);
                    if (box.size.x > 0.01f && box.size.y > 0.01f)
                    {
                        var sc = b.transform.localScale;
                        b.transform.localScale = new Vector3(sc.x * BannerWidth / box.size.x, sc.y * BannerLength / box.size.y,
                            sc.z * Mathf.Min(1f, 0.08f / Mathf.Max(0.01f, box.size.z)));
                        box = LocalBounds(b);
                    }
                    float top = ArmY - 0.78f * LanternScale - 0.12f;
                    b.transform.localPosition += new Vector3(x - box.center.x, top - box.max.y, face + 0.04f - box.min.z);
                    foreach (var r in b.GetComponentsInChildren<Renderer>())
                    {
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        if (look.banner != null) r.sharedMaterial = look.banner;
                    }
                }
                // The pillar is solid (the fence blocker only covers the fence's own line).
                var col = new GameObject("PillarCollider").AddComponent<BoxCollider>();
                col.transform.SetParent(frame, false);
                col.transform.localPosition = new Vector3(x, 1.9f, 0f);
                col.size = new Vector3(PillarWidth + 0.1f, 3.8f, PillarWidth + 0.1f);
            }
        }

        /// <summary>The bounds of a child's meshes in this gate's local space (whatever the gate's turn).</summary>
        Bounds LocalBounds(GameObject go)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        static void StripColliders(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>()) Kill(c);
        }

        void GlowTint(Renderer r)
        {
            if (r == null) return;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(EmissionId, chainColor * 2f);
            r.SetPropertyBlock(block);
        }

        static Material s_default;
        static Material DefaultMaterial()
        {
            if (s_default != null) return s_default;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s_default = go.GetComponent<Renderer>().sharedMaterial;
            Kill(go);
            return s_default;
        }

        // ───────────────────────────── shared meshes ─────────────────────────────

        static Mesh Shared(string key, Func<Mesh> make)
        {
            if (s_meshes.TryGetValue(key, out var m) && m != null) return m;
            m = make();
            m.name = "SM_Gate_" + key;
            s_meshes[key] = m;
            return m;
        }

        static Mesh Primitive(ref Mesh cache, PrimitiveType type)
        {
            if (cache != null) return cache;
            var go = GameObject.CreatePrimitive(type);
            cache = go.GetComponent<MeshFilter>().sharedMesh;
            Kill(go);
            return cache;
        }

        static Mesh Cube => Primitive(ref s_cube, PrimitiveType.Cube);
        static Mesh Cylinder => Primitive(ref s_cylinder, PrimitiveType.Cylinder);

        sealed class Combiner
        {
            readonly List<CombineInstance> _parts = new();
            public void Add(Mesh mesh, Vector3 at, Quaternion rot, Vector3 size) =>
                _parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(at, rot, size) });
            public void Box(Vector3 at, Vector3 size, float rollDegrees = 0f) => Add(Cube, at, Quaternion.Euler(0f, 0f, rollDegrees), size);
            public Mesh Done()
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(_parts.ToArray(), true, true);
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>The y of the arch's inner edge over x (the leaves' bars stop under it).</summary>
        static float ArchInnerY(float x) => ArchCentreY + ArchRise * Mathf.Sqrt(Mathf.Max(0f, 1f - x * x / (ArchInner * ArchInner)));

        static Mesh FrameStone()
        {
            var c = new Combiner();
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * PillarX;
                c.Box(new Vector3(x, 0.2f, 0f), new Vector3(PillarWidth + 0.24f, 0.4f, PillarWidth + 0.24f));      // plinth
                c.Box(new Vector3(x, 1.75f, 0f), new Vector3(PillarWidth, 2.7f, PillarWidth));                     // shaft
                c.Box(new Vector3(x, 3.27f, 0f), new Vector3(PillarWidth + 0.08f, 0.34f, PillarWidth + 0.08f));    // upper course
            }
            // The arch: a low (elliptical) arch of wedge blocks springing from the pillars' inner faces, its crown
            // a little over the pillar caps as in concept 12; the keystone is bigger.
            const int blocks = 11;
            float rx = ArchInner + ArchBlock * 0.5f, ry = ArchRise + ArchBlock * 0.5f;
            for (int i = 0; i < blocks; i++)
            {
                float a0 = Mathf.PI * i / blocks, a1 = Mathf.PI * (i + 1) / blocks, a = (a0 + a1) * 0.5f;
                bool key = i == blocks / 2;
                var at = new Vector3(Mathf.Cos(a) * rx, ArchCentreY + Mathf.Sin(a) * ry + (key ? 0.06f : 0f), 0f);
                // Each block's length is its chord on the ellipse, and it is turned to the ellipse's normal.
                var p0 = new Vector2(Mathf.Cos(a0) * rx, Mathf.Sin(a0) * ry);
                var p1 = new Vector2(Mathf.Cos(a1) * rx, Mathf.Sin(a1) * ry);
                float chord = (p1 - p0).magnitude - 0.04f;
                float normal = Mathf.Atan2(Mathf.Sin(a) / ry, Mathf.Cos(a) / rx) * Mathf.Rad2Deg;
                c.Add(Cube, at, Quaternion.Euler(0f, 0f, normal - 90f),
                    key ? new Vector3(0.66f, ArchBlock + 0.22f, ArchDepth + 0.14f) : new Vector3(chord, ArchBlock, ArchDepth));
            }
            return c.Done();
        }

        static Mesh FrameTrim()
        {
            var c = new Combiner();
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * PillarX;
                c.Box(new Vector3(x, 0.44f, 0f), new Vector3(PillarWidth + 0.12f, 0.1f, PillarWidth + 0.12f));     // plinth moulding
                c.Box(new Vector3(x, PillarTop + 0.06f, 0f), new Vector3(PillarWidth + 0.34f, 0.18f, PillarWidth + 0.34f)); // cap slab
                c.Box(new Vector3(x, PillarTop + 0.27f, 0f), new Vector3(PillarWidth + 0.06f, 0.24f, PillarWidth + 0.06f));
                // A low pyramid on top: a cube turned 45 degrees, squashed.
                c.Add(Cube, new Vector3(x, PillarTop + 0.47f, 0f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.62f, 0.2f, 0.62f));
                c.Box(new Vector3(x, PillarTop + 0.62f, 0f), new Vector3(0.24f, 0.18f, 0.24f));
            }
            return c.Done();
        }

        static Mesh FrameIron()
        {
            var c = new Combiner();
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * PillarX;
                float face = PillarWidth * 0.5f;
                c.Box(new Vector3(x, ArmY, face + 0.26f), new Vector3(0.08f, 0.08f, 0.54f));          // lantern arm
                c.Box(new Vector3(x, ArmY - 0.14f, face + 0.08f), new Vector3(0.05f, 0.3f, 0.05f));    // its brace
                c.Box(new Vector3(x, ArmY, face + 0.02f), new Vector3(0.22f, 0.26f, 0.04f));           // wall plate
                // Chain staples: an iron plate on each pillar's front face where a chain ends.
                c.Box(new Vector3(s * ChainEndX, 3.0f, face + 0.03f), new Vector3(0.26f, 0.4f, 0.06f));
                c.Box(new Vector3(s * ChainEndX, 0.7f, face + 0.03f), new Vector3(0.26f, 0.4f, 0.06f));
            }
            return c.Done();
        }

        /// <summary>One leaf in its hinge's space: the bars run from the hinge (x 0) toward the centre (x = dir * ArchInner).</summary>
        static Mesh Leaf(float dir)
        {
            var c = new Combiner();
            const int bars = 7;
            float hingeX = -dir * ArchInner; // the hinge's x in the gate's space
            const float gapAtMiddle = 0.03f;
            float span = ArchInner - gapAtMiddle;
            // Stiles at the hinge and at the meeting edge.
            for (int e = 0; e < 2; e++)
            {
                float lx = e == 0 ? 0.06f : span - 0.05f;
                float top = ArchInnerY(hingeX + dir * lx) - 0.08f;
                c.Box(new Vector3(dir * lx, top * 0.5f, 0f), new Vector3(0.1f, top, 0.09f));
            }
            for (int i = 0; i < bars; i++)
            {
                float lx = Mathf.Lerp(0.36f, span - 0.3f, i / (float)(bars - 1));
                float top = ArchInnerY(hingeX + dir * lx) - 0.32f;
                c.Box(new Vector3(dir * lx, (top + 0.12f) * 0.5f, 0f), new Vector3(0.075f, top - 0.12f, 0.075f));
                // A spear tip: a flattened diamond over a small collar.
                c.Box(new Vector3(dir * lx, top - 0.02f, 0f), new Vector3(0.11f, 0.05f, 0.08f));
                c.Box(new Vector3(dir * lx, top + 0.1f, 0f), new Vector3(0.15f, 0.15f, 0.05f), 45f);
            }
            // Rails: two straight ones and an arched top rail following the arch, in short segments.
            c.Box(new Vector3(dir * span * 0.5f, 0.2f, 0f), new Vector3(span, 0.09f, 0.08f));
            c.Box(new Vector3(dir * span * 0.5f, 1.3f, 0f), new Vector3(span, 0.08f, 0.08f));
            const int segs = 8;
            for (int i = 0; i < segs; i++)
            {
                float a = span * i / segs, b = span * (i + 1) / segs;
                float ya = ArchInnerY(hingeX + dir * a) - 0.62f, yb = ArchInnerY(hingeX + dir * b) - 0.62f;
                var pa = new Vector3(dir * a, ya, 0f);
                var pb = new Vector3(dir * b, yb, 0f);
                var d = pb - pa;
                c.Add(Cube, (pa + pb) * 0.5f, Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg), new Vector3(d.magnitude + 0.03f, 0.08f, 0.08f));
            }
            return c.Done();
        }

        /// <summary>Two diagonals of chain links from the pillar anchors through the seal, on the leaves' outward face.</summary>
        static Mesh Chains()
        {
            var c = new Combiner();
            float edge = ChainEndX;
            Diagonal(c, new Vector3(-edge, 3.0f, FaceZ), new Vector3(edge, 0.7f, FaceZ));
            Diagonal(c, new Vector3(edge, 3.0f, FaceZ), new Vector3(-edge, 0.7f, FaceZ));
            // A glowing clamp where each chain end meets a pillar.
            foreach (var at in new[] { new Vector3(-edge, 3.0f, FaceZ), new Vector3(edge, 3.0f, FaceZ), new Vector3(-edge, 0.7f, FaceZ), new Vector3(edge, 0.7f, FaceZ) })
                c.Box(at + new Vector3(0f, 0f, 0.02f), new Vector3(0.2f, 0.32f, 0.14f));
            return c.Done();
        }

        static void Diagonal(Combiner c, Vector3 from, Vector3 to)
        {
            var d = to - from;
            float len = d.magnitude;
            const float pitch = 0.33f;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / pitch));
            var along = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            for (int i = 0; i < n; i++)
            {
                var at = from + d * ((i + 0.5f) / n);
                bool flat = i % 2 == 0;
                // A link as an open frame: two long sides and two short ends, flat or edge-on in turn.
                var roll = flat ? Quaternion.identity : Quaternion.Euler(90f, 0f, 0f);
                var rot = along * roll;
                const float l = 0.46f, w = 0.26f, t = 0.1f;
                c.Add(Cube, at + rot * new Vector3(0f, w * 0.5f, 0f), rot, new Vector3(l, t, t));
                c.Add(Cube, at + rot * new Vector3(0f, -w * 0.5f, 0f), rot, new Vector3(l, t, t));
                c.Add(Cube, at + rot * new Vector3(l * 0.5f, 0f, 0f), rot, new Vector3(t, w, t));
                c.Add(Cube, at + rot * new Vector3(-l * 0.5f, 0f, 0f), rot, new Vector3(t, w, t));
            }
        }

        static Mesh SealRing()
        {
            var c = new Combiner();
            // A thick slate disc (a cylinder turned to face out) with a raised rim of blocks.
            c.Add(Cylinder, new Vector3(0f, 0f, -0.04f), Quaternion.Euler(90f, 0f, 0f), new Vector3(SealRadius * 2f, 0.12f, SealRadius * 2f));
            const int blocks = 16;
            for (int i = 0; i < blocks; i++)
            {
                float a = Mathf.PI * 2f * i / blocks;
                c.Add(Cube, new Vector3(Mathf.Cos(a) * SealRadius * 0.9f, Mathf.Sin(a) * SealRadius * 0.9f, 0.06f), Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg),
                    new Vector3(0.2f, 0.38f, 0.16f));
            }
            return c.Done();
        }

        static Mesh SealStuds()
        {
            var c = new Combiner();
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.5f * i + Mathf.PI * 0.5f;
                c.Add(Cube, new Vector3(Mathf.Cos(a) * SealRadius * 0.9f, Mathf.Sin(a) * SealRadius * 0.9f, 0.17f), Quaternion.Euler(0f, 0f, 45f + a * Mathf.Rad2Deg),
                    new Vector3(0.2f, 0.2f, 0.1f));
            }
            // A glowing ring round the swirl: 24 short segments.
            for (int i = 0; i < 24; i++)
            {
                float a = Mathf.PI * 2f * i / 24f;
                c.Add(Cube, new Vector3(Mathf.Cos(a) * SealRadius * 0.74f, Mathf.Sin(a) * SealRadius * 0.74f, 0.1f), Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg),
                    new Vector3(0.05f, 0.21f, 0.05f));
            }
            return c.Done();
        }

        /// <summary>Detaches a part, then destroys it: in play <c>Destroy</c> waits for the frame's end, and a rebuild must not find it.</summary>
        static void Drop(Transform part)
        {
            part.SetParent(null, false);
            Kill(part.gameObject);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
