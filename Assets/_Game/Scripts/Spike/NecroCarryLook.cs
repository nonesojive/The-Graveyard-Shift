// SPIKE (necro powers, 2026-12-03): throwaway code to feel the look before the real design. Not for merging.
using System.Collections.Generic;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Spike
{
    /// <summary>
    /// Two looks for the player (owner, 2026-12-03):
    /// - the Grasp: faint ghostly wisps reach out from your hand to each piece of loot it is drawing in;
    /// - carrying: instead of a stack in your arms, what you carry hovers and swirls round in a ball of faint necro energy.
    /// Looks only: the stack, its slots, pick-up, toss and set-down are the game's own. Added by <see cref="NecroPowers"/>.
    /// </summary>
    public sealed class NecroCarryLook : MonoBehaviour
    {
        // ───────── tuning (the panel edits them live) ─────────
        public static bool WispsOn = true;
        public static float WispAlpha = 0.35f;
        public static float WispWidth = 0.035f;
        public static float WispWave = 0.12f;     // how far the strands writhe off the straight line (m)
        public static float WispReachSeconds = 0.25f;
        public static int WispStrands = 2;        // per piece of loot

        public static bool OrbOn = true;
        public static Vector3 OrbOffset = new(0.4f, -0.4f, 1.35f); // camera space; a little right of centre (owner, 2026-12-03)
        public static float OrbRadius = 0.32f;
        public static float OrbSpin = 70f;        // degrees a second round the ball
        public static float OrbItemScale = 1f;    // x the stack's own carried scale: 1 = the size they had in the stack
        public static float OrbGlowAlpha = 0.16f;
        public static float OrbMotes = 18f;       // motes a second

        public static void ResetDefaults()
        {
            WispsOn = true; WispAlpha = 0.35f; WispWidth = 0.035f; WispWave = 0.12f; WispReachSeconds = 0.25f; WispStrands = 2;
            OrbOn = true; OrbOffset = new Vector3(0.4f, -0.4f, 1.35f); OrbRadius = 0.32f; OrbSpin = 70f; OrbItemScale = 1f;
            OrbGlowAlpha = 0.16f; OrbMotes = 18f;
        }

        float StackScale = 0.55f; // the player's CarryStack.carriedScale, read in Init (SPIKE: by reflection)
        const int Points = 16;
        static readonly Color Green = new(0.45f, 1f, 0.6f, 1f);

        PlayerVerbs _verbs;
        CarryStack _carry;
        Camera _cam;
        Material _wispMat, _orbMat;
        Texture2D _soft;
        readonly List<LineRenderer> _lines = new();
        readonly Dictionary<LootPickup, float> _reachStart = new();
        readonly List<LootPickup> _gone = new();
        ParticleSystem _wispMotes, _orbMotes;
        Transform _orb;
        readonly Vector3[] _pts = new Vector3[Points];

        public void Init(PlayerVerbs verbs, Camera cam)
        {
            _verbs = verbs;
            _cam = cam;
            _carry = verbs != null ? verbs.GetComponentInChildren<CarryStack>() : null;
            if (_carry == null && verbs != null) _carry = verbs.GetComponentInParent<CarryStack>();
            var f = typeof(CarryStack).GetField("carriedScale", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (_carry != null && f != null) StackScale = (float)f.GetValue(_carry);
            _soft = SoftStrip();
            var glow = SpikeAssets.Glow;
            _wispMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _wispMat.SetTexture("_BaseMap", _soft);
            _wispMat.SetColor("_BaseColor", Color.white);
            _orbMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _wispMotes = Motes("GraspMotes", transform, true, 200);
            BuildOrb();
        }

        void OnDestroy()
        {
            if (_wispMat != null) Destroy(_wispMat);
            if (_orbMat != null) Destroy(_orbMat);
            if (_soft != null) Destroy(_soft);
        }

        void LateUpdate()
        {
            if (_verbs == null || _cam == null) return;
            TickWisps();
            TickOrb();
        }

        // ───────────────────────────── the Grasp's wisps ─────────────────────────────

        void TickWisps()
        {
            var pulling = _verbs.Pulling;
            int used = 0;
            if (WispsOn && _verbs.IsPulling && pulling.Count > 0)
            {
                var ct = _cam.transform;
                var hand = ct.position + ct.forward * 0.7f - ct.up * 0.35f; // where the Grasp draws loot to (PlayerVerbs.Pull)
                float now = Time.time;
                for (int i = 0; i < pulling.Count; i++)
                {
                    var p = pulling[i];
                    if (p == null) continue;
                    if (!_reachStart.TryGetValue(p, out float t0)) { t0 = now; _reachStart[p] = t0; }
                    float reach = WispReachSeconds > 0f ? Mathf.Clamp01((now - t0) / WispReachSeconds) : 1f;
                    var to = p.transform.position + Vector3.up * 0.1f;
                    for (int s = 0; s < Mathf.Max(1, WispStrands); s++)
                        DrawStrand(Line(used++), hand, to, reach, i * 1.7f + s * 2.9f, s);
                    // A faint mote or two off the loot, drifting toward you.
                    if (reach >= 1f && Random.value < Time.deltaTime * 14f) EmitMote(_wispMotes, to, (hand - to).normalized * 0.6f);
                }
            }
            for (int i = used; i < _lines.Count; i++) if (_lines[i].enabled) _lines[i].enabled = false;
            // Forget loot no longer being drawn in, so a second grab reaches out again.
            if (_reachStart.Count > 0)
            {
                _gone.Clear();
                foreach (var kv in _reachStart)
                {
                    bool still = false;
                    if (_verbs.IsPulling) for (int i = 0; i < pulling.Count && !still; i++) still = ReferenceEquals(pulling[i], kv.Key);
                    if (!still) _gone.Add(kv.Key);
                }
                foreach (var g in _gone) _reachStart.Remove(g);
            }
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
            for (int i = 0; i < Points; i++)
            {
                float s = i / (float)(Points - 1) * reach;            // the strand reaches out from the hand
                float env = Mathf.Sin(Mathf.Clamp01(s / Mathf.Max(0.01f, reach)) * Mathf.PI); // pinned at both ends
                float a = Mathf.Sin(s * 9f - t * 7f * sign + phase);
                float b = Mathf.Cos(s * 6f + t * 5f + phase * 1.3f);
                _pts[i] = from + dir * s + (side * a * sign + upv * b * 0.7f) * WispWave * env * Mathf.Min(1f, len * 0.4f);
            }
            lr.positionCount = Points;
            lr.SetPositions(_pts);
            lr.widthMultiplier = WispWidth;
            float al = WispAlpha * (0.8f + 0.2f * Mathf.Sin(t * 11f + phase));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Green, 0f), new GradientColorKey(new Color(0.7f, 1f, 0.8f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(al, 0.25f), new GradientAlphaKey(al * 0.8f, 0.8f), new GradientAlphaKey(al * 0.3f, 1f) });
            lr.colorGradient = g;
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

        // ───────────────────────────── the carry orb ─────────────────────────────

        void BuildOrb()
        {
            _orb = new GameObject("CarryOrb").transform;
            _orb.SetParent(transform, false);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Glow";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(_orb, false);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = _orbMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _orbMotes = Motes("OrbMotes", _orb, false, 120);
            var shape = _orbMotes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radiusThickness = 0.2f;
            var vel = _orbMotes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0.4f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(2.2f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0.3f);
            vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
            _orb.gameObject.SetActive(false);
        }

        void TickOrb()
        {
            var items = _carry != null ? _carry.Carried : null;
            int n = items != null ? items.Count : 0;
            if (!OrbOn || n == 0)
            {
                if (_orb.gameObject.activeSelf) _orb.gameObject.SetActive(false);
                return;
            }
            if (!_orb.gameObject.activeSelf) { _orb.gameObject.SetActive(true); _orbMotes.Clear(); _orbMotes.Play(); }

            var ct = _cam.transform;
            float t = Time.time;
            var centre = ct.TransformPoint(OrbOffset) + ct.up * Mathf.Sin(t * 1.7f) * 0.015f;
            float radius = OrbRadius * (n == 1 ? 0.25f : Mathf.Lerp(0.75f, 1.15f, Mathf.Clamp01((n - 2) / 6f)));
            _orb.SetPositionAndRotation(centre, ct.rotation);
            var glow = _orb.GetChild(0);
            glow.localScale = Vector3.one * (radius + 0.12f) * 2.6f;
            glow.localRotation = Quaternion.Euler(0f, 0f, t * 12f);
            float pulse = 1f + Mathf.Sin(t * 2.3f) * 0.15f;
            var c = Green * OrbGlowAlpha * pulse;
            _orbMat.SetColor("_BaseColor", new Color(c.r, c.g, c.b, OrbGlowAlpha * pulse));
            var shape = _orbMotes.shape;
            shape.radius = radius + 0.05f;
            var em = _orbMotes.emission;
            em.rateOverTime = OrbMotes;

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
                float ang = (t * OrbSpin * (1f + 0.12f * (i % 3)) + i * 360f / n) * Mathf.Deg2Rad;
                var local = (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * radius + axis * Mathf.Sin(t * 2f + i) * 0.02f;
                p.transform.position = centre + ct.rotation * local;
                p.transform.rotation = ct.rotation * Quaternion.Euler(t * 25f + i * 47f, t * 40f + i * 83f, i * 31f);
                // Same size as in the old stack (owner, 2026-12-03); the slider scales from there.
                p.transform.localScale = Vector3.one * (StackScale * OrbItemScale);
            }
        }

        // ───────────────────────────── helpers ─────────────────────────────

        ParticleSystem Motes(string name, Transform parent, bool world, int max)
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
            main.startColor = Green;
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
            pr.sharedMaterial = SpikeAssets.Hot != null ? SpikeAssets.Hot : _wispMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            if (world) ps.Play();
            return ps;
        }

        static void EmitMote(ParticleSystem ps, Vector3 at, Vector3 velocity)
        {
            var e = new ParticleSystem.EmitParams { position = at + Random.insideUnitSphere * 0.08f, velocity = velocity + Random.insideUnitSphere * 0.15f, applyShapeToPosition = false };
            ps.Emit(e, 1);
        }

        /// <summary>A strip that is soft across its width (v) and even along it (u), for the wisp lines.</summary>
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
