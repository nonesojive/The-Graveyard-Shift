using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Gameplay
{
    /// <summary>
    /// The "you can take this" cue on loose loot (playtest, 2026-11-20: loot was hard to see on the ground unless you
    /// were right on top of it). In the necro language: a faint green rim, stronger with a green outline on the item
    /// under the crosshair (the one E would pick up, <see cref="Player.PlayerVerbs.LookedAtLoot"/>), plus the shared
    /// glints (<see cref="LootGlints"/>, one particle system for every item).
    /// <para>
    /// The rim and outline are the Toon shader's own properties, on runtime copies of each loot material (one On and
    /// one Focus copy per source material, shared by every item that uses it), swapped in as the renderer's shared
    /// materials. Not a property block: <see cref="Smelting.HotIngot"/> drives its glow through a block and clears it
    /// when cold, which would wipe a cue kept there; and shared copies keep the renderers batchable. The heat's block
    /// overrides emission and tint only, so a cooling ingot keeps the rim underneath.
    /// </para>
    /// Who gets it is <see cref="LootPickup"/>'s call (<see cref="LootPickup.Cue"/>): resting, collectable loot only;
    /// never buried loot, carried loot, or loot the portal's base or the smelter's hearth has claimed.
    /// </summary>
    public static class LootCue
    {
        public enum Level { Off, On, Focus }

        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        /// <summary>The faint rim on every loose item (HDR green, so the silhouette's edge just catches the bloom).</summary>
        public static readonly Color RimColor = new(0.4f, 1.5f, 0.6f, 1f);
        public const float RimStrength = 0.55f, RimPower = 2.2f;
        /// <summary>The item under the crosshair: a wider, brighter rim and a green outline.</summary>
        public static readonly Color FocusRimColor = new(0.55f, 2.2f, 0.85f, 1f);
        public const float FocusRimStrength = 0.85f, FocusRimPower = 1.4f;
        public static readonly Color FocusOutlineColor = new(0.3f, 1f, 0.45f, 1f);
        public const float FocusOutlineWidth = 0.005f;

        /// <summary>The loot under the player's crosshair this frame (set by PlayerVerbs; null if none).</summary>
        public static LootPickup Focused { get; internal set; }

        static readonly Dictionary<Material, Material> s_on = new(), s_focus = new();

        /// <summary>A renderer's materials as the cue draws them (one new array per renderer and level; callers cache it).</summary>
        public static Material[] Variants(Material[] source, Level level)
        {
            var mats = new Material[source.Length];
            for (int m = 0; m < mats.Length; m++) mats[m] = Variant(source[m], level);
            return mats;
        }

        /// <summary>The cue copy of a loot material (the material itself for Off, or one without a rim to drive).</summary>
        public static Material Variant(Material source, Level level)
        {
            if (source == null || level == Level.Off || !source.HasProperty(RimColorId)) return source;
            var cache = level == Level.Focus ? s_focus : s_on;
            if (cache.TryGetValue(source, out var v) && v != null) return v;
            v = new Material(source) { name = source.name + (level == Level.Focus ? "_CueFocus" : "_Cue"), hideFlags = HideFlags.DontSave };
            if (level == Level.Focus)
            {
                v.SetColor(RimColorId, FocusRimColor);
                v.SetFloat(RimStrengthId, FocusRimStrength);
                v.SetFloat(RimPowerId, FocusRimPower);
                if (v.HasProperty(OutlineColorId)) v.SetColor(OutlineColorId, FocusOutlineColor);
                if (v.HasProperty(OutlineWidthId)) v.SetFloat(OutlineWidthId, Mathf.Max(FocusOutlineWidth, source.GetFloat(OutlineWidthId)));
            }
            else
            {
                v.SetColor(RimColorId, RimColor);
                v.SetFloat(RimStrengthId, RimStrength);
                v.SetFloat(RimPowerId, RimPower);
            }
            cache[source] = v;
            return v;
        }

        /// <summary>The rim strength a renderer's first material draws with (tests: which cue it shows).</summary>
        public static float RimStrengthOf(Renderer r)
        {
            var m = r != null ? r.sharedMaterial : null;
            return m != null && m.HasProperty(RimStrengthId) ? m.GetFloat(RimStrengthId) : 0f;
        }

        /// <summary>
        /// Bumped whenever the cached copies are destroyed (<see cref="ResetStatics"/>): a pickup's cached On / Focus
        /// arrays from an older generation hold destroyed materials and are rebuilt.
        /// </summary>
        public static int Generation { get; private set; }

        /// <summary>
        /// Entering Play mode (with or without a domain reload): the copies are DontSave runtime objects, so without
        /// this each play session in the editor leaked a set, and keys for deleted materials stayed in the maps.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Focused = null;
            foreach (var cache in new[] { s_on, s_focus })
            {
                foreach (var v in cache.Values)
                    if (v != null) Object.DestroyImmediate(v);
                cache.Clear();
            }
            Generation++;
        }
    }
}
