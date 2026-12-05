using UnityEngine;

namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// What a blow looks like where it lands (owner, 2026-11-18: digging should feel real and tactile): a spray
    /// of dirt from a grave, chips from wood, sparks and grit from ore, plus a small nod of the camera.
    /// Listens to <see cref="PlayerVerbs.Struck"/>; the particle systems are built by the editor (NecroVfx).
    /// </summary>
    public sealed class StrikeEffects : MonoBehaviour
    {
        [SerializeField] PlayerVerbs verbs;
        [SerializeField] FirstPersonMotor motor;
        [SerializeField] ParticleSystem dirt;
        [SerializeField] ParticleSystem chips;
        [SerializeField] ParticleSystem sparks;
        [SerializeField] int dirtCount = 18;
        [SerializeField] int chipCount = 9;
        [SerializeField] int sparkCount = 12;
        [Tooltip("Degrees the camera nods on a blow.")]
        [SerializeField] float kick = 0.9f;

        /// <summary>The burst systems, for the spectral tools to copy (they spray the same dirt, chips and sparks).</summary>
        public ParticleSystem Dirt => dirt;
        public ParticleSystem Chips => chips;
        public ParticleSystem Sparks => sparks;

        void Awake()
        {
            if (verbs == null) verbs = GetComponent<PlayerVerbs>();
            if (motor == null) motor = GetComponent<FirstPersonMotor>();
        }

        void OnEnable() { if (verbs != null) verbs.Struck += OnStruck; }
        void OnDisable() { if (verbs != null) verbs.Struck -= OnStruck; }

        void OnStruck(IWorkTarget target, Vector3 point, WorkKind kind)
        {
            if (motor != null) motor.Kick(kind == WorkKind.Grave ? kick : kick * 0.7f);
            if (verbs != null) Audio.GameAudio.Strike(verbs.Equipped, kind, point);
            // Spray back toward the player, off the face that was hit.
            var back = transform.position + Vector3.up * 1.2f - point;
            var facing = back.sqrMagnitude > 0.001f ? Quaternion.LookRotation(back.normalized + Vector3.up * 0.8f) : Quaternion.identity;
            switch (kind)
            {
                case WorkKind.Grave: Burst(dirt, point, facing, dirtCount); break;
                case WorkKind.Wood: Burst(chips, point, facing, chipCount); break;
                case WorkKind.Craft: Burst(chips, point, facing, chipCount / 2); break; // the coffin bench: a few shavings
                case WorkKind.Metal:
                    Burst(sparks, point, facing, sparkCount);
                    Burst(dirt, point, facing, dirtCount / 3);
                    break;
            }
        }

        static void Burst(ParticleSystem ps, Vector3 at, Quaternion facing, int count)
        {
            if (ps == null || count <= 0) return;
            ps.transform.SetPositionAndRotation(at, facing);
            ps.Emit(count);
        }
    }
}
