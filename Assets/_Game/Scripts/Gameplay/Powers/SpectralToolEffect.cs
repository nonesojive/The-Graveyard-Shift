using System.Collections.Generic;
using GraveyardShift.Core.Night;
using GraveyardShift.Core.Powers;
using GraveyardShift.Data;
using GraveyardShift.Gameplay.Player;
using UnityEngine;

namespace GraveyardShift.Gameplay.Powers
{
    /// <summary>
    /// What a spectral tool may take (piece 2, Task 5). The tool kind follows <see cref="ToolRules.CanWork"/>: the shovel
    /// takes graves, the axe takes wood (wooden grave markers included), the pick takes metal (ore and stone headstones
    /// included). In every case the target must be workable, not claimed by a minion or another ghost tool, and not
    /// summoning in or banishing. Pure rules, no state.
    /// </summary>
    public static class SpectralToolRules
    {
        /// <summary>The manual tool a spectral tool stands for.</summary>
        public static Equip ToolOf(Spell spell) => spell switch
        {
            Spell.SpectralShovel => Equip.Digger,
            Spell.SpectralAxe => Equip.Axe,
            Spell.SpectralPick => Equip.Pick,
            _ => Equip.Hands,
        };

        /// <summary>Allocation-free: the Spellbook asks this for every candidate every frame while charging.</summary>
        public static bool Accepts(Spell spell, Object target)
        {
            var tool = ToolOf(spell);
            if (tool == Equip.Hands) return false;
            if (target is Grave g)
                return ToolRules.CanWork(tool, g.Kind) && g.Kind == WorkKind.Grave && g.IsDiggable && g.ClaimedBy == null;
            if (target is Breakable b)
            {
                var kind = b.Kind;
                // A tool never takes the other kinds (the hands-work-everything and any-tool-crafts rules are for the player).
                if (kind != WorkKind.Wood && kind != WorkKind.Metal) return false;
                if (!ToolRules.CanWork(tool, kind) || ToolRules.ToolFor(kind) != tool) return false;
                if (!b.IsWorkable || b.ClaimedBy != null) return false;
                var summon = b.GetComponentInParent<GraveSummon>();
                return summon == null || !summon.IsPlaying;
            }
            return false;
        }
    }

    /// <summary>One <see cref="ISpellEffect"/> per spectral tool: asks the rules, and on its turn hands the target to the rig.</summary>
    public sealed class SpectralToolEffect : ISpellEffect
    {
        readonly SpectralToolRig _rig;
        readonly Spell _spell;

        public SpectralToolEffect(SpectralToolRig rig, Spell spell) { _rig = rig; _spell = spell; }

        public Spell Spell => _spell;
        public bool Accepts(Object target) => SpectralToolRules.Accepts(_spell, target);
        public void Play(Object target, Spellbook book) => _rig.Launch(_spell, target, book != null ? book.transform.position : _rig.transform.position);
    }

    /// <summary>The shared things every ghost tool is built from: the additive materials, the rune, the model to copy and the debris bursts.</summary>
    public sealed class SpectralToolKit
    {
        public Material Glow, Hot;
        public Texture2D Rune;
        public ParticleSystem Dirt, Chips, Sparks;
        public GameObject ShovelModel, AxeModel, PickModel;

        public GameObject ModelFor(Spell spell) => spell switch
        {
            Spell.SpectralAxe => AxeModel,
            Spell.SpectralPick => PickModel,
            _ => ShovelModel,
        };

        public void Burst(ParticleSystem ps, Vector3 at, Vector3 dir, int count)
        {
            if (ps == null || count <= 0) return;
            ps.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.up));
            ps.Emit(count);
        }
    }
}
