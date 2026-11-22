using GraveyardShift.Core.Audio;
using UnityEngine;

namespace GraveyardShift.Intro
{
    /// <summary>The intro's sound cues, by name (spec: audio is hooks only; the owner is gathering sounds).</summary>
    public enum IntroCue { RadioTuning, SquirrelSqueak, TyreScreech, Crash, Swoosh, TunnelRush }

    /// <summary>
    /// Named sound hooks for the intro (intro/onboarding Task 10). <see cref="IntroSequence"/> calls <see cref="Play"/> on
    /// each beat; every cue is silent until a clip is assigned here (an AudioSource is only made once one is). Plays on
    /// the effects channel of the <see cref="AudioBus"/>.
    /// </summary>
    public sealed class IntroCues : MonoBehaviour
    {
        [SerializeField] AudioClip radioTuning;
        [SerializeField] AudioClip squirrelSqueak;
        [SerializeField] AudioClip tyreScreech;
        [SerializeField] AudioClip crash;
        [SerializeField] AudioClip swoosh;
        [SerializeField] AudioClip tunnelRush;

        AudioSource _source;

        /// <summary>How many cues have been asked for (clip or not), and the last one: for tests.</summary>
        public int Count { get; private set; }
        public IntroCue Last { get; private set; }

        public AudioClip ClipFor(IntroCue cue) => cue switch
        {
            IntroCue.RadioTuning => radioTuning,
            IntroCue.SquirrelSqueak => squirrelSqueak,
            IntroCue.TyreScreech => tyreScreech,
            IntroCue.Crash => crash,
            IntroCue.Swoosh => swoosh,
            IntroCue.TunnelRush => tunnelRush,
            _ => null,
        };

        public void Play(IntroCue cue)
        {
            Count++;
            Last = cue;
            var clip = ClipFor(cue);
            if (clip == null) return;
            if (_source == null)
            {
                _source = gameObject.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            _source.PlayOneShot(clip, AudioBus.Volume(AudioBus.Channel.Effects));
        }
    }
}
