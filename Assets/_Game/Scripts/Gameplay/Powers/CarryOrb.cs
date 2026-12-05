using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// The carry orb (piece 2, Task 8, from the spike): what the player carries hovers and swirls round in a faint ball of
    /// necro energy low and a little right of centre, each piece at its stack size. A look only: the stack, its slots,
    /// pick-up, toss and set-down are the game's own (<see cref="CarryStack"/>); this moves the carried pieces' transforms
    /// each frame and nothing else. Everything comes from the player's <see cref="CarryLook"/> asset; the glow is the
    /// Spellbook's additive material, so it adds no lights. One component on the player, wired by <c>GreyboxSetup</c>.
    /// Allocates nothing per frame and keeps no static state.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class CarryOrb : MonoBehaviour
    {
        [SerializeField] CarryLook look;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        CarryStack _carry;
        Camera _cam;
        CarryLook _look;
        Material _orbMat;
        ParticleSystem _motes;
        Transform _orb, _glow;

        /// <summary>True while the orb is on show (the stack is not empty).</summary>
        public bool IsShowing => _orb != null && _orb.gameObject.activeSelf;
        /// <summary>Where the orb is in the world (the last frame it showed).</summary>
        public Vector3 Centre { get; private set; }

        void Start()
        {
            _carry = GetComponent<CarryStack>();
            _cam = GetComponentInChildren<Camera>();
            _look = look != null ? look : ScriptableObject.CreateInstance<CarryLook>();
            var book = GetComponent<Spellbook>();
            var glow = book != null ? book.GlowMaterial : null;
            var hot = book != null ? book.HotMaterial : null;
            _orbMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            Build(hot != null ? hot : _orbMat);
        }

        void OnDestroy()
        {
            if (_orbMat != null) Destroy(_orbMat);
        }

        void Build(Material moteMaterial)
        {
            _orb = new GameObject("CarryOrb").transform;
            _orb.SetParent(transform, false);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Glow";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(_orb, false);
            _glow = q.transform;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = _orbMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _motes = GraspWisps.MakeMotes("OrbMotes", _orb, false, 120, _look.green, moteMaterial);
            var shape = _motes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radiusThickness = 0.2f;
            var vel = _motes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0.4f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(2.2f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0.3f);
            vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
            _orb.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (_carry == null || _cam == null || _orb == null) return;
            var items = _carry.Carried;
            int n = items.Count;
            if (!_look.orbOn || n == 0)
            {
                if (_orb.gameObject.activeSelf) _orb.gameObject.SetActive(false);
                return;
            }
            if (!_orb.gameObject.activeSelf) { _orb.gameObject.SetActive(true); _motes.Clear(); _motes.Play(); }

            var ct = _cam.transform;
            float t = Time.time;
            var centre = ct.TransformPoint(_look.orbOffset) + ct.up * (Mathf.Sin(t * 1.7f) * 0.015f);
            Centre = centre;
            float radius = _look.orbRadius * (n == 1 ? 0.25f : Mathf.Lerp(0.75f, 1.15f, Mathf.Clamp01((n - 2) / 6f)));
            _orb.SetPositionAndRotation(centre, ct.rotation);
            _glow.localScale = Vector3.one * ((radius + 0.12f) * 2.6f);
            _glow.localRotation = Quaternion.Euler(0f, 0f, t * 12f);
            float pulse = 1f + Mathf.Sin(t * 2.3f) * 0.15f;
            float a = _look.orbGlowAlpha * pulse;
            var c = _look.green * a;
            _orbMat.SetColor(BaseColorId, new Color(c.r, c.g, c.b, a));
            var shape = _motes.shape;
            shape.radius = radius + 0.05f;
            var em = _motes.emission;
            em.rateOverTime = _look.orbMotes;

            float scale = _carry.CarriedScale * _look.orbItemScale; // the size they had in the stack
            for (int i = 0; i < n; i++)
            {
                var p = items[i];
                if (p == null) continue;
                // Each piece on its own tilted orbit (golden-angle axes), spaced round it, bobbing a little.
                float k = (i + 0.5f) / n;
                float incl = Mathf.Acos(1f - 2f * k), az = i * 2.39996f;
                var axis = new Vector3(Mathf.Sin(incl) * Mathf.Cos(az), Mathf.Cos(incl), Mathf.Sin(incl) * Mathf.Sin(az));
                axis = Vector3.Slerp(Vector3.up, axis, 0.55f).normalized; // mostly round the vertical, so it reads as a swirl
                var u = Vector3.Cross(axis, Vector3.forward);
                if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(axis, Vector3.right);
                u.Normalize();
                var v = Vector3.Cross(axis, u);
                float ang = (t * _look.orbSpin * (1f + 0.12f * (i % 3)) + i * 360f / n) * Mathf.Deg2Rad;
                var local = (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * radius + axis * (Mathf.Sin(t * 2f + i) * 0.02f);
                p.transform.position = centre + ct.rotation * local;
                p.transform.rotation = ct.rotation * Quaternion.Euler(t * 25f + i * 47f, t * 40f + i * 83f, i * 31f);
                p.transform.localScale = Vector3.one * scale;
            }
        }
    }
}
