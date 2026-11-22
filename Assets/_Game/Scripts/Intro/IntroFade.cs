using GraveyardShift.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GraveyardShift.Intro
{
    /// <summary>
    /// The white the intro hands over to the yard in (intro/onboarding Task 10, beat 23-25 s). Lives on the intro's UI
    /// object (its own <see cref="UIDocument"/> on <c>PS_Intro</c>, sorted over the Graveyard's UI). At activation
    /// <see cref="HandOff"/> shows a full white layer and moves the object to DontDestroyOnLoad; once the Graveyard is
    /// in and Night 0's staged nightfall is ready (<see cref="NightController.IsNightReady"/>, or after
    /// <see cref="MaxHoldSeconds"/>), the white fades out and the object destroys itself.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class IntroFade : MonoBehaviour
    {
        public const string FlashName = "Intro_Flash";
        public const float FadeSeconds = 1.4f, MaxHoldSeconds = 4f, SceneTimeoutSeconds = 30f, MaxFadeStep = 0.1f;

        UIDocument _doc;
        VisualElement _flash;
        NightController _night;
        bool _handedOff, _waitForScene, _sceneIn;
        float _held, _fade;

        public bool HandedOff => _handedOff;
        /// <summary>The white layer's opacity (1 at the hand-off, 0 when the yard shows).</summary>
        public float Opacity => _flash != null ? _flash.resolvedStyle.opacity : 0f;

        void Awake() => _doc = GetComponent<UIDocument>();

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void Start() => Build();

        void Build()
        {
            if (_flash != null || _doc == null || _doc.rootVisualElement == null) return;
            _flash = new VisualElement { name = FlashName, pickingMode = PickingMode.Ignore };
            _flash.style.position = Position.Absolute;
            _flash.style.left = 0; _flash.style.right = 0; _flash.style.top = 0; _flash.style.bottom = 0;
            _flash.style.backgroundColor = Color.white;
            _flash.style.opacity = 0f;
            _flash.style.display = DisplayStyle.None;
            _doc.rootVisualElement.Add(_flash);
        }

        /// <summary>Full white now; fades out once the yard (and Night 0) is ready. <paramref name="waitForScene"/>: a real load is activating.</summary>
        public void HandOff(bool waitForScene)
        {
            if (_handedOff) return;
            Build();
            _handedOff = true;
            _waitForScene = waitForScene;
            if (_flash != null) // null if Build found no document root: the yard simply shows without the white
            {
                _flash.style.display = DisplayStyle.Flex;
                _flash.style.opacity = 1f;
                _flash.BringToFront();
            }
            transform.SetParent(null, false);
            DontDestroyOnLoad(gameObject);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_handedOff) return;
            _sceneIn = true;
            _held = 0f; // Night 0's hold counts from the yard's arrival
            _night = FindFirstObjectByType<NightController>(); // once, on the load
        }

        void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>How far the fade-out has run, in seconds (0 until it starts).</summary>
        public float FadeElapsed => _fade;

        /// <summary>One frame of real time (Update; tests pass a long frame).</summary>
        public void Tick(float dt)
        {
            if (!_handedOff) return;
            _held += dt;
            if (_fade <= 0f)
            {
                if (_waitForScene && !_sceneIn && _held < SceneTimeoutSeconds) return;
                bool nightPending = _night != null && _night.IsOnboardingNight && !_night.IsNightReady;
                if (nightPending && _held < MaxHoldSeconds) return;
            }
            // Clamped: one long frame (a WebGL hitch) must not skip the fade-out.
            _fade += Mathf.Min(dt, MaxFadeStep);
            float a = 1f - Mathf.SmoothStep(0f, 1f, _fade / FadeSeconds);
            if (_flash != null) _flash.style.opacity = a;
            if (_fade >= FadeSeconds) Destroy(gameObject);
        }
    }
}
