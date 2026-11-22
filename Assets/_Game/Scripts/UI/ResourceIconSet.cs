using GraveyardShift.Core.Economy;
using UnityEngine;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The three resource icons (owner's night-6 playtest, 2026-11-21): Power the gem, Metal the iron bar, Wood the log,
    /// rendered from the forge models by Editor/ResourceIcons (menu Graveyard Shift/Art/Render Resource Icons, also run
    /// by the scene build) into Art/Textures/UI/T_Icon_*.png. The HUD and the upgrade tree draw these instead of the words.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/UI/Resource Icons")]
    public sealed class ResourceIconSet : ScriptableObject
    {
        public Texture2D power;
        public Texture2D metal;
        public Texture2D wood;

        public Texture2D Get(Resource r) => r switch
        {
            Resource.Metal => metal,
            Resource.Wood => wood,
            _ => power,
        };
    }
}
