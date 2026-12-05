using System.Collections.Generic;
using GraveyardShift.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// What the Spellbook draws while a spell charges (the spike's ring, no lights): a spinning rune decal lying on the
    /// ground at the ring's centre, motes rising off its edge, and a small glowing marker above every target the cast
    /// would take right now. Additive particle materials only. Nothing here allocates while it runs once the marker
    /// pool has grown to the biggest cast seen.
    /// </summary>
    public sealed class ChargeRing : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        Transform _ring;
        Material _ringMat;
        ParticleSystem _motes;
        Material _markerMat;
        Texture2D _dot;
        readonly List<Transform> _markers = new();
        bool _active;
        float _spin;

        /// <summary>The rune decal is drawn at this scale (the diameter is twice the ring's radius).</summary>
        public float Diameter => _ring != null ? _ring.localScale.x : 0f;
        public bool Active => _active;
        /// <summary>Markers shown right now.</summary>
        public int MarkersShown { get; private set; }

        /// <param name="glow">An additive particle material (M_Vfx_Glow).</param>
        /// <param name="hot">The HDR additive material for motes and markers (M_Vfx_GlowHot).</param>
        /// <param name="rune">The rune texture.</param>
        public void Init(Material glow, Material hot, Texture2D rune)
        {
            if (_ring != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "RuneRing";
            Destroy(q.GetComponent<Collider>());
            _ring = q.transform;
            _ring.SetParent(transform, false);
            _ring.rotation = Quaternion.Euler(90f, 0f, 0f);
            _ringMat = glow != null ? new Material(glow) : new Material(shader);
            if (rune != null) _ringMat.SetTexture(BaseMap, rune);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = _ringMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            var go = new GameObject("RingMotes");
            go.transform.SetParent(transform, false);
            _motes = go.AddComponent<ParticleSystem>();
            _motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _motes.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = new Color(0.45f, 1f, 0.55f, 1f);
            main.maxParticles = 300;
            var shape = _motes.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = _motes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = _motes.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = hot != null ? hot : _ringMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;

            // Markers: a soft dot, drawn with the hot additive material.
            _dot = MakeDot();
            _markerMat = hot != null ? new Material(hot) : new Material(shader);
            _markerMat.SetTexture(BaseMap, _dot);

            _ring.gameObject.SetActive(false);
        }

        static Texture2D MakeDot()
        {
            const int n = 32;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "ChargeMarkerDot", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a *= a;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply(false, true);
            return t;
        }

        public void Begin(Vector3 centre)
        {
            if (_ring == null) return;
            _active = true;
            _ring.gameObject.SetActive(true);
            _ring.position = centre + Vector3.up * 0.06f;
            _motes.Clear();
            _motes.Play();
        }

        /// <summary>One frame of the ring: where it lies, how big, how charged (0..1), and the look's colour and brightness.</summary>
        public void Tick(float dt, Vector3 centre, float radius, float charge, SpellLook look, float time)
        {
            if (!_active || _ring == null) return;
            var at = centre + Vector3.up * 0.06f;
            _ring.position = at;
            _ring.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            _spin += (40f + 160f * charge) * dt;
            _ring.rotation = Quaternion.Euler(90f, 0f, _spin);
            float full = charge >= 1f ? 1f + Mathf.Sin(time * 10f) * 0.25f : 1f;
            float bright = look != null ? look.ringBrightness : 1f;
            float a = Mathf.Lerp(0.35f, 0.9f, charge) * full * bright;
            var c = look != null ? look.green : new Color(0.45f, 1f, 0.55f, 1f);
            _ringMat.SetColor(BaseColor, new Color(c.r * a, c.g * a, c.b * a, a));
            _motes.transform.position = at;
            var shape = _motes.shape;
            shape.radius = radius;
            var em = _motes.emission;
            em.rateOverTime = Mathf.Lerp(20f, 120f, charge) * Mathf.Clamp01(radius / 6f);
        }

        /// <summary>Puts a marker above each of the first <paramref name="count"/> targets (the rest are hidden), turned to the camera.</summary>
        public void SetMarkers(IReadOnlyList<IWorkTarget> targets, int count, Camera cam, SpellLook look)
        {
            if (_markerMat == null) return;
            while (_markers.Count < count) _markers.Add(MakeMarker());
            var c = look != null ? look.pale : new Color(0.8f, 1f, 0.75f, 1f);
            _markerMat.SetColor(BaseColor, new Color(c.r, c.g, c.b, 1f));
            Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (int i = 0; i < _markers.Count; i++)
            {
                bool on = i < count && targets[i] != null && (targets[i] as Object) != null;
                var m = _markers[i];
                if (m.gameObject.activeSelf != on) m.gameObject.SetActive(on);
                if (!on) continue;
                m.position = targets[i].transform.position + Vector3.up * 2f;
                m.rotation = face;
            }
            MarkersShown = Mathf.Min(count, _markers.Count);
        }

        Transform MakeMarker()
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "TargetMarker";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            q.transform.localScale = Vector3.one * 0.45f;
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = _markerMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            q.SetActive(false);
            return q.transform;
        }

        /// <summary>Hides the ring and markers. A release bursts a few motes first.</summary>
        public void End(bool burst, float charge)
        {
            if (!_active) return;
            _active = false;
            if (burst && _motes != null) _motes.Emit(Mathf.RoundToInt(30 + 60 * charge));
            if (_ring != null) _ring.gameObject.SetActive(false);
            if (_motes != null) _motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            for (int i = 0; i < _markers.Count; i++) if (_markers[i].gameObject.activeSelf) _markers[i].gameObject.SetActive(false);
            MarkersShown = 0;
        }
    }
}
