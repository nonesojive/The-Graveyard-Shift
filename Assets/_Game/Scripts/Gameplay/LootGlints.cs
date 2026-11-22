using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The glint half of the loot cue (<see cref="LootCue"/>): ONE shared particle system for all loose loot (built by
    /// NecroVfx.LootGlints). Round-robin over <see cref="LootPickup.Loose"/>, each item showing the cue gets a soft
    /// green halo pulse and a mote drifting up off it about every <see cref="period"/> seconds; the item under the
    /// crosshair pulses faster. Far items get a bigger, brighter halo and mote (scaled by distance from the viewer at
    /// emission, <see cref="nearDistance"/> to <see cref="farDistance"/>), so loot at 10-15 m keeps a readable glint
    /// while close loot stays soft. Cost at ~220 loose items: ~170 emits a second and a few hundred live billboards in
    /// one additive draw, no lights, nothing per item.
    /// </summary>
    public sealed class LootGlints : MonoBehaviour
    {
        [SerializeField] ParticleSystem glints;
        [Tooltip("Seconds between an item's glints.")]
        [SerializeField, Min(0.2f)] float period = 1.3f;
        [Tooltip("Seconds between glints on the item under the crosshair.")]
        [SerializeField, Min(0.05f)] float focusPeriod = 0.4f;
        [SerializeField] Color haloColor = new(0.35f, 1f, 0.5f, 0.42f);
        [SerializeField] Color moteColor = new(0.65f, 1f, 0.72f, 0.9f);
        [SerializeField] float haloSize = 0.65f, moteSize = 0.08f;
        [Header("Distance boost (playtest fix round 1: the 14 m pair was a speck)")]
        [Tooltip("Up to here the glint is as above.")]
        [SerializeField] float nearDistance = 5f;
        [Tooltip("From here on the glint gets the full boost below.")]
        [SerializeField] float farDistance = 13f;
        [SerializeField] float farHaloAlpha = 0.9f, farHaloScale = 1.6f, farMoteScale = 2.6f;

        /// <summary>Glint size at strength 0 (scaled up to 1x at full strength, <see cref="LootCue.Strength"/>).</summary>
        const float MinSizeScale = 0.6f;

        float _budget, _focusTimer;
        int _cursor, _seq;
        Camera _cam;

        public ParticleSystem System => glints;

        void Update()
        {
            if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main;
            Step(Time.deltaTime, LootCue.Focused, _cam != null ? _cam.transform.position : (Vector3?)null);
        }

        /// <summary>
        /// Emits this frame's glints (review captures call it in edit mode, then Simulate). <paramref name="eye"/> is the
        /// viewer, for the distance boost (none if null). Returns how many items glinted.
        /// </summary>
        public int Step(float dt, LootPickup focused, Vector3? eye = null)
        {
            if (glints == null) return 0;
            var loose = LootPickup.Loose;
            int n = 0;
            if (loose.Count > 0)
            {
                _budget += loose.Count * dt / period;
                int due = Mathf.Min((int)_budget, loose.Count);
                _budget -= due;
                for (int k = 0; k < due; k++)
                {
                    _cursor = (_cursor + 1) % loose.Count;
                    var p = loose[_cursor];
                    if (p != null && p.Cue == LootCue.Level.On) { Emit(p.transform.position, eye); n++; }
                }
            }
            else _budget = 0f;

            _focusTimer -= dt;
            if (focused != null && focused.Cue == LootCue.Level.Focus && _focusTimer <= 0f)
            {
                _focusTimer = focusPeriod;
                Emit(focused.transform.position, eye);
                n++;
            }
            return n;
        }

        /// <summary>0 for loot within <see cref="nearDistance"/> of the viewer, 1 from <see cref="farDistance"/> on.</summary>
        public float FarBoost(Vector3 at, Vector3? eye) =>
            eye.HasValue ? Mathf.Clamp01((Vector3.Distance(at, eye.Value) - nearDistance) / Mathf.Max(0.01f, farDistance - nearDistance)) : 0f;

        void Emit(Vector3 at, Vector3? eye)
        {
            // Hashed jitter, no RNG stream (cosmetic, and gameplay streams must not move).
            _seq++;
            float a = _seq * 2.39996f, j = Frac(_seq * 0.618034f);
            float far = FarBoost(at, eye);
            // Night-6 playtest: dimmer and a little smaller while the timer runs, the full glint in overtime.
            float strength = LootCue.Strength;
            float sizeScale = Mathf.Lerp(MinSizeScale, 1f, strength);
            var hc = haloColor;
            hc.a = Mathf.Lerp(haloColor.a, farHaloAlpha, far) * strength;
            var halo = new ParticleSystem.EmitParams
            {
                position = at + Vector3.up * 0.12f,
                velocity = Vector3.zero,
                startSize = haloSize * sizeScale * Mathf.Lerp(1f, farHaloScale, far) * (0.85f + 0.3f * j),
                startLifetime = 1.4f,
                startColor = hc,
                applyShapeToPosition = false,
            };
            glints.Emit(halo, 1);
            var mc = moteColor;
            mc.a = Mathf.Lerp(moteColor.a, 1f, far) * strength;
            var mote = new ParticleSystem.EmitParams
            {
                position = at + new Vector3(Mathf.Cos(a) * 0.12f, 0.1f, Mathf.Sin(a) * 0.12f),
                velocity = new Vector3(Mathf.Cos(a) * 0.05f, 0.32f + 0.12f * j, Mathf.Sin(a) * 0.05f),
                startSize = moteSize * sizeScale * Mathf.Lerp(1f, farMoteScale, far) * (0.8f + 0.4f * j),
                startLifetime = 1.2f + 0.4f * j,
                startColor = mc,
                applyShapeToPosition = false,
            };
            glints.Emit(mote, 1);
        }

        static float Frac(float x) => x - Mathf.Floor(x);
    }
}
