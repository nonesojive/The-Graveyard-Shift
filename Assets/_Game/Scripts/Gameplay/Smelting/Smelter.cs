using GraveyardShift.Gameplay.Stations;
using UnityEngine;

namespace GraveyardShift.Gameplay.Smelting
{
    /// <summary>
    /// The smelter in the yard (2026-11-19): a stone furnace on a pad by the portal. It is a <see cref="Station"/> (piece
    /// 3): iron ore and charcoal resting on its hearth (the station's intake) are drawn into the mouth while the night
    /// is Running (as long as there is room), each ore and one fuel unit (1 charcoal = 2 fuel units) make an ingot, and
    /// the ingot lands at <see cref="Station.OutputPoint"/>, off the hearth so it isn't taken back in. The capture, the
    /// rules, the set-down snap, the HUD line and dawn are the station's; this keeps what is the smelter's alone: the
    /// <see cref="Active"/> handle and the ingot that comes out hot and cools on the ground. The mouth glow, smoke and
    /// ember burst are the station's hot hooks, wired by SmelterSetup. No lights: the glow is emission and particles.
    /// </summary>
    public sealed class Smelter : Station
    {
        /// <summary>The smelter in the scene (there is one).</summary>
        public static Smelter Active { get; private set; }

        protected override void OnEnable()
        {
            base.OnEnable();
            Active = this;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (Active == this) Active = null;
        }

        /// <summary>Fresh out of the fire: the ingot glows hot and cools on the ground (only the smelter's ingots do).</summary>
        protected override void OnOutput(LootPickup p)
        {
            var hot = p.GetComponentInChildren<HotIngot>(true);
            if (hot != null) hot.Heat();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static new void ResetStatics() => Active = null;
    }
}
