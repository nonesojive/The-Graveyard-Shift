using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Smelting;
using GraveyardShift.Core.Stats;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Progression;
using UnityEngine;

namespace GraveyardShift.Gameplay.Smelting
{
    /// <summary>
    /// The smelter in the yard (2026-11-19): a stone furnace on a pad by the portal. Loose iron ore and wood resting
    /// on its hearth are drawn into the mouth while the night is Running (as long as <see cref="Core"/> has room);
    /// it smelts through Running and Overtime and drops each <see cref="ingot"/> at <see cref="OutputPoint"/>, off
    /// the hearth so it isn't taken back in. The rules are <see cref="SmelterCore"/>; this is the thin scene side.
    /// The pad (this object, with its collider) is yard dressing from night 1; the furnace only shows once
    /// SmelterBuilt is owned, summoned in with the green magic. No lights: the glow is emission and particles.
    /// </summary>
    public sealed class Smelter : MonoBehaviour
    {
        /// <summary>The smelter in the scene (there is one).</summary>
        public static Smelter Active { get; private set; }

        [Tooltip("The furnace (hidden until SmelterBuilt). Its look is the child 'Visual'; the anchors sit beside it.")]
        [SerializeField] GameObject furnace;
        [Tooltip("Centre of the hearth, where loot is set down (on the pad in front of the mouth).")]
        [SerializeField] Transform hearth;
        [Tooltip("Where loot flies in and ingots come out.")]
        [SerializeField] Transform mouth;
        [Tooltip("Where ingots land: off the hearth, beside the furnace.")]
        [SerializeField] Transform output;
        [SerializeField, Min(0.1f)] float hearthRadius = 1.1f;
        [SerializeField] LootDef ingot;
        [Tooltip("Seconds for a captured piece to fly into the mouth.")]
        [SerializeField, Min(0.05f)] float drawSeconds = 0.4f;
        [Tooltip("The mouth's renderers: cold material when idle (hidden if none), hot (emissive) while smelting.")]
        [SerializeField] Renderer[] mouthGlow;
        [SerializeField] Material coldMaterial;
        [SerializeField] Material hotMaterial;
        [Tooltip("Fake light shown only while the mouth is hot: the orange glow pool on the hearth in front of the mouth.")]
        [SerializeField] Renderer[] hotGlow;
        [SerializeField] ParticleSystem smoke;
        [Tooltip("Burst at the mouth as each ingot pops out.")]
        [SerializeField] ParticleSystem embers;
        [Tooltip("The graves' green summon magic, for the furnace's arrival.")]
        [SerializeField] Material summonMaterial;

        struct Feeding
        {
            public LootPickup Pickup;
            public Vector3 Start;
            public float T;
        }

        readonly List<Feeding> _feeding = new();
        bool _hot, _hotInit;
        float _hotHold;
        int _ingotsOut;

        /// <summary>The farthest an ingot lands from <see cref="OutputPoint"/> (PopIngot's spread).</summary>
        public const float MaxIngotSpread = 0.18f;

        public SmelterCore Core { get; } = new SmelterCore();
        public bool Built { get; private set; }
        public float HearthRadius => hearthRadius;
        public Vector3 HearthCentre => hearth != null ? hearth.position : transform.position;
        public Vector3 OutputPoint => output != null ? output.position : transform.position + transform.right * 2f;
        Vector3 MouthPoint => mouth != null ? mouth.position : transform.position + Vector3.up;

        /// <summary>Whether a point is on the hearth (flat distance from its centre).</summary>
        public bool OnHearth(Vector3 p)
        {
            var d = p - HearthCentre;
            d.y = 0f;
            return d.sqrMagnitude <= hearthRadius * hearthRadius;
        }

        /// <summary>
        /// Whether this loot is the smelter's while it lies where it is: ore or fuel resting on the hearth of a built,
        /// accepting smelter (about to be eaten, or refused and waiting for room). Carriers leave it alone, both the
        /// brain's search (MinionBrain.NearestFreeLoot) and walk-past auto-collect (CarryStack), so nobody takes it
        /// back off the hearth. In overtime it is false: what still lies there is ordinary loot for the portal.
        /// </summary>
        public bool Holds(LootPickup p)
        {
            if (p == null || !Built || !Core.Accepting || !isActiveAndEnabled) return false;
            if (!OnHearth(p.transform.position)) return false;
            return SmelterIntake.Classify(p.Item.Def, out _) != SmeltRole.None;
        }

        void Awake()
        {
            if (furnace != null) furnace.SetActive(false);
            SetHot(false);
        }

        void OnEnable() => Active = this;
        void OnDisable() { if (Active == this) Active = null; }

        void Update()
        {
            var s = GameSession.Current;
            if (s == null || s.Clock == null || s.Stats == null) return;

            var phase = s.Clock.Phase;
            bool night = phase == NightPhase.Running || phase == NightPhase.Overtime;
            bool built = s.Stats.GetInt(StatId.SmelterBuilt) >= 1;
            if (built != Built) SetBuilt(built, night);
            if (!Built) return;
            // Bought by day (at the workshop counter, out of sight): the furnace is already there for the night's
            // NavMesh bake; its arrival plays as the night starts, with the graves' summon wave.
            if (_summonPending && phase == NightPhase.Running)
            {
                _summonPending = false;
                Summon(SummonAtNightfall);
            }

            float dt = Time.deltaTime;
            Core.Accepting = phase == NightPhase.Running;
            if (phase == NightPhase.Running) CaptureFromHearth();
            DrawIn(dt);

            if (night)
            {
                float speed = s.Stats.Get(StatId.SmeltSpeed);
                if (speed <= 0f) speed = 1f; // older content without the stat
                int crucibles = Mathf.Max(1, s.Stats.GetInt(StatId.SmelterCrucibles));
                int done = Core.Tick(dt, speed, crucibles);
                for (int i = 0; i < done; i++) PopIngot();
            }

            // Hold the glow a moment so it doesn't blink between one smelt and the next. Only hot at night: a smelt
            // banked by Banked Coals sits in the hearth all Day without the mouth glowing or the chimney smoking.
            if (Core.Smelting > 0 && night) _hotHold = 0.35f;
            else _hotHold -= dt;
            SetHot(night && _hotHold > 0f);
        }

        /// <summary>Delay of a summon held over from the Day, so it plays with the graves' wave.</summary>
        const float SummonAtNightfall = 0.35f;

        bool _summonPending;

        void SetBuilt(bool built, bool night)
        {
            Built = built;
            _summonPending = false;
            if (furnace == null) return;
            if (!built) { furnace.SetActive(false); return; }
            // Active (and its collider) at once, at full scale, so the night's NavMesh bake sees it; the summon,
            // which starts it at scale zero, waits for the night unless it is night already.
            furnace.SetActive(true);
            if (night) Summon(0.1f);
            else _summonPending = true;
        }

        void Summon(float delay)
        {
            if (!Application.isPlaying || summonMaterial == null || furnace == null) return;
            var old = furnace.GetComponent<GraveSummon>();
            if (old != null) DestroyImmediate(old);
            GraveSummon.Appear(furnace, summonMaterial, delay);
        }

        /// <summary>Ore and fuel resting on the hearth go in while there's room; anything else, or what doesn't fit, stays.</summary>
        void CaptureFromHearth()
        {
            var loose = LootPickup.Loose;
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                var p = loose[i];
                if (!OnHearth(p.transform.position)) continue;
                var role = SmelterIntake.Classify(p.Item.Def, out int charges);
                bool taken = role switch
                {
                    SmeltRole.Ore => Core.TryAddOre(),
                    SmeltRole.Fuel => Core.TryAddFuel(charges),
                    _ => false,
                };
                if (!taken) continue;
                Audio.GameAudio.Play(role == SmeltRole.Ore ? GraveyardShift.Core.Audio.SoundId.OreIn : GraveyardShift.Core.Audio.SoundId.Bellows, MouthPoint);
                p.Offer();
                var trail = p.GetComponent<TrailRenderer>(); // Offer lights the portal's green trail; not here
                if (trail != null) { trail.emitting = false; trail.Clear(); }
                _feeding.Add(new Feeding { Pickup = p, Start = p.transform.position, T = 0f });
            }
        }

        void DrawIn(float dt)
        {
            var to = MouthPoint;
            for (int i = _feeding.Count - 1; i >= 0; i--)
            {
                var f = _feeding[i];
                if (f.Pickup == null || !f.Pickup.IsOffered) { _feeding.RemoveAt(i); continue; }
                f.T = Mathf.Min(1f, f.T + dt / drawSeconds);
                float t = f.T * f.T; // a little hop, then fast into the mouth
                var p = Vector3.Lerp(f.Start, to, t) + Vector3.up * Mathf.Sin(f.T * Mathf.PI) * 0.35f;
                var tr = f.Pickup.transform;
                tr.position = p;
                tr.rotation = Quaternion.Euler(f.T * 160f, f.T * 120f, 0f);
                tr.localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, t);
                _feeding[i] = f;
                if (f.T >= 1f)
                {
                    LootPickup.Release(f.Pickup);
                    _feeding.RemoveAt(i);
                }
            }
        }

        void PopIngot()
        {
            if (ingot == null) return;
            // A fixed spread (golden angle), no RNG stream: ingots don't stack on one spot.
            // Within MaxIngotSpread of the output point (it sits 0.49 m off the furnace, the grave east of it close by).
            float a = _ingotsOut * 2.39996f, r = 0.06f + 0.06f * (_ingotsOut % 3);
            _ingotsOut++;
            var land = OutputPoint + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var pickup = LootPickup.Spawn(new LootItem(ingot), MouthPoint, land);
            // Fresh out of the fire: it glows hot and cools on the ground (only the smelter's ingots do).
            var hot = pickup.GetComponentInChildren<HotIngot>(true);
            if (hot != null) hot.Heat();
            Audio.GameAudio.Play(GraveyardShift.Core.Audio.SoundId.IngotHiss, MouthPoint);
            if (embers != null)
            {
                embers.transform.position = MouthPoint;
                embers.Emit(16);
            }
        }

        void SetHot(bool hot)
        {
            if (hot == _hot && Application.isPlaying && _hotInit) return;
            _hotInit = true;
            _hot = hot;
            // No material for a state hides the glow then (the owner's model has its own dark, painted mouth).
            var m = hot ? hotMaterial : coldMaterial;
            if (mouthGlow != null)
                foreach (var r in mouthGlow)
                {
                    if (r == null) continue;
                    r.enabled = m != null;
                    if (m != null) r.sharedMaterial = m;
                }
            if (hotGlow != null)
                foreach (var r in hotGlow)
                    if (r != null) r.enabled = hot;
            if (smoke != null)
            {
                if (hot && !smoke.isEmitting) smoke.Play(true);
                else if (!hot && smoke.isEmitting) smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// <summary>The HUD line: what's inside and what it needs.</summary>
        public string Status()
        {
            if (!Built) return "Smelter site: Build the Smelter in the upgrade tree";
            var s = GameSession.Current;
            var phase = s != null && s.Clock != null ? s.Clock.Phase : NightPhase.Day;
            bool keep = s != null && s.Stats != null && s.Stats.GetInt(StatId.SmelterKeep) >= 1;
            bool empty = Core.Ore == 0 && Core.Fuel == 0 && Core.Smelting == 0;

            if (phase != NightPhase.Running && phase != NightPhase.Overtime)
                return keep && !empty ? "Banked for tomorrow: " + Contents() : "Smelter: cold";

            string line;
            if (empty) line = phase == NightPhase.Running ? "Smelter: empty, set iron ore and wood on the hearth" : "Smelter: empty";
            else if (Core.Smelting == 0 && Core.Ore > 0 && Core.Fuel == 0) line = $"Smelter: {Core.Ore} ore. Needs fuel";
            else if (Core.Smelting == 0 && Core.Ore == 0) line = $"Smelter: fuel for {Core.Fuel}. Needs ore";
            else line = "Smelter: " + Contents() + (Core.Smelting > 0 ? ", smelting" : "");

            if (phase == NightPhase.Overtime)
            {
                line += ". Takes nothing after dark";
                if (keep && !empty) line += ", banked for tomorrow";
            }
            else if (Core.OreRoom == 0) line += ". Hearth full";
            return line;
        }

        string Contents() => $"{Core.Ore} ore, fuel for {Core.Fuel}";

        /// <summary>
        /// The night is over (NightController.EndNight): anything on its way in is already counted and goes; then
        /// the hearth is cleared unless Banked Coals (SmelterKeep) is owned.
        /// </summary>
        public void EndNight()
        {
            foreach (var f in _feeding)
                if (f.Pickup != null && f.Pickup.IsOffered) LootPickup.Release(f.Pickup);
            _feeding.Clear();
            var s = GameSession.Current;
            bool keep = s != null && s.Stats != null && s.Stats.GetInt(StatId.SmelterKeep) >= 1;
            Core.EndNight(keep);
            _hotHold = 0f;
            SetHot(false);
            // Each night's ingots spread from the first spot again, so a continued run lands them where one that never
            // stopped would (the count is not in the save).
            _ingotsOut = 0;
        }

        /// <summary>The hearth for the save: ore, fuel and each crucible's progress.</summary>
        public (int ore, int fuel, float[] crucibles) CaptureCore() => Core.Capture();

        /// <summary>
        /// Continue (in the Day): the saved hearth back, and the furnace up at once if it is built (no arrival summon:
        /// it was already standing).
        /// </summary>
        public void RestoreCore(int ore, int fuel, float[] crucibles)
        {
            Core.Restore(ore, fuel, crucibles);
            _ingotsOut = 0;
            var s = GameSession.Current;
            bool built = s != null && s.Stats != null && s.Stats.GetInt(StatId.SmelterBuilt) >= 1;
            if (built && !Built)
            {
                SetBuilt(true, false);
                _summonPending = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics() => Active = null;
    }
}
