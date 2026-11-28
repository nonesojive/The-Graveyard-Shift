using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Audio;
using UnityEngine;

namespace GraveyardShift.Intro
{
    /// <summary>The intro's sound cues, by name (spec: audio is hooks only; the owner is gathering sounds).</summary>
    public enum IntroCue { RadioTuning, SquirrelSqueak, TyreScreech, Crash, Swoosh, TunnelRush }

    /// <summary>
    /// Named sound hooks for the intro (intro/onboarding Task 10). <see cref="IntroSequence"/> calls <see cref="Play"/> on
    /// each beat. A clip assigned here wins; otherwise the cue plays its sound from the game's sound bank (playtest
    /// 2026-11-23: the owner's picks, under <c>Assets/_Game/Audio/*/16 Intro/</c>). Effects channel of the <see cref="AudioBus"/>.
    /// The car radio (<see cref="Radio"/>): each station plays its own loop (a song, or static between stations) through
    /// a low-pass filter so it sounds like the dashboard speaker, and stops when the world cuts to black.
    /// </summary>
    public sealed class IntroCues : MonoBehaviour
    {
        [SerializeField] AudioClip radioTuning;
        [SerializeField] AudioClip squirrelSqueak;
        [SerializeField] AudioClip tyreScreech;
        [SerializeField] AudioClip crash;
        [SerializeField] AudioClip swoosh;
        [SerializeField] AudioClip tunnelRush;

        /// <summary>How the dashboard speaker muffles the radio (Hz).</summary>
        const float RadioCutoff = 3200f;

        AudioSource _source, _radio;
        int _station = -1;

        /// <summary>How many cues have been asked for (clip or not), and the last one: for tests.</summary>
        public int Count { get; private set; }
        public IntroCue Last { get; private set; }
        /// <summary>The station the radio is playing (-1 off): for tests.</summary>
        public int RadioStation => _station;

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

        /// <summary>The bank sound a cue falls back to.</summary>
        public static SoundId SoundFor(IntroCue cue) => cue switch
        {
            IntroCue.RadioTuning => SoundId.IntroRadioStatic,
            IntroCue.SquirrelSqueak => SoundId.IntroAlert,
            IntroCue.TyreScreech => SoundId.IntroTyreScreech,
            IntroCue.Crash => SoundId.IntroCrash,
            IntroCue.Swoosh => SoundId.IntroSwoosh,
            IntroCue.TunnelRush => SoundId.IntroTunnelRush,
            _ => SoundId.None,
        };

        /// <summary>The loop a station plays: static between stations, the jazz, the squirrel show.</summary>
        public static SoundId StationSound(string station)
        {
            if (string.IsNullOrEmpty(station)) return SoundId.None;
            if (station.Contains("JAZZ")) return SoundId.IntroRadioJazz;
            if (station.Contains("SQUIRREL")) return SoundId.IntroRadioSquirrel;
            if (station.Contains("COFFEE")) return SoundId.IntroRadioCoffee;
            if (station.Contains("FUNK")) return SoundId.IntroRadioFunk;
            if (station.Contains("EASY")) return SoundId.IntroRadioEasy;
            if (station.Contains("8-BIT")) return SoundId.IntroRadio8Bit;
            return SoundId.IntroRadioStatic;
        }

        public void Play(IntroCue cue)
        {
            Count++;
            Last = cue;
            // The tuning crackle is the static station's own loop now (Radio), not a one-shot on top of it.
            if (cue == IntroCue.RadioTuning && radioTuning == null) return;
            var clip = ClipFor(cue);
            if (clip == null)
            {
                GameAudio.Play(SoundFor(cue));
                return;
            }
            if (_source == null)
            {
                _source = gameObject.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            _source.PlayOneShot(clip, AudioBus.Volume(AudioBus.Channel.Effects));
        }

        /// <summary>
        /// Tunes the radio to <paramref name="station"/> (an index into <see cref="RadioDisplay.Stations"/>; -1 turns it
        /// off). Each station's loop starts where it would be had it been playing all along, so flipping back resumes.
        /// </summary>
        public void Radio(int station)
        {
            if (station == _station) return;
            _station = station;
            if (_radio == null)
            {
                _radio = gameObject.AddComponent<AudioSource>();
                _radio.playOnAwake = false;
                _radio.loop = true;
                _radio.spatialBlend = 0f;
                var lp = gameObject.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = RadioCutoff;
            }
            if (station < 0 || station >= RadioDisplay.Stations.Length)
            {
                _radio.Stop();
                return;
            }
            var clip = GameAudio.ClipFor(StationSound(RadioDisplay.Stations[station]), out float volume);
            if (clip == null) { _radio.Stop(); return; }
            _radio.clip = clip;
            _radio.volume = volume;
            // Only a loaded clip has a length (WebGL logs a warning for every read of a streamed one that isn't).
            _radio.time = clip.loadState == AudioDataLoadState.Loaded ? Mathf.Repeat(Time.time, Mathf.Max(0.1f, clip.length - 0.1f)) : 0f;
            _radio.Play();
        }

        /// <summary>
        /// How often the rush asks the bank for its sound while it is on. The bank's "Intro: tunnel rush" slot plays one
        /// voice at a time (its whooshes are 1.5-3.3 s), so a request while one still plays is dropped and the next
        /// whoosh starts within this long of the last one ending: one continuous rush, re-triggered.
        /// </summary>
        public const float RushEvery = 0.25f;

        AudioSource _rushLoop;
        float _rushIn;
        bool _rushOn;

        /// <summary>How many times the rush has asked for its sound (played or not): for tests.</summary>
        public int RushRequests { get; private set; }
        public bool RushPlaying => _rushOn;

        /// <summary>
        /// The tunnel's rush (owner playtest 2026-11-27), called every frame by <see cref="IntroSequence"/>: while
        /// <paramref name="on"/> (the pinpoint to the flash, the loop included) it re-triggers
        /// <see cref="SoundId.IntroTunnelRush"/> every <see cref="RushEvery"/> s of real time, the first request at once.
        /// An assigned <c>tunnelRush</c> clip plays as a loop on its own source instead. Silent without a clip. Allocates nothing.
        /// </summary>
        public void Rush(bool on, float dt)
        {
            if (!on)
            {
                if (_rushOn && _rushLoop != null) _rushLoop.Stop();
                _rushOn = false;
                _rushIn = 0f;
                return;
            }
            if (tunnelRush != null)
            {
                if (_rushLoop == null)
                {
                    _rushLoop = gameObject.AddComponent<AudioSource>();
                    _rushLoop.playOnAwake = false;
                    _rushLoop.loop = true;
                    _rushLoop.spatialBlend = 0f;
                    _rushLoop.clip = tunnelRush;
                }
                if (!_rushOn)
                {
                    RushRequests++;
                    _rushLoop.volume = AudioBus.Volume(AudioBus.Channel.Effects);
                    _rushLoop.Play();
                }
                _rushOn = true;
                return;
            }
            _rushOn = true;
            _rushIn -= Mathf.Max(0f, dt);
            if (_rushIn > 0f) return;
            _rushIn += RushEvery;
            if (_rushIn <= 0f) _rushIn = RushEvery; // a huge dt
            RushRequests++;
            GameAudio.Play(SoundId.IntroTunnelRush);
        }

        void OnDisable()
        {
            if (_radio != null) _radio.Stop();
            _station = -1;
            if (_rushLoop != null) _rushLoop.Stop();
            _rushOn = false;
            _rushIn = 0f;
        }
    }
}
