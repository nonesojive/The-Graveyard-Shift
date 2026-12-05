using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Audio;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// One pooled ghost tool working one target (piece 2, Task 5; the look and feel are the spike's SpectralTool, the code is not).
    /// <list type="number">
    /// <item>Green magic swirls above the target and its motes fly onto the shape of the tool (Gather, Morph).</item>
    /// <item>The ghostly tool works the target (Work): the shovel stabs and flings, the axe chops from the caster's side,
    /// the pick swings overhead point-first. Work is applied every frame at <see cref="PowerLevers.WorkPerSecond"/>
    /// (Strength x Speed), through <see cref="IWorkTarget.ApplyWork"/> like a minion, so loot drops exactly as it does for one.
    /// The strokes are the look only (their beats play the sounds and debris).</item>
    /// <item>When the target is done, gone or no longer workable, the tool rises and comes apart (Finish) and goes back to the pool.</item>
    /// </list>
    /// It claims its target (<c>ClaimedBy</c>) from <see cref="Begin"/> until it finishes or is cleared. Built once by
    /// <see cref="Create"/> and reused, so a cast after warm-up instantiates nothing and a steady frame allocates nothing.
    /// Every number is in the spell's <see cref="SpellLook"/>. No lights: additive particles and an emissive ghost material.
    /// </summary>
    public sealed class GhostTool : MonoBehaviour
    {
        public enum Phase { Idle, Gather, Morph, Work, Finish }

        const int MaxParticles = 400;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        // Where each stroke lands, as a fraction of the grave's length / the trunk's radius / the chop height (cycled per stroke).
        static readonly float[] DigSpots = { -0.22f, 0.18f, -0.05f, 0.28f, -0.32f, 0.08f };
        static readonly float[] ChopHeights = { 0f, 0.12f, -0.08f, 0.06f, -0.12f };
        static readonly float[] PickSpots = { 0f, 0.18f, -0.15f, 0.08f, -0.22f };

        SpectralToolKit _kit;
        SpellLook _look;
        Spell _spell;
        bool _axe, _pick, _beside; // beside: the tool works from the caster's side (axe, pick)

        IWorkTarget _target;
        Object _targetObject;
        Grave _grave;
        float _rockTop;
        Phase _phase;
        float _t, _u;
        int _spot;
        bool _struck, _flung;
        Vector3 _hover, _side;
        Transform _pivot, _orient, _wispRoot, _rune, _core;
        Renderer[] _renderers;
        Material _ghostMat, _runeMat, _coreMat;
        ParticleSystem _swirl, _wisps, _motes;
        Vector3 _tipPivot;              // shovel: the blade tip, pivot space
        Vector3 _gripPivot, _headPivot; // axe and pick: the handle's end and the head, pivot space
        Vector3[] _shape;
        ParticleSystem.Particle[] _buf;
        Vector3[] _from;
        readonly System.Collections.Generic.List<Collider> _cols = new();
        int _morphCount;
        Vector3 _blendFromPos;
        Quaternion _blendFromRot;
        float _blendT = 1f, _spinDeg;

        /// <summary>In use: claimed a target and not yet back in the pool.</summary>
        public bool IsBusy { get; private set; }
        public Phase Current => _phase;
        public IWorkTarget Target => _target;
        public Spell Spell => _spell;
        /// <summary><see cref="Time.time"/> when the tool began to work (its Work phase); the work rate counts from here.</summary>
        public float WorkStartedAt { get; private set; }
        /// <summary>How many strokes have landed on this job (visual beats).</summary>
        public int Strokes => _spot;

        // ───────────────────────────── build (once per pool entry) ─────────────────────────────

        public static GhostTool Create(Transform parent, SpectralToolKit kit, Spell spell, SpellLook look)
        {
            var go = new GameObject("GhostTool_" + spell);
            if (parent != null) go.transform.SetParent(parent, false); // normally null: the tool works in world space and must not follow the player
            var g = go.AddComponent<GhostTool>();
            g.Build(kit, spell, look);
            go.SetActive(false);
            return g;
        }

        void Build(SpectralToolKit kit, Spell spell, SpellLook look)
        {
            _kit = kit;
            _spell = spell;
            _look = look;
            _axe = spell == Spell.SpectralAxe;
            _pick = spell == Spell.SpectralPick;
            _beside = _axe || _pick;
            _buf = new ParticleSystem.Particle[MaxParticles];
            _from = new Vector3[MaxParticles];
            var glow = kit.Glow;
            var hot = kit.Hot;

            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            _orient = new GameObject("Orient").transform;
            _orient.SetParent(_pivot, false);
            _orient.localRotation = Quaternion.Euler(look.orient);
            _ghostMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _ghostMat.SetTexture(BaseMapId, Texture2D.whiteTexture);
            BuildModel(kit.ModelFor(spell));
            SetGhost(0f);
            SampleShape();
            MeasureModel();

            if (kit.Rune != null && glow != null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Rune";
                Destroy(q.GetComponent<Collider>());
                _rune = q.transform;
                _rune.SetParent(transform, false);
                _rune.rotation = Quaternion.Euler(90f, 0f, 0f);
                _runeMat = new Material(glow);
                _runeMat.SetTexture(BaseMapId, kit.Rune);
                var rr = q.GetComponent<Renderer>();
                rr.sharedMaterial = _runeMat;
                rr.shadowCastingMode = ShadowCastingMode.Off;
                rr.receiveShadows = false;
            }
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Core";
                Destroy(q.GetComponent<Collider>());
                _core = q.transform;
                _core.SetParent(transform, false);
                _core.localScale = Vector3.zero;
                _coreMat = new Material(hot != null ? hot : _ghostMat);
                var cr = q.GetComponent<Renderer>();
                cr.sharedMaterial = _coreMat;
                cr.shadowCastingMode = ShadowCastingMode.Off;
                cr.receiveShadows = false;
            }

            _swirl = MakeSwirl(hot != null ? hot : glow);
            _wispRoot = new GameObject("WispRoot").transform;
            _wispRoot.SetParent(transform, false);
            _wisps = MakeWisps(_wispRoot, hot != null ? hot : glow);
            _motes = MakeMotes(_wispRoot, glow);
            StopSystems();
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
                var b = BoundsOf(copy);
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (size > 0.001f)
                {
                    copy.transform.localScale *= _look.toolSize / size;
                    b = BoundsOf(copy);
                    copy.transform.position -= b.center - _orient.position;
                }
            }
            else
            {
                // No model to copy (a scene without the first-person tools): a plain handle and head so the spell still reads.
                Greybox("Handle", PrimitiveType.Cylinder, new Vector3(0f, -0.1f, 0f), new Vector3(0.06f, 0.5f, 0.06f));
                Greybox("Head", PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(0.3f, 0.25f, 0.04f));
            }
            _renderers = _orient.GetComponentsInChildren<Renderer>(true);
            foreach (var r in _renderers)
            {
                r.enabled = true;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = _ghostMat;
                r.sharedMaterials = mats;
            }
        }

        void Greybox(string name, PrimitiveType type, Vector3 pos, Vector3 scale)
        {
            var p = GameObject.CreatePrimitive(type);
            p.name = name;
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(_orient, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>
        /// Points on the tool (orient space) for the swirl's motes to fly onto: the mesh's vertices when it is readable,
        /// else a sketch from each part's bounds (the game's tool meshes are not readable and reading one logs an error).
        /// Done once at build.
        /// </summary>
        void SampleShape()
        {
            var pts = new System.Collections.Generic.List<Vector3>();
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

        /// <summary>The shovel's blade tip (lowest point); the axe's and pick's grip and head (their ends along the pivot's forward).</summary>
        void MeasureModel()
        {
            _pivot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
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
            main.maxParticles = MaxParticles;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.trailMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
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
            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = _look.green;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radiusThickness = 0.3f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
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
            main.startColor = _look.green;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            var noise = ps.noise;
            noise.enabled = true;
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
            main.startColor = _look.pale;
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
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.8f;
            noise.damping = true;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInOut();
            return ps;
        }

        void StopSystems()
        {
            if (_swirl != null) _swirl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_wisps != null) _wisps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_motes != null) _motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        // ───────────────────────────── a job ─────────────────────────────

        /// <summary>Takes a target: claims it and starts the swirl. <paramref name="viewFrom"/> is where the caster stands (the axe and pick work from that side).</summary>
        public void Begin(IWorkTarget target, Vector3 viewFrom)
        {
            _target = target;
            _targetObject = target as Object;
            _grave = target as Grave;
            IsBusy = true;
            gameObject.SetActive(true);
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
                tc.GetComponentsInChildren(_cols);
                var cols = _cols;
                for (int i = 0; i < cols.Count; i++)
                {
                    var col = cols[i];
                    if (col.enabled && !col.isTrigger) { _rockTop = any ? Mathf.Max(_rockTop, col.bounds.max.y) : col.bounds.max.y; any = true; }
                }
            }
            _hover = _beside ? tp + _side * (TrunkRadius + 0.9f) + Vector3.up * _look.hoverHeight : tp + Vector3.up * _look.hoverHeight;

            _pivot.gameObject.SetActive(true);
            _pivot.localScale = Vector3.one;
            _pivot.position = _hover;
            _pivot.rotation = _beside ? Quaternion.LookRotation(-_side) : target.transform.rotation;
            _orient.localRotation = Quaternion.Euler(_look.orient);
            SetGhost(0f);

            if (_rune != null)
            {
                _rune.position = tp + Vector3.up * 0.04f;
                _rune.rotation = Quaternion.Euler(90f, 0f, 0f);
                _rune.localScale = Vector3.one * _look.runeSize;
                SetColour(_runeMat, _look.green, 0f);
            }
            _core.position = _hover;
            _core.localScale = Vector3.zero;
            _swirl.transform.position = _hover;
            _wispRoot.position = _hover;

            // Every tunable is set from the look here, so the per-frame code touches only what moves.
            var swirlMain = _swirl.main; swirlMain.startColor = _look.green;
            var swirlShape = _swirl.shape; swirlShape.radius = _look.swirlRadius;
            var swirlEm = _swirl.emission; swirlEm.rateOverTime = _look.swirlRate;
            var swirlVel = _swirl.velocityOverLifetime; swirlVel.enabled = true;
            swirlVel.orbitalY = new ParticleSystem.MinMaxCurve(_look.swirlSpin);
            swirlVel.radial = new ParticleSystem.MinMaxCurve(-_look.swirlRadius * 0.5f);
            var swirlCol = _swirl.colorOverLifetime; swirlCol.enabled = true;
            var wispMain = _wisps.main; wispMain.startColor = _look.green;
            var wispShape = _wisps.shape; wispShape.radius = _look.wispOrbit;
            var wispVel = _wisps.velocityOverLifetime; wispVel.orbitalY = new ParticleSystem.MinMaxCurve(_look.wispSpeed);
            var wispNoise = _wisps.noise; wispNoise.strength = _look.wispDance;
            var moteMain = _motes.main; moteMain.startColor = _look.pale;
            var moteNoise = _motes.noise; moteNoise.strength = _look.moteDance;
            var moteEm = _motes.emission; moteEm.rateOverTime = 0f;
            _wisps.Clear();
            _motes.Clear();
            _swirl.Clear();
            _swirl.Play();
            _wisps.Play();
            _motes.Play();

            GameAudio.Play(SoundId.GraveSummoned, _hover, 0.7f);
            _phase = Phase.Gather;
            _t = 0f;
            _u = 0f;
            _spot = 0;
            _struck = _flung = false;
            _blendT = 1f;
            _spinDeg = 0f;
        }

        /// <summary>Clock-off, or a reset: drops the claim and goes straight back to the pool, no fade.</summary>
        public void Clear()
        {
            if (!IsBusy) return;
            Claim(false);
            Recycle();
        }

        void Recycle()
        {
            Claim(false);
            StopSystems();
            if (_core != null) _core.localScale = Vector3.zero;
            _target = null;
            _targetObject = null;
            _grave = null;
            _phase = Phase.Idle;
            IsBusy = false;
            gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            Claim(false);
            if (_ghostMat != null) Destroy(_ghostMat);
            if (_runeMat != null) Destroy(_runeMat);
            if (_coreMat != null) Destroy(_coreMat);
        }

        float TrunkRadius => _target is Breakable b ? b.Radius : 0.4f;

        bool TargetAlive => _targetObject != null && _target != null && _target.IsWorkable;

        void Claim(bool on)
        {
            if (_targetObject == null) return;
            if (_target is Grave g) { if (on) g.ClaimedBy = this; else if (ReferenceEquals(g.ClaimedBy, this)) g.ClaimedBy = null; }
            else if (_target is Breakable b) { if (on) b.ClaimedBy = this; else if (ReferenceEquals(b.ClaimedBy, this)) b.ClaimedBy = null; }
        }

        // ───────────────────────────── update ─────────────────────────────

        void Update()
        {
            if (!IsBusy) return;
            // A target that is gone or can no longer be worked (banished at overtime, despawned, finished by someone else):
            // the tool fades out and goes back to the pool. No refund.
            if (_phase != Phase.Finish && !TargetAlive) BeginFinish();
            float dt = Time.deltaTime;
            _t += dt;
            switch (_phase)
            {
                case Phase.Gather: TickGather(); break;
                case Phase.Morph: TickMorph(); break;
                case Phase.Work: TickWork(dt); break;
                case Phase.Finish: TickFinish(); break;
            }
            if (!IsBusy) return;
            _wispRoot.position = _pivot.position;
            var em = _motes.emission;
            if (_phase != Phase.Finish)
                em.rateOverTime = _phase == Phase.Work ? _look.moteRate : _phase == Phase.Morph ? _look.moteRate * 0.5f : 0f;
            var cam = Camera.main;
            if (cam != null && _core != null) _core.rotation = Quaternion.LookRotation(_core.position - cam.transform.position);
        }

        void TickGather()
        {
            float k = _look.gatherSeconds > 0f ? Mathf.Clamp01(_t / _look.gatherSeconds) : 1f;
            var shape = _swirl.shape;
            shape.radius = _look.swirlRadius * Mathf.Lerp(1.15f, 0.7f, k);
            var vel = _swirl.velocityOverLifetime;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(_look.swirlSpin * Mathf.Lerp(0.6f, 1.4f, k));
            if (_runeMat != null)
            {
                SetColour(_runeMat, _look.green, _look.runeAlpha * Smooth(k));
                _rune.Rotate(0f, 0f, 40f * Time.deltaTime, Space.Self);
            }
            float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.12f;
            _core.localScale = Vector3.one * _look.coreSize * Smooth(k) * pulse;
            if (k >= 1f) BeginMorph();
        }

        void BeginMorph()
        {
            _phase = Phase.Morph;
            _t = 0f;
            var em = _swirl.emission;
            em.rateOverTime = 0f;
            _morphCount = _swirl.GetParticles(_buf);
            for (int i = 0; i < _morphCount; i++)
            {
                _from[i] = _buf[i].position;
                _buf[i].remainingLifetime = _look.morphSeconds + 0.5f;
                _buf[i].startLifetime = _look.morphSeconds + 0.5f;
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
            float k = _look.morphSeconds > 0f ? Mathf.Clamp01(_t / _look.morphSeconds) : 1f;
            _spinDeg += _look.morphSpin * (1f - k) * (1f - k) * Time.deltaTime;
            _pivot.position = _hover;
            _pivot.rotation = RestRotation * Quaternion.Euler(0f, _spinDeg, 0f);
            int n = _swirl.GetParticles(_buf);
            float e = Smooth(k);
            for (int i = 0; i < n && i < _morphCount && _shape.Length > 0; i++)
            {
                var goal = _orient.TransformPoint(_shape[(i * 7) % _shape.Length]);
                var p = Vector3.Lerp(_from[i], goal, e);
                var off = p - _hover;
                p = _hover + Quaternion.AngleAxis((1f - e) * 140f, Vector3.up) * off;
                _buf[i].position = p;
                _buf[i].velocity = Vector3.zero;
                var c = _look.green;
                c.a = 1f - Mathf.Clamp01((k - 0.75f) / 0.25f);
                _buf[i].startColor = c;
            }
            _swirl.SetParticles(_buf, n);
            SetGhost(Smooth(Mathf.Clamp01((k - 0.35f) / 0.65f)));
            float punch = k > 0.85f ? 1f + Mathf.Sin((k - 0.85f) / 0.15f * Mathf.PI) * 0.12f : 1f;
            _pivot.localScale = Vector3.one * punch;
            _core.localScale = Vector3.one * _look.coreSize * (1f - e) * 1.2f;
            if (k >= 1f) BeginWork();
        }

        void BeginWork()
        {
            _phase = Phase.Work;
            _t = 0f;
            _swirl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _core.localScale = Vector3.zero;
            _pivot.localScale = Vector3.one;
            _wisps.Emit(Mathf.Clamp(_look.wispCount, 0, 12));
            _motes.Emit(_look.moteBurst);
            GameAudio.Play(SoundId.GraspCatch, _hover, 0.8f);
            _u = _look.startStrokeAt;
            _struck = _flung = false;
            _blendFromPos = _pivot.position;
            _blendFromRot = _pivot.rotation;
            _blendT = 0f;
            WorkStartedAt = Time.time;
        }

        void TickWork(float dt)
        {
            SetGhost(1f);
            if (_runeMat != null)
            {
                SetColour(_runeMat, _look.green, _look.runeAlpha * _look.runeWorkFactor);
                _rune.Rotate(0f, 0f, 20f * dt, Space.Self);
            }
            // The work itself: Strength x Speed a second, applied as the frame passes (a stroke is only the look).
            var s = GameSession.Current;
            float rate = s != null ? PowerLevers.WorkPerSecond(s.Stats, _spell) : 0f;
            bool done = rate > 0f && _target.ApplyWork(dt, rate);

            _u += dt * Mathf.Max(0.05f, _look.strokeRate);
            if (_u >= 1f)
            {
                _u -= 1f;
                _struck = _flung = false;
                _spot++;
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
                _blendT = Mathf.Min(1f, _blendT + dt / Mathf.Max(0.01f, _look.blendSeconds));
                float b = Smooth(_blendT);
                pos = Vector3.Lerp(_blendFromPos, pos, b);
                rot = Quaternion.Slerp(_blendFromRot, rot, b);
            }
            _pivot.SetPositionAndRotation(pos, rot);

            if (!_struck && _u >= _look.impactAt) { _struck = true; Impact(hit); }
            if (!_flung && _u >= _look.beat4) { _flung = true; if (!_beside) Fling(hit); }

            if (done)
            {
                if (!_beside) GameAudio.Play(SoundId.GraveDugOut, hit, 1f);
                else if (_pick) GameAudio.Play(SoundId.OreBreaks, hit, 1f);
                BeginFinish();
            }
        }

        /// <summary>
        /// The shovel, phase 0..1: lift and cock back, stab down, hold in the dirt, pry back and fling, rest. The blade
        /// tip's position and the shovel's rotation (tilted about the grave's length).
        /// </summary>
        void DigPose(float u, out Vector3 tip, out Quaternion rot)
        {
            var g = _grave.transform;
            float len = Mathf.Max(0.6f, _grave.PitSize.y);
            float along = DigSpots[_spot % DigSpots.Length] * len;
            float surface = -(1f - _grave.DirtLevel) * _grave.PitDepth * 0.85f;
            var dirtTop = g.TransformPoint(new Vector3(0f, 0f, along)) + Vector3.up * surface;
            var dug = dirtTop - Vector3.up * _look.strikeDepth;
            var lifted = dirtTop + Vector3.up * _look.liftHeight;
            var pried = dirtTop + Vector3.up * 0.25f;

            float tilt;
            float a = _look.beat1, b = _look.impactAt, c = _look.beat3, d = _look.beat4;
            if (u < a)
            {
                float k = Smooth(u / a);
                tip = Vector3.Lerp(pried, lifted, k);
                tilt = Mathf.Lerp(-_look.recoverAngle, -_look.windAngle, k);
            }
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                k *= k;
                tip = Vector3.Lerp(lifted, dug, k);
                tilt = Mathf.Lerp(-_look.windAngle, _look.strikeAngle, k);
            }
            else if (u < c)
            {
                float k = (u - b) / Mathf.Max(0.001f, c - b);
                tip = dug - Vector3.up * 0.03f * Mathf.Sin(k * Mathf.PI);
                tilt = _look.strikeAngle;
            }
            else if (u < d)
            {
                float k = Smooth((u - c) / Mathf.Max(0.001f, d - c));
                tip = Vector3.Lerp(dug, pried, k);
                tilt = Mathf.Lerp(_look.strikeAngle, -_look.recoverAngle, k);
            }
            else
            {
                tip = pried + Vector3.up * Mathf.Sin(Time.time * 3f) * 0.02f;
                tilt = -_look.recoverAngle;
            }
            rot = g.rotation * Quaternion.AngleAxis(tilt, Vector3.forward);
        }

        /// <summary>The axe, phase 0..1: swing back, chop into the trunk (accelerating), stick, pull out, rest; floating beside the trunk on the caster's side.</summary>
        void ChopPose(float u, out Vector3 hit, out Vector3 pos, out Quaternion rot)
        {
            var c0 = _target.transform.position;
            float r = TrunkRadius;
            float len = Mathf.Max(0.2f, _headPivot.z - _gripPivot.z);
            float h = _look.liftHeight + ChopHeights[_spot % ChopHeights.Length];
            var grip = c0 + _side * (r + len * 0.92f) + Vector3.up * h;
            hit = c0 + _side * r + Vector3.up * h;

            float yaw, pitch;
            float a = _look.beat1, b = _look.impactAt, c = _look.beat3, d = _look.beat4;
            if (u < a)
            {
                float k = Smooth(u / a);
                yaw = Mathf.Lerp(-_look.recoverAngle, -_look.windAngle, k);
                pitch = Mathf.Lerp(0f, -12f, k);
            }
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                k *= k;
                yaw = Mathf.Lerp(-_look.windAngle, _look.strikeAngle, k);
                pitch = Mathf.Lerp(-12f, 4f, k);
            }
            else if (u < c)
            {
                float k = (u - b) / Mathf.Max(0.001f, c - b);
                yaw = _look.strikeAngle + Mathf.Sin(k * Mathf.PI * 3f) * 2f * (1f - k);
                pitch = 4f;
            }
            else if (u < d)
            {
                float k = Smooth((u - c) / Mathf.Max(0.001f, d - c));
                yaw = Mathf.Lerp(_look.strikeAngle, -_look.recoverAngle, k);
                pitch = Mathf.Lerp(4f, 0f, k);
            }
            else
            {
                yaw = -_look.recoverAngle + Mathf.Sin(Time.time * 3f) * 2f;
                pitch = 0f;
            }
            var toTrunk = -_side;
            var dir = Quaternion.AngleAxis(yaw, Vector3.up) * toTrunk;
            var right = Vector3.Cross(Vector3.up, dir);
            dir = Quaternion.AngleAxis(pitch, right) * dir;
            rot = Quaternion.LookRotation(dir, Vector3.up);
            pos = grip - rot * _gripPivot;
            pos += toTrunk * _look.strikeDepth * (u >= b && u < d ? 1f : 0f);
        }

        /// <summary>The pick, phase 0..1: raise it overhead, swing down onto the ore (accelerating), stick with a shudder, wrench it out, rest.</summary>
        void PickPose(float u, out Vector3 hit, out Vector3 pos, out Quaternion rot)
        {
            var c0 = _target.transform.position;
            float r = TrunkRadius;
            float len = Mathf.Max(0.2f, _headPivot.z - _gripPivot.z);
            var toRock = -_side;
            var across = Vector3.Cross(Vector3.up, toRock).normalized;
            var c = c0 + across * PickSpots[_spot % PickSpots.Length] * r;
            hit = c + _side * r * 0.45f;
            hit.y = Mathf.Lerp(c0.y, _rockTop, 0.8f);

            var grip = hit - PickDir(toRock, -_look.strikeAngle) * len + Vector3.up * (_look.liftHeight - 1f) * 0.5f;

            float pitch;
            float a = _look.beat1, b = _look.impactAt, cc = _look.beat3, d = _look.beat4;
            if (u < a) pitch = Mathf.Lerp(_look.recoverAngle, _look.windAngle, Smooth(u / a));
            else if (u < b)
            {
                float k = (u - a) / Mathf.Max(0.001f, b - a);
                pitch = Mathf.Lerp(_look.windAngle, -_look.strikeAngle, k * k);
            }
            else if (u < cc)
            {
                float k = (u - b) / Mathf.Max(0.001f, cc - b);
                pitch = -_look.strikeAngle + Mathf.Sin(k * Mathf.PI * 3f) * 2.5f * (1f - k);
            }
            else if (u < d) pitch = Mathf.Lerp(-_look.strikeAngle, _look.recoverAngle, Smooth((u - cc) / Mathf.Max(0.001f, d - cc)));
            else pitch = _look.recoverAngle + Mathf.Sin(Time.time * 3f) * 2f;

            var dir = PickDir(toRock, pitch);
            rot = Quaternion.LookRotation(dir, Vector3.Cross(dir, across));
            pos = grip - rot * _gripPivot;
            pos += dir * _look.strikeDepth * (u >= b && u < d ? 1f : 0f);
        }

        static Vector3 PickDir(Vector3 toRock, float deg) =>
            Mathf.Cos(deg * Mathf.Deg2Rad) * toRock + Mathf.Sin(deg * Mathf.Deg2Rad) * Vector3.up;

        /// <summary>A blow lands: the sound and the debris (the work itself is applied every frame).</summary>
        void Impact(Vector3 at)
        {
            if (_pick)
            {
                _kit.Burst(_kit.Sparks, at, _side + Vector3.up * 0.8f, _look.debrisOnImpact);
                GameAudio.Play(SoundId.PickaxeRock, at);
            }
            else if (_axe)
            {
                _kit.Burst(_kit.Chips, at, _side + Vector3.up * 0.6f, _look.debrisOnImpact);
                GameAudio.Play(SoundId.AxeChop, at);
            }
            else
            {
                _kit.Burst(_kit.Dirt, at, Vector3.up, _look.debrisOnImpact);
                GameAudio.Play(SoundId.ShovelDig, at);
            }
            _motes.Emit(_look.moteBurst / 2);
        }

        void Fling(Vector3 tip)
        {
            if (!TargetAlive) return;
            var toPile = (_target.transform.right + Vector3.up * 1.1f).normalized;
            _kit.Burst(_kit.Dirt, tip + Vector3.up * 0.1f, toPile, _look.debrisOnFling);
            GameAudio.Play(SoundId.TossWhoosh, tip, 0.5f);
        }

        void BeginFinish()
        {
            if (_phase == Phase.Finish) return;
            _phase = Phase.Finish;
            _t = 0f;
            _blendFromPos = _pivot.position;
            _swirl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _core.localScale = Vector3.zero;
            _motes.Emit(_look.moteBurst);
            Claim(false);
            GameAudio.Play(SoundId.GraveBanished, _pivot.position, 0.6f);
        }

        void TickFinish()
        {
            float k = _look.fadeSeconds > 0f ? Mathf.Clamp01(_t / _look.fadeSeconds) : 1f;
            float e = Smooth(k);
            _pivot.position = _blendFromPos + Vector3.up * 1.4f * e;
            _pivot.Rotate(0f, 540f * Time.deltaTime * e, 0f, Space.World);
            _pivot.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, e);
            SetGhost(1f - e);
            if (_runeMat != null) SetColour(_runeMat, _look.green, _look.runeAlpha * _look.runeWorkFactor * (1f - e));
            var em = _motes.emission;
            em.rateOverTime = _look.moteRate * 2f * (1f - e);
            if (k > 0.3f && _wisps.particleCount > 0) _wisps.Clear();
            if (k >= 1f)
            {
                em.rateOverTime = 0f;
                _pivot.gameObject.SetActive(false);
                // Back to the pool once the last mote has gone (they live at most 1.6 s), or after a safety cap.
                if (_motes.particleCount == 0 || _t > _look.fadeSeconds + 2f) Recycle();
            }
        }

        // ───────────────────────────── helpers ─────────────────────────────

        void SetGhost(float a)
        {
            float flicker = 1f + Mathf.Sin(Time.time * 23f) * 0.06f + Mathf.Sin(Time.time * 7.3f) * 0.05f;
            var c = _look.green * (_look.ghostIntensity * flicker);
            SetColour(_ghostMat, c, Mathf.Clamp01(a * _look.ghostAlpha));
        }

        static void SetColour(Material m, Color c, float alpha)
        {
            if (m == null) return;
            var hdr = new Color(c.r * alpha, c.g * alpha, c.b * alpha, alpha);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, hdr);
            if (m.HasProperty(ColorId)) m.SetColor(ColorId, hdr);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}
