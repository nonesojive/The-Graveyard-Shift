using System.Collections.Generic;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// The Grasp's look (piece 2, Task 8, from the spike): faint ghostly strands reach out from your hand to each piece of
    /// loot the Grasp is drawing in, with a mote or two drifting off the loot toward you. A look only: what flies, what it
    /// costs and when it stops are <see cref="PlayerVerbs.Pull"/>'s. Everything it shows comes from the player's
    /// <see cref="CarryLook"/> asset; the materials are the Spellbook's additive glow ones, so it adds no lights. One
    /// component on the player, wired by <c>GreyboxSetup</c>. It allocates nothing once its strands exist, and keeps no
    /// static state.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class GraspWisps : MonoBehaviour
    {
        [SerializeField] CarryLook look;

        const int Points = 16;

        PlayerVerbs _verbs;
        Camera _cam;
        Material _wispMat, _moteMat;
        Texture2D _soft;
        ParticleSystem _motes;
        CarryLook _look;
        readonly List<LineRenderer> _lines = new();
        readonly Dictionary<LootPickup, float> _reachStart = new();
        readonly List<LootPickup> _gone = new();
        readonly Vector3[] _pts = new Vector3[Points];
        readonly Gradient _gradient = new();
        readonly GradientColorKey[] _colorKeys = new GradientColorKey[2];
        readonly GradientAlphaKey[] _alphaKeys = new GradientAlphaKey[4];
        uint _noise = 2463534242u;

        /// <summary>Strands drawn this frame (tests; 0 when the Grasp is not drawing anything in).</summary>
        public int ActiveStrands { get; private set; }

        void Start()
        {
            _verbs = GetComponent<PlayerVerbs>();
            _cam = GetComponentInChildren<Camera>();
            _look = look != null ? look : ScriptableObject.CreateInstance<CarryLook>();
            var book = GetComponent<Spellbook>();
            var glow = book != null ? book.GlowMaterial : null;
            var hot = book != null ? book.HotMaterial : null;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            _soft = SoftStrip();
            _wispMat = glow != null ? new Material(glow) : new Material(shader);
            _wispMat.SetTexture("_BaseMap", _soft);
            _wispMat.SetColor("_BaseColor", Color.white);
            _moteMat = hot != null ? hot : _wispMat;
            _motes = MakeMotes("GraspMotes", transform, true, 200, _look.green, _moteMat);
        }

        void OnDestroy()
        {
            if (_wispMat != null) Destroy(_wispMat);
            if (_soft != null) Destroy(_soft);
        }

        void LateUpdate()
        {
            if (_verbs == null || _cam == null) return;
            var pulling = _verbs.Pulling;
            int used = 0;
            if (_look.wispsOn && _verbs.IsPulling && pulling.Count > 0)
            {
                var hand = _verbs.GraspHand;
                float now = Time.time;
                int strands = Mathf.Max(1, _look.wispStrands);
                for (int i = 0; i < pulling.Count; i++)
                {
                    var p = pulling[i];
                    if (p == null) continue;
                    if (!_reachStart.TryGetValue(p, out float t0)) { t0 = now; _reachStart[p] = t0; }
                    float reach = _look.wispReachSeconds > 0f ? Mathf.Clamp01((now - t0) / _look.wispReachSeconds) : 1f;
                    var to = p.transform.position + Vector3.up * 0.1f;
                    for (int s = 0; s < strands; s++)
                        DrawStrand(Line(used++), hand, to, reach, i * 1.7f + s * 2.9f, s);
                    // A faint mote or two off the loot, drifting toward you.
                    if (reach >= 1f && Noise01() < Time.deltaTime * 14f) EmitMote(to, (hand - to).normalized * 0.6f);
                }
            }
            ActiveStrands = used;
            for (int i = used; i < _lines.Count; i++) if (_lines[i].enabled) _lines[i].enabled = false;
            Forget(pulling);
        }

        // Forget loot no longer being drawn in, so a second grab reaches out again.
        void Forget(IReadOnlyList<LootPickup> pulling)
        {
            if (_reachStart.Count == 0) return;
            _gone.Clear();
            foreach (var kv in _reachStart)
            {
                bool still = false;
                if (_verbs.IsPulling) for (int i = 0; i < pulling.Count && !still; i++) still = ReferenceEquals(pulling[i], kv.Key);
                if (!still) _gone.Add(kv.Key);
            }
            for (int i = 0; i < _gone.Count; i++) _reachStart.Remove(_gone[i]);
        }

        void DrawStrand(LineRenderer lr, Vector3 from, Vector3 to, float reach, float phase, int strand)
        {
            var dir = to - from;
            float len = dir.magnitude;
            if (len < 0.01f) { lr.enabled = false; return; }
            var fwd = dir / len;
            var side = Vector3.Cross(fwd, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(fwd, Vector3.right);
            side.Normalize();
            var upv = Vector3.Cross(side, fwd);
            float t = Time.time;
            float sign = strand % 2 == 0 ? 1f : -1f;
            float wave = _look.wispWave;
            for (int i = 0; i < Points; i++)
            {
                float s = i / (float)(Points - 1) * reach;            // the strand reaches out from the hand
                float env = Mathf.Sin(Mathf.Clamp01(s / Mathf.Max(0.01f, reach)) * Mathf.PI); // pinned at both ends
                float a = Mathf.Sin(s * 9f - t * 7f * sign + phase);
                float b = Mathf.Cos(s * 6f + t * 5f + phase * 1.3f);
                _pts[i] = from + dir * s + (side * a * sign + upv * b * 0.7f) * wave * env * Mathf.Min(1f, len * 0.4f);
            }
            lr.positionCount = Points;
            lr.SetPositions(_pts);
            lr.widthMultiplier = _look.wispWidth;
            float al = _look.wispAlpha * (0.8f + 0.2f * Mathf.Sin(t * 11f + phase));
            _colorKeys[0] = new GradientColorKey(_look.green, 0f);
            _colorKeys[1] = new GradientColorKey(new Color(0.7f, 1f, 0.8f), 1f);
            _alphaKeys[0] = new GradientAlphaKey(0f, 0f);
            _alphaKeys[1] = new GradientAlphaKey(al, 0.25f);
            _alphaKeys[2] = new GradientAlphaKey(al * 0.8f, 0.8f);
            _alphaKeys[3] = new GradientAlphaKey(al * 0.3f, 1f);
            _gradient.SetKeys(_colorKeys, _alphaKeys);
            lr.colorGradient = _gradient;
            lr.enabled = true;
        }

        LineRenderer Line(int i)
        {
            while (_lines.Count <= i)
            {
                var go = new GameObject("GraspWisp");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.sharedMaterial = _wispMat;
                lr.textureMode = LineTextureMode.Stretch;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.25f));
                lr.enabled = false;
                _lines.Add(lr);
            }
            return _lines[i];
        }

        void EmitMote(Vector3 at, Vector3 velocity)
        {
            var e = new ParticleSystem.EmitParams
            {
                position = at + Spread(0.08f),
                velocity = velocity + Spread(0.15f),
                applyShapeToPosition = false,
            };
            _motes.Emit(e, 1);
        }

        // Looks only, so a private xorshift rather than any game random stream (and no UnityEngine.Random in gameplay code).
        float Noise01()
        {
            _noise ^= _noise << 13; _noise ^= _noise >> 17; _noise ^= _noise << 5;
            return (_noise & 0xFFFFFF) / (float)0x1000000;
        }

        Vector3 Spread(float r) => new Vector3(Noise01() - 0.5f, Noise01() - 0.5f, Noise01() - 0.5f) * (2f * r);

        /// <summary>
        /// A mote emitter: tiny additive specks that fade in and out. Shared with <see cref="CarryOrb"/>. In world space it
        /// is fed by <c>Emit</c> and plays at once; otherwise it is the caller's to start.
        /// </summary>
        internal static ParticleSystem MakeMotes(string name, Transform parent, bool world, int max, Color colour, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.startColor = colour;
            main.maxParticles = max;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = material;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            if (world) ps.Play();
            return ps;
        }

        /// <summary>A strip that is soft across its width (v) and even along it (u), for the strands.</summary>
        static Texture2D SoftStrip()
        {
            const int H = 32;
            var tex = new Texture2D(4, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "WispSoft" };
            for (int y = 0; y < H; y++)
            {
                float v = (y + 0.5f) / H;
                float a = Mathf.Pow(Mathf.Sin(v * Mathf.PI), 2f);
                for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }
    }
}
