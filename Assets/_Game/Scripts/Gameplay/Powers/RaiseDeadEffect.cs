using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Audio;
using GraveyardShift.Gameplay.Minions;
using UnityEngine;
using UnityEngine.AI;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// What Raise Dead may take (piece 2, Task 6): an undug grave only. Diggable (so not summoning in or banishing),
    /// never dug (<see cref="GraveState.Untouched"/>, so nobody has started on it), and not claimed by a minion or a
    /// ghost tool. Pure rules, no state, allocation-free (the Spellbook asks every frame while charging).
    /// </summary>
    public static class RaiseDeadRules
    {
        public static bool Accepts(Object target) =>
            target is Grave g && g != null && g.IsDiggable && g.State == GraveState.Untouched && g.ClaimedBy == null;
    }

    /// <summary>
    /// Raise Dead's <see cref="ISpellEffect"/>, one component on the player beside the <see cref="Spellbook"/> (piece 2,
    /// Task 6). On a grave's turn it raises the selected minion type through <see cref="MinionSpawner.Raise"/> (the only
    /// way a minion appears; the grave is left open and empty) and plays the climb-out ported from the spike, read from
    /// <see cref="ClimbLook"/>: the minion rises from the pit floor to the rim with a little scramble while a green
    /// glow wells up out of the pit (the graves' summon beam; no lights), then hops onto the NavMesh beside the grave.
    /// It fills the Spellbook's cap hook with the minion cap: <c>RaiseCap</c> minus <see cref="MinionSpawner.RaisedWorking"/>.
    /// Climb-outs and pit glows are cleared at clock-off. No static state. Wired by <c>GreyboxSetup</c>.
    /// </summary>
    public sealed class RaiseDeadEffect : MonoBehaviour, ISpellEffect, ISpellTurnCheck
    {
        [SerializeField] Spellbook spellbook;
        [SerializeField] MinionSpawner spawner;
        [SerializeField] ClimbLook climbLook;
        [Tooltip("The graves' green summon magic, for the glow out of the pit. Empty: the yard generator's.")]
        [SerializeField] Material summonMaterial;

        struct Climb
        {
            public MinionBrain Brain;
            public NavMeshAgent Agent;
            public Vector3 Floor, Mouth, Stand;
            public Quaternion Rot;
            public float T, Total;
        }

        struct Glow { public GameObject Marker; public float Until; }

        readonly List<Climb> _climbs = new();
        readonly List<Glow> _glows = new();
        NightClock _clock;
        bool _lookedForMagic;

        /// <summary>Minions still climbing out of their graves.</summary>
        public int Climbing => _climbs.Count;
        /// <summary>Pit glows still showing.</summary>
        public int GlowsShowing => _glows.Count;
        public MinionSpawner Spawner => spawner;

        /// <summary>Fires after each raise, with the new minion (tests, the playtest recorder, later the newsletter).</summary>
        public event System.Action<MinionBrain> Raised;

        void Awake()
        {
            if (spellbook == null) spellbook = GetComponent<Spellbook>();
            if (spellbook != null)
            {
                // Registered in Awake, so a test may still replace it afterwards.
                spellbook.Register(Spell.RaiseDead, this);
                spellbook.CapRoom = CapRoom;
            }
        }

        void Start()
        {
            if (spawner == null) spawner = FindFirstObjectByType<MinionSpawner>();
            var s = GameSession.Current;
            if (s != null && s.Clock != null)
            {
                _clock = s.Clock;
                _clock.PhaseChanged += OnPhaseChanged;
            }
        }

        void OnDestroy()
        {
            if (_clock != null) _clock.PhaseChanged -= OnPhaseChanged;
            ClearAll();
        }

        /// <summary>The room left under the minion cap for Raise Dead; no cap for the other spells.</summary>
        public int CapRoom(Spell spell)
        {
            if (spell != Spell.RaiseDead) return int.MaxValue;
            var s = GameSession.Current;
            if (s == null || spawner == null) return 0;
            return Mathf.Max(0, s.Stats.GetInt(Core.Stats.StatId.RaiseCap) - spawner.RaisedWorking);
        }

        public bool Accepts(Object target) => RaiseDeadRules.Accepts(target);

        /// <summary>
        /// At a grave's turn, before its mana is taken: a minion raised there would stand where it can walk to the portal
        /// (<see cref="MinionSpawner.CanRaiseFrom"/>). A grave beside a cut-off pocket is refused unpaid.
        /// </summary>
        public bool CanPlayNow(Object target) => spawner != null && spawner.CanRaiseFrom(target as Grave);

        /// <summary>A grave's turn (its mana already paid): raises the selected type from it. Nothing rose: the mana comes back.</summary>
        public void Play(Object target, Spellbook book)
        {
            var s = GameSession.Current;
            var grave = target as Grave;
            if (s == null || grave == null) return;
            var role = book != null ? book.SelectedType : MinionRole.Hauler;
            var brain = spawner != null ? spawner.Raise(role, grave) : null;
            if (brain == null)
            {
                // No spot beside the grave reaches the portal (or no spawner): nothing rose, so nothing is spent.
                s.Mana.Gain(PowerLevers.Cost(s.Stats, Spell.RaiseDead));
                return;
            }
            GameAudio.Play(SoundId.GraveDugOut, grave.transform.position, 0.8f);
            BeginClimb(brain, grave);
            Raised?.Invoke(brain);
        }

        // ───────────────────────────── the climb-out ─────────────────────────────

        void BeginClimb(MinionBrain brain, Grave grave)
        {
            float total = Mathf.Max(0.2f, climbLook != null ? climbLook.climbSeconds : 1.6f);
            var agent = brain.GetComponent<NavMeshAgent>();
            var stand = brain.transform.position; // Raise put it on the nearest NavMesh, beside the grave
            var mouth = grave.transform.position;
            mouth.y = stand.y;
            var floor = mouth + Vector3.down * Mathf.Max(0.4f, grave.PitDepth);
            var face = stand - mouth;
            face.y = 0f;
            var rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face.normalized) : brain.transform.rotation;
            brain.HoldFor(total + 0.3f);
            if (agent != null) agent.enabled = false;
            brain.transform.SetPositionAndRotation(floor, rot);
            _climbs.Add(new Climb { Brain = brain, Agent = agent, Floor = floor, Mouth = mouth, Stand = stand, Rot = rot, T = 0f, Total = total });
            if (climbLook == null || climbLook.pitGlow) PitGlow(mouth, total);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _climbs.Count - 1; i >= 0; i--)
            {
                var c = _climbs[i];
                if (c.Brain == null) { _climbs.RemoveAt(i); continue; }
                c.T += dt;
                if (c.T >= c.Total)
                {
                    c.Brain.transform.SetPositionAndRotation(c.Stand, c.Rot);
                    if (c.Agent != null)
                    {
                        c.Agent.enabled = true;
                        c.Agent.Warp(c.Stand);
                    }
                    _climbs.RemoveAt(i);
                    continue;
                }
                c.Brain.transform.SetPositionAndRotation(ClimbPoint(c), c.Rot);
                _climbs[i] = c;
            }
            float now = Time.time;
            for (int i = _glows.Count - 1; i >= 0; i--)
            {
                var g = _glows[i];
                if (g.Marker != null && now < g.Until) continue;
                if (g.Marker != null) Destroy(g.Marker);
                _glows.RemoveAt(i);
            }
        }

        /// <summary>Where a climbing minion is: up the pit with a slight scramble, then a small hop over the rim onto the ground.</summary>
        Vector3 ClimbPoint(in Climb c)
        {
            float k = c.T / c.Total;
            float rise = Mathf.Clamp01(climbLook != null ? climbLook.riseShare : 0.65f);
            if (k < rise)
            {
                float u = k / Mathf.Max(0.01f, rise);
                var p = Vector3.Lerp(c.Floor, c.Mouth, 1f - (1f - u) * (1f - u));
                p.y += Mathf.Sin(u * Mathf.PI * 4f) * (climbLook != null ? climbLook.scrambleBob : 0.04f) * (1f - u);
                return p;
            }
            float v = Smooth01((k - rise) / Mathf.Max(0.01f, 1f - rise));
            return Vector3.Lerp(c.Mouth, c.Stand, v) + Vector3.up * (Mathf.Sin(v * Mathf.PI) * (climbLook != null ? climbLook.hopHeight : 0.18f));
        }

        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>A green glow welling up out of the open pit while the dead climbs out (the graves' summon beam, short).</summary>
        void PitGlow(Vector3 mouth, float seconds)
        {
            var magic = Magic();
            if (magic == null) return;
            var marker = new GameObject("RaisePitGlow");
            marker.transform.position = mouth;
            GraveSummon.Appear(marker, magic, 0f);
            _glows.Add(new Glow { Marker = marker, Until = Time.time + seconds + 1.5f });
        }

        Material Magic()
        {
            if (summonMaterial == null && !_lookedForMagic)
            {
                _lookedForMagic = true;
                var generator = FindFirstObjectByType<GraveyardGenerator>();
                if (generator != null) summonMaterial = generator.SummonMaterial;
            }
            return summonMaterial;
        }

        // ───────────────────────────── clock-off ─────────────────────────────

        /// <summary>Drops every climb-out (the minions themselves are despawned by the night) and every pit glow.</summary>
        public void ClearAll()
        {
            for (int i = 0; i < _climbs.Count; i++)
            {
                var c = _climbs[i];
                if (c.Brain != null && c.Agent != null && !c.Agent.enabled)
                {
                    c.Agent.enabled = true;
                    c.Agent.Warp(c.Stand);
                }
            }
            _climbs.Clear();
            for (int i = 0; i < _glows.Count; i++) if (_glows[i].Marker != null) Destroy(_glows[i].Marker);
            _glows.Clear();
        }

        void OnPhaseChanged(NightPhase from, NightPhase to)
        {
            if (to != NightPhase.Running && to != NightPhase.Overtime) ClearAll();
        }
    }
}
