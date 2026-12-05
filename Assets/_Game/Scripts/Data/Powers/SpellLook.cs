using GraveyardShift.Core.Powers;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// The look and timing of one spell (piece 2, the powers). Seeded from the throwaway spike's final defaults
    /// (the spike's <c>SpellTuning</c>) so the owner tunes it in the Inspector. Numbers that are
    /// game rules (range, mana, cooldown, targets, work speed) are not here: they come from the stat sheet through
    /// <see cref="PowerLevers"/>. No lights: effects use additive particles and emissive materials.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Powers/Spell Look", fileName = "Look_")]
    public sealed class SpellLook : ScriptableObject
    {
        public Spell spell;

        [Header("Charge")]
        [Tooltip("Seconds for the ring to grow from the tap size to full range while the key is held.")]
        public float chargeSeconds = 1.4f;
        [Tooltip("Growth curve: 1 is linear, above 1 starts slow.")]
        public float chargeCurve = 1.4f;
        [Tooltip("Seconds between one target's cast and the next.")]
        public float stagger = 0.12f;
        public float ringBrightness = 1f;

        [Header("Timing")]
        public float gatherSeconds = 1.1f;
        public float morphSeconds = 0.6f;
        public float blendSeconds = 0.3f;
        public float fadeSeconds = 0.7f;
        public float strokeRate = 1.1f;
        public float startStrokeAt = 0.25f;
        public float morphSpin = 1080f;
        [Tooltip("Stroke beats (0..1 of a stroke). Shovel: stab starts, hits, pry starts, dirt flies. Axe and pick: swing starts, bites, pull starts, rests.")]
        public float beat1 = 0.4f, impactAt = 0.52f, beat3 = 0.62f, beat4 = 0.82f;

        [Header("Motion")]
        public float hoverHeight = 1.7f;
        public float liftHeight = 0.9f;
        public float strikeDepth = 0.28f;
        public float windAngle = 15f;
        public float strikeAngle = 8f;
        public float recoverAngle = 45f;

        [Header("Look")]
        public float toolSize = 1.3f;
        public float ghostIntensity = 1.6f;
        public float ghostAlpha = 0.85f;
        [Tooltip("Euler turn that sets the tool model's haft and head in the swing plane.")]
        public Vector3 orient = new Vector3(0f, 90f, 180f);
        public float swirlRadius = 0.9f;
        public float swirlRate = 110f;
        public float swirlSpin = 5f;
        public float coreSize = 0.6f;
        public float runeSize = 2.4f;
        public float runeAlpha = 0.7f;
        public float runeWorkFactor = 0.45f;
        public int wispCount = 3;
        public int moteBurst = 24;
        public int debrisOnImpact = 10;
        public int debrisOnFling = 22;
        public float wispOrbit = 0.45f;
        public float wispSpeed = 5f;
        public float wispDance = 0.35f;
        public float moteRate = 22f;
        public float moteDance = 0.6f;
        public Color green = new Color(0.45f, 1f, 0.55f, 1f);
        public Color pale = new Color(0.8f, 1f, 0.75f, 1f);

        /// <summary>Resets every field to the spike's final default for the spell (the values the look assets are seeded with).</summary>
        public void ApplyDefaults(Spell forSpell)
        {
            spell = forSpell;
            chargeSeconds = 1.4f; chargeCurve = 1.4f; stagger = 0.12f; ringBrightness = 1f;
            gatherSeconds = 1.1f; morphSeconds = 0.6f; blendSeconds = 0.3f; fadeSeconds = 0.7f; strokeRate = 1.1f; startStrokeAt = 0.25f;
            morphSpin = 1080f;
            ghostIntensity = 1.6f; ghostAlpha = 0.85f;
            swirlRadius = 0.9f; swirlRate = 110f; swirlSpin = 5f; coreSize = 0.6f; runeSize = 2.4f; runeAlpha = 0.7f; runeWorkFactor = 0.45f;
            wispCount = 3; moteBurst = 24;
            wispOrbit = 0.45f; wispSpeed = 5f; wispDance = 0.35f; moteRate = 22f; moteDance = 0.6f;
            green = new Color(0.45f, 1f, 0.55f, 1f);
            pale = new Color(0.8f, 1f, 0.75f, 1f);

            switch (forSpell)
            {
                case Spell.SpectralPick:
                    strokeRate = 0.9f; startStrokeAt = 0.1f;
                    beat1 = 0.4f; impactAt = 0.55f; beat3 = 0.66f; beat4 = 0.85f;
                    hoverHeight = 2.0f; liftHeight = 1.0f; strikeDepth = 0.06f; windAngle = 105f; strikeAngle = 35f; recoverAngle = 30f;
                    toolSize = 1.2f; orient = new Vector3(0f, 90f, 90f);
                    runeSize = 2.6f;
                    debrisOnImpact = 14; debrisOnFling = 0;
                    break;
                case Spell.SpectralAxe:
                    strokeRate = 1.0f; startStrokeAt = 0.1f;
                    beat1 = 0.42f; impactAt = 0.55f; beat3 = 0.68f; beat4 = 0.85f;
                    hoverHeight = 1.9f; liftHeight = 1.0f; strikeDepth = 0.08f; windAngle = 75f; strikeAngle = 4f; recoverAngle = 25f;
                    toolSize = 1.2f; orient = new Vector3(90f, 0f, 0f);
                    runeSize = 2.2f;
                    debrisOnImpact = 12; debrisOnFling = 0;
                    break;
                default:
                    // The shovel; Raise Dead only uses the charge numbers (its stagger was 0.18 in the spike).
                    beat1 = 0.4f; impactAt = 0.52f; beat3 = 0.62f; beat4 = 0.82f;
                    hoverHeight = 1.7f; liftHeight = 0.9f; strikeDepth = 0.28f; windAngle = 15f; strikeAngle = 8f; recoverAngle = 45f;
                    toolSize = 1.3f; orient = new Vector3(0f, 90f, 180f);
                    debrisOnImpact = 10; debrisOnFling = 22;
                    if (forSpell == Spell.RaiseDead) stagger = 0.18f;
                    break;
            }
        }
    }
}
