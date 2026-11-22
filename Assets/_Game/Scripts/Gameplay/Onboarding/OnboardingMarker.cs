using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// Night 0's "go here" marker (intro/onboarding Task 6): a green bobbing, turning arrow over the step's target (an
    /// emissive palette cell, no light) and a faint <c>GlowDecal</c> pool under it. Follows a Transform or sits on a point.
    /// Presentation only: no collider. Built by GreyboxSetup under <c>Systems/Onboarding</c>; the director shows and
    /// hides it. Allocates nothing per frame.
    /// </summary>
    public sealed class OnboardingMarker : MonoBehaviour
    {
        [Tooltip("The arrow (points down), moved up and down over the target.")]
        [SerializeField] Transform arrow;
        [Tooltip("The glow pool on the ground under the target.")]
        [SerializeField] Transform pool;
        [SerializeField] float bobHeight = 0.18f, bobHz = 0.9f, spinDegreesPerSecond = 90f;

        Transform _target;
        Vector3 _point;
        float _height, _t;

        public bool Showing => gameObject.activeSelf;
        public Transform Target => _target;
        /// <summary>Where it points (the target's position, or the fixed point).</summary>
        public Vector3 Anchor => _target != null ? _target.position : _point;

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

        /// <summary>One frame of the bob and the follow (LateUpdate; tests call it to check it allocates nothing).</summary>
        public void Tick(float dt)
        {
            if (_target == null && !ReferenceEquals(_target, null)) { _point = transform.position; _target = null; } // destroyed: stay put
            _t += dt;
            transform.position = Anchor;
            if (arrow != null)
            {
                float bob = Mathf.Sin(_t * bobHz * 2f * Mathf.PI) * bobHeight;
                arrow.localPosition = new Vector3(0f, _height + bob, 0f);
                arrow.localRotation = Quaternion.Euler(0f, _t * spinDegreesPerSecond, 0f);
            }
            if (pool != null) pool.localPosition = new Vector3(0f, 0.04f, 0f);
        }
    }
}
