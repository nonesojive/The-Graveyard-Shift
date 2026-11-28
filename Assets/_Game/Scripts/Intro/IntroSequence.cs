using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Intro
{
    /// <summary>
    /// The intro (intro/onboarding Task 10; spec "The intro scene"), about 25 s: a night drive with the radio flipping
    /// stations, a squirrel frozen in the road ("!" and a hop), the swerve into a tree, black, then a pinpoint of light
    /// growing into a rainbow-fringed wormhole that hides the Graveyard's load, and a white flash into the yard.
    /// <para><b>Clock:</b> one time <see cref="Time"/>, advanced by <see cref="IntroBeats.Advance"/> each frame. The car,
    /// the driver's head and camera, and the squirrel's run are the Timeline <c>Data/Intro/TL_Intro.playable</c> (built
    /// by <c>IntroSetup</c>), evaluated by hand at that time (<see cref="DirectorUpdateMode.Manual"/>), so the tunnel can
    /// loop and the skip can jump. The squirrel's Alert and Hop are Animator triggers, the radio text, the full-screen
    /// wormhole quad (<c>GraveyardShift/WormholeTunnel</c>) and the sound cues (<see cref="IntroCues"/>) are driven
    /// from here.</para>
    /// <para><b>Load hand-off:</b> at the black cut (12.5 s) <c>LoadSceneAsync("Graveyard")</c> starts with activation
    /// held. The tunnel loops until the load is at 0.9 (and has played at least its own length); then the flash goes
    /// white and <see cref="IntroFade.HandOff"/> carries the white into the yard while it activates.
    /// <see cref="Skip"/> (hold E) jumps straight to that. <c>RunRequest</c> is never touched, so
    /// <c>GameSession.Awake</c> takes the title's request (onboarding on).</para>
    /// <para>Nothing in <see cref="Update"/> allocates; the city is switched off at the cut, so the tunnel frames draw
    /// only the one quad.</para>
    /// </summary>
    public sealed class IntroSequence : MonoBehaviour
    {
        public const string NextScene = "Graveyard";
        public const float Length = IntroBeats.Length;
        public const float LoadReadyProgress = 0.9f;

        /// <summary>Test hook, like the title's: replaces the scene change (the intro calls it with "Graveyard" at activation and starts no real load).</summary>
        public static Action<string> SceneLoader;

        /// <summary>Test hook with <see cref="SceneLoader"/>: the fake load's progress (0.9 = ready); null = ready at once.</summary>
        public static Func<float> LoadProgress;

        public static IntroSequence Active { get; private set; }

        /// <summary>Test hook: play as if the Zenthrall pack were missing (the stand-in squirrel, hopped in code).</summary>
        public static bool ForceStandIn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active = null;
            SceneLoader = null;
            LoadProgress = null;
            ForceStandIn = false;
        }

        [SerializeField] PlayableDirector director;
        [Tooltip("The street, the cabin, the headlight: everything hidden once the screen is black (the camera stays).")]
        [SerializeField] GameObject[] hideAtCut;
        [SerializeField] Camera cam;
        [Tooltip("The camera-facing quad with GraveyardShift/WormholeTunnel: black, the light, the tunnel, the flash.")]
        [SerializeField] Renderer effect;
        [Tooltip("The squirrel's Animator (AC_Squirrel); empty for the stand-in.")]
        [SerializeField] Animator squirrelAnimator;
        [Tooltip("The Zenthrall squirrel's root (PF_Squirrel); missing on a clone without the git-ignored pack.")]
        [SerializeField] Transform squirrelModel;
        [Tooltip("The palette stand-in squirrel, always built, inactive unless the real one is missing.")]
        [SerializeField] Transform squirrelStandIn;
        [Tooltip("The \"!\" (its height is moved to suit the stand-in when that one plays).")]
        [SerializeField] Transform squirrelBang;
        [SerializeField] float standInBangHeight = 0.75f;
        [SerializeField] RadioDisplay radio;
        [SerializeField] IntroCues cues;
        [SerializeField] IntroSkip skip;
        [SerializeField] IntroFade fade;

        static readonly int AlertId = Animator.StringToHash("Alert"), HopId = Animator.StringToHash("Hop");
        static readonly int BlackId = Shader.PropertyToID("_Black"), RadiusId = Shader.PropertyToID("_Radius"),
            TunnelId = Shader.PropertyToID("_Tunnel"), TunnelTimeId = Shader.PropertyToID("_TunnelTime"),
            FlashId = Shader.PropertyToID("_Flash");

        /// <summary>The squirrel's cues, in time order: two quick hops darting into the lane, Alert ("!"), the surprised hop.</summary>
        public static readonly float[] HopTimes = { IntroBeats.SquirrelStart, IntroBeats.SquirrelStart + 0.2f, IntroBeats.SurpriseStart + 0.17f };
        public const float AlertTime = IntroBeats.SurpriseStart;
        const float StandInHopSeconds = 0.4f, StandInHopHeight = 0.14f;

        float _t, _tunnelClock, _hopAt = -10f;
        bool _loadStarted, _activated, _skipped, _looped, _worldOn = true, _effectOn = true;
        AsyncOperation _op;
        MaterialPropertyBlock _block;
        Vector3 _modelRest;
        bool _standIn;
        float _lift;

        public float Time => _t;
        public IntroBeat Beat => IntroBeats.At(_t);
        public bool Skipped => _skipped;
        public bool Activated => _activated;
        public bool LoadStarted => _loadStarted;
        public bool TunnelLooped => _looped;
        public float SkipFill => skip != null ? skip.Fill : 0f;
        public Camera Camera => cam;
        public RadioDisplay Radio => radio;
        public IntroCues Cues => cues;

        public bool LoadReady
        {
            get
            {
                if (!_loadStarted) return false;
                if (SceneLoader != null) return LoadProgress == null || LoadProgress() >= LoadReadyProgress;
                return _op == null || _op.progress >= LoadReadyProgress;
            }
        }

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            ChooseSquirrel();
            if (director != null)
            {
                director.playOnAwake = false;
                director.timeUpdateMode = DirectorUpdateMode.Manual;
            }
        }

        /// <summary>
        /// The real squirrel when its model and Animator came through (the Zenthrall pack is git-ignored: on a clone
        /// without it the prefab instance is missing and these references are null), else the stand-in, hopped in code,
        /// with the "!" moved to its height.
        /// </summary>
        void ChooseSquirrel()
        {
            bool real = !ForceStandIn && squirrelModel != null && squirrelAnimator != null
                && squirrelAnimator.runtimeAnimatorController != null;
            _standIn = !real && squirrelStandIn != null;
            if (squirrelModel != null) squirrelModel.gameObject.SetActive(real);
            if (squirrelStandIn != null)
            {
                squirrelStandIn.gameObject.SetActive(_standIn);
                _modelRest = squirrelStandIn.localPosition;
            }
            if (_standIn && squirrelBang != null)
            {
                var p = squirrelBang.localPosition;
                squirrelBang.localPosition = new Vector3(p.x, standInBangHeight, p.z);
            }
        }

        /// <summary>True when the stand-in squirrel plays (no Zenthrall pack, or <see cref="ForceStandIn"/>).</summary>
        public bool UsesStandIn => _standIn;
        /// <summary>The squirrel on show (the real model or the stand-in), and the "!".</summary>
        public Transform Squirrel => _standIn ? squirrelStandIn : squirrelModel;
        public Transform SquirrelBang => squirrelBang;
        /// <summary>The stand-in's current hop height (0 between hops).</summary>
        public float StandInLift => _lift;

        void OnEnable() => Active = this;

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        void Start()
        {
            UnityEngine.Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (director != null && director.playableAsset != null) director.RebuildGraph();
            Apply(0f);
        }

        /// <summary>Jumps the clock (tests, review shots); no cue fires for the beats jumped over.</summary>
        public void Seek(float t)
        {
            if (_activated) return;
            _t = Mathf.Clamp(t, 0f, Length);
            if (_t >= IntroBeats.CutTime && !_loadStarted) StartLoad();
            Apply(_t);
        }

        /// <summary>Hold-E: straight to the load and activation (the tunnel only while the load still needs it).</summary>
        public void Skip()
        {
            if (_activated || _skipped) return;
            _skipped = true;
            if (!_loadStarted) StartLoad();
            float to = LoadReady ? IntroBeats.FlashStart : IntroBeats.TunnelLoopStart;
            if (_t < to) _t = to;
            Cue(IntroCue.Swoosh);
            Apply(_t);
        }

        void Update()
        {
            if (_activated) return;
            float dt = UnityEngine.Time.deltaTime;
            float prev = _t;
            bool ready = LoadReady;
            if (_skipped && ready && _t < IntroBeats.FlashStart) _t = IntroBeats.FlashStart; // a skip waits for nothing more
            _t = IntroBeats.Advance(_t, dt, ready, out bool activate);
            if (_t < prev) _looped = true;
            else Fire(prev, _t);
            if (IntroBeats.At(_t) >= IntroBeat.Pinpoint) _tunnelClock += dt * IntroBeats.TunnelSpeed(_t);
            if (!_loadStarted && _t >= IntroBeats.CutTime) StartLoad();
            Apply(_t);
            if (cues != null) cues.Rush(IntroBeats.RushOn(_t), dt);
            if (activate) Activate();
        }

        void StartLoad()
        {
            _loadStarted = true;
            if (SceneLoader != null) return;
            _op = SceneManager.LoadSceneAsync(NextScene);
            if (_op == null) Debug.LogError("[Intro] can't load " + NextScene + " (is it in the build settings?)");
            else _op.allowSceneActivation = false;
        }

        void Activate()
        {
            _activated = true;
            // Activation first: nothing the fade does may strand the player on the tunnel (the scene still swaps
            // a frame or more later, after the hand-off below has moved the white to DontDestroyOnLoad).
            if (SceneLoader == null && _op != null) _op.allowSceneActivation = true;
            try
            {
                if (fade != null) fade.HandOff(SceneLoader == null && _op != null);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (SceneLoader != null) SceneLoader(NextScene);
            else if (_op == null) SceneManager.LoadScene(NextScene);
        }

        void Fire(float prev, float t)
        {
            for (int i = 0; i < IntroBeats.Flips.Length; i++)
                if (Crossed(prev, t, IntroBeats.Flips[i])) { Cue(IntroCue.RadioTuning); break; }
            for (int i = 0; i < HopTimes.Length; i++)
                if (Crossed(prev, t, HopTimes[i])) Hop();
            if (Crossed(prev, t, AlertTime))
            {
                if (!_standIn && squirrelAnimator != null) squirrelAnimator.SetTrigger(AlertId);
                Cue(IntroCue.SquirrelSqueak);
            }
            if (Crossed(prev, t, IntroBeats.SwerveStart)) Cue(IntroCue.TyreScreech);
            if (Crossed(prev, t, IntroBeats.CutTime)) Cue(IntroCue.Crash);
            if (Crossed(prev, t, IntroBeats.PinpointStart)) Cue(IntroCue.Swoosh);
            // The tunnel's rush runs by itself from the pinpoint to the flash (IntroCues.Rush, from Update).
        }

        static bool Crossed(float prev, float t, float at) => prev < at && t >= at;

        void Cue(IntroCue cue)
        {
            if (cues != null) cues.Play(cue);
        }

        void Hop()
        {
            if (!_standIn && squirrelAnimator != null) squirrelAnimator.SetTrigger(HopId);
            else _hopAt = _t;
        }

        void Apply(float t)
        {
            bool worldOn = t < IntroBeats.CutTime;
            if (worldOn != _worldOn)
            {
                _worldOn = worldOn;
                if (hideAtCut != null) foreach (var g in hideAtCut) if (g != null) g.SetActive(worldOn);
            }
            if (worldOn && director != null && director.playableAsset != null)
            {
                director.time = Mathf.Min(t, (float)director.duration);
                director.Evaluate();
            }
            if (worldOn && _standIn && squirrelStandIn != null)
            {
                float u = (t - _hopAt) / StandInHopSeconds;
                _lift = u >= 0f && u <= 1f ? Mathf.Sin(u * Mathf.PI) * StandInHopHeight : 0f;
                squirrelStandIn.localPosition = _modelRest + new Vector3(0f, _lift, 0f);
            }
            if (worldOn && radio != null) radio.Show(IntroBeats.StationAt(t), t);
            // The radio plays what its display shows, and dies with the world at the crash.
            if (cues != null) cues.Radio(worldOn ? IntroBeats.StationAt(t) : -1);

            if (effect == null) return;
            float black = IntroBeats.Black(t), radius = IntroBeats.LightRadius(t), flash = IntroBeats.Flash(t);
            bool on = black > 0.001f || radius > 0f || flash > 0f;
            if (on != _effectOn)
            {
                _effectOn = on;
                effect.enabled = on;
            }
            if (!on) return;
            effect.GetPropertyBlock(_block);
            _block.SetFloat(BlackId, black);
            _block.SetFloat(RadiusId, radius);
            _block.SetFloat(TunnelId, IntroBeats.Tunnel(t));
            _block.SetFloat(TunnelTimeId, _tunnelClock);
            _block.SetFloat(FlashId, flash);
            effect.SetPropertyBlock(_block);
        }
    }
}
