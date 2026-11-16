using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The half-rotted postman of Necromancer Industries. After every shift he is summoned in at the foot of
    /// the crypt stairs with your newsletter, turns to watch you, and waits. NightController hands over the
    /// report when you're within reach and press E, then banishes him. Presentation only.
    /// </summary>
    public sealed class Mailman : MonoBehaviour
    {
        [SerializeField, Min(0.5f)] float reach = 2.6f;
        [SerializeField] float turnSpeed = 240f;

        Transform _watch;

        public void Watch(Transform target) => _watch = target;

        public bool InReach(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= reach * reach;
        }

        void Update()
        {
            if (_watch == null) return;
            var to = _watch.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
        }
    }
}
