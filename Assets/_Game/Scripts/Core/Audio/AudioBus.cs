using System;
using UnityEngine;

namespace GraveyardShift.Core.Audio
{
    /// <summary>
    /// The four volume sliders (Master, Music, Effects, Ambience), 0..1, persisted in PlayerPrefs (<c>gs.opt.vol.*</c>).
    /// Stands in for the spec's AudioMixer (a mixer asset can't be made from code without internal editor API, and the
    /// game has no sounds yet): sources read <see cref="Volume"/> (the channel's own level), and Master alone drives
    /// <c>AudioListener.volume</c> through <c>SettingsApplier</c> (applied once, never multiplied into a channel). If a mixer is added later this class forwards to its
    /// exposed parameters.
    /// </summary>
    public static class AudioBus
    {
        public enum Channel { Master, Music, Effects, Ambience }

        const string KeyPrefix = "gs.opt.vol.";
        static readonly string[] Keys = { KeyPrefix + "master", KeyPrefix + "music", KeyPrefix + "effects", KeyPrefix + "ambience" };

        static readonly float[] s_levels = { 1f, 1f, 1f, 1f };
        static bool s_loaded;

        /// <summary>Fires after any level changes.</summary>
        public static event Action Changed;

        /// <summary>The slider value, 0..1.</summary>
        public static float Get(Channel c)
        {
            Load();
            return s_levels[(int)c];
        }

        public static void Set(Channel c, float v01)
        {
            Load();
            s_levels[(int)c] = Mathf.Clamp01(v01);
            Save();
        }

        /// <summary>What a source on this channel plays at: the channel's own level. Master is NOT folded in: it is applied once,
        /// on <c>AudioListener.volume</c> (by <c>SettingsApplier</c>), so multiplying it here too would square it.</summary>
        public static float Volume(Channel c)
        {
            Load();
            return s_levels[(int)c];
        }

        /// <summary>All four back to 1 and saved (called by <c>GameSettings.ResetToDefaults</c>; no PlayerPrefs.Save here).</summary>
        public static void ResetToDefaults()
        {
            for (int i = 0; i < s_levels.Length; i++)
            {
                s_levels[i] = 1f;
                PlayerPrefs.DeleteKey(Keys[i]);
            }
            s_loaded = true;
            Changed?.Invoke();
        }

        /// <summary>Forget the cached levels and read PlayerPrefs again (what a restart does).</summary>
        public static void ReloadFromPrefs() => s_loaded = false;

        static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            for (int i = 0; i < s_levels.Length; i++)
                s_levels[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(Keys[i], 1f));
        }

        /// <summary>While true <see cref="Set"/> applies the level (and fires <see cref="Changed"/>) without writing PlayerPrefs;
        /// <see cref="FlushPending"/> writes it (the Options sliders: not on every drag tick).</summary>
        public static bool DeferSave { get; set; }

        static bool s_dirty;

        public static void FlushPending()
        {
            if (!s_dirty) return;
            s_dirty = false;
            Write();
        }

        static void Write()
        {
            for (int i = 0; i < s_levels.Length; i++) PlayerPrefs.SetFloat(Keys[i], s_levels[i]);
            PlayerPrefs.Save();
        }

        static void Save()
        {
            if (DeferSave) { s_dirty = true; Changed?.Invoke(); return; }
            s_dirty = false;
            Write();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_loaded = false;
            s_dirty = false;
            DeferSave = false;
            Changed = null;
        }
    }
}
