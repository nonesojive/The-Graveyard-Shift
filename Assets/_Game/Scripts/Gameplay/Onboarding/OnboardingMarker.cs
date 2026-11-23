using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Night 0's "go here" marker (intro/onboarding Task 6): a bobbing, turning arrow over the step's target and a
    /// faint green <c>GlowDecal</c> pool under it. Follows a Transform or sits on a point. Presentation only: no
    /// collider, no light. Built by GreyboxSetup under <c>Systems/Onboarding</c>; the director shows and hides it.
    /// <para><b>Look</b> (owner playtest 2026-11-22: the green arrow vanished into the portal's green, and should be
    /// bigger and pulse more): a bone-white emissive body (<see cref="BodyColour"/>, on a white palette cell, tinted
    /// through a property block) inside a green rim (<see cref="RimColour"/>, an inverted-hull shell drawn back faces
    /// only, a child of the arrow), 1.5x the old size (the mesh itself). It bobs <see cref="BobHeight"/> m and pulses:
    /// its scale by +/- <c>pulseScale</c> and its glow between <c>glowMin</c> and <c>glowMax</c>, at <c>pulseHz</c>.</para>
    /// Allocates nothing per frame (one cached <see cref="MaterialPropertyBlock"/>).
    /// </summary>
    public sealed class OnboardingMarker : MonoBehaviour
    {
        [Tooltip("The arrow (points down), moved up and down over the target.")]
        [SerializeField] Transform arrow;
        [Tooltip("The glow pool on the ground under the target.")]
        [SerializeField] Transform pool;
        [Tooltip("The arrow's body (bone-white).")]
        [SerializeField] Renderer body;
        [Tooltip("The arrow's green rim (an inverted-hull shell, child of the arrow).")]
        [SerializeField] Renderer rim;
        [SerializeField] float bobHeight = 0.3f, bobHz = 0.9f, spinDegreesPerSecond = 90f;
        [SerializeField] float pulseHz = 1.4f, pulseScale = 0.12f, glowMin = 0.55f, glowMax = 1.5f;
        [SerializeField] Color bodyColour = new(0.94f, 0.91f, 0.83f, 1f);
        [SerializeField, ColorUsage(false, true)] Color rimColour = new(0.3f, 1.9f, 0.55f, 1f);

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

        Transform _target;
        Vector3 _point;
        float _height, _t;
        MaterialPropertyBlock _block;

        public bool Showing => gameObject.activeSelf;
        public Transform Target => _target;
        /// <summary>Where it points (the target's position, or the fixed point).</summary>
        public Vector3 Anchor => _target != null ? _target.position : _point;
        /// <summary>The arrow's own position this frame (over the anchor), what the edge chevron points at.</summary>
        public Vector3 ArrowPosition => arrow != null ? arrow.position : Anchor + Vector3.up * _height;
        public float BobHeight => bobHeight;
        public Color BodyColour => bodyColour;
        public Color RimColour => rimColour;
        public Renderer Body => body;
        public Renderer Rim => rim;
        /// <summary>This frame's scale factor (1 +/- pulseScale) and glow factor (glowMin..glowMax).</summary>
        public float Pulse { get; private set; } = 1f;
        public float Glow { get; private set; } = 1f;

        /// <summary>Over <paramref name="target"/>, the arrow <paramref name="height"/> m above it. Cheap when unchanged.</summary>
        public void Show(Transform target, float height)
        {
            if (Showing && ReferenceEquals(_target, target) && _height == height) return;
            _target = target;
            _height = height;
            Activate();
        }

        /// <summary>Over a fixed point (the portal's base, say).</summary>
        public void ShowAt(Vector3 point, float height)
        {
            if (Showing && _target == null && _point == point && _height == height) return;
            _target = null;
            _point = point;
            _height = height;
            Activate();
        }

        public void Hide()
        {
            _target = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void Activate()
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Tick(0f);
        }

        void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>One frame of the bob, the pulse and the follow (LateUpdate; tests call it to check it allocates nothing).</summary>
        public void Tick(float dt)
        {
            if (_target == null && !ReferenceEquals(_target, null)) { _point = transform.position; _target = null; } // destroyed: stay put
            _t += dt;
            transform.position = Anchor;
            float wave = Mathf.Sin(_t * pulseHz * 2f * Mathf.PI);
            Pulse = 1f + pulseScale * wave;
            Glow = Mathf.Lerp(glowMin, glowMax, 0.5f + 0.5f * wave);
            if (arrow != null)
            {
                float bob = Mathf.Sin(_t * bobHz * 2f * Mathf.PI) * bobHeight;
                arrow.localPosition = new Vector3(0f, _height + bob, 0f);
                arrow.localRotation = Quaternion.Euler(0f, _t * spinDegreesPerSecond, 0f);
                arrow.localScale = new Vector3(Pulse, Pulse, Pulse);
            }
            if (pool != null) pool.localPosition = new Vector3(0f, 0.04f, 0f);
            Paint();
        }

        void Paint()
        {
            _block ??= new MaterialPropertyBlock();
            if (body != null)
            {
                body.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, bodyColour);
                _block.SetColor(EmissionId, bodyColour * Glow);
                body.SetPropertyBlock(_block);
            }
            if (rim != null)
            {
                rim.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, rimColour * Mathf.Lerp(0.8f, 1.2f, Mathf.InverseLerp(glowMin, glowMax, Glow)));
                rim.SetPropertyBlock(_block);
            }
        }
    }
}
