using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>Turns a transform slowly round a local axis (the dais rune). Presentation only.</summary>
    public sealed class Spin : MonoBehaviour
    {
        [SerializeField] Vector3 axis = Vector3.up;
        [SerializeField] float degreesPerSecond = 10f;

        public void Set(Vector3 localAxis, float speed)
        {
            axis = localAxis;
            degreesPerSecond = speed;
        }

        void Update() => transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
    }
}
