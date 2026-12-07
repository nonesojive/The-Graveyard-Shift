using UnityEngine;

namespace GraveyardShift.Gameplay.Districts
{
    /// <summary>
    /// The gate in a district's fence (piece 4, concept a1-gate). Two greybox leaves swing 100 degrees over 0.8 s. While
    /// closed, green emissive chain links cross the leaves, a portal-sigil disc (the rune circle quad) hangs on them, and a
    /// collider fills the gap; opening hides the chains and the seal and removes the collider. The root sits on the ground
    /// at the middle of the gap; local +X runs along the fence and local +Z points OUT of the district, onto the open land the
    /// player approaches from. So the layout's <c>gateYaw</c> is the yaw (degrees about +Y, +Z at 0) of the outward direction
    /// at the gate (<c>MapLayoutDefaults</c> sets it to the outward normal of the outline edge the gate is on).
    /// The chains and the seal stand on the +Z (outward) face of the leaves.
    /// The leaves, chains, seal and collider are built the first time they are needed, so the component needs no prefab;
    /// a gate built in edit mode (the scene build) keeps its children and its open state, and reuses them when it wakes.
    /// </summary>
    public sealed class DistrictGate : MonoBehaviour
    {
        /// <summary>The clear width of the gap (the same 5 m as the fence runs leave).</summary>
        public const float Width = 5f;
        public const float OpenAngle = 100f;
        public const float SwingSeconds = 0.8f;
        const float LeafHeight = 2.2f, LeafThickness = 0.14f, ColliderThickness = 0.8f, ColliderHeight = 4f;
        public const string ChainsName = "Chains", SealName = "Seal";

        [Tooltip("Optional: the sigil's material (the T_RuneCircle_Eye quad, additive or cutout). A tinted greybox disc if empty.")]
        [SerializeField] Material sealMaterial;
        [Tooltip("Optional: the chain links' material. A tinted greybox one if empty.")]
        [SerializeField] Material chainMaterial;
        [Tooltip("Optional green burst played when the gate opens with animation (Task 9 wires it; NecroVfx is editor-only).")]
        [SerializeField] ParticleSystem openBurst;
        [SerializeField] Color chainColor = new(0.55f, 1f, 0.35f);

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        Transform _leafL, _leafR, _chains, _seal;
        BoxCollider _blocker;
        Material _glowMaterial;
        bool _built;
        [SerializeField, HideInInspector] bool _open;
        float _angle, _target;

        /// <summary>True when the leaves stand open (the chains and the seal are gone, nothing blocks the gap).</summary>
        public bool IsOpen => _open;

        /// <summary>The leaves' current swing in degrees (0 closed, <see cref="OpenAngle"/> open).</summary>
        public float Angle => _angle;

        void Awake()
        {
            Build();
            // The saved state (a gate built in edit mode): the leaves where they belong, the dressing and the collider to match.
            _target = _angle = _open ? OpenAngle : 0f;
            ApplyAngle();
            SetDressing(!_open);
            _blocker.enabled = !_open;
            enabled = false;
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
                enabled = false;
                return;
            }
            // Opening with animation: the chains and the seal go at once, the leaves swing.
            SetDressing(false);
            enabled = true;
            if (changed && openBurst != null) openBurst.Play();
        }

        void Update()
        {
            _angle = Mathf.MoveTowards(_angle, _target, OpenAngle / SwingSeconds * Time.deltaTime);
            ApplyAngle();
            if (Mathf.Approximately(_angle, _target)) enabled = false;
        }

        void ApplyAngle()
        {
            _leafL.localRotation = Quaternion.Euler(0f, -_angle, 0f);
            _leafR.localRotation = Quaternion.Euler(0f, _angle, 0f);
        }

        void SetDressing(bool shown)
        {
            _chains.gameObject.SetActive(shown);
            _seal.gameObject.SetActive(shown);
        }

        void Build()
        {
            if (_built) return;
            _built = true;
            // Built before (in edit mode, saved with the scene): reuse the children rather than adding a second set.
            _leafL = transform.Find("LeafLeft");
            _leafR = transform.Find("LeafRight");
            _chains = transform.Find(ChainsName);
            _seal = transform.Find(SealName);
            var blocker = transform.Find("Blocker");
            if (_leafL != null && _leafR != null && _chains != null && _seal != null && blocker != null && blocker.TryGetComponent(out _blocker))
                return;
            for (int i = transform.childCount - 1; i >= 0; i--) Kill(transform.GetChild(i).gameObject);
            float half = Width * 0.5f;
            var wood = new Color(0.2f, 0.17f, 0.2f);
            _leafL = Leaf("LeafLeft", -half, wood);
            _leafR = Leaf("LeafRight", half, wood);

            _chains = new GameObject(ChainsName).transform;
            _chains.SetParent(transform, false);
            for (int i = 0; i < 6; i++)
            {
                float x = Mathf.Lerp(-half + 0.4f, half - 0.4f, i / 5f);
                var link = Greybox.Primitive(PrimitiveType.Cube, _chains, new Vector3(x, LeafHeight * 0.5f + (i % 2 == 0 ? 0.35f : -0.35f), LeafThickness),
                    new Vector3(0.5f, 0.12f, 0.1f), chainColor, false, "Link");
                link.transform.localRotation = Quaternion.Euler(0f, 0f, i % 2 == 0 ? 25f : -25f);
                Glow(link.GetComponent<Renderer>());
            }

            var seal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            seal.name = SealName;
            _seal = seal.transform;
            Kill(seal.GetComponent<Collider>());
            _seal.SetParent(transform, false);
            _seal.localPosition = new Vector3(0f, LeafHeight * 0.55f, LeafThickness + 0.05f);
            // A Quad faces -Z (its visible side); turned round it faces +Z, out of the district.
            _seal.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _seal.localScale = Vector3.one * 2f;
            var sealRenderer = seal.GetComponent<Renderer>();
            if (sealMaterial != null) sealRenderer.sharedMaterial = sealMaterial;
            else { Greybox.Tint(sealRenderer, chainColor); Glow(sealRenderer, false); }

            _blocker = new GameObject("Blocker").AddComponent<BoxCollider>();
            _blocker.transform.SetParent(transform, false);
            _blocker.transform.localPosition = new Vector3(0f, ColliderHeight * 0.5f, 0f);
            _blocker.size = new Vector3(Width, ColliderHeight, ColliderThickness);
        }

        Transform Leaf(string name, float hingeX, Color colour)
        {
            var hinge = new GameObject(name).transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = new Vector3(hingeX, 0f, 0f);
            float half = Width * 0.25f;
            Greybox.Primitive(PrimitiveType.Cube, hinge, new Vector3(-Mathf.Sign(hingeX) * half, LeafHeight * 0.5f, 0f),
                new Vector3(half * 2f, LeafHeight, LeafThickness), colour, false, "Plank");
            return hinge;
        }

        void Glow(Renderer r, bool useChainMaterial = true)
        {
            if (r == null) return;
            if (useChainMaterial && chainMaterial != null) r.sharedMaterial = chainMaterial;
            // The emission keyword is per material (the property block only sets the colour): one copy per gate with it on.
            if (_glowMaterial == null && r.sharedMaterial != null)
            {
                _glowMaterial = new Material(r.sharedMaterial) { name = "GateGlow" };
                _glowMaterial.EnableKeyword("_EMISSION");
            }
            if (_glowMaterial != null) r.sharedMaterial = _glowMaterial;
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(EmissionId, chainColor * 2f);
            r.SetPropertyBlock(block);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
