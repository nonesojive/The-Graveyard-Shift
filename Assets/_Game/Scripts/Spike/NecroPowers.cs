// SPIKE (necro powers, 2026-12-02): throwaway code to feel the powers before the real design. Not for merging.
// It breaks the architecture rules on purpose (reads the keyboard, keeps its numbers in statics, not the stat sheet).
using System.Collections.Generic;
using System.Reflection;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Night;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Gameplay;
using GraveyardShift.Gameplay.Minions;
using GraveyardShift.Gameplay.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

namespace GraveyardShift.Spike
{
    /// <summary>
    /// The necro powers spike: a mana pool, raising minions from graves (R), animated tools (G), several targets per
    /// cast, and an IMGUI tuning panel (Tab). Adds itself to any scene with a <see cref="NightController"/>.
    /// See Docs/spike/necro-powers-spike.md.
    /// </summary>
    public sealed class NecroPowers : MonoBehaviour
    {
        // ───────── tuning (statics so the tools read them; the panel edits them live) ─────────
        public static float ManaMax = 100f;
        public static bool RegenOn = false;
        public static float RegenPerSecond = 2f;
        public static bool DepositManaOn = false;
        public static float ManaPerItem = 2f;
        public static float ToolCost = 15f;      // per tool sent
        public static float MinionSeconds = 30f;
        public static int MinionCap = 4;
        public static int TargetsPerCast = 1;
        public static float CastRadius = 6f;     // metres round the aim point that a multi-target cast reaches
        public static float CastRange = 30f;     // how far you can aim
        public static float ToolWorkSpeed = 0.5f; // work per second, like a swing speed (bare hands 0.5, garden spade 1)
        public static float ToolSwingRate = 1.6f; // strokes a second (looks and sounds only)
        public static bool SuppressNightlyCrew = true; // the bought crew no longer rises every night
        public static bool InfiniteMana = false;
        public static float ToolCooldown = 1f;   // seconds after an old mage-tool cast (the CastAt test hook) before the next

        public static float Mana;
        public static bool PanelOpen;

        float _toolReadyAt;
        float _toolCdLen = 1f;

        static readonly MinionRole[] Types = { MinionRole.Digger, MinionRole.Hauler, MinionRole.Logger, MinionRole.Miner };
        int _type;

        NightController _night;
        MinionSpawner _spawner;
        PlayerVerbs _verbs;
        Camera _cam;
        Material _magic;
        GameObject _shovelModel, _axeModel, _pickModel;

        struct Summoned { public MinionBrain Brain; public float EndsAt; }
        readonly List<Summoned> _summoned = new();
        readonly List<Grave> _raise = new();
        readonly List<IWorkTarget> _tools = new();
        readonly List<(IWorkTarget t, float d)> _scratch = new();
        bool _hasAim;
        Vector3 _aim;
        IWorkTarget _direct;
        Breakable _aimMarker; // the grave marker under the crosshair, if any (even when the grave is the direct target)
        string _toast;
        float _toastUntil;
        NightPhase _lastPhase = NightPhase.Idle;
        Rect _panelRect = new(20, 60, 380, 10);
        Vector2 _panelScroll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<NecroPowers>() != null) return;
            if (FindFirstObjectByType<NightController>() == null) return;
            new GameObject("NecroPowersSpike").AddComponent<NecroPowers>();
        }

        void Start()
        {
            _night = FindFirstObjectByType<NightController>();
            _spawner = FindFirstObjectByType<MinionSpawner>();
            _verbs = FindFirstObjectByType<PlayerVerbs>();
            _cam = _verbs != null ? _verbs.GetComponentInChildren<Camera>() : Camera.main;
            var gen = FindFirstObjectByType<GraveyardGenerator>();
            _magic = gen != null ? gen.SummonMaterial : null;
            FindToolModels();
            if (_verbs != null) gameObject.AddComponent<NecroCarryLook>().Init(_verbs, _cam);
            Mana = ManaMax;
            PanelOpen = false;
            Portal.Deposited += OnDeposited;
        }

        void OnDestroy()
        {
            Portal.Deposited -= OnDeposited;
            PanelOpen = false;
        }

        /// <summary>Copies of the player's own tool models (private fields on the view model: read by reflection, spike only).</summary>
        void FindToolModels()
        {
            var vm = FindFirstObjectByType<PlayerViewModel>(FindObjectsInactive.Include);
            if (vm == null) return;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
            var t = typeof(PlayerViewModel);
            if (t.GetField("tools", F)?.GetValue(vm) is GameObject[] tools)
            {
                if (tools.Length > 1 && tools[1] != null) _shovelModel = tools[1]; // the wooden shovel
                for (int i = 0; i < tools.Length && _shovelModel == null; i++) if (tools[i] != null) _shovelModel = tools[i];
            }
            _axeModel = t.GetField("axe", F)?.GetValue(vm) as GameObject;
            _pickModel = t.GetField("pick", F)?.GetValue(vm) as GameObject;
        }

        void OnDeposited(GraveyardShift.Core.Economy.ResourceSet gained, int items, CarryStack by)
        {
            if (!DepositManaOn || items <= 0) return;
            Mana = Mathf.Min(ManaMax, Mana + items * ManaPerItem);
        }

        static bool IsNight(NightPhase p) => p == NightPhase.Running || p == NightPhase.Overtime;

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null) return;
            var phase = s.Clock.Phase;
            var kb = Keyboard.current;

            if (kb != null && kb.tabKey.wasPressedThisFrame) PanelOpen = !PanelOpen;

            // Between nights the pool refills (the workshop, the report, the next nightfall).
            if (!IsNight(phase)) Mana = ManaMax;
            if (InfiniteMana) Mana = ManaMax;
            if (IsNight(_lastPhase) && !IsNight(phase))
            {
                MageTool.ClearAll();
                SpectralTool.ClearAll();
                _summoned.Clear();
            }
            _lastPhase = phase;
            Mana = Mathf.Min(Mana, ManaMax);

            bool live = IsNight(phase) && !s.Clock.Orienting && (_night == null || !_night.IsOnboardingNight);
            if (live && RegenOn) Mana = Mathf.Min(ManaMax, Mana + RegenPerSecond * Time.deltaTime);

            // Summons whose time is up set down what they carry and sink away.
            for (int i = _summoned.Count - 1; i >= 0; i--)
            {
                var m = _summoned[i];
                if (m.Brain == null) { _summoned.RemoveAt(i); continue; }
                if (Time.time >= m.EndsAt) { m.Brain.EndSummon(); _summoned.RemoveAt(i); }
            }

            // F6: put every grave back (the sandbox; anywhere in a night).
            if (kb != null && !InputGate.Blocked && kb.f6Key.wasPressedThisFrame && IsNight(phase))
            {
                CancelCharge();
                if (NecroSandbox.Active) { NecroSandbox.RespawnGraves(); Toast("Every grave is back"); }
                else Toast("F6 resets graves in the sandbox (Scenes/Spike/NecroSandbox)");
            }

            FindAim(live);
            if (!live || kb == null || InputGate.Blocked) { CancelCharge(); return; }

            if (kb.qKey.wasPressedThisFrame) { _type = (_type + 1) % Types.Length; Toast("Raise: " + MinionJobs.Title(Types[_type])); }
            TickPowers(kb);
        }

        // ───────────────────────────── charging (hold G, V or B) ─────────────────────────────
        // One power charges at a time: G the Spectral Shovel (graves), V the Spectral Axe (wood), B the Spectral Pick (ore). Each has its own
        // ring size, charge time, target cap and cooldown in its SpellTuning.

                const int RaisePower = 3;
        static readonly SpellTuning[] Powers = { SpellTuning.Shovel, SpellTuning.Axe, SpellTuning.Pick, SpellTuning.Raise };
        readonly float[] _readyAt = new float[4];
        readonly float[] _cdLen = { 1f, 1f, 1f, 1f };

        SpellTuning _chargeTuning;
        int _chargeIndex;
        bool _charging;
        float _chargeT, _chargeRadius;
        Vector3 _chargeAt;
        Transform _ring;
        Material _ringMat;
        ParticleSystem _ringMotes;
        bool _fullCueDone;

        float ChargeK => _chargeTuning != null && _chargeTuning.ChargeSeconds > 0f ? Mathf.Clamp01(_chargeT / _chargeTuning.ChargeSeconds) : 1f;
        static string KeyOf(int power) => power switch { 0 => "G", 1 => "V", 2 => "B", _ => "R" };
        static KeyControl KeyControlOf(Keyboard kb, int power) => power switch { 0 => kb.gKey, 1 => kb.vKey, 2 => kb.bKey, _ => kb.rKey };

        void TickPowers(Keyboard kb)
        {
            if (!_charging)
            {
                if (kb.gKey.wasPressedThisFrame) BeginCharge(0);
                else if (kb.vKey.wasPressedThisFrame) BeginCharge(1);
                else if (kb.bKey.wasPressedThisFrame) BeginCharge(2);
                else if (kb.rKey.wasPressedThisFrame) BeginCharge(RaisePower);
            }
            if (_charging) TickCharge(kb);
        }

        void BeginCharge(int power)
        {
            var t = Powers[power];
            if (Time.time < _readyAt[power]) { Toast($"{t.Name}: cooling down ({_readyAt[power] - Time.time:0.0} s)"); return; }
            if (t.IsRaise && GameSession.Current.Clock.Phase != NightPhase.Running) { Toast("No graves to raise in overtime"); return; }
            if (t.IsRaise && MinionsOut >= MinionCap) { Toast($"Minion cap reached ({MinionCap})"); return; }
            _chargeIndex = power;
            _chargeTuning = t;
            _charging = true;
            _chargeT = 0f;
            _fullCueDone = false;
            _chargeAt = _hasAim ? _aim : (_cam != null ? _cam.transform.position + _cam.transform.forward * 4f : Vector3.zero);
            EnsureRing();
            _ring.gameObject.SetActive(true);
            _ringMotes.Clear();
            _ringMotes.Play();
            GameAudio.Play(SoundId.GraspPull, _chargeAt, 0.5f);
        }

        void TickCharge(Keyboard kb)
        {
            var t = _chargeTuning;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame) { CancelCharge(); Toast("Cast cancelled"); return; }
            _chargeT += Time.deltaTime;
            float k = ChargeK;
            _chargeRadius = Mathf.Lerp(t.ChargeMinRadius, Mathf.Max(t.ChargeMinRadius, t.ChargeMaxRadius), Mathf.Pow(k, Mathf.Max(0.05f, t.ChargeCurve)));
            if (_hasAim) _chargeAt = _aim;
            CollectChargeTargets();
            UpdateRing(k);
            if (k >= 1f && !_fullCueDone) { _fullCueDone = true; GameAudio.Play(SoundId.GraspCatch, _chargeAt, 0.6f); }
            if (!KeyControlOf(kb, _chargeIndex).isPressed) ReleaseCharge();
        }

        /// <summary>
        /// What the ring covers for the power charging: diggable graves (shovel) or standing wood (axe: trees, and
        /// wooden grave markers if that is on), nearest the centre first, up to its cap; whatever is aimed at first.
        /// </summary>
        void CollectChargeTargets()
        {
            _tools.Clear();
            _scratch.Clear();
            var t = _chargeTuning;
            if (t.Kind == WorkKind.Grave)
            {
                foreach (var grave in Grave.All)
                {
                    if (!grave.IsDiggable || ToolOn(grave)) continue;
                    if (t.IsRaise && grave.State != GraveState.Untouched) continue;
                    float d = Flat(grave.transform.position, _chargeAt);
                    if (ReferenceEquals(grave, _direct)) d = -1f;
                    else if (d > _chargeRadius) continue;
                    _scratch.Add((grave, d));
                }
            }
            else
            {
                foreach (var node in WorkRegistry.Breakables)
                {
                    if (node == null || !node.IsWorkable || node.Kind != t.Kind || ToolOn(node)) continue;
                    // Aimed at directly: a tree or ore node, or a grave's marker (the grave stays the direct target for G and R).
                    bool aimed = ReferenceEquals(node, _direct) || ReferenceEquals(node, _aimMarker);
                    if (node.OnGrave && !t.IncludeGraveMarkers && !aimed) continue;
                    float d = Flat(node.transform.position, _chargeAt);
                    if (aimed) d = -1f;
                    else if (d > _chargeRadius + node.Radius * 0.5f) continue;
                    _scratch.Add((node, d));
                }
            }
            _scratch.Sort((x, y) => x.d.CompareTo(y.d));
            int cap = Mathf.Max(1, t.ChargeMaxTargets);
            if (t.IsRaise) cap = Mathf.Min(cap, Mathf.Max(0, MinionCap - MinionsOut));
            for (int i = 0; i < _scratch.Count && _tools.Count < cap; i++) _tools.Add(_scratch[i].t);
        }

        void ReleaseCharge()
        {
            _charging = false;
            var list = new List<IWorkTarget>(_tools);
            HideRing(true);
            if (list.Count == 0) { Toast(_chargeTuning.IsRaise ? "No undug graves in the ring (or the minion cap is full)" : _chargeTuning.Kind == WorkKind.Grave ? "No graves in the ring" : _chargeTuning.Kind == WorkKind.Wood ? "No trees in the ring" : "No ore in the ring"); return; }
            if (_chargeTuning.IsRaise) StartCoroutine(RaiseSequence(list, Types[_type]));
            else StartCoroutine(CastSequence(_chargeIndex, list));
        }

        void CancelCharge()
        {
            if (!_charging) return;
            _charging = false;
            HideRing(false);
        }

        /// <summary>One minion of the chosen type per grave, a beat apart, nearest the centre first, while the cap and mana last.</summary>
        System.Collections.IEnumerator RaiseSequence(List<IWorkTarget> list, MinionRole role)
        {
            var t = SpellTuning.Raise;
            _cdLen[RaisePower] = t.Cooldown;
            _readyAt[RaisePower] = Time.time + t.Cooldown;
            int raised = 0, skipped = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Grave grave) || grave == null || !grave.IsDiggable || grave.State != GraveState.Untouched) continue;
                if (MinionsOut >= MinionCap || (!InfiniteMana && t.ManaCost > 0f && Mana + 1e-4f < t.ManaCost)) { skipped++; continue; }
                if (!RaiseOne(grave, role)) continue;
                raised++;
                if (t.ChargeStagger > 0f && i < list.Count - 1) yield return new WaitForSeconds(t.ChargeStagger);
            }
            Toast(raised == 0 ? (skipped > 0 ? "Nothing rose: cap or mana" : "Nothing rose (no NavMesh there?)")
                : $"Raised {raised} {MinionJobs.Title(role)}{(raised > 1 ? "s" : "")}" + (skipped > 0 ? $" ({skipped} short: cap or mana)" : ""));
        }

        /// <summary>Empties one grave (its loot goes with the dead) and raises a minion from it. False if nothing could spawn there.</summary>
        bool RaiseOne(Grave grave, MinionRole role)
        {
            var brain = _spawner != null ? _spawner.SpawnSummoned(role, grave.transform.position) : null;
            if (brain == null) return false;
            // The grave is left open and empty where the dead climbed out (owner, 2026-12-02: vanishing looked wrong).
            grave.EmptyOut();
            GameAudio.Play(SoundId.GraveDugOut, grave.transform.position, 0.8f);
            StartCoroutine(ClimbOut(brain, grave));
            _summoned.Add(new Summoned { Brain = brain, EndsAt = Time.time + MinionSeconds + ClimbSeconds });
            if (!InfiniteMana) Mana -= SpellTuning.Raise.ManaCost;
            return true;
        }

        public static float ClimbSeconds = 1.6f;   // pit floor to standing beside the grave
        public static float ClimbRiseShare = 0.65f; // of that, the part spent rising up out of the pit (the rest steps out)

        /// <summary>
        /// The minion climbs out of the pit (owner, 2026-12-03): its agent is off while it rises from the pit floor to the
        /// rim (its rise animation plays as it comes up), then it steps over the rim onto the NavMesh spot it was spawned on.
        /// </summary>
        System.Collections.IEnumerator ClimbOut(MinionBrain brain, Grave grave)
        {
            var agent = brain.GetComponent<UnityEngine.AI.NavMeshAgent>();
            var stand = brain.transform.position; // SpawnSummoned put it on the nearest NavMesh, beside the grave
            var mouth = grave.transform.position;
            mouth.y = stand.y;
            var floor = mouth + Vector3.down * Mathf.Max(0.4f, grave.PitDepth);
            var face = stand - mouth; face.y = 0f;
            var rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face.normalized) : brain.transform.rotation;
            float total = Mathf.Max(0.2f, ClimbSeconds);
            brain.HoldFor(total + 0.3f);
            if (agent != null) agent.enabled = false;
            brain.transform.SetPositionAndRotation(floor, rot);
            if (_magic != null) PitGlow(mouth, total);
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                if (brain == null) yield break;
                float k = t / total, rise = Mathf.Clamp01(ClimbRiseShare);
                Vector3 p;
                if (k < rise)
                {
                    // Up the pit with a slight scramble (a little bob and lean).
                    float u = k / rise;
                    p = Vector3.Lerp(floor, mouth, 1f - (1f - u) * (1f - u));
                    p.y += Mathf.Sin(u * Mathf.PI * 4f) * 0.04f * (1f - u);
                }
                else
                {
                    // Over the rim: a small hop onto the ground beside the grave.
                    float u = Smooth01((k - rise) / Mathf.Max(0.01f, 1f - rise));
                    p = Vector3.Lerp(mouth, stand, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.18f;
                }
                brain.transform.SetPositionAndRotation(p, rot);
                yield return null;
            }
            if (brain == null) yield break;
            brain.transform.position = stand;
            if (agent != null) { agent.enabled = true; agent.Warp(stand); }
        }

        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>A green glow welling up out of the open pit while the dead climbs out (the graves' summon beam, short).</summary>
        void PitGlow(Vector3 mouth, float seconds)
        {
            var marker = new GameObject("RaisePitGlow");
            marker.transform.position = mouth;
            GraveSummon.Appear(marker, _magic, 0f);
            Destroy(marker, seconds + 1.5f);
        }

        GameObject ModelFor(SpellTuning t) => t.Kind == WorkKind.Wood ? _axeModel : t.Kind == WorkKind.Metal ? _pickModel : _shovelModel;

        /// <summary>One spectral tool per target, a beat apart, nearest the centre first. The cooldown starts on release.</summary>
        System.Collections.IEnumerator CastSequence(int power, List<IWorkTarget> list)
        {
            var t = Powers[power];
            _cdLen[power] = t.Cooldown;
            _readyAt[power] = Time.time + t.Cooldown;
            var from = _cam != null ? _cam.transform.position : _chargeAt;
            int sent = 0, skippedMana = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var target = list[i];
                if (target == null || (target as Object) == null || !target.IsWorkable || ToolOn(target)) continue;
                if (!InfiniteMana && t.ManaCost > 0f && Mana + 1e-4f < t.ManaCost) { skippedMana++; continue; }
                SpectralTool.Launch(target, t, ModelFor(t), from);
                if (!InfiniteMana) Mana -= t.ManaCost;
                sent++;
                if (t.ChargeStagger > 0f && i < list.Count - 1) yield return new WaitForSeconds(t.ChargeStagger);
            }
            if (sent == 0) { Toast(skippedMana > 0 ? "Not enough mana" : "Nothing to work"); yield break; }
            Toast($"{t.Name} x{sent}" + (skippedMana > 0 ? $" ({skippedMana} short on mana)" : ""));
        }

        void EnsureRing()
        {
            if (_ring != null) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "NecroChargeRing";
            Destroy(q.GetComponent<Collider>());
            _ring = q.transform;
            _ring.SetParent(transform, false);
            _ring.rotation = Quaternion.Euler(90f, 0f, 0f);
            var glow = SpikeAssets.Glow;
            _ringMat = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            if (SpikeAssets.Rune != null) _ringMat.SetTexture("_BaseMap", SpikeAssets.Rune);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = _ringMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            // Motes rising off the ring's edge.
            var go = new GameObject("RingMotes");
            go.transform.SetParent(transform, false);
            _ringMotes = go.AddComponent<ParticleSystem>();
            _ringMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _ringMotes.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = SpellTuning.Green;
            main.maxParticles = 300;
            var shape = _ringMotes.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var vel = _ringMotes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = _ringMotes.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = SpikeAssets.Hot != null ? SpikeAssets.Hot : glow;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.gameObject.SetActive(false);
        }

        void UpdateRing(float k)
        {
            var t = _chargeTuning;
            var at = _chargeAt + Vector3.up * 0.06f;
            _ring.position = at;
            _ring.localScale = Vector3.one * _chargeRadius * 2f;
            _ring.Rotate(0f, 0f, (40f + 160f * k) * Time.deltaTime, Space.Self);
            float full = k >= 1f ? 1f + Mathf.Sin(Time.time * 10f) * 0.25f : 1f;
            float a = Mathf.Lerp(0.35f, 0.9f, k) * full * t.ChargeRingBrightness;
            var c = SpellTuning.Green;
            _ringMat.SetColor("_BaseColor", new Color(c.r * a, c.g * a, c.b * a, a));
            _ringMotes.transform.position = at;
            var shape = _ringMotes.shape;
            shape.radius = _chargeRadius;
            var em = _ringMotes.emission;
            em.rateOverTime = Mathf.Lerp(20f, 120f, k) * (_chargeRadius / Mathf.Max(0.1f, t.ChargeMaxRadius));
        }

        void HideRing(bool burst)
        {
            if (_ring == null) return;
            if (burst && _ringMotes != null) _ringMotes.Emit(Mathf.RoundToInt(30 + 60 * ChargeK));
            _ring.gameObject.SetActive(false);
            if (_ringMotes != null) _ringMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Raised minions still working (one that has sunk away frees its place).</summary>
        public int MinionsOut
        {
            get
            {
                int n = 0;
                foreach (var m in _summoned) if (m.Brain != null) n++;
                return n;
            }
        }

        // ───────────────────────────── aiming ─────────────────────────────

        void FindAim(bool live)
        {
            _raise.Clear();
            _tools.Clear();
            _hasAim = false;
            _direct = null;
            _aimMarker = null;
            if (!live || _cam == null) return;
            var ray = _cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(ray, out var hit, CastRange, ~0, QueryTriggerInteraction.Ignore)) return;
            _hasAim = true;
            _aim = hit.point;
            var b = hit.collider.GetComponentInParent<Breakable>();
            var g = hit.collider.GetComponentInParent<Grave>();
            // A grave's marker aimed at directly: the grave is still G's and R's target, but V or B takes the marker.
            if (b != null && b.IsWorkable && b.OnGrave) _aimMarker = b;
            if (b != null && b.IsWorkable && !(b.OnGrave && g != null && g.IsDiggable)) _direct = b;
            else if (g != null && g.IsDiggable) _direct = g;
            if (_direct != null) _aim = _direct.transform.position;
            CollectTargets();
        }

        /// <summary>Spike capture hook: cast as if aiming at <paramref name="aim"/> (raise or tools), with <paramref name="role"/> selected.</summary>
        public void CastAt(Vector3 aim, bool raise, MinionRole role = MinionRole.Digger)
        {
            _type = System.Array.IndexOf(Types, role) is var i && i >= 0 ? i : 0;
            _hasAim = true;
            _aim = aim;
            _direct = null;
            CollectTargets();
            if (raise) CastRaise(GameSession.Current.Clock.Phase);
            else CastTools();
        }

        void CollectTargets()
        {
            _raise.Clear();
            _tools.Clear();
            int n = Mathf.Clamp(TargetsPerCast, 1, 5);

            // Raise: undug graves (never one being dug or a tool is on) nearest the aim point.
            _scratch.Clear();
            foreach (var grave in Grave.All)
            {
                if (!grave.IsDiggable || grave.State != GraveState.Untouched || ToolOn(grave)) continue;
                float d = Flat(grave.transform.position, _aim);
                if (d <= CastRadius) _scratch.Add((grave, d));
            }
            _scratch.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < _scratch.Count && _raise.Count < n; i++) _raise.Add((Grave)_scratch[i].t);

            // Tools: graves, trees and ore (a grave's own marker only when aimed at directly) with no tool on them yet.
            _scratch.Clear();
            foreach (var grave in Grave.All)
            {
                if (!grave.IsDiggable || ToolOn(grave)) continue;
                float d = Flat(grave.transform.position, _aim);
                if (d <= CastRadius) _scratch.Add((grave, d));
            }
            foreach (var node in WorkRegistry.Breakables)
            {
                if (node == null || !node.IsWorkable || ToolOn(node)) continue;
                if (node.OnGrave && !ReferenceEquals(node, _direct)) continue;
                float d = Flat(node.transform.position, _aim);
                if (d <= CastRadius) _scratch.Add((node, d));
            }
            _scratch.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < _scratch.Count && _tools.Count < n; i++) _tools.Add(_scratch[i].t);
        }

        static bool ToolOn(IWorkTarget t)
        {
            foreach (var tool in MageTool.All) if (tool != null && ReferenceEquals(tool.Target, t)) return true;
            foreach (var spell in SpectralTool.All) if (spell != null && ReferenceEquals(spell.Target, t)) return true;
            return false;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ───────────────────────────── casts ─────────────────────────────

        void CastRaise(NightPhase phase)
        {
            if (phase != NightPhase.Running) { Toast("No graves to raise in overtime"); return; }
            if (Time.time < _readyAt[RaisePower]) { Toast($"Raise: cooling down ({_readyAt[RaisePower] - Time.time:0.0} s)"); return; }
            if (_raise.Count == 0) { Toast("Aim at an undug grave"); return; }
            int room = MinionCap - MinionsOut;
            if (room <= 0) { Toast($"Minion cap reached ({MinionCap})"); return; }
            float cost = SpellTuning.Raise.ManaCost;
            int afford = cost <= 0f || InfiniteMana ? 99 : Mathf.FloorToInt(Mana / cost + 1e-4f);
            int n = Mathf.Min(_raise.Count, room, afford);
            if (n <= 0) { Toast("Not enough mana"); return; }
            var role = Types[_type];
            int raised = 0;
            for (int i = 0; i < n; i++) if (RaiseOne(_raise[i], role)) raised++;
            if (raised > 0) { _cdLen[RaisePower] = SpellTuning.Raise.Cooldown; _readyAt[RaisePower] = Time.time + SpellTuning.Raise.Cooldown; }
            Toast(raised == 0 ? "Nothing rose (no NavMesh there?)"
                : $"Raised {raised} {MinionJobs.Title(role)}{(raised > 1 ? "s" : "")}" + (raised < _raise.Count ? $" ({_raise.Count - raised} short: cap or mana)" : ""));
        }

        void CastTools()
        {
            if (_tools.Count == 0) { Toast("Aim at a grave, tree or ore"); return; }
            var from = _cam != null ? _cam.transform.position + _cam.transform.right * 0.4f - Vector3.up * 0.3f : _aim;
            var view = _cam != null ? _cam.transform.position : _aim;
            bool digReady = Time.time >= _readyAt[0], axeReady = Time.time >= _readyAt[1], pickReady = Time.time >= _readyAt[2], toolReady = Time.time >= _toolReadyAt;
            int axes = 0, picks = 0;
            int sent = 0, graves = 0, others = 0, skippedCd = 0, skippedMana = 0;
            foreach (var t in _tools)
            {
                bool isGrave = t is Grave;
                bool isWood = !isGrave && t.Kind == WorkKind.Wood, isOre = !isGrave && t.Kind == WorkKind.Metal;
                if (isGrave ? !digReady : isWood ? !axeReady : isOre ? !pickReady : !toolReady) { skippedCd++; continue; }
                float cost = isGrave ? SpellTuning.Shovel.ManaCost : isWood ? SpellTuning.Axe.ManaCost : isOre ? SpellTuning.Pick.ManaCost : ToolCost;
                if (!InfiniteMana && cost > 0f && Mana + 1e-4f < cost) { skippedMana++; continue; }
                if (isGrave) { SpectralTool.Launch(t, SpellTuning.Shovel, _shovelModel, view); graves++; }
                else if (isWood) { SpectralTool.Launch(t, SpellTuning.Axe, _axeModel, view); axes++; }
                else if (isOre) { SpectralTool.Launch(t, SpellTuning.Pick, _pickModel, view); picks++; }
                else
                {
                    var model = t.Kind == WorkKind.Metal ? _pickModel : _shovelModel;
                    MageTool.Launch(t, from, model, _magic);
                    others++;
                }
                if (!InfiniteMana) Mana -= cost;
                sent++;
            }
            if (graves > 0) { _cdLen[0] = SpellTuning.Shovel.Cooldown; _readyAt[0] = Time.time + SpellTuning.Shovel.Cooldown; }
            if (axes > 0) { _cdLen[1] = SpellTuning.Axe.Cooldown; _readyAt[1] = Time.time + SpellTuning.Axe.Cooldown; }
            if (picks > 0) { _cdLen[2] = SpellTuning.Pick.Cooldown; _readyAt[2] = Time.time + SpellTuning.Pick.Cooldown; }
            if (others > 0) { _toolCdLen = ToolCooldown; _toolReadyAt = Time.time + ToolCooldown; }
            if (sent == 0)
            {
                if (skippedCd > 0) Toast($"Cooling down ({Mathf.Max(Mathf.Max(_readyAt[0], Mathf.Max(_readyAt[1], _readyAt[2])), _toolReadyAt) - Time.time:0.0} s)");
                else Toast("Not enough mana");
                return;
            }
            Toast((graves > 0 ? $"Spectral Shovel x{graves} " : "") + (axes > 0 ? $"Spectral Axe x{axes} " : "") + (picks > 0 ? $"Spectral Pick x{picks} " : "") + (others > 0 ? $"Tool x{others}" : "")
                  + (skippedMana > 0 ? $" ({skippedMana} short on mana)" : ""));
        }

        void Toast(string line)
        {
            _toast = line;
            _toastUntil = Time.time + 2f;
        }

        // ───────────────────────────── HUD and panel ─────────────────────────────

        GUIStyle _label, _small, _marker;
        Texture2D _white;

        void Styles()
        {
            if (_label != null) return;
            _white = Texture2D.whiteTexture;
            _label = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            _label.normal.textColor = Color.white;
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            _small.normal.textColor = new Color(0.85f, 0.95f, 0.88f);
            _marker = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        void OnGUI()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null || (_night != null && _night.ReportOpen)) return;
            Styles();
            var phase = s.Clock.Phase;
            bool live = IsNight(phase) && !s.Clock.Orienting && (_night == null || !_night.IsOnboardingNight);

            // Mana and the abilities, bottom left.
            float x = 20f, y = Screen.height - 248f, w = 320f;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 8, y - 8, w + 16, 236), _white);
            GUI.color = new Color(0.1f, 0.15f, 0.25f, 1f);
            GUI.DrawTexture(new Rect(x, y + 22, w, 12), _white);
            GUI.color = new Color(0.35f, 0.65f, 1f, 1f);
            GUI.DrawTexture(new Rect(x, y + 22, w * Mathf.Clamp01(ManaMax > 0 ? Mana / ManaMax : 0), 12), _white);
            GUI.color = Color.white;
            GUI.Label(new Rect(x, y, w, 22), InfiniteMana ? "MANA  infinite" : $"MANA  {Mana:0} / {ManaMax:0}" + (RegenOn ? $"   +{RegenPerSecond:0.#}/s" : "") + (DepositManaOn ? $"   +{ManaPerItem:0.#}/item" : ""), _label);
            Ability(x, y + 42, w, "G", "Spectral Shovel (graves)", _readyAt[0], _cdLen[0], SpellTuning.Shovel.ManaCost);
            Ability(x, y + 68, w, "V", "Spectral Axe (trees)", _readyAt[1], _cdLen[1], SpellTuning.Axe.ManaCost);
            Ability(x, y + 94, w, "B", "Spectral Pick (ore)", _readyAt[2], _cdLen[2], SpellTuning.Pick.ManaCost);
            Ability(x, y + 146, w, "R", $"Raise {MinionJobs.Title(Types[_type])}  [Q] type", _readyAt[RaisePower], _cdLen[RaisePower], SpellTuning.Raise.ManaCost);
            GUI.Label(new Rect(x, y + 174, w, 20), $"[Q] Raise type: {MinionJobs.Title(Types[_type])}    Minions out: {MinionsOut}/{MinionCap}", _small);
            GUI.Label(new Rect(x, y + 194, w, 20), "[Tab] Dev panel" + (NecroSandbox.Active ? "  ·  SANDBOX" : "  ·  SPIKE"), _small);

            if (!live && IsNight(phase) == false && !PanelOpen)
                CentreLine(Screen.height * 0.5f + 90f, "Necro powers work at night: walk up the crypt stairs", new Color(1f, 0.9f, 0.6f));

            // What G and R would do right now, under the crosshair.
            if (live && !PanelOpen && _cam != null)
            {
                string line = null;
                if (_charging && _chargeTuning.IsRaise)
                    line = $"Raise {MinionJobs.Title(Types[_type])}: {_tools.Count} grave{(_tools.Count == 1 ? "" : "s")} (max {_chargeTuning.ChargeMaxTargets}, room for {Mathf.Max(0, MinionCap - MinionsOut)})  ·  [Q] type  ·  release R  ·  right-click cancels";
                else if (_charging)
                    line = $"{_chargeTuning.Name}: {_tools.Count} target{(_tools.Count == 1 ? "" : "s")} (max {_chargeTuning.ChargeMaxTargets})  ·  release {KeyOf(_chargeIndex)} to cast  ·  right-click cancels";
                else if (_direct is Grave && _aimMarker != null)
                    line = (_aimMarker.Kind == WorkKind.Wood ? "Hold [V] Spectral Axe on the marker" : "Hold [B] Spectral Pick on the headstone")
                        + $"     [G] Shovel     [R] Raise {MinionJobs.Title(Types[_type])}";
                else if (_direct is Grave) line = $"Hold [G] Spectral Shovel     Hold [R] Raise {MinionJobs.Title(Types[_type])}  ([Q] type)";
                else if (_direct is Breakable bk && bk.Kind == WorkKind.Wood) line = "Hold [V] Spectral Axe (charge for more trees)";
                else if (_direct is Breakable bo && bo.Kind == WorkKind.Metal) line = "Hold [B] Spectral Pick (charge for more ore)";
                else if (_hasAim) line = "Hold [G] graves / [V] trees / [B] ore: charge a ring, release to work everything in it";
                if (line != null) CentreLine(Screen.height * 0.5f + 34f, line, new Color(0.6f, 1f, 0.7f));
            }
            if (NecroSandbox.Active && !PanelOpen) GUI.Label(new Rect(Screen.width - 260f, 20f, 240f, 20f), "[F6] Put every grave back", _small);

            if (_toast != null && Time.time < _toastUntil) CentreLine(Screen.height * 0.5f + 62f, _toast, Color.white);

            // Markers on what each cast would hit: R (green) on graves to raise, G (blue) on tool targets.
            if (live && _hasAim && _cam != null && !PanelOpen)
            {
                if (_charging) foreach (var t in _tools) Marker(t.transform.position + Vector3.up * 2.0f, KeyOf(_chargeIndex), new Color(0.5f, 1f, 0.6f));
            }

            if (PanelOpen) _panelRect = GUILayout.Window(77177, _panelRect, Panel, "Necro powers — dev panel (SPIKE)", GUILayout.Width(460));
        }

        GUIStyle _centre;

        void CentreLine(float y, string text, Color colour)
        {
            if (_centre == null) _centre = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter };
            var r = new Rect(Screen.width * 0.5f - 320f, y, 640f, 26f);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            var size = _centre.CalcSize(new GUIContent(text));
            GUI.DrawTexture(new Rect(Screen.width * 0.5f - size.x * 0.5f - 10f, y, size.x + 20f, 26f), _white);
            GUI.color = Color.white;
            _centre.normal.textColor = colour;
            GUI.Label(r, text, _centre);
        }

        /// <summary>One ability line: key, name, cost, and a cooldown bar that empties as it comes back.</summary>
        void Ability(float x, float y, float w, string key, string name, float readyAt, float cdLen, float cost)
        {
            float left = readyAt - Time.time;
            bool ready = left <= 0f;
            GUI.color = new Color(0.12f, 0.14f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(x, y + 19, w, 4), _white);
            if (!ready)
            {
                GUI.color = new Color(1f, 0.55f, 0.3f, 1f);
                GUI.DrawTexture(new Rect(x, y + 19, w * Mathf.Clamp01(left / Mathf.Max(0.01f, cdLen)), 4), _white);
            }
            GUI.color = Color.white;
            _small.normal.textColor = ready ? new Color(0.75f, 1f, 0.8f) : new Color(1f, 0.75f, 0.55f);
            string tail = ready ? (InfiniteMana ? "" : $"   {cost:0} mana") : $"   {left:0.0} s";
            GUI.Label(new Rect(x, y, w, 20), $"[{key}] {name}{tail}", _small);
            _small.normal.textColor = new Color(0.85f, 0.95f, 0.88f);
        }

        void Marker(Vector3 world, string text, Color color)
        {
            var sp = _cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return;
            var r = new Rect(sp.x - 12f, Screen.height - sp.y - 12f, 24f, 24f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(r, _white);
            GUI.color = color;
            _marker.normal.textColor = color;
            GUI.Label(r, text, _marker);
            GUI.color = Color.white;
        }

        static bool s_foldSandbox = true, s_foldDig = true, s_foldAxe, s_foldPick, s_foldRaise, s_foldCarry, s_foldMana, s_foldCast;
        static readonly bool[] s_foldCharge = { true, true, true, true }, s_foldTiming = { true, true, true, true }, s_foldMotion = new bool[4], s_foldLook = new bool[4];

        void Panel(int id)
        {
            _panelScroll = GUILayout.BeginScrollView(_panelScroll, GUILayout.Height(Mathf.Min(760f, Screen.height - 80f)));

            if (Fold(ref s_foldSandbox, "Sandbox"))
            {
                InfiniteMana = GUILayout.Toggle(InfiniteMana, " Infinite mana");
                float ts = Slider("Time scale (slow-mo)", Time.timeScale, 0.05f, 2f, "0.00");
                if (!Mathf.Approximately(ts, Time.timeScale)) Time.timeScale = ts;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("x0.25")) Time.timeScale = 0.25f;
                if (GUILayout.Button("x0.5")) Time.timeScale = 0.5f;
                if (GUILayout.Button("x1")) Time.timeScale = 1f;
                GUILayout.EndHorizontal();
                if (NecroSandbox.Active)
                {
                    NecroSandbox.HoldTimer = GUILayout.Toggle(NecroSandbox.HoldTimer, " Hold the night timer (endless night)");
                    NecroSandbox.OpenDistricts = GUILayout.Toggle(NecroSandbox.OpenDistricts, " Open every district (more graves)");
                    if (GUILayout.Button("Put every grave back  [F6]", GUILayout.Height(30))) NecroSandbox.RespawnGraves();
                }
                else GUILayout.Label("Open Scenes/Spike/NecroSandbox for the endless-night sandbox.", _small);
                if (GUILayout.Button("Clear every spell now")) { SpectralTool.ClearAll(); MageTool.ClearAll(); }
            }

            if (Fold(ref s_foldDig, "Spectral Shovel (hold G: graves)")) SpellPanel(SpellTuning.Shovel, 0);
            if (Fold(ref s_foldAxe, "Spectral Axe (hold V: trees)")) SpellPanel(SpellTuning.Axe, 1);
            if (Fold(ref s_foldPick, "Spectral Pick (hold B: ore)")) SpellPanel(SpellTuning.Pick, 2);
            if (Fold(ref s_foldRaise, "Raise Dead (hold R: undug graves)"))
            {
                var r = SpellTuning.Raise;
                GUILayout.Label("  Minion type (also [Q], even while charging):", _small);
                GUILayout.BeginHorizontal();
                for (int ti = 0; ti < Types.Length; ti++)
                    if (GUILayout.Toggle(_type == ti, MinionJobs.Title(Types[ti]), GUI.skin.button)) _type = ti;
                GUILayout.EndHorizontal();
                r.Cooldown = Slider("Cooldown (s)", r.Cooldown, 0f, 30f, "0.0");
                r.ManaCost = Slider("Cost per grave", r.ManaCost, 0f, 100f, "0");
                MinionSeconds = Slider("Minion lifetime (s)", MinionSeconds, 5f, 180f, "0");
                MinionCap = Mathf.RoundToInt(Slider("Cap on minions out", MinionCap, 1f, 20f, "0"));
                SuppressNightlyCrew = GUILayout.Toggle(SuppressNightlyCrew, " No nightly crew (bought minions don't rise; next night)");
                ClimbSeconds = Slider("Climb out of the pit (s)", ClimbSeconds, 0.3f, 4f, "0.0");
                ClimbRiseShare = Slider("  Part spent rising (rest steps out)", ClimbRiseShare, 0.2f, 0.95f, "0.00");
                ChargeFold(r, RaisePower);
                if (GUILayout.Button("Reset Raise Dead to defaults")) r.Reset();
            }

            if (Fold(ref s_foldCarry, "Grasp wisps and carry orb"))
            {
                NecroCarryLook.WispsOn = GUILayout.Toggle(NecroCarryLook.WispsOn, " Grasp wisps (hold F)");
                NecroCarryLook.WispAlpha = Slider("  Wisp opacity", NecroCarryLook.WispAlpha, 0f, 1f, "0.00");
                NecroCarryLook.WispWidth = Slider("  Wisp width (m)", NecroCarryLook.WispWidth, 0.005f, 0.15f, "0.000");
                NecroCarryLook.WispWave = Slider("  Wisp writhe (m)", NecroCarryLook.WispWave, 0f, 0.5f, "0.00");
                NecroCarryLook.WispReachSeconds = Slider("  Reach-out time (s)", NecroCarryLook.WispReachSeconds, 0f, 1f, "0.00");
                NecroCarryLook.WispStrands = Mathf.RoundToInt(Slider("  Strands per item", NecroCarryLook.WispStrands, 1f, 4f, "0"));
                NecroCarryLook.OrbOn = GUILayout.Toggle(NecroCarryLook.OrbOn, " Carry orb (off = the old stack)");
                NecroCarryLook.OrbRadius = Slider("  Orb radius (m)", NecroCarryLook.OrbRadius, 0.08f, 0.6f, "0.00");
                NecroCarryLook.OrbSpin = Slider("  Swirl speed (deg/s)", NecroCarryLook.OrbSpin, 0f, 360f, "0");
                NecroCarryLook.OrbItemScale = Slider("  Item size (1 = as in the stack)", NecroCarryLook.OrbItemScale, 0.2f, 1.5f, "0.00");
                NecroCarryLook.OrbGlowAlpha = Slider("  Energy glow", NecroCarryLook.OrbGlowAlpha, 0f, 0.6f, "0.00");
                NecroCarryLook.OrbMotes = Slider("  Motes per second", NecroCarryLook.OrbMotes, 0f, 80f, "0");
                var o = NecroCarryLook.OrbOffset;
                o.x = Slider("  Orb left/right", o.x, -0.8f, 0.8f, "0.00");
                o.y = Slider("  Orb up/down", o.y, -0.8f, 0.2f, "0.00");
                o.z = Slider("  Orb distance", o.z, 0.6f, 2f, "0.00");
                NecroCarryLook.OrbOffset = o;
                if (GUILayout.Button("Reset grasp and orb to defaults")) NecroCarryLook.ResetDefaults();
            }

            if (Fold(ref s_foldMana, "Mana"))
            {
                ManaMax = Slider("Pool size", ManaMax, 10f, 500f, "0");
                if (GUILayout.Button("Refill mana now")) Mana = ManaMax;
                RegenOn = GUILayout.Toggle(RegenOn, " Regenerate during the night");
                RegenPerSecond = Slider("  Regen per second", RegenPerSecond, 0f, 20f, "0.0");
                DepositManaOn = GUILayout.Toggle(DepositManaOn, " Mana back per item deposited at the portal");
                ManaPerItem = Slider("  Mana per item", ManaPerItem, 0f, 20f, "0.0");
            }

            if (Fold(ref s_foldCast, "Casting"))
            {
                CastRange = Slider("Aim range (m)", CastRange, 5f, 60f, "0");
            }

            GUILayout.Space(6);
            if (GUILayout.Button("Reset everything to defaults")) { ResetDefaults(); SpellTuning.Shovel.Reset(); SpellTuning.Axe.Reset(); SpellTuning.Pick.Reset(); SpellTuning.Raise.Reset(); NecroCarryLook.ResetDefaults(); ClimbSeconds = 1.6f; ClimbRiseShare = 0.65f; Time.timeScale = 1f; }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        void ChargeFold(SpellTuning t, int i)
        {
            string key = KeyOf(i);
            if (Fold(ref s_foldCharge[i], $"  Charge (hold {key})"))
            {
                t.ChargeMinRadius = Slider("Ring at a tap (m)", t.ChargeMinRadius, 0.3f, 5f, "0.00");
                t.ChargeMaxRadius = Slider("Ring fully charged (m)", Mathf.Max(t.ChargeMaxRadius, t.ChargeMinRadius), 0.5f, 20f, "0.00");
                t.ChargeSeconds = Slider("Hold to full charge (s)", t.ChargeSeconds, 0f, 5f, "0.00");
                t.ChargeCurve = Slider("Growth curve (1 = even)", t.ChargeCurve, 0.3f, 3f, "0.00");
                t.ChargeMaxTargets = Mathf.RoundToInt(Slider("Most targets per cast", t.ChargeMaxTargets, 1f, 20f, "0"));
                t.ChargeStagger = Slider("Beat between targets (s)", t.ChargeStagger, 0f, 1f, "0.00");
                t.ChargeRingBrightness = Slider("Ring brightness", t.ChargeRingBrightness, 0.1f, 3f, "0.00");
            }
        }

        /// <summary>One spell's tuning: the same sliders for the shovel and the axe, labelled for each.</summary>
        void SpellPanel(SpellTuning t, int i)
        {
            bool axe = t.Kind == WorkKind.Wood, pick = t.Kind == WorkKind.Metal, side = axe || pick;
            string key = KeyOf(i), tool = axe ? "axe" : pick ? "pick" : "shovel";
            t.Cooldown = Slider("Cooldown (s)", t.Cooldown, 0f, 15f, "0.0");
            t.ManaCost = Slider("Mana cost", t.ManaCost, 0f, 100f, "0");
            t.WorkSpeed = Slider(axe ? "Chop power per second" : pick ? "Mining power per second" : "Dig power per second", t.WorkSpeed, 0.1f, 5f, "0.00");
            GUILayout.Label(axe ? "  Sapling = 8 s of work at 0.5 (bare hands); large dead tree 12 s." : pick ? "  Ore veins: compare with the Old Pick (power 1)." : "  Plain grave = 3.5 s of work at 1; shallow 2 s; family plot 5 s.", _small);
            if (axe) t.IncludeGraveMarkers = GUILayout.Toggle(t.IncludeGraveMarkers, " Ring also takes wooden grave markers");
            if (pick) t.IncludeGraveMarkers = GUILayout.Toggle(t.IncludeGraveMarkers, " Ring also takes stone headstones");
            ChargeFold(t, i);
            if (Fold(ref s_foldTiming[i], "  Timing"))
            {
                t.GatherSeconds = Slider("Swirl gathers (s)", t.GatherSeconds, 0f, 4f, "0.00");
                t.MorphSeconds = Slider($"Morphs into {tool} (s)", t.MorphSeconds, 0.05f, 3f, "0.00");
                t.BlendSeconds = Slider(side ? "Settles into the swing (s)" : "Settles into the dig (s)", t.BlendSeconds, 0.01f, 1.5f, "0.00");
                t.StrokeRate = Slider("Strokes per second", t.StrokeRate, 0.2f, 4f, "0.00");
                t.FadeSeconds = Slider("Fades away (s)", t.FadeSeconds, 0.05f, 3f, "0.00");
                GUILayout.Label("  Stroke beats (fraction of a stroke):", _small);
                t.Beat1 = Slider(side ? "  swing starts" : "  stab starts", t.Beat1, 0.05f, 0.9f, "0.00");
                t.ImpactAt = Slider(pick ? "  point bites" : axe ? "  blade bites" : "  blade hits", Mathf.Max(t.ImpactAt, t.Beat1 + 0.01f), 0.06f, 0.95f, "0.00");
                t.Beat3 = Slider(side ? "  pull starts" : "  pry starts", Mathf.Max(t.Beat3, t.ImpactAt + 0.01f), 0.07f, 0.97f, "0.00");
                t.Beat4 = Slider(side ? "  back at rest" : "  dirt flies", Mathf.Max(t.Beat4, t.Beat3 + 0.01f), 0.08f, 0.99f, "0.00");
            }
            if (Fold(ref s_foldMotion[i], "  Motion"))
            {
                t.HoverHeight = Slider("Swirl height (m)", t.HoverHeight, 0.5f, 4f, "0.00");
                t.LiftHeight = Slider(axe ? "Chop height (m)" : pick ? "Grip height (1 = even)" : "Lift per stroke (m)", t.LiftHeight, 0.1f, 2.5f, "0.00");
                t.StrikeDepth = Slider(side ? "Bite depth (m)" : "Stab depth (m)", t.StrikeDepth, 0f, 0.8f, "0.00");
                t.WindAngle = Slider(pick ? "Raised overhead (deg)" : axe ? "Swing back (deg)" : "Cock back (deg)", t.WindAngle, -30f, 150f, "0");
                t.StrikeAngle = Slider(pick ? "Strikes down at (deg)" : axe ? "Follow through (deg)" : "Stab lean (deg)", t.StrikeAngle, -30f, 45f, "0");
                t.RecoverAngle = Slider(side ? "Pull back to (deg)" : "Pry back (deg)", t.RecoverAngle, 0f, 90f, "0");
                t.MorphSpin = Slider("Spin as it forms (deg/s)", t.MorphSpin, 0f, 3000f, "0");
            }
            if (Fold(ref s_foldLook[i], "  Look"))
            {
                t.ToolSize = Slider($"{(axe ? "Axe" : pick ? "Pick" : "Shovel")} size (m, next cast)", t.ToolSize, 0.5f, 3f, "0.00");
                t.GhostIntensity = Slider("Ghost glow", t.GhostIntensity, 0.1f, 5f, "0.00");
                t.GhostAlpha = Slider("Ghost opacity", t.GhostAlpha, 0.05f, 1f, "0.00");
                t.OrientX = Slider("Model fix X (deg)", t.OrientX, -180f, 180f, "0");
                t.OrientY = Slider("Model fix Y (deg)", t.OrientY, -180f, 180f, "0");
                t.OrientZ = Slider("Model fix Z (deg)", t.OrientZ, -180f, 180f, "0");
                t.SwirlRadius = Slider("Swirl radius (m)", t.SwirlRadius, 0.2f, 3f, "0.00");
                t.SwirlRate = Slider("Swirl motes per second", t.SwirlRate, 10f, 400f, "0");
                t.SwirlSpin = Slider("Swirl spin", t.SwirlSpin, 0f, 15f, "0.0");
                t.CoreSize = Slider("Core glow size (m)", t.CoreSize, 0f, 2f, "0.00");
                t.RuneSize = Slider("Ground rune size (m)", t.RuneSize, 0f, 5f, "0.00");
                t.RuneAlpha = Slider("Ground rune brightness", t.RuneAlpha, 0f, 2f, "0.00");
                t.RuneWorkFactor = Slider("Rune while working (x)", t.RuneWorkFactor, 0f, 1.5f, "0.00");
                t.WispCount = Mathf.RoundToInt(Slider("Wisps (next cast)", t.WispCount, 0f, 12f, "0"));
                t.WispOrbit = Slider("Wisp orbit (m, next cast)", t.WispOrbit, 0.1f, 1.5f, "0.00");
                t.WispSpeed = Slider("Wisp speed", t.WispSpeed, 0f, 15f, "0.0");
                t.WispDance = Slider("Wisp dance", t.WispDance, 0f, 2f, "0.00");
                t.MoteRate = Slider("Motes per second", t.MoteRate, 0f, 120f, "0");
                t.MoteBurst = Mathf.RoundToInt(Slider("Mote bursts", t.MoteBurst, 0f, 120f, "0"));
                t.MoteDance = Slider("Mote dance", t.MoteDance, 0f, 3f, "0.00");
                t.DebrisOnImpact = Mathf.RoundToInt(Slider(axe ? "Chips on a bite" : pick ? "Sparks on a bite" : "Dirt on impact", t.DebrisOnImpact, 0f, 60f, "0"));
                if (!side) t.DebrisOnFling = Mathf.RoundToInt(Slider("Dirt flung", t.DebrisOnFling, 0f, 80f, "0"));
            }
            if (GUILayout.Button($"Reset the {t.Name} to defaults")) t.Reset();
        }

        static bool Fold(ref bool open, string title)
        {
            GUILayout.Space(4);
            open = GUILayout.Toggle(open, (open ? "▼ " : "► ") + title, GUI.skin.button);
            return open;
        }

        static float Slider(string label, float v, float min, float max, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(200));
            v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(170));
            GUILayout.Label(v.ToString(fmt), GUILayout.Width(50));
            GUILayout.EndHorizontal();
            return v;
        }

        static void ResetDefaults()
        {
            ManaMax = 100f; RegenOn = false; RegenPerSecond = 2f; DepositManaOn = false; ManaPerItem = 2f;
            ToolCost = 15f; MinionSeconds = 30f; MinionCap = 4; TargetsPerCast = 1;
            CastRadius = 6f; CastRange = 30f; ToolWorkSpeed = 0.5f; ToolSwingRate = 1.6f; SuppressNightlyCrew = true;
            ToolCooldown = 1f;
            Mana = ManaMax;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { PanelOpen = false; }
    }
}
