using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GraveyardShift.Gameplay.Rendering
{
    /// <summary>
    /// The forest backdrop round the piece 4 map (Task 9): many copies of one model drawn with GPU instancing, no
    /// GameObjects, colliders or shadows. The scene build fills it: the model's parts (mesh, materials, pose under the
    /// model's root) and every tree's matrix, cut into square chunks so each chunk is culled on its own bounds. It draws
    /// for every camera from <see cref="RenderPipelineManager.beginCameraRendering"/>, so edit-mode review renders get it
    /// too. Nothing is allocated per frame: the per-chunk arrays are built once when it is enabled.
    /// </summary>
    [ExecuteAlways]
    public sealed class InstancedBackdrop : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Part
        {
            public Mesh mesh;
            public Material[] materials;
            public Matrix4x4 local = Matrix4x4.identity;
        }

        [System.Serializable]
        public sealed class Chunk
        {
            public Bounds bounds;
            public List<Matrix4x4> instances = new();
        }

        [SerializeField] List<Part> parts = new();
        [SerializeField] List<Chunk> chunks = new();
        [Tooltip("Layer the instances draw on (SmallProps culls them early; Default keeps them to the far clip).")]
        [SerializeField] int layer;

        // Per chunk, per part: the instances' final matrices (instance x part pose), built on enable.
        Matrix4x4[][][] _matrices;

        public int InstanceCount
        {
            get { int n = 0; foreach (var c in chunks) n += c.instances.Count; return n; }
        }

        /// <summary>The scene build: the model's parts and the instances, chunked by <paramref name="chunkSize"/> metres.</summary>
        public void Fill(List<Part> modelParts, List<Matrix4x4> instances, float chunkSize, Vector3 modelExtent)
        {
            parts = modelParts;
            chunks = new List<Chunk>();
            var byCell = new Dictionary<(int, int), Chunk>();
            foreach (var m in instances)
            {
                Vector3 p = m.GetColumn(3);
                var key = (Mathf.FloorToInt(p.x / chunkSize), Mathf.FloorToInt(p.z / chunkSize));
                if (!byCell.TryGetValue(key, out var c))
                {
                    c = new Chunk { bounds = new Bounds(p, Vector3.zero) };
                    byCell[key] = c;
                    chunks.Add(c);
                }
                c.instances.Add(m);
                c.bounds.Encapsulate(new Bounds(p + Vector3.up * modelExtent.y * 0.5f, modelExtent * 2f));
            }
            Rebuild();
        }

        void OnEnable()
        {
            Rebuild();
            RenderPipelineManager.beginCameraRendering += Draw;
        }

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        void Rebuild()
        {
            _matrices = new Matrix4x4[chunks.Count][][];
            for (int c = 0; c < chunks.Count; c++)
            {
                var inst = chunks[c].instances;
                _matrices[c] = new Matrix4x4[parts.Count][];
                for (int p = 0; p < parts.Count; p++)
                {
                    var arr = new Matrix4x4[inst.Count];
                    for (int i = 0; i < inst.Count; i++) arr[i] = inst[i] * parts[p].local;
                    _matrices[c][p] = arr;
                }
            }
        }

        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (_matrices == null || cam == null) return;
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            for (int c = 0; c < chunks.Count && c < _matrices.Length; c++)
            {
                var chunk = chunks[c];
                for (int p = 0; p < parts.Count; p++)
                {
                    var part = parts[p];
                    if (part.mesh == null || part.materials == null) continue;
                    var arr = _matrices[c][p];
                    for (int s = 0; s < part.materials.Length && s < part.mesh.subMeshCount; s++)
                    {
                        var mat = part.materials[s];
                        if (mat == null) continue;
                        var rp = new RenderParams(mat)
                        {
                            camera = cam,
                            layer = layer,
                            worldBounds = chunk.bounds,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = true,
                        };
                        for (int from = 0; from < arr.Length; from += 1023)
                            Graphics.RenderMeshInstanced(rp, part.mesh, s, arr, Mathf.Min(1023, arr.Length - from), from);
                    }
                }
            }
        }
    }
}
