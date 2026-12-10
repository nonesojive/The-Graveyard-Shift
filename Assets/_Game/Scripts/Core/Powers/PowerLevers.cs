using System;
using GraveyardShift.Core.Stats;

namespace GraveyardShift.Core.Powers
{
    /// <summary>The five powers. Append-only: the numbers index arrays (see <see cref="Cooldowns"/>).</summary>
    public enum Spell
    {
        SpectralShovel = 0,
        SpectralAxe = 1,
        SpectralPick = 2,
        RaiseDead = 3,
        Grasp = 4,
    }

    /// <summary>
    /// The lever table: maps each spell to the stats that tune it. Plain C#, reads the stat sheet and holds no state.
    /// Every system that casts a spell asks here, so a stat node changes one place only.
    /// </summary>
    public static class PowerLevers
    {
        /// <summary>How far ahead of the camera the aim ray looks for a ring centre, in metres.</summary>
        public const float AimReach = 20f;
        /// <summary>How far above or below you (or a ring) a power still reaches: loot down in a pit, but not through a floor (the Chapel Ruin's crypt lies 3.8 m under its churchyard).</summary>
        public const float FloorReach = 2.5f;

        /// <summary>Radius of the single-target tap ring, in metres.</summary>
        public const float TapRadius = 1.2f;

        /// <summary>Radius of the ring the spell works inside, in metres.</summary>
        public static float Range(StatSheet s, Spell spell) => s.Get(spell switch
        {
            Spell.SpectralShovel => StatId.ShovelRange,
            Spell.SpectralAxe => StatId.AxeRange,
            Spell.SpectralPick => StatId.PickRange,
            Spell.RaiseDead => StatId.RaiseRange,
            _ => StatId.PullRange,
        });

        /// <summary>How many targets one cast takes. The stat is rounded to the nearest whole number, never below 0.</summary>
        public static int MaxTargets(StatSheet s, Spell spell)
        {
            float v = s.Get(spell switch
            {
                Spell.SpectralShovel => StatId.ShovelMaxTargets,
                Spell.SpectralAxe => StatId.AxeMaxTargets,
                Spell.SpectralPick => StatId.PickMaxTargets,
                Spell.RaiseDead => StatId.RaiseMaxTargets,
                _ => StatId.GraspMaxTargets,
            });
            return Math.Max(0, (int)Math.Round(v, MidpointRounding.AwayFromZero));
        }

        /// <summary>Mana for one cast (per target), already times ManaCostMult and never below 0.</summary>
        public static float Cost(StatSheet s, Spell spell)
        {
            float v = s.Get(spell switch
            {
                Spell.SpectralShovel => StatId.ShovelCost,
                Spell.SpectralAxe => StatId.AxeCost,
                Spell.SpectralPick => StatId.PickCost,
                Spell.RaiseDead => StatId.RaiseCost,
                _ => StatId.GraspCost,
            });
            return Math.Max(0f, v * s.Get(StatId.ManaCostMult));
        }

        /// <summary>Seconds before the spell can be cast again.</summary>
        public static float Cooldown(StatSheet s, Spell spell) => s.Get(spell switch
        {
            Spell.SpectralShovel => StatId.ShovelCooldown,
            Spell.SpectralAxe => StatId.AxeCooldown,
            Spell.SpectralPick => StatId.PickCooldown,
            Spell.RaiseDead => StatId.RaiseCooldown,
            _ => StatId.GraspCooldown,
        });

        /// <summary>Work done per second by a spectral tool: Strength times Speed. Zero for Raise Dead and the Grasp.</summary>
        public static float WorkPerSecond(StatSheet s, Spell spell)
        {
            switch (spell)
            {
                case Spell.SpectralShovel: return s.Get(StatId.ShovelStrength) * s.Get(StatId.ShovelSpeed);
                case Spell.SpectralAxe: return s.Get(StatId.AxeStrength) * s.Get(StatId.SpectralAxeSpeed);
                case Spell.SpectralPick: return s.Get(StatId.PickStrength) * s.Get(StatId.SpectralPickSpeed);
                default: return 0f;
            }
        }

        /// <summary>Whether the player has the spell. The Grasp is always owned.</summary>
        public static bool Owned(StatSheet s, Spell spell)
        {
            switch (spell)
            {
                case Spell.SpectralShovel: return s.Get(StatId.ShovelOwned) >= 0.5f;
                case Spell.SpectralAxe: return s.Get(StatId.AxeOwned) >= 0.5f;
                case Spell.SpectralPick: return s.Get(StatId.PickOwned) >= 0.5f;
                case Spell.RaiseDead: return s.Get(StatId.RaiseDead) >= 0.5f;
                default: return true;
            }
        }
    }
}
