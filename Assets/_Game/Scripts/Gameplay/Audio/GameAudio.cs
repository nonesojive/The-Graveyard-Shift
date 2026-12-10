using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Economy;
using GraveyardShift.Core.Night;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Audio
{
    /// <summary>
    /// The game's one sound service (owner, 2026-11-23: "wire the kept sounds into the game"). Gameplay calls the
    /// static verbs (<see cref="Play"/>, <see cref="Strike"/>, <see cref="PickUp"/>, <see cref="Land"/>...) and this
    /// object plays them from the <see cref="SoundBank"/>. It also listens to the game's existing events (breaks,
    /// graves opened, deposits, minions clocking off) and reads the night clock each frame, so the night flow,
    /// ambience and music need no calls at all.
    /// One instance, made at start-up and kept across scenes. One-shots come from a fixed pool of sources (no
    /// allocation per sound); loops (ambience, music, the portal hum, the Grasp, the furnace) have a source each and
    /// fade. Volumes follow <see cref="AudioBus"/> (Master is the listener's). The Esc menu (timeScale 0) pauses world
    /// sounds; UI and music keep going. A sound whose clips are missing (a fresh clone: the bought clips are
    /// git-ignored) is silent, but its request is still counted (<see cref="Requests"/>, for tests).
    /// Timing and variation come from its own xorshift, never the run's RNG streams.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        const int PoolSize = 24;
        const float LoopFade = 1.2f, MusicFade = 2.0f;
        const float BigDepositWindow = 1.0f;
        const int BigDepositCount = 5;

        static GameAudio s_instance;
        static readonly Dictionary<SoundId, int> s_requests = new();
        static bool s_disabled;

        SoundBank _bank;
        AudioSource[] _pool;
        SoundBank.Channel[] _poolChannel;
        readonly Dictionary<SoundId, float> _lastPlayed = new();
        readonly Dictionary<SoundId, int> _voices = new();
        readonly Dictionary<AudioSource, SoundId> _playingId = new();
        uint _rng = 0x9E3779B9u;
        int _next;
        bool _paused;

        Loop _ambNight, _ambCrickets, _ambWorkshop, _music, _hum, _grasp, _furnace, _breath, _tick;
        NightPhase _phase = NightPhase.Idle;
        bool _sawSession, _wonPlayed;
        float _gustIn = 12f, _dripIn = 4f, _groanIn = 6f, _shuffleIn = 1f, _haulersIn;
        readonly List<MinionBrain> _haulers = new();
        float _depositWindowStart = -10f;
        int _depositsInWindow;
        PlayerVerbs _verbs;
        FirstPersonMotor _motor;
        float _stepDistance;
        bool _wasExhausted;

        // ───────────────────────────── statics (the seam) ─────────────────────────────

        /// <summary>How many times a sound was asked for since start-up (or <see cref="ResetCounts"/>), played or not.</summary>
        public static int Requests(SoundId id) => s_requests.TryGetValue(id, out int n) ? n : 0;

        public static void ResetCounts() => s_requests.Clear();

        public static GameAudio Instance => s_instance;

        /// <summary>Plays a sound: at <paramref name="at"/> if it is a 3D one, else flat. Safe to call from anywhere, any time.</summary>
        public static void Play(SoundId id, Vector3 at = default, float volumeScale = 1f)
        {
            if (id == SoundId.None) return;
            s_requests[id] = Requests(id) + 1;
            var a = Ensure();
            if (a != null) a.PlayNow(id, at, volumeScale);
        }

        /// <summary>
        /// A clip for <paramref name="id"/> and the level it plays at (its bank volume times its channel's slider), for a
        /// caller that runs its own source (the intro's car radio). Null when the sound has no clip (a fresh clone).
        /// </summary>
        public static AudioClip ClipFor(SoundId id, out float volume)
        {
            volume = 0f;
            var a = Ensure();
            var e = a != null && a._bank != null ? a._bank.Get(id) : null;
            if (e == null) return null;
            volume = e.volume * ChannelVolume(e.channel);
            return e.Pick(a.Next01);
        }

        /// <summary>A blow landed: the sound for this tool on this kind of thing.</summary>
        public static void Strike(Equip tool, WorkKind kind, Vector3 at)
        {
            var id = (tool, kind) switch
            {
                (_, WorkKind.Craft) => SoundId.PunchWood, // the coffin bench, whatever is in hand (hand speed)
                (Equip.Hands, WorkKind.Grave) => SoundId.HandsScoop,
                (Equip.Hands, WorkKind.Wood) => SoundId.PunchWood,
                (Equip.Hands, WorkKind.Metal) => SoundId.PickaxeRock,
                (Equip.Digger, _) => SoundId.ShovelDig,
                (Equip.Axe, _) => SoundId.AxeChop,
                (Equip.Pick, _) => SoundId.PickaxeRock,
                _ => SoundId.None,
            };
            Play(id, at, tool == Equip.Hands && kind == WorkKind.Metal ? 0.6f : 1f);
        }

        /// <summary>What a piece of loot sounds like: remains are bone (small) or body (big); goods are wood (only Wood) or metal; coins jingle.</summary>
        public enum LootSound { Bone, Body, Metal, Wood, Coin }

        public static LootSound SoundOf(LootDef def)
        {
            if (def == null) return LootSound.Metal;
            if (def.kind == LootKind.Remains) return def.slots >= 3 ? LootSound.Body : LootSound.Bone;
            if (!string.IsNullOrEmpty(def.name) && def.name.IndexOf("Coin", System.StringComparison.OrdinalIgnoreCase) >= 0) return LootSound.Coin;
            if (def.yields != null && def.yields.Length > 0)
            {
                bool woodOnly = true;
                foreach (var y in def.yields) if (y.resource != Resource.Wood) { woodOnly = false; break; }
                if (woodOnly) return LootSound.Wood;
            }
            return LootSound.Metal;
        }

        /// <summary>The player took a piece of loot into their hands.</summary>
        public static void PickUp(LootDef def)
        {
            switch (SoundOf(def))
            {
                case LootSound.Bone: Play(SoundId.PickUpBone); break;
                case LootSound.Body: Play(SoundId.PickUpBody); break;
                case LootSound.Wood: Play(SoundId.PickUpWood); break;
                case LootSound.Coin: Play(SoundId.CoinJingle); break;
                default: Play(SoundId.PickUpMetal); break;
            }
        }

        /// <summary>A piece of loot finished its flight and hit the ground.</summary>
        public static void Land(LootDef def, Vector3 at)
        {
            var id = SoundOf(def) switch
            {
                LootSound.Bone => SoundId.LandBone,
                LootSound.Body => SoundId.LandBody,
                LootSound.Wood => SoundId.LandWood,
                _ => SoundId.LandMetal,
            };
            Play(id, at);
        }

        /// <summary>The instance, made on first use (only while playing; never in edit mode or a headless sim).</summary>
        static GameAudio Ensure()
        {
            if (s_instance != null || s_disabled || !Application.isPlaying) return s_instance;
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            return s_instance = go.AddComponent<GameAudio>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => Ensure();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_instance = null;
            s_requests.Clear();
            s_disabled = false;
        }

        // ───────────────────────────── life ─────────────────────────────

        void Awake()
        {
            if (s_instance != null && s_instance != this) { Destroy(gameObject); return; }
            s_instance = this;
            _bank = Resources.Load<SoundBank>(SoundBank.ResourcePath);
            _pool = new AudioSource[PoolSize];
            _poolChannel = new SoundBank.Channel[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var child = new GameObject("Voice " + i);
                child.transform.SetParent(transform, false);
                _pool[i] = NewSource(child);
            }
            _ambNight = new Loop(NewSource(gameObject), LoopFade);
            _ambCrickets = new Loop(NewSource(gameObject), LoopFade);
            _music = new Loop(NewSource(gameObject), MusicFade);
            _grasp = new Loop(NewSource(gameObject), 0.25f);
            _breath = new Loop(NewSource(gameObject), 0.6f);
            _tick = new Loop(NewSource(gameObject), 0.15f);
            _ambWorkshop = new Loop(NewSource(gameObject), LoopFade);
            var humGo = new GameObject("Portal hum");
            humGo.transform.SetParent(transform, false);
            _hum = new Loop(NewSource(humGo), LoopFade);
            var furnaceGo = new GameObject("Furnace");
            furnaceGo.transform.SetParent(transform, false);
            _furnace = new Loop(NewSource(furnaceGo), 0.8f);
            _music.Source.ignoreListenerPause = true;
        }

        static AudioSource NewSource(GameObject go)
        {
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            return s;
        }

        void OnEnable()
        {
            Breakable.Broke += OnBroke;
            Grave.Opened += OnGraveOpened;
            Portal.Deposited += OnDeposited;
            MinionBrain.WentOffDuty += OnOffDuty;
            AudioBus.Changed += OnVolumes;
        }

        void OnDisable()
        {
            Breakable.Broke -= OnBroke;
            Grave.Opened -= OnGraveOpened;
            Portal.Deposited -= OnDeposited;
            MinionBrain.WentOffDuty -= OnOffDuty;
            AudioBus.Changed -= OnVolumes;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        float Next01()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / (float)0x1000000;
        }

        static float ChannelVolume(SoundBank.Channel c) => c switch
        {
            SoundBank.Channel.Music => AudioBus.Volume(AudioBus.Channel.Music),
            SoundBank.Channel.Ambience => AudioBus.Volume(AudioBus.Channel.Ambience),
            _ => AudioBus.Volume(AudioBus.Channel.Effects),
        };

        // ───────────────────────────── one-shots ─────────────────────────────

        void PlayNow(SoundId id, Vector3 at, float volumeScale)
        {
            var e = _bank != null ? _bank.Get(id) : null;
            if (e == null) return;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(id, out float last) && now - last < e.minGap) return;
            if (_voices.TryGetValue(id, out int v) && v >= Mathf.Max(1, e.maxVoices)) return;
            var clip = e.Pick(Next01);
            if (clip == null) return;
            _lastPlayed[id] = now;

            var src = TakeVoice();
            if (_playingId.TryGetValue(src, out var was)) { _voices[was] = Mathf.Max(0, (_voices.TryGetValue(was, out int w) ? w : 1) - 1); _playingId.Remove(src); }
            src.transform.position = at;
            src.spatialBlend = e.spatial ? 1f : 0f;
            src.minDistance = e.minDistance;
            src.maxDistance = Mathf.Max(e.minDistance + 0.1f, e.maxDistance);
            src.pitch = Mathf.Lerp(e.pitch.x, e.pitch.y, Next01());
            src.volume = e.volume * volumeScale * ChannelVolume(e.channel);
            src.ignoreListenerPause = e.channel == SoundBank.Channel.Ui;
            src.clip = clip;
            src.loop = false;
            src.Play();
            int idx = System.Array.IndexOf(_pool, src);
            if (idx >= 0) _poolChannel[idx] = e.channel;
            _playingId[src] = id;
            _voices[id] = (_voices.TryGetValue(id, out int c) ? c : 0) + 1;
        }

        /// <summary>A free voice, or the oldest one (round robin) when all are busy.</summary>
        AudioSource TakeVoice()
        {
            for (int k = 0; k < PoolSize; k++)
            {
                int i = (_next + k) % PoolSize;
                if (!_pool[i].isPlaying && !(_paused && _pool[i].time > 0f)) { _next = (i + 1) % PoolSize; return _pool[i]; }
            }
            var s = _pool[_next];
            _next = (_next + 1) % PoolSize;
            s.Stop();
            return s;
        }

        void ReleaseFinished()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                var s = _pool[i];
                if (s.isPlaying || _paused) continue;
                if (_playingId.TryGetValue(s, out var id))
                {
                    _playingId.Remove(s);
                    if (_voices.TryGetValue(id, out int n)) _voices[id] = Mathf.Max(0, n - 1);
                }
            }
        }

        // ───────────────────────────── loops ─────────────────────────────

        sealed class Loop
        {
            public readonly AudioSource Source;
            readonly float _fade;
            SoundId _id;
            float _level, _target, _baseVolume = 1f;
            SoundBank.Channel _channel;

            public Loop(AudioSource source, float fade)
            {
                Source = source;
                _fade = fade;
                Source.loop = true;
            }

            /// <summary>The loop it plays or fades out; None once silent after a fade to None.</summary>
            public SoundId Id => _wantNone && !_playing ? SoundId.None : _id;

            // A fade to None pauses the source and keeps its clip: stopping a streamed clip (the music and ambience are
            // streamed) tears its stream down on the main thread, 4-8 ms in the editor (SoundHandle.Instance.Destructor),
            // which landed on the late game's second-nightfall bake frame (piece 3 fix wave, I2). Wanted again, it carries
            // on where it paused; only a different clip stops and swaps.
            bool _wantNone, _paused;

            /// <summary>An extra factor on the loop's volume (the clock tick swells toward zero).</summary>
            public float Scale = 1f;

            /// <summary>Fades to <paramref name="id"/> (None: fade out). A different id fades out first, then swaps.</summary>
            public void Want(SoundId id, SoundBank bank, System.Func<float> next01)
            {
                if (id == SoundId.None) { _wantNone = true; _target = 0f; return; } // fade out; paused once silent (Tick)
                _wantNone = false;
                if (id == _id && Source.clip != null)
                {
                    _target = 1f;
                    if (!_playing)
                    {
                        if (_paused) Source.UnPause(); else Source.Play();
                        _paused = false;
                        _playing = true;
                    }
                    return;
                }
                if (_level > 0.001f && Source.clip != null) { _target = 0f; return; } // fade the old one out first
                _id = id;
                Source.Stop();
                _playing = false;
                _paused = false;
                Source.clip = null;
                var e = id != SoundId.None && bank != null ? bank.Get(id) : null;
                var clip = e?.Pick(next01);
                if (clip == null) { _target = 0f; return; }
                _baseVolume = e.volume;
                _channel = e.channel;
                Source.clip = clip;
                Source.spatialBlend = e.spatial ? 1f : 0f;
                Source.minDistance = e.minDistance;
                Source.maxDistance = Mathf.Max(e.minDistance + 0.1f, e.maxDistance);
                Source.pitch = 1f;
                // Don't always start at the top. Only once the clip has loaded: on WebGL a streamed clip that isn't loaded
                // yet logs "Trying to get length of sound which is not loaded yet" for every read (hundreds per load in the
                // browser bench, 2026-11-24), and the console is slow there.
                float start = 0f;
                if (clip.loadState == AudioDataLoadState.Loaded && clip.length > 4f) start = next01() * clip.length * 0.8f;
                else next01(); // keep the draw count the same either way
                if (start > 0f) Source.time = start; // the setter reads the length too
                _level = 0f;
                _target = 1f;
                Source.volume = 0f;
                Source.Play();
                _playing = true;
            }

            bool _playing;

            public void Tick(float dt)
            {
                _level = Mathf.MoveTowards(_level, _target, dt / Mathf.Max(0.01f, _fade));
                Source.volume = _level * _baseVolume * Scale * ChannelVolume(_channel);
                // Our own flag, not Source.isPlaying: on WebGL that asks a not-yet-loaded clip for its length every frame.
                if (_playing && _level <= 0f && _target <= 0f) { Source.Pause(); _playing = false; _paused = true; }
            }
        }

        // ───────────────────────────── events ─────────────────────────────

        void OnBroke(Breakable b)
        {
            if (b == null) return;
            var at = b.transform.position;
            if (b.Kind == WorkKind.Metal) Play(SoundId.OreBreaks, at);
            else if (b.Label != null && (b.Label.Contains("Tree") || b.Label.Contains("Sapling")))
            {
                Play(SoundId.CrossBreaks, at);
                Play(SoundId.TreeFalls, at);
            }
            else Play(SoundId.CrossBreaks, at);
        }

        void OnGraveOpened(Grave g)
        {
            if (g == null) return;
            Play(SoundId.GraveDugOut, g.transform.position);
            Play(SoundId.LootPopsOut, g.transform.position);
        }

        /// <summary>
        /// The deposit sound for what a deposit paid (the resource it paid most of). A deposit that pays nothing (a material,
        /// a coffin crate) has none: <c>false</c>, so it no longer plays the Power sound (Task 10).
        /// </summary>
        public static bool TryDepositSound(in ResourceSet gained, out SoundId id)
        {
            id = SoundId.DepositPower;
            if (gained.IsZero) return false;
            Resource best = Resource.Power;
            double most = -1;
            foreach (Resource r in System.Enum.GetValues(typeof(Resource)))
            {
                double v = gained[r];
                if (v > most) { most = v; best = r; }
            }
            id = best switch { Resource.Metal => SoundId.DepositMetal, Resource.Wood => SoundId.DepositWood, _ => SoundId.DepositPower };
            return true;
        }

        void OnDeposited(ResourceSet gained, int count, CarryStack who)
        {
            var at = Portal.Active != null ? Portal.Active.transform.position : Vector3.zero;
            Play(SoundId.LootDrawnIn, at);
            // A material or a crate pays no resource: the drawn-in sound is all it gets (no Power chime).
            if (TryDepositSound(gained, out var sound)) Play(sound, at);
            float now = Time.unscaledTime;
            if (now - _depositWindowStart > BigDepositWindow) { _depositWindowStart = now; _depositsInWindow = 0; }
            if (++_depositsInWindow == BigDepositCount) Play(SoundId.BigDeposit, at);
        }

        // The clock-off sting plays once a night, for the first minion off duty (fix wave 2026-11-27: it played once per
        // minion); each minion's own sink still plays GraveSummon's banish. Keyed by the session and its night index, so
        // a new run's Night 1 gets it again.
        GameSession _clockOffSession, _eventsSession;
        int _clockOffNight = -1;

        void OnOffDuty(MinionBrain m)
        {
            var s = GameSession.Current;
            int night = s != null && s.Clock != null ? s.Clock.NightIndex : -1;
            if (ReferenceEquals(s, _clockOffSession) && night == _clockOffNight) return;
            _clockOffSession = s;
            _clockOffNight = night;
            Play(SoundId.MinionsClockOff);
        }

        void OnVolumes()
        {
            // Loops pick up the new levels on their next Tick; one-shots in flight keep theirs (they're short).
        }

        // ───────────────────────────── per frame ─────────────────────────────

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool paused = Time.timeScale == 0f;
            if (paused != _paused) SetPaused(paused);
            ReleaseFinished();

            var s = GameSession.Current;
            // Every GameSession.Awake clears the scene's static events (SceneStatics), this service's handlers with them
            // (it outlives scenes and subscribed in OnEnable, before the Graveyard loaded): subscribe again once per new
            // session (fix wave 2026-11-27, found when the clock-off sting never came in the Graveyard scene).
            if (s != null && !ReferenceEquals(s, _eventsSession) && isActiveAndEnabled)
            {
                _eventsSession = s;
                OnDisable();
                OnEnable();
            }
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Idle;
            if (s != null && !_sawSession) { _sawSession = true; _phase = phase; }
            if (phase != _phase) OnPhase(_phase, phase);
            _phase = phase;

            bool night = phase == NightPhase.Running || phase == NightPhase.Overtime;
            bool below = phase == NightPhase.Day || phase == NightPhase.Report;
            bool title = UI.TitleScreen.Active != null;

            if (!paused && s != null)
            {

                // Gusts over the night, drips in the workshop.
                if (night && (_gustIn -= dt) <= 0f) { _gustIn = 14f + Next01() * 22f; Play(SoundId.WindGust, default, 0.5f + 0.4f * Next01()); }
                if (night && (_groanIn -= dt) <= 0f) { _groanIn = 9f + Next01() * 8f; Groan(); }
                if (night && (_shuffleIn -= dt) <= 0f) { _shuffleIn = 0.9f + Next01() * 0.7f; Shuffle(); }
                if (below && (_dripIn -= dt) <= 0f) { _dripIn = 3.5f + Next01() * 6f; Play(SoundId.WorkshopDrip, default, 0.35f + 0.3f * Next01()); }

                if (!_wonPlayed && s.HasWon) { _wonPlayed = true; }
            }

            // Ambience and music follow where you are.
            _ambNight.Want(night ? SoundId.AmbNight : SoundId.None, _bank, Next01);
            _ambCrickets.Want(night ? SoundId.AmbNightCrickets : SoundId.None, _bank, Next01);
            _ambWorkshop.Want(below ? SoundId.AmbWorkshop : SoundId.None, _bank, Next01);
            // The clock ticks through the last ten seconds of the night (owner, 2026-11-23), and stops as the timer runs out.
            _tick.Want(LastTenSeconds(s, phase) ? SoundId.ClockTick : SoundId.None, _bank, Next01);
            SoundId music = title ? SoundId.MusicTitle
                : _wonPlayed ? SoundId.MusicWin
                : phase == NightPhase.Overtime ? SoundId.MusicOvertime
                : phase == NightPhase.Running ? SoundId.MusicNight
                : below ? SoundId.MusicWorkshop
                : SoundId.None;
            _music.Want(music, _bank, Next01);

            // The portal hums at night; the Grasp sucks while held; the furnace roars while smelting.
            var portal = Portal.Active;
            if (portal != null) _hum.Source.transform.position = portal.transform.position;
            _hum.Want(night && portal != null ? SoundId.PortalHum : SoundId.None, _bank, Next01);
            if (_verbs == null && s != null) _verbs = FindAnyObjectByType<PlayerVerbs>();
            if (_motor == null && s != null) _motor = FindAnyObjectByType<FirstPersonMotor>();
            if (!paused) Steps(dt);
            bool exhausted = _verbs != null && _verbs.Stamina.Exhausted;
            if (_wasExhausted && !exhausted) Play(SoundId.CatchBreath);
            _wasExhausted = exhausted;
            _breath.Want(exhausted ? SoundId.HeavyBreathing : SoundId.None, _bank, Next01);
            _grasp.Want(_verbs != null && _verbs.IsPulling ? SoundId.GraspPull : SoundId.None, _bank, Next01);
            var smelter = Smelting.Smelter.Active;
            if (smelter != null) _furnace.Source.transform.position = smelter.transform.position;
            _furnace.Want(smelter != null && smelter.Core != null && smelter.Core.Busy > 0 && night ? SoundId.FurnaceRoar : SoundId.None, _bank, Next01);

            _ambNight.Tick(dt);
            _ambCrickets.Tick(dt);
            _ambWorkshop.Tick(dt);
            _breath.Tick(dt);
            _tick.Scale = s != null ? TickLoudness(s.Clock.Remaining) : 1f;
            _tick.Tick(dt);
            _music.Tick(dt);
            _hum.Tick(dt);
            _grasp.Tick(dt);
            _furnace.Tick(dt);
        }

        void OnPhase(NightPhase from, NightPhase to)
        {
            if (to == NightPhase.Running && from != NightPhase.Running) Play(SoundId.NightfallSting);
            else if (to == NightPhase.Overtime) Play(SoundId.OvertimeBell);
            else if (to == NightPhase.Report) Play(SoundId.BackInWorkshop);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            for (int i = 0; i < PoolSize; i++)
            {
                var src = _pool[i];
                if (_poolChannel[i] == SoundBank.Channel.Ui) continue;
                if (paused) src.Pause(); else src.UnPause();
            }
            foreach (var l in new[] { _ambNight, _ambCrickets, _ambWorkshop, _hum, _grasp, _furnace, _breath, _tick })
                if (paused) l.Source.Pause(); else l.Source.UnPause();
        }

        /// <summary>The zombie haulers, refreshed every few seconds (a scene search, never every frame).</summary>
        List<MinionBrain> Haulers()
        {
            if (Time.unscaledTime < _haulersIn) return _haulers;
            _haulersIn = Time.unscaledTime + 3f;
            _haulers.Clear();
            foreach (var m in FindObjectsByType<MinionBrain>(FindObjectsSortMode.None))
                if (m.Role == MinionRole.Hauler) _haulers.Add(m);
            return _haulers;
        }

        /// <summary>Now and then one of the zombie haulers groans.</summary>
        void Groan()
        {
            var haulers = Haulers();
            if (haulers.Count == 0) return;
            var m = haulers[(int)(Next01() * haulers.Count) % haulers.Count];
            if (m != null) Play(SoundId.ZombieGroan, m.transform.position);
        }

        /// <summary>The nearest walking zombie within earshot drags its feet (one shuffle at a time, about every second).</summary>
        void Shuffle()
        {
            var listener = _motor != null ? _motor.transform.position : Vector3.zero;
            MinionBrain best = null;
            float bestD = 14f * 14f;
            foreach (var m in Haulers())
            {
                if (m == null || !m.isActiveAndEnabled) continue;
                var agent = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (agent == null || agent.velocity.sqrMagnitude < 0.04f) continue;
                float d = (m.transform.position - listener).sqrMagnitude;
                if (d < bestD) { bestD = d; best = m; }
            }
            if (best != null) Play(SoundId.ZombieShuffle, best.transform.position);
        }

        /// <summary>A footstep every stride while walking on the ground (longer strides sprinting).</summary>
        void Steps(float dt)
        {
            if (_motor == null || !_motor.isActiveAndEnabled) { _stepDistance = 0f; return; }
            var v = _motor.Velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (speed < 0.5f || Mathf.Abs(v.y) > 1.5f) { _stepDistance = Mathf.Min(_stepDistance, 1.2f); return; }
            _stepDistance += speed * dt;
            float stride = _motor.IsSprinting ? 1.9f : 1.55f;
            if (_stepDistance < stride) return;
            _stepDistance -= stride;
            // Stone underfoot in the workshop and on its stairs (below ground), grass and earth up in the yard.
            Play(_motor.transform.position.y < NightController.BreakroomBelowY ? SoundId.FootstepStone : SoundId.Footstep, default, _motor.IsSprinting ? 1f : 0.8f);
        }

        /// <summary>The night timer is in its last ten seconds (the clock ticks).</summary>
        public static bool LastTenSeconds(GameSession s, NightPhase phase) =>
            s != null && phase == NightPhase.Running && s.Clock.Remaining > 0f && s.Clock.Remaining <= 10f;

        /// <summary>
        /// How loud the clock tick is with <paramref name="remaining"/> seconds left (owner, 2026-11-27): 0.2 at 10 s,
        /// rising along a square to 1 at 0 s.
        /// </summary>
        public static float TickLoudness(float remaining)
        {
            float u = 1f - Mathf.Clamp01(remaining / 10f);
            return Mathf.Clamp01(0.2f + 0.8f * u * u);
        }

        /// <summary>The loop on the clock-tick source (tests).</summary>
        public SoundId TickId => _tick.Id;

        /// <summary>The loop playing on the music source (tests).</summary>
        public SoundId MusicId => _music.Id;
    }
}
