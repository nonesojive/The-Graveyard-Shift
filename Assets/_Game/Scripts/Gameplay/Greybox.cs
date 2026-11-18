using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>Placeholder geometry helpers. Everything built here gets replaced by prefabs on art week.</summary>
    public static class Greybox
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static MaterialPropertyBlock s_block;

        public static GameObject Primitive(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale,
            Color color, bool keepCollider, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            if (!keepCollider)
            {
                // DestroyImmediate outside Play mode (edit-mode tests and review captures).
                if (Application.isPlaying) Object.Destroy(go.GetComponent<Collider>());
                else Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Tint(go.GetComponent<Renderer>(), color);
            return go;
        }

        public static void Tint(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            s_block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(s_block);
            s_block.SetColor(BaseColorId, color);
            s_block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(s_block);
        }
    }
}
