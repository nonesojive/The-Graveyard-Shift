using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The Necromancer's magic bringing a grave in at nightfall and taking it away at overtime: a green rune
    /// disc opens on the ground, a beam rises, and the grave pops up out of it (or shrinks down into it).
    /// Presentation only. While it plays the Grave component is disabled, so the grave can't be dug, targeted
    /// by minions or counted. Graves animate in a wave out from the portal (the delay).
    /// Works on any object, not just graves: the mailman arrives and leaves the same way.
    /// </summary>
    public sealed class GraveSummon : MonoBehaviour
    {
        const float Duration = 0.6f;
        const float DiscSize = 2.4f, BeamHeight = 2.6f, BeamWidth = 0.9f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static MaterialPropertyBlock s_block;

        enum Mode { Appear, Vanish, Done }

        Grave _grave;
        Transform _disc, _beam;
        Renderer _discR, _beamR;
        Color _color = new(0.35f, 1f, 0.55f, 0.75f);
        Vector3 _scale;
        Mode _mode;
        float _t, _delay;

        /// <summary>Adds the effect to a freshly spawned grave and starts it hidden.</summary>
        public static GraveSummon Appear(Grave grave, Material magic, float delay) => Appear(grave.gameObject, magic, delay);

        /// <summary>Summons any object in (it starts hidden). A Grave on it is disabled until the effect ends.</summary>
        public static GraveSummon Appear(GameObject target, Material magic, float delay)
        {
            var s = target.AddComponent<GraveSummon>();
            s.Setup(magic);
            s.Play(Mode.Appear, delay);
            return s;
        }

        /// <summary>Plays the banish on a grave and destroys it afterwards.</summary>
        public static void Banish(Grave grave, Material magic, float delay) => Banish(grave.gameObject, magic, delay);

        /// <summary>Banishes any object and destroys it afterwards.</summary>
        public static void Banish(GameObject target, Material magic, float delay)
        {
            var s = target.GetComponent<GraveSummon>();
            if (s == null)
            {
                s = target.AddComponent<GraveSummon>();
                s.Setup(magic);
            }
            else if (s._disc == null)
            {
                s.Setup(magic); // the arrival effect already finished and cleaned up; make a fresh one
            }
            s.Play(Mode.Vanish, delay);
        }

        /// <summary>
        /// Banishes an object without destroying it: it sinks away the same way, then is deactivated at its full scale
        /// and the effect removes itself (an off-duty minion, owner 2026-11-27: kept until clock-off despawns it).
        /// </summary>
        public static void Dismiss(GameObject target, Material magic, float delay, Core.Audio.SoundId sound = Core.Audio.SoundId.GraveBanished)
        {
            var s = target.GetComponent<GraveSummon>();
            if (s == null)
            {
                s = target.AddComponent<GraveSummon>();
                s.Setup(magic);
            }
            else if (s._disc == null) s.Setup(magic);
            s._hideOnly = true;
            s._vanishSound = sound;
            s.Play(Mode.Vanish, delay);
        }

        /// <summary>True while the arrival or the banish is playing (the object is not yet, or no longer, ready to work).</summary>
        public bool IsPlaying => _mode != Mode.Done;

        bool _hideOnly;
        Core.Audio.SoundId _vanishSound = Core.Audio.SoundId.GraveBanished;

        // The 60 fps floor (Task 4): nightfall and overtime start ~180 of these at once (every grave and node). Each
        // used to make two primitives (CreatePrimitive builds a collider, then it was destroyed) and destroy them after;
        // the disc-and-beam pairs are pooled now, and made from the cached cylinder mesh with no collider at all.
        static readonly System.Collections.Generic.Stack<Transform> s_pool = new();
        static Mesh s_cylinder;
        static Transform s_poolRoot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            s_pool.Clear();
            // The root is DontDestroyOnLoad: without this each reload would orphan one (and its pooled children).
            if (Application.isPlaying && s_poolRoot != null) Object.Destroy(s_poolRoot.gameObject);
            s_poolRoot = null;
            s_block = null;
        }

        void Setup(Material magic)
        {
            _grave = GetComponent<Grave>();
            _scale = transform.localScale;
            // The effect lives beside the grave (not under it) so scaling the grave doesn't scale the magic.
            var fx = TakeFx(magic);
            fx.SetParent(transform.parent, false);
            fx.position = transform.position;
            fx.rotation = Quaternion.identity;
            _disc = fx.GetChild(0);
            _beam = fx.GetChild(1);
            _discR = _disc.GetComponent<Renderer>();
            _beamR = _beam.GetComponent<Renderer>();
            if (magic != null && magic.HasProperty(BaseColorId)) _color = magic.GetColor(BaseColorId);
            fx.gameObject.SetActive(false);
        }

        /// <summary>A disc-and-beam pair: from the pool (play mode), else new.</summary>
        static Transform TakeFx(Material magic)
        {
            while (Application.isPlaying && s_pool.Count > 0)
            {
                var pooled = s_pool.Pop();
                if (pooled == null) continue; // went with its scene
                for (int i = 0; i < 2; i++)
                {
                    var child = pooled.GetChild(i);
                    child.GetComponent<Renderer>().sharedMaterial = magic;
                    child.localScale = Vector3.zero;
                    child.localPosition = Vector3.zero;
                    child.localRotation = Quaternion.identity;
                }
                return pooled;
            }
            var fx = new GameObject("SummonFx").transform;
            Shape(fx, magic, "RuneDisc");
            Shape(fx, magic, "Beam");
            return fx;
        }

        /// <summary>Done with a pair: back to the pool (hidden, its old colour cleared), or destroyed outside play mode.</summary>
        static void ReturnFx(Transform fx)
        {
            if (fx == null) return;
            if (!Application.isPlaying) { Kill(fx.gameObject); return; }
            if (s_poolRoot == null)
            {
                var root = new GameObject("SummonFxPool");
                Object.DontDestroyOnLoad(root);
                s_poolRoot = root.transform;
            }
            fx.gameObject.SetActive(false);
            fx.SetParent(s_poolRoot, false);
            for (int i = 0; i < fx.childCount; i++) fx.GetChild(i).GetComponent<Renderer>().SetPropertyBlock(null);
            s_pool.Push(fx);
        }

        static void Shape(Transform parent, Material mat, string name)
        {
            if (s_cylinder == null)
            {
                // The built-in cylinder, the same mesh CreatePrimitive uses, taken once.
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                s_cylinder = probe.GetComponent<MeshFilter>().sharedMesh;
                Kill(probe);
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = s_cylinder;
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = Vector3.zero;
        }

        void Play(Mode mode, float delay)
        {
            _mode = mode;
            _t = 0f;
            _delay = Mathf.Max(0f, delay);
            if (_grave != null) _grave.enabled = false; // not diggable / targetable while the magic plays
            if (mode == Mode.Appear) transform.localScale = Vector3.zero;
        }

        /// <summary>Review shots: freeze a summon (or banish) at <paramref name="t"/> (0-1) in edit mode.</summary>
        public static void Preview(Grave grave, Material magic, float t, bool banish)
        {
            var s = grave.gameObject.AddComponent<GraveSummon>();
            s.Setup(magic);
            s._mode = banish ? Mode.Vanish : Mode.Appear;
            s._disc.parent.gameObject.SetActive(true);
            s.Pose(Mathf.Clamp01(t));
        }

        void Update()
        {
            if (_mode == Mode.Done) return;
            if (_delay > 0f) { _delay -= Time.deltaTime; return; }
            if (_t == 0f && _disc != null) _disc.parent.gameObject.SetActive(true);
            // Crowds (nightfall raises ~180 at once): the bank's gap and voice cap thin them to a rolling wave.
            if (_t == 0f) Audio.GameAudio.Play(_mode == Mode.Vanish ? _vanishSound : Core.Audio.SoundId.GraveSummoned, transform.position);
            // A dug grave going away throws the loot still lying in its pit up onto the ground first.
            if (_t == 0f && _mode == Mode.Vanish && _grave != null) _grave.PopLootOut();
            _t += Time.deltaTime / Duration;
            float t = Mathf.Clamp01(_t);
            Pose(t);
            if (t >= 1f) Finish();
        }

        void Pose(float t)
        {
            // Disc and beam: open fast, hold, close (a bump over the whole effect).
            float open = Mathf.Sin(Mathf.Clamp01(t * 1.15f) * Mathf.PI);
            if (_disc != null)
            {
                _disc.localScale = new Vector3(DiscSize * open, 0.01f, DiscSize * open);
                _disc.localPosition = new Vector3(0f, 0.02f, 0f);
                _disc.localRotation = Quaternion.Euler(0f, t * 240f, 0f);
            }
            if (_beam != null)
            {
                // A soft column that shoots up and thins out as it fades.
                float h = BeamHeight * Mathf.Clamp01(t * 2.5f);
                float w = BeamWidth * (1f - 0.6f * t) * open;
                _beam.localScale = new Vector3(w, h * 0.5f, w);
                _beam.localPosition = new Vector3(0f, h * 0.5f, 0f);
            }
            SetAlpha(_discR, open);
            SetAlpha(_beamR, open * (1f - t * 0.6f));

            if (_mode == Mode.Appear)
            {
                // Pops up from the ground after the circle opens, overshooting a little.
                float k = Mathf.Clamp01((t - 0.2f) / 0.6f);
                transform.localScale = _scale * EaseOutBack(k);
            }
            else
            {
                float k = Mathf.Clamp01((t - 0.1f) / 0.55f);
                transform.localScale = _scale * (1f - k * k);
            }
        }

        void Finish()
        {
            if (_disc != null) ReturnFx(_disc.parent);
            _disc = _beam = null;
            if (_mode == Mode.Appear)
            {
                transform.localScale = _scale;
                if (_grave != null) _grave.enabled = true;
                _mode = Mode.Done;
            }
            else if (_hideOnly)
            {
                _mode = Mode.Done;
                transform.localScale = _scale; // hidden at full size, so nothing that shows it again finds it shrunk
                gameObject.SetActive(false);
                Destroy(this);
            }
            else
            {
                _mode = Mode.Done;
                Destroy(gameObject);
            }
        }

        void OnDestroy()
        {
            if (_disc == null) return;
            // Fix round 1 (M-3): while the scene unloads, never re-parent into the DontDestroyOnLoad pool (the pair
            // would outlive its scene); it goes with the scene instead.
            if (gameObject.scene.isLoaded) ReturnFx(_disc.parent);
            else Kill(_disc.parent.gameObject);
        }

        void SetAlpha(Renderer r, float a)
        {
            if (r == null) return;
            s_block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(s_block);
            var c = _color;
            c.a *= Mathf.Clamp01(a);
            s_block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(s_block);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }
    }
}
