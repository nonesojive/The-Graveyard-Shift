// SPIKE (necro powers, 2026-12-02): throwaway code to feel the powers. Not for merging.
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Audio;
using UnityEngine;

namespace GraveyardShift.Spike
{
    /// <summary>
    /// A floating "mage hand" tool: flies from the player to its target, hovers beside it and swings at it by itself
    /// (<see cref="IWorkTarget.ApplyWork"/>, the same seam the player and minions use) until the target is done or
    /// gone, then shrinks away. The model is a copy of the player's own shovel, axe or pick when one can be found.
    /// </summary>
    public sealed class MageTool : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<MageTool> All = new();

        IWorkTarget _target;
        Object _targetObject;
        Transform _model;
        Vector3 _from;
        float _flyT, _swingT, _fadeT = -1f, _strikeClock;
        const float FlySeconds = 0.45f, FadeSeconds = 0.35f;

        public IWorkTarget Target => _target;

        public static MageTool Launch(IWorkTarget target, Vector3 from, GameObject modelSource, Material glow)
        {
            var go = new GameObject("MageTool (" + target.Label + ")");
            var t = go.AddComponent<MageTool>();
            t._target = target;
            t._targetObject = target as Object;
            t._from = from;
            go.transform.position = from;

            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(go.transform, false);
            t._model = pivot;
            if (modelSource != null)
            {
                var copy = Instantiate(modelSource, pivot, false);
                copy.SetActive(true);
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                foreach (var tr in copy.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 0;
                foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = true; // the view model switches its tools' renderers off rather than the objects
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
                // Size it to about 1.3 m whatever scale the view model used, centred on the pivot.
                var b = Bounds(copy);
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                Debug.Log($"[NecroSpike] tool model {modelSource.name}: {copy.GetComponentsInChildren<Renderer>(true).Length} renderers, size {size:0.000}");
                if (size > 0.001f)
                {
                    float k = 1.3f / size;
                    copy.transform.localScale *= k;
                    b = Bounds(copy);
                    copy.transform.position -= b.center - pivot.position;
                }
            }
            else
            {
                // Greybox fallback: a handle and a head.
                var col = new Color(0.55f, 1f, 0.65f);
                Greybox.Primitive(PrimitiveType.Cylinder, pivot, Vector3.zero, new Vector3(0.06f, 0.55f, 0.06f), col, false, "Handle");
                Greybox.Primitive(PrimitiveType.Cube, pivot, new Vector3(0f, 0.6f, 0f), new Vector3(0.35f, 0.12f, 0.08f), col, false, "Head");
            }
            // A faint green ring under it, from the graves' summon magic.
            if (glow != null)
            {
                var ring = Greybox.Primitive(PrimitiveType.Cylinder, go.transform, new Vector3(0f, -0.9f, 0f), new Vector3(0.9f, 0.005f, 0.9f), Color.white, false, "Glow");
                var r = ring.GetComponent<Renderer>();
                r.sharedMaterial = glow;
                r.SetPropertyBlock(null);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ClaimTarget(target, t);
            All.Add(t);
            GameAudio.Play(SoundId.GraspPull, from);
            return t;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static void ClaimTarget(IWorkTarget t, object by)
        {
            if (t is Grave g) g.ClaimedBy = by;
            else if (t is Breakable b) b.ClaimedBy = by;
        }

        bool TargetAlive => _targetObject != null && _target != null && _target.IsWorkable;

        /// <summary>Where it hovers: beside the target, on the side facing where it came from.</summary>
        Vector3 HoverPoint()
        {
            var tp = _target.transform.position;
            var side = _from - tp;
            side.y = 0f;
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.forward;
            float r = _target is Breakable b ? b.Radius + 0.5f : 0.9f;
            return tp + side * r + Vector3.up * 1.2f;
        }

        void Update()
        {
            var s = GameSession.Current;
            if (_fadeT >= 0f)
            {
                _fadeT += Time.deltaTime / FadeSeconds;
                transform.localScale = Vector3.one * Mathf.Max(0f, 1f - _fadeT);
                transform.position += Vector3.up * Time.deltaTime * 1.5f;
                if (_fadeT >= 1f) Destroy(gameObject);
                return;
            }
            if (!TargetAlive) { Fade(); return; }
            if (s != null && s.Clock.Orienting) return;

            var hover = HoverPoint();
            if (_flyT < 1f)
            {
                _flyT = Mathf.Min(1f, _flyT + Time.deltaTime / FlySeconds);
                float e = 1f - (1f - _flyT) * (1f - _flyT);
                transform.position = Vector3.Lerp(_from, hover, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 1.2f;
                transform.Rotate(0f, 720f * Time.deltaTime, 0f, Space.World);
                return;
            }

            // Hover and bob, face the target, and swing at it (a chop down, a pull back).
            transform.position = hover + Vector3.up * Mathf.Sin(Time.time * 2.3f) * 0.08f;
            var look = _target.transform.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
            float speed = NecroPowers.ToolWorkSpeed;
            _swingT += Time.deltaTime * NecroPowers.ToolSwingRate;
            float phase = _swingT % 1f;
            float swing = phase < 0.7f ? Mathf.Lerp(-35f, 75f, phase / 0.7f) * (phase / 0.7f) : Mathf.Lerp(75f, -35f, (phase - 0.7f) / 0.3f);
            // The spade's blade faces sideways in its model: turn it so the player sees the broad side, not the edge.
            _model.localRotation = Quaternion.Euler(swing, _target.Kind == WorkKind.Grave ? 90f : 0f, _target.Kind == WorkKind.Grave ? 180f : 0f); // and blade down

            _strikeClock += Time.deltaTime * NecroPowers.ToolSwingRate;
            if (_strikeClock >= 1f)
            {
                _strikeClock -= 1f;
                GameAudio.Play(_target.Kind switch
                {
                    WorkKind.Wood => SoundId.AxeChop,
                    WorkKind.Metal => SoundId.PickaxeRock,
                    _ => SoundId.ShovelDig,
                }, _target.transform.position);
            }
            if (_target.ApplyWork(Time.deltaTime, speed)) Fade();
        }

        void Fade()
        {
            if (_fadeT >= 0f) return;
            _fadeT = 0f;
            if (_targetObject != null) ClaimTarget(_target, null);
        }

        void OnDestroy() => All.Remove(this);

        public static void ClearAll()
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i] != null) Destroy(All[i].gameObject);
            All.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
