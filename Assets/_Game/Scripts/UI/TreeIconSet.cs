using System;
using UnityEngine;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The upgrade tree's node icons (tree revamp, 2026-11-23): white silhouettes of the game's own models, rendered by
    /// the editor tool TreeIcons (menu Graveyard Shift/Art/Render Tree Icons; the scene build runs it) into
    /// Art/Textures/UI/TreeIcons. Keyed by <see cref="Data.UpgradeDef.icon"/>; "glyph:*" keys are drawn in code instead.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Tree Icon Set", fileName = "TreeIcons")]
    public sealed class TreeIconSet : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string key;
            public Texture2D texture;
        }

        public Entry[] entries = Array.Empty<Entry>();

        /// <summary>The icon for a key, or null (a glyph key, or not rendered).</summary>
        public Texture2D Get(string key)
        {
            if (string.IsNullOrEmpty(key) || entries == null) return null;
            foreach (var e in entries)
                if (e.key == key) return e.texture;
            return null;
        }
    }
}
