using UnityEngine;

namespace GraveyardShift.Gameplay.Smelting
{
    /// <summary>
    /// A fresh ingot out of the smelter glows hot orange and cools to its normal look over <see cref="fadeSeconds"/>
    /// (critic pass 16: "you made something valuable", and easy to find as it lands). On the ingot's loot wrapper
    /// (PF_LootSet_IronIngot), disabled: only <see cref="Smelter"/> heats it (<see cref="Heat"/>), so an ingot from any
    /// other path starts cold. Drives _EmissionColor through a MaterialPropertyBlock and clears the block once cold
    /// (so the SRP batcher takes the renderer back). LootPickup pools its pickups and keeps the visual for the same
    /// loot: deactivating it (pooling) cools it at once, so a reused ingot never comes back warm.
    /// </summary>
    public sealed class HotIngot : MonoBehaviour
    {
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Seconds from fresh out of the smelter to its normal look.")]
        [SerializeField, Min(0.1f)] float fadeSeconds = 4f;
        [Tooltip("Emission at its hottest (HDR, so bloom catches it).")]
        // #FF8A2A-ish on screen (renders ~#EF8022): red far past bloom's threshold (0.8) even after the base tint, so
        // the bar gets a halo (~35 px at 1.6 m in the review shot). Going higher (4.5) only turned it yellower
        // (tonemapping) without a bigger halo; green kept at ~1/8 of red so it stays orange.
        [SerializeField, ColorUsage(false, true)] Color hotEmission = new(3.4f, 0.42f, 0.04f, 1f);
        [Tooltip("Tint over the steel while hot (its cool blue base otherwise turns the glow pink).")]
        [SerializeField] Color hotTint = new(1f, 0.55f, 0.3f, 1f);

        Renderer[] _renderers;
        Color[] _cold, _tint;
        MaterialPropertyBlock _block;
        float _t;

        public float FadeSeconds { get => fadeSeconds; set => fadeSeconds = Mathf.Max(0.1f, value); }
        /// <summary>1 fresh out of the smelter, 0 cold.</summary>
        public float Heat01 { get; private set; }
        public bool IsHot => Heat01 > 0f;

        /// <summary>Fresh out of the smelter: full heat now, cooling from here.</summary>
        public void Heat()
        {
            Cache();
            _t = 0f;
            Heat01 = 1f;
            Apply();
            enabled = true;
        }

        void Update()
        {
            _t += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(_t / fadeSeconds);
            Heat01 = k;
            if (k <= 0f) { Cool(); return; }
            Apply();
        }

        // Pooled (LootPickup.Release deactivates it) or destroyed: cold at once.
        void OnDisable() => Cool();

        /// <summary>Back to its normal look: no property block, not ticking.</summary>
        public void Cool()
        {
            Heat01 = 0f;
            if (_renderers != null)
                foreach (var r in _renderers)
                    if (r != null) r.SetPropertyBlock(null);
            if (enabled) enabled = false;
        }

        void Cache()
        {
            if (_renderers != null) return;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _cold = new Color[_renderers.Length];
            _tint = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                var m = _renderers[i].sharedMaterial;
                _cold[i] = m != null && m.HasProperty(EmissionId) ? m.GetColor(EmissionId) : Color.black;
                _tint[i] = m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
            }
            _block = new MaterialPropertyBlock();
        }

        void Apply()
        {
            // Eased: white-hot orange for the first moments, then it dims faster toward the end.
            float k = Heat01 * Heat01 * (3f - 2f * Heat01);
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(EmissionId, Color.Lerp(_cold[i], hotEmission, k));
                _block.SetColor(BaseColorId, Color.Lerp(_tint[i], _tint[i] * hotTint, k));
                r.SetPropertyBlock(_block);
            }
        }
    }
}
