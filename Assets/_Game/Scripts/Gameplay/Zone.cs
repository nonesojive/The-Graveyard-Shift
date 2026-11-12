using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// An invisible box that game code asks "is this point inside you?" (no collider, so it never
    /// blocks movement, the NavMesh bake or grave placement). Used for the top and bottom of the
    /// crypt stairs and the Necromancer's counter.
    /// </summary>
    public sealed class Zone : MonoBehaviour
    {
        [SerializeField] Vector3 size = new(2f, 2f, 2f);

        public Vector3 Size { get => size; set => size = value; }

        public bool Contains(Vector3 worldPoint)
        {
            var p = transform.InverseTransformPoint(worldPoint);
            return Mathf.Abs(p.x) <= size.x * 0.5f && Mathf.Abs(p.y) <= size.y * 0.5f && Mathf.Abs(p.z) <= size.z * 0.5f;
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.4f, 1f, 0.6f, 0.35f);
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
