// SPIKE (necro powers, 2026-12-02): throwaway code to feel the powers. Not for merging.
using System.Collections.Generic;
using System.Reflection;
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Spike
{
    /// <summary>
    /// A spectral tool: green necro magic swirls over its target, the swirl's motes fly onto the shape of the tool and
    /// it appears, ghostly, then works the target by itself with wisps and motes dancing round it, and when the work
    /// is done it rises and comes apart into motes. The Spectral Shovel digs graves (stab, pry, fling); the Spectral
    /// Axe chops wood (wind back, swing into the trunk, pull out). Every number is in its <see cref="SpellTuning"/>,
    /// edited live by the spike's panel.
    /// </summary>
    public sealed class SpectralTool : MonoBehaviour
    {
        public static readonly List<SpectralTool> All = new();

        enum Phase { Gather, Morph, Work, Finish }

        IWorkTarget _target;
        Object _targetObject;
        SpellTuning T;
        bool _axe, _pick, _beside; // beside: the tool works the target from the caster's side (axe, pick)
        float _rockTop;             // pick: the top of the ore pile, world y
        Phase _phase;
        float _t, _u;
        int _spot;
        bool _struck, _flung, _doneAfterStroke;
        Vector3 _hover, _side;
        Transform _pivot, _orient, _wispRoot, _rune, _core;
        Renderer[] _renderers;
        Material _ghostMat, _runeMat, _coreMat;
        ParticleSystem _swirl, _wisps, _motes;
        Vector3 _tipPivot;              // shovel: the blade tip, pivot space
        Vector3 _gripPivot, _headPivot; // axe: the handle's end and the head, pivot space
        Vector3[] _shape;
        ParticleSystem.Particle[] _buf;
        Vector3[] _from;
        int _morphCount;
        Vector3 _blendFromPos;
        Quaternion _blendFromRot;
        float _blendT = 1f, _spinDeg;

        public IWorkTarget Target => _target;
        public SpellTuning Tuning => T;
        bool TargetAlive => _targetObject != null && _target != null && _target.IsWorkable;

        // ───────────────────────────── launch ─────────────────────────────

        /// <param name="viewFrom">Where the caster stands: the axe works the trunk from that side.</param>
        public static SpectralTool Launch(IWorkTarget target, SpellTuning tuning, GameObject modelSource, Vector3 viewFrom)
        {
            var go = new GameObject("Spectral" + tuning.Name.Replace(" ", "") + " (" + target.Label + ")");
            var d = go.AddComponent<SpectralTool>();
            d.Build(target, tuning, modelSource, viewFrom);
            All.Add(d);
            return d;
        }

        void Build(IWorkTarget target, SpellTuning tuning, GameObject modelSource, Vector3 viewFrom)
        {
            _target = target;
            _targetObject = target as Object;
            T = tuning;
            _axe = tuning.Kind == WorkKind.Wood;
            _pick = tuning.Kind == WorkKind.Metal;
            _beside = _axe || _pick;
            Claim(true);
            var tp = target.transform.position;
            transform.position = tp;
            _side = viewFrom - tp;
            _side.y = 0f;
            _side = _side.sqrMagnitude > 0.01f ? _side.normalized : Vector3.back;
            _rockTop = tp.y + 0.9f;
            if (_pick && _targetObject is Component tc)
            {
                bool any = false;
                foreach (var col in tc.GetComponentsInChildren<Collider>())
                    if (col.enabled && !col.isTrigger) { _rockTop = any ? Mathf.Max(_rockTop, col.bounds.max.y) : col.bounds.max.y; any = true; }
            }
            _hover = _beside ? tp + _side * (TrunkRadius + 0.9f) + Vector3.up * T.HoverHeight : tp + Vector3.up * T.HoverHeight;

            var glow = SpikeAssets.Glow;
            var hot = SpikeAssets.Hot;

            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            _pivot.position = _hover;
            _pivot.rotation = _beside ? Quaternion.LookRotation(-_side) : target.transform.rotation;
            _orient = new GameObject("Orient").transform;
            _orient.SetParent(_pivot, false);
            _orient.localRotation = Quaternion.Euler(T.OrientX, T.OrientY, T.OrientZ);
            _ghostMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _ghostMat.SetTexture("_BaseMap", Texture2D.whiteTexture);
            BuildModel(modelSource);
            SetGhost(0f);
            SampleShape();
            MeasureModel();

            if (SpikeAssets.Rune != null && glow != null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Rune";
                Destroy(q.GetComponent<Collider>());
                _rune = q.transform;
                _rune.SetParent(transform, false);
                _rune.position = tp + Vector3.up * 0.04f;
                _rune.rotation = Quaternion.Euler(90f, 0f, 0f);
                _rune.localScale = Vector3.one * T.RuneSize;
                _runeMat = new Material(glow);
                _runeMat.SetTexture("_BaseMap", SpikeAssets.Rune);
                var rr = q.GetComponent<Renderer>();
                rr.sharedMaterial = _runeMat;
                rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                SetColour(_runeMat, SpellTuning.Green, 0f);
            }
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Core";
                Destroy(q.GetComponent<Collider>());
                _core = q.transform;
                _core.SetParent(transform, false);
                _core.position = _hover;
                _core.localScale = Vector3.zero;
                _coreMat = new Material(hot != null ? hot : _ghostMat);
                var cr = q.GetComponent<Renderer>();
                cr.sharedMaterial = _coreMat;
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _swirl = MakeSwirl(hot != null ? hot : glow);
            _wispRoot = new GameObject("WispRoot").transform;
            _wispRoot.SetParent(transform, false);
            _wispRoot.position = _hover;
            _wisps = MakeWisps(_wispRoot, hot != null ? hot : glow);
            _motes = MakeMotes(_wispRoot, glow);

            GameAudio.Play(SoundId.GraveSummoned, _hover, 0.7f);
            _phase = Phase.Gather;
            _t = 0f;
        }

        float TrunkRadius => _target is Breakable b ? b.Radius : 0.4f;

        void Claim(bool on)
        {
            if (_targetObject == null) return;
            object by = on ? this : null;
            if (_target is Grave g) { if (on || ReferenceEquals(g.ClaimedBy, this)) g.ClaimedBy = by; }
            else if (_target is Breakable b) { if (on || ReferenceEquals(b.ClaimedBy, this)) b.ClaimedBy = by; }
        }

        void BuildModel(GameObject src)
        {
            if (src != null)
            {
                var copy = Instantiate(src, _orient, false);
                copy.SetActive(true);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                foreach (var tr in copy.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 0;
                foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
                var b = Bounds(copy);
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (size > 0.001f)
                {
                    copy.transform.localScale *= T.ToolSize / size;
                    b = Bounds(copy);
                    copy.transform.position -= b.center - _orient.position;
                }
            }
            else
            {
                Greybox.Primitive(PrimitiveType.Cylinder, _orient, new Vector3(0f, -0.1f, 0f), new Vector3(0.06f, 0.5f, 0.06f), Color.white, false, "Handle");
                Greybox.Primitive(PrimitiveType.Cube, _orient, new Vector3(0f, 0.5f, 0f), new Vector3(0.3f, 0.25f, 0.04f), Color.white, false, "Head");
            }
            _renderers = _orient.GetComponentsInChildren<Renderer>(true);
            foreach (var r in _renderers)
            {
                r.enabled = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = _ghostMat;
                r.sharedMaterials = mats;
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>
        /// Points on the tool (orient space) for the swirl's motes to fly onto: the mesh's vertices when it is readable,
        /// else a sketch from the bounds of each part, thick at the head end (the game's tool meshes are not readable,
        /// and reading one logs an error).
        /// </summary>
        void SampleShape()
        {
            var pts = new List<Vector3>();
            foreach (var r in _renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var v = mesh.vertices;
                int step = Mathf.Max(1, v.Length / 160);
                for (int i = 0; i < v.Length; i += step)
                    pts.Add(_orient.InverseTransformPoint(r.transform.TransformPoint(v[i])));
            }
            if (pts.Count >= 12) { _shape = pts.ToArray(); return; }

            // Sketch: points through each part's own box (in its local axes), so a handle reads as a line and a
            // head as a slab; more points in bigger parts.
            pts.Clear();
            var rng = new System.Random(7);
            float total = 0f;
            foreach (var r in _renderers) total += Mathf.Max(0.001f, r.localBounds.size.magnitude);
            foreach (var r in _renderers)
            {
                var lb = r.localBounds;
                int n = Mathf.Clamp(Mathf.RoundToInt(140f * lb.size.magnitude / Mathf.Max(0.001f, total)), 10, 140);
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector3(
                        lb.min.x + (float)rng.NextDouble() * lb.size.x,
                        lb.min.y + (float)rng.NextDouble() * lb.size.y,
                        lb.min.z + (float)rng.NextDouble() * lb.size.z);
                    pts.Add(_orient.InverseTransformPoint(r.transform.TransformPoint(p)));
                }
            }
            if (pts.Count == 0) pts.Add(Vector3.zero);
            _shape = pts.ToArray();
        }

        /// <summary>The shovel's blade tip (lowest point); the axe's grip and head (its ends along the pivot's forward).</summary>
        void MeasureModel()
        {
            float minY = float.MaxValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in _shape)
            {
                var pv = _pivot.InverseTransformPoint(_orient.TransformPoint(p));
                minY = Mathf.Min(minY, pv.y);
                minZ = Mathf.Min(minZ, pv.z);
                maxZ = Mathf.Max(maxZ, pv.z);
            }
            Vector3 tipSum = Vector3.zero; int tipN = 0;
            foreach (var p in _shape)
            {
                var pv = _pivot.InverseTransformPoint(_orient.TransformPoint(p));
                if (pv.y < minY + 0.12f) { tipSum += pv; tipN++; }
            }
            _tipPivot = tipN > 0 ? tipSum / tipN : new Vector3(0f, minY, 0f);
            _tipPivot.y = minY;
            _gripPivot = new Vector3(0f, 0f, minZ);
            _headPivot = new Vector3(0f, 0f, maxZ);
        }

        // ───────────────────────────── particles ─────────────────────────────

        static ParticleSystem NewSystem(string name, Transform parent, Material mat, bool world)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.playOnAwake = false;
            main.maxParticles = 400;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.trailMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static ParticleSystem.MinMaxGradient FadeInOut()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        ParticleSystem MakeSwirl(Material mat)
        {
            var ps = NewSystem("Swirl", transform, mat, world: true);
            ps.transform.position = _hover;
            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = SpellTuning.Green;
            var em = ps.emission;
            em.rateOverTime = T.SwirlRate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = T.SwirlRadius;
            shape.radiusThickness = 0.3f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(T.SwirlSpin);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            vel.radial = new ParticleSystem.MinMaxCurve(-T.SwirlRadius * 0.5f);
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.25f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInOut();
            var trails = ps.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 0.6f;
            trails.lifetime = 0.22f;
            trails.minVertexDistance = 0.01f;
            trails.worldSpace = true;
            trails.dieWithParticles = true;
            trails.inheritParticleColor = true;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ps.Play();
            return ps;
        }

        ParticleSystem MakeWisps(Transform parent, Material mat)
        {
            var ps = NewSystem("Wisps", parent, mat, world: false);
            var main = ps.main;
            main.loop = false;
            main.duration = 1f;
            main.startLifetime = 10000f;
            main.startSpeed = 0f;
            main.startSize = 0.09f;
            main.startColor = SpellTuning.Green;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = T.WispOrbit;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(T.WispSpeed);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = T.WispDance;
            noise.frequency = 1.3f;
            noise.scrollSpeed = 0.6f;
            noise.damping = true;
            var trails = ps.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1f;
            trails.lifetime = 0.35f;
            trails.minVertexDistance = 0.01f;
            trails.worldSpace = true;
            trails.dieWithParticles = true;
            trails.inheritParticleColor = true;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ps.Play();
            return ps;
        }

        ParticleSystem MakeMotes(Transform parent, Material mat)
        {
            var ps = NewSystem("Motes", parent, mat, world: true);
            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startColor = SpellTuning.Pale;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = T.MoteDance;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.8f;
            noise.damping = true;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInOut();
            ps.Play();
            return ps;
        }

        // ───────────────────────────── update ─────────────────────────────

        void Update()
        {
            if (!TargetAlive && _phase == Phase.Work) BeginFinish();
            if (_targetObject == null && _phase != Phase.Finish) BeginFinish();
            float dt = Time.deltaTime;
            _t += dt;
            _orient.localRotation = Quaternion.Euler(T.OrientX, T.OrientY, T.OrientZ);
            switch (_phase)
            {
                case Phase.Gather: TickGather(); break;
                case Phase.Morph: TickMorph(); break;
                case Phase.Work: TickWork(dt); break;
                case Phase.Finish: TickFinish(); break;
            }
            _wispRoot.position = _pivot.position;
            var em = _motes.emission;
            if (_phase != Phase.Finish)
                em.rateOverTime = _phase == Phase.Work ? T.MoteRate : _phase == Phase.Morph ? T.MoteRate * 0.5f : 0f;
            var n = _motes.noise;
            n.strength = T.MoteDance;
            var wn = _wisps.noise;
            wn.strength = T.WispDance;
            var wv = _wisps.velocityOverLifetime;
            wv.orbitalY = new ParticleSystem.MinMaxCurve(T.WispSpeed);
            var cam = Camera.main;
            if (cam != null && _core != null) _core.rotation = Quaternion.LookRotation(_core.position - cam.transform.position);
        }

        void TickGather()
        {
            float k = T.GatherSeconds > 0f ? Mathf.Clamp01(_t / T.GatherSeconds) : 1f;
            var em = _swirl.emission;
            em.rateOverTime = T.SwirlRate;
            var shape = _swirl.shape;
            shape.radius = T.SwirlRadius * Mathf.Lerp(1.15f, 0.7f, k);
            var vel = _swirl.velocityOverLifetime;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(T.SwirlSpin * Mathf.Lerp(0.6f, 1.4f, k));
            vel.radial = new ParticleSystem.MinMaxCurve(-T.SwirlRadius * 0.5f);
            if (_runeMat != null)
            {
                SetColour(_runeMat, SpellTuning.Green, T.RuneAlpha * Smooth(k));
                _rune.localScale = Vector3.one * T.RuneSize;
                _rune.Rotate(0f, 0f, 40f * Time.deltaTime, Space.Self);
            }
            float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.12f;
            _core.localScale = Vector3.one * T.CoreSize * Smooth(k) * pulse;
            if (k >= 1f) BeginMorph();
        }

        void BeginMorph()
        {
            _phase = Phase.Morph;
            _t = 0f;
            var em = _swirl.emission;
            em.rateOverTime = 0f;
            int max = _swirl.particleCount;
            if (_buf == null || _buf.Length < max) _buf = new ParticleSystem.Particle[Mathf.Max(64, max)];
            _morphCount = _swirl.GetParticles(_buf);
            _from = new Vector3[_morphCount];
            for (int i = 0; i < _morphCount; i++)
            {
                _from[i] = _buf[i].position;
                _buf[i].remainingLifetime = T.MorphSeconds + 0.5f;
                _buf[i].startLifetime = T.MorphSeconds + 0.5f;
                _buf[i].velocity = Vector3.zero;
            }
            _swirl.SetParticles(_buf, _morphCount);
            var vel = _swirl.velocityOverLifetime;
            vel.enabled = false;
            var col = _swirl.colorOverLifetime;
            col.enabled = false;
            _spinDeg = 0f;
        }

        Quaternion RestRotation => _beside ? Quaternion.LookRotation(-_side) : (_targetObject != null ? _target.transform.rotation : _pivot.rotation);

        void TickMorph()
        {
            float k = T.MorphSeconds > 0f ? Mathf.Clamp01(_t / T.MorphSeconds) : 1f;
            _spinDeg += T.MorphSpin * (1f - k) * (1f - k) * Time.deltaTime;
            _pivot.position = _hover;
            _pivot.rotation = RestRotation * Quaternion.Euler(0f, _spinDeg, 0f);
            int n = _swirl.GetParticles(_buf);
            float e = Smooth(k);
            for (int i = 0; i < n && i < _morphCount && _shape.Length > 0; i++)
            {
                var target = _orient.TransformPoint(_shape[(i * 7) % _shape.Length]);
                var p = Vector3.Lerp(_from[i], target, e);
                var off = p - _hover;
                p = _hover + Quaternion.AngleAxis((1f - e) * 140f, Vector3.up) * off;
                _buf[i].position = p;
                _buf[i].velocity = Vector3.zero;
                var c = SpellTuning.Green;
                c.a = 1f - Mathf.Clamp01((k - 0.75f) / 0.25f);
                _buf[i].startColor = c;
            }
            _swirl.SetParticles(_buf, n);
            SetGhost(Smooth(Mathf.Clamp01((k - 0.35f) / 0.65f)));
            float punch = k > 0.85f ? 1f + Mathf.Sin((k - 0.85f) / 0.15f * Mathf.PI) * 0.12f : 1f;
            _pivot.localScale = Vector3.one * punch;
            _core.localScale = Vector3.one * T.CoreSize * (1f - e) * 1.2f;
            if (k >= 1f) BeginWork();
        }

        void BeginWork()
        {
            _phase = Phase.Work;
            _t = 0f;
            _swirl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _core.localScale = Vector3.zero;
            _pivot.localScale = Vector3.one;
            _wisps.Emit(Mathf.Clamp(T.WispCount, 0, 12));
            _motes.Emit(T.MoteBurst);
            GameAudio.Play(SoundId.GraspCatch, _hover, 0.8f);
            _u = T.StartStrokeAt;
            _struck = _flung = false;
            _blendFromPos = _pivot.position;
            _blendFromRot = _pivot.rotation;
            _blendT = 0f;
        }

        void TickWork(float dt)
        {
            if (!TargetAlive) { BeginFinish(); return; }
            SetGhost(1f);
            if (_runeMat != null)
            {
                SetColour(_runeMat, SpellTuning.Green, T.RuneAlpha * T.RuneWorkFactor);
                _rune.Rotate(0f, 0f, 20f * dt, Space.Self);
            }
            _u += dt * Mathf.Max(0.05f, T.StrokeRate);
            if (_u >= 1f)
            {
                _u -= 1f;
                _struck = _flung = false;
                _spot++;
                if (_doneAfterStroke) { BeginFinish(); return; }
            }
            Vector3 hit, pos;
            Quaternion rot;
            if (_axe) ChopPose(_u, out hit, out pos, out rot);
            else if (_pick) PickPose(_u, out hit, out pos, out rot);
            else
            {
                DigPose(_u, out hit, out rot);
                pos = hit - rot * _tipPivot;
            }
            if (_blendT < 1f)
            {
                _blendT = Mathf.Min(1f, _blendT + dt / Mathf.Max(0.01f, T.BlendSeconds));
                float b = Smooth(_blendT);
                pos = Vector3.Lerp(_blendFromPos, pos, b);
                rot = Quaternion.Slerp(_blendFromRot, rot, b);
            }
            _pivot.SetPositionAndRotation(pos, rot);

            if (!_struck && _u >= T.ImpactAt) { _struck = true; Impact(hit); }
            if (!_flung && _u >= T.Beat4) { _flung = true; if (!_beside) Fling(hit); }
        }

        /// <summary>
        /// The shovel, phase 0..1: lift and cock back, stab down, hold in the dirt, pry back and fling, rest. The blade
        /// tip's position and the shovel's rotation (tilted about the grave's length; prying leans the handle away from
        /// the pile side, +X).
        /// </summary>
        void DigPose(float u, out Vector3 tip, out Quaternion rot)
        {
            var grave = (Grave)_target;
            var g = grave.transform;
            float len = Mathf.Max(0.6f, grave.PitSize.y);
            float[] spots = { -0.22f, 0.18f, -0.05f, 0.28f, -0.32f, 0.08f };
            float along = spots[_spot % spots.Length] * len;
            float surface = -(1f - grave.DirtLevel) * grave.PitDepth * 0.85f;
            var dirtTop = g.TransformPoint(new Vector3(0f, 0f, along)) + Vector3.up * surface;
            var dug = dirtTop - Vector3.up * T.StrikeDepth;
            var lifted = dirtTop + Vector3.up * T.LiftHeight;
            var pried = dirtTop + Vector3.up * 0.25f;

            float tilt;
            float a = T.Beat1, b = T.ImpactAt, c = T.Beat3, d = T.Beat4;
            if (u < a)
            {
                float k = Smooth(u / a);
                tip = Vector3.Lerp(pried, lifted, k);
                tilt = Mathf.Lerp(-T.RecoverAngle, -T.WindAngle, k);
            }
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                k *= k;
                tip = Vector3.Lerp(lifted, dug, k);
                tilt = Mathf.Lerp(-T.WindAngle, T.StrikeAngle, k);
            }
            else if (u < c)
            {
                float k = (u - b) / Mathf.Max(0.001f, c - b);
                tip = dug - Vector3.up * 0.03f * Mathf.Sin(k * Mathf.PI);
                tilt = T.StrikeAngle;
            }
            else if (u < d)
            {
                float k = Smooth((u - c) / Mathf.Max(0.001f, d - c));
                tip = Vector3.Lerp(dug, pried, k);
                tilt = Mathf.Lerp(T.StrikeAngle, -T.RecoverAngle, k);
            }
            else
            {
                tip = pried + Vector3.up * Mathf.Sin(Time.time * 3f) * 0.02f;
                tilt = -T.RecoverAngle;
            }
            rot = g.rotation * Quaternion.AngleAxis(tilt, Vector3.forward);
        }

        /// <summary>
        /// The axe, phase 0..1: swing back, chop into the trunk (accelerating), stick, pull out, rest. The axe floats
        /// beside the trunk on the caster's side, its grip held in the air, and swings in a level arc so the head
        /// meets the trunk at chop height. Angles are yaw away from the trunk (wind) and past it (strike).
        /// </summary>
        void ChopPose(float u, out Vector3 hit, out Vector3 pos, out Quaternion rot)
        {
            var c0 = _target.transform.position;
            float r = TrunkRadius;
            float len = Mathf.Max(0.2f, _headPivot.z - _gripPivot.z);
            // Each stroke a little higher or lower on the trunk.
            float[] heights = { 0f, 0.12f, -0.08f, 0.06f, -0.12f };
            float h = T.LiftHeight + heights[_spot % heights.Length];
            var grip = c0 + _side * (r + len * 0.92f) + Vector3.up * h;
            hit = c0 + _side * r + Vector3.up * h;

            float yaw, pitch;
            float a = T.Beat1, b = T.ImpactAt, c = T.Beat3, d = T.Beat4;
            if (u < a)
            {
                float k = Smooth(u / a);
                yaw = Mathf.Lerp(-T.RecoverAngle, -T.WindAngle, k);
                pitch = Mathf.Lerp(0f, -12f, k);
            }
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                k *= k;
                yaw = Mathf.Lerp(-T.WindAngle, T.StrikeAngle, k);
                pitch = Mathf.Lerp(-12f, 4f, k);
            }
            else if (u < c)
            {
                float k = (u - b) / Mathf.Max(0.001f, c - b);
                yaw = T.StrikeAngle + Mathf.Sin(k * Mathf.PI * 3f) * 2f * (1f - k);
                pitch = 4f;
            }
            else if (u < d)
            {
                float k = Smooth((u - c) / Mathf.Max(0.001f, d - c));
                yaw = Mathf.Lerp(T.StrikeAngle, -T.RecoverAngle, k);
                pitch = Mathf.Lerp(4f, 0f, k);
            }
            else
            {
                yaw = -T.RecoverAngle + Mathf.Sin(Time.time * 3f) * 2f;
                pitch = 0f;
            }
            var toTrunk = -_side;
            var dir = Quaternion.AngleAxis(yaw, Vector3.up) * toTrunk;
            var right = Vector3.Cross(Vector3.up, dir);
            dir = Quaternion.AngleAxis(pitch, right) * dir;
            rot = Quaternion.LookRotation(dir, Vector3.up);
            pos = grip - rot * _gripPivot;
            // The axe bites a strike depth into the bark.
            pos += toTrunk * T.StrikeDepth * (u >= b && u < d ? 1f : 0f);
        }

        /// <summary>
        /// The pick, phase 0..1: raise it overhead, swing down onto the ore (accelerating), stick with a shudder, wrench
        /// it out, rest. The grip floats in the air on the caster's side; the haft turns in the upright plane through
        /// the rock, so the head lands on the pile's near shoulder. Angles are the haft's pitch above level toward the
        /// rock: wind (up and over, past 90 leans back), strike (below level, into the rock), rest.
        /// </summary>
        void PickPose(float u, out Vector3 hit, out Vector3 pos, out Quaternion rot)
        {
            var c0 = _target.transform.position;
            float r = TrunkRadius;
            float len = Mathf.Max(0.2f, _headPivot.z - _gripPivot.z);
            var toRock = -_side;
            // Each blow a little to the left or right on the pile.
            float[] spots = { 0f, 0.18f, -0.15f, 0.08f, -0.22f };
            var across = Vector3.Cross(Vector3.up, toRock).normalized;
            var c = c0 + across * spots[_spot % spots.Length] * r;
            hit = c + _side * r * 0.45f;
            hit.y = Mathf.Lerp(c0.y, _rockTop, 0.8f);

            Vector3 Dir(float deg) => Mathf.Cos(deg * Mathf.Deg2Rad) * toRock + Mathf.Sin(deg * Mathf.Deg2Rad) * Vector3.up;
            // The grip sits where the head meets the rock at the strike angle, lifted by the lift height.
            var grip = hit - Dir(-T.StrikeAngle) * len + Vector3.up * (T.LiftHeight - 1f) * 0.5f;

            float pitch;
            float a = T.Beat1, b = T.ImpactAt, cc = T.Beat3, d = T.Beat4;
            if (u < a) pitch = Mathf.Lerp(T.RecoverAngle, T.WindAngle, Smooth(u / a));
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                pitch = Mathf.Lerp(T.WindAngle, -T.StrikeAngle, k * k);
            }
            else if (u < cc)
            {
                float k = (u - b) / Mathf.Max(0.001f, cc - b);
                pitch = -T.StrikeAngle + Mathf.Sin(k * Mathf.PI * 3f) * 2.5f * (1f - k);
            }
            else if (u < d) pitch = Mathf.Lerp(-T.StrikeAngle, T.RecoverAngle, Smooth((u - cc) / Mathf.Max(0.001f, d - cc)));
            else pitch = T.RecoverAngle + Mathf.Sin(Time.time * 3f) * 2f;

            var dir = Dir(pitch);
            rot = Quaternion.LookRotation(dir, Vector3.Cross(dir, across));
            pos = grip - rot * _gripPivot;
            // The point bites a strike depth into the rock.
            pos += dir * T.StrikeDepth * (u >= b && u < d ? 1f : 0f);
        }

        void Impact(Vector3 at)        {
            if (_pick)
            {
                Burst(Sparks, at, _side + Vector3.up * 0.8f, T.DebrisOnImpact);
                GameAudio.Play(SoundId.PickaxeRock, at);
            }
            else if (_axe)
            {
                Burst(Chips, at, _side + Vector3.up * 0.6f, T.DebrisOnImpact);
                GameAudio.Play(SoundId.AxeChop, at);
            }
            else
            {
                Burst(Dirt, at, Vector3.up, T.DebrisOnImpact);
                GameAudio.Play(SoundId.ShovelDig, at);
            }
            _motes.Emit(T.MoteBurst / 2);
            if (TargetAlive && _target.ApplyWork(1f / Mathf.Max(0.05f, T.StrokeRate), T.WorkSpeed))
            {
                _doneAfterStroke = true;
                if (!_beside) GameAudio.Play(SoundId.GraveDugOut, at);
                else if (_pick) GameAudio.Play(SoundId.OreBreaks, at);
            }
            else Claim(true);
        }

        void Fling(Vector3 tip)
        {
            if (!TargetAlive) return;
            var toPile = (_target.transform.right + Vector3.up * 1.1f).normalized;
            Burst(Dirt, tip + Vector3.up * 0.1f, toPile, T.DebrisOnFling);
            GameAudio.Play(SoundId.TossWhoosh, tip, 0.5f);
        }

        void BeginFinish()
        {
            if (_phase == Phase.Finish) return;
            _phase = Phase.Finish;
            _t = 0f;
            _blendFromPos = _pivot.position;
            if (_swirl != null) _swirl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _motes.Emit(T.MoteBurst);
            Claim(false);
            GameAudio.Play(SoundId.GraveBanished, _pivot.position, 0.6f);
        }

        void TickFinish()
        {
            float k = T.FadeSeconds > 0f ? Mathf.Clamp01(_t / T.FadeSeconds) : 1f;
            float e = Smooth(k);
            _pivot.position = _blendFromPos + Vector3.up * 1.4f * e;
            _pivot.Rotate(0f, 540f * Time.deltaTime * e, 0f, Space.World);
            _pivot.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, e);
            SetGhost(1f - e);
            if (_runeMat != null) SetColour(_runeMat, SpellTuning.Green, T.RuneAlpha * T.RuneWorkFactor * (1f - e));
            var em = _motes.emission;
            em.rateOverTime = T.MoteRate * 2f * (1f - e);
            if (k > 0.3f && _wisps.particleCount > 0) _wisps.Clear();
            if (k >= 1f && _t > T.FadeSeconds + 1.7f) Destroy(gameObject);
            else if (k >= 1f) { em.rateOverTime = 0f; _pivot.gameObject.SetActive(false); }
        }

        // ───────────────────────────── helpers ─────────────────────────────

        void SetGhost(float a)
        {
            float flicker = 1f + Mathf.Sin(Time.time * 23f) * 0.06f + Mathf.Sin(Time.time * 7.3f) * 0.05f;
            var c = SpellTuning.Green * T.GhostIntensity * flicker;
            SetColour(_ghostMat, c, Mathf.Clamp01(a * T.GhostAlpha));
        }

        static void SetColour(Material m, Color c, float alpha)
        {
            if (m == null) return;
            var hdr = new Color(c.r * alpha, c.g * alpha, c.b * alpha, alpha);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hdr);
            if (m.HasProperty("_Color")) m.SetColor("_Color", hdr);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        // Dirt and wood chips: copies of the player's own strike bursts (StrikeEffects), shared by every spectral tool.
        static ParticleSystem s_dirt, s_chips, s_sparks;
        static ParticleSystem Sparks => s_sparks != null ? s_sparks : s_sparks = CopyBurst("sparks");
        static ParticleSystem Dirt => s_dirt != null ? s_dirt : s_dirt = CopyBurst("dirt");
        static ParticleSystem Chips => s_chips != null ? s_chips : s_chips = CopyBurst("chips");

        static ParticleSystem CopyBurst(string field)
        {
            var fx = FindFirstObjectByType<StrikeEffects>(FindObjectsInactive.Include);
            var src = fx != null ? typeof(StrikeEffects).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(fx) as ParticleSystem : null;
            if (src == null) return null;
            var copy = Instantiate(src);
            copy.name = "Spectral_" + field;
            copy.gameObject.layer = 0;
            return copy;
        }

        static void Burst(ParticleSystem ps, Vector3 at, Vector3 dir, int count)
        {
            if (ps == null || count <= 0) return;
            ps.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up));
            ps.Emit(count);
        }

        void OnDestroy()
        {
            All.Remove(this);
            Claim(false);
            if (_ghostMat != null) Destroy(_ghostMat);
            if (_runeMat != null) Destroy(_runeMat);
            if (_coreMat != null) Destroy(_coreMat);
        }

        public static void ClearAll()
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i] != null) Destroy(All[i].gameObject);
            All.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); s_dirt = null; s_chips = null; s_sparks = null; }
    }

    /// <summary>One spectral tool power's tuning: every number the panel edits. Defaults in <see cref="Reset"/>.</summary>
    public sealed class SpellTuning
    {
        public static Color Green = new(0.45f, 1f, 0.55f, 1f);
        public static Color Pale = new(0.8f, 1f, 0.75f, 1f);

        public static readonly SpellTuning Shovel = new("Spectral Shovel", WorkKind.Grave);
        public static readonly SpellTuning Axe = new("Spectral Axe", WorkKind.Wood);
        public static readonly SpellTuning Pick = new("Spectral Pick", WorkKind.Metal);
        /// <summary>Raise Dead: only the casting and charge numbers apply (no spectral tool). Takes undug graves.</summary>
        public static readonly SpellTuning Raise = new("Raise Dead", WorkKind.Grave, raise: true);

        public readonly string Name;
        public readonly WorkKind Kind;
        public readonly bool IsRaise;

        // Casting
        public float Cooldown, ManaCost, WorkSpeed;
        // Charge (hold the key)
        public float ChargeMinRadius, ChargeMaxRadius, ChargeSeconds, ChargeCurve, ChargeStagger, ChargeRingBrightness;
        public int ChargeMaxTargets;
        // Timing
        public float GatherSeconds, MorphSeconds, BlendSeconds, FadeSeconds, StrokeRate, StartStrokeAt;
        public float Beat1, ImpactAt, Beat3, Beat4; // shovel: stab starts, hits, pry starts, dirt flies; axe: swing starts, bites, pull starts, rests
        // Motion
        public float HoverHeight, LiftHeight, StrikeDepth, WindAngle, StrikeAngle, RecoverAngle, MorphSpin;
        // Look
        public float ToolSize, GhostIntensity, GhostAlpha, OrientX, OrientY, OrientZ;
        public float SwirlRadius, SwirlRate, SwirlSpin, CoreSize, RuneSize, RuneAlpha, RuneWorkFactor;
        public int WispCount, MoteBurst, DebrisOnImpact, DebrisOnFling;
        public float WispOrbit, WispSpeed, WispDance, MoteRate, MoteDance;
        // Axe: also take wooden grave markers; pick: also take stone headstones
        public bool IncludeGraveMarkers;

        SpellTuning(string name, WorkKind kind, bool raise = false) { Name = name; Kind = kind; IsRaise = raise; Reset(); }

        public void Reset()
        {
            // Shared
            Cooldown = 1.5f; ManaCost = 15f; WorkSpeed = 1f;
            ChargeMinRadius = 1.2f; ChargeMaxRadius = 6f; ChargeSeconds = 1.4f; ChargeCurve = 1.4f; ChargeStagger = 0.12f; ChargeRingBrightness = 1f;
            ChargeMaxTargets = 5;
            GatherSeconds = 1.1f; MorphSeconds = 0.6f; BlendSeconds = 0.3f; FadeSeconds = 0.7f; StrokeRate = 1.1f; StartStrokeAt = 0.25f;
            MorphSpin = 1080f;
            GhostIntensity = 1.6f; GhostAlpha = 0.85f;
            SwirlRadius = 0.9f; SwirlRate = 110f; SwirlSpin = 5f; CoreSize = 0.6f; RuneSize = 2.4f; RuneAlpha = 0.7f; RuneWorkFactor = 0.45f;
            WispCount = 3; MoteBurst = 24;
            WispOrbit = 0.45f; WispSpeed = 5f; WispDance = 0.35f; MoteRate = 22f; MoteDance = 0.6f;
            // On by default (owner, 2026-12-03: the axe has to work on wooden grave markers, the pick on headstones).
            IncludeGraveMarkers = true;

            if (IsRaise)
            {
                // Each grave raised is used up and becomes a minion; the cap on minions out also limits a cast.
                Cooldown = 1f; ManaCost = 25f; ChargeMaxTargets = 4; ChargeMaxRadius = 6f; ChargeStagger = 0.18f;
            }
            if (Kind == WorkKind.Metal)
            {
                // An iron vein: same work as a sapling-ish node; tune against the Old Pick (PickSpeed 1).
                WorkSpeed = 1.5f; StrokeRate = 0.9f; StartStrokeAt = 0.1f;
                Beat1 = 0.4f; ImpactAt = 0.55f; Beat3 = 0.66f; Beat4 = 0.85f;
                HoverHeight = 2.0f; LiftHeight = 1.0f; StrikeDepth = 0.06f; WindAngle = 105f; StrikeAngle = 35f; RecoverAngle = 30f;
                // Haft along the swing, and turned a quarter round it so the point leads, not the flat side
                // (owner, 2026-12-03: it hit with the side). Model X (the head) to pivot up, model Y (haft) to forward.
                ToolSize = 1.2f; OrientX = 0f; OrientY = 90f; OrientZ = 90f;
                RuneSize = 2.6f;
                DebrisOnImpact = 14; DebrisOnFling = 0;
            }
            else if (Kind == WorkKind.Wood)
            {
                // A yard sapling is ~8 s of bare-hand work at 0.5 (4 s at 1), a large tree ~12 s at 0.5.
                WorkSpeed = 1.5f; StrokeRate = 1.0f; StartStrokeAt = 0.1f;
                Beat1 = 0.42f; ImpactAt = 0.55f; Beat3 = 0.68f; Beat4 = 0.85f;
                HoverHeight = 1.9f; LiftHeight = 1.0f; StrikeDepth = 0.08f; WindAngle = 75f; StrikeAngle = 4f; RecoverAngle = 25f;
                ToolSize = 1.2f; OrientX = 90f; OrientY = 0f; OrientZ = 0f;
                RuneSize = 2.2f;
                DebrisOnImpact = 12; DebrisOnFling = 0;
            }
            else
            {
                Beat1 = 0.4f; ImpactAt = 0.52f; Beat3 = 0.62f; Beat4 = 0.82f;
                HoverHeight = 1.7f; LiftHeight = 0.9f; StrikeDepth = 0.28f; WindAngle = 15f; StrikeAngle = 8f; RecoverAngle = 45f;
                ToolSize = 1.3f; OrientX = 0f; OrientY = 90f; OrientZ = 180f;
                DebrisOnImpact = 10; DebrisOnFling = 22;
            }
        }
    }

    /// <summary>Spike-only access to the VFX assets (editor: straight from the AssetDatabase).</summary>
    public static class SpikeAssets
    {
        static Material s_glow, s_hot;
        static Texture2D s_rune;
        public static Material Glow => s_glow != null ? s_glow : s_glow = Load<Material>("Assets/_Game/Art/Vfx/M_Vfx_Glow.mat");
        public static Material Hot => s_hot != null ? s_hot : s_hot = Load<Material>("Assets/_Game/Art/Vfx/M_Vfx_GlowHot.mat");
        public static Texture2D Rune => s_rune != null ? s_rune : s_rune = Load<Texture2D>("Assets/_Game/Art/Vfx/T_RuneCircle.png");

        static T Load<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
#else
            return null;
#endif
        }
    }
}
