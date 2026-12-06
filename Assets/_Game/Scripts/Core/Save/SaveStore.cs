using System;
using System.IO;
using UnityEngine;

namespace GraveyardShift.Core.Save
{
    public enum LoadResult
    {
        None, Ok, SetAside,
        /// <summary>A readable save from before this version (2 is the core-loop rebuild): not loadable, left on disk.</summary>
        TooOld,
    }

    /// <summary>
    /// The one save slot. Windows: save.json in persistentDataPath, written to save.json.tmp first and swapped in.
    /// WebGL: PlayerPrefs key gs.save. A save that can't be read, or comes from a newer version, is set aside
    /// (save.bad-&lt;UTC ticks&gt;.json / key gs.save.bad), never deleted.
    /// </summary>
    public static class SaveStore
    {
        /// <summary>2 = the core-loop rebuild (orders and ranks). A version 1 save is not loadable, by design.</summary>
        public const int Version = 2;
        /// <summary>The oldest version this code can continue.</summary>
        public const int MinLoadableVersion = 2;
        const string FileName = "save.json", TempName = "save.json.tmp";
        const string Key = "gs.save", BadKey = "gs.save.bad";

        /// <summary>Tests: a temp folder. Null = persistentDataPath.</summary>
        public static string PathOverride;

#if UNITY_WEBGL && !UNITY_EDITOR
        public static bool Exists => PlayerPrefs.HasKey(Key);

        public static bool Write(SaveData d)
        {
            d.version = Version;
            try
            {
                PlayerPrefs.SetString(Key, JsonUtility.ToJson(d));
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("SaveStore: could not write the save: " + e.Message);
                return false;
            }
        }

        public static void Delete()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }

        static string ReadRaw(out bool failed) { failed = false; return PlayerPrefs.GetString(Key, null); }

        static void SetAside(string raw)
        {
            PlayerPrefs.SetString(BadKey, raw ?? "");
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
#else
        static string Folder => string.IsNullOrEmpty(PathOverride) ? Application.persistentDataPath : PathOverride;
        static string SavePath => Path.Combine(Folder, FileName);
        static string TempPath => Path.Combine(Folder, TempName);

        public static bool Exists => File.Exists(SavePath);

        /// <summary>Stamps the version and writes. Never throws: a failure (locked file, full disk, permissions) is logged, returns false and leaves any good save as it was.</summary>
        public static bool Write(SaveData d)
        {
            d.version = Version;
            try
            {
                Directory.CreateDirectory(Folder);
                // A stray .tmp from a crashed write is simply overwritten (and left for the next write on failure).
                File.WriteAllText(TempPath, JsonUtility.ToJson(d));
                if (File.Exists(SavePath)) File.Replace(TempPath, SavePath, null);
                else File.Move(TempPath, SavePath);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("SaveStore: could not write the save: " + e.Message);
                return false;
            }
        }

        public static void Delete()
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
            if (File.Exists(TempPath)) File.Delete(TempPath);
        }

        /// <summary>The file's text. <paramref name="failed"/> is true when it could not be read at all (a sharing lock from a
        /// virus scanner or a sync client, say): that is transient, so the file is left alone, never judged bad.</summary>
        static string ReadRaw(out bool failed)
        {
            try { failed = false; return File.ReadAllText(SavePath); }
            catch (Exception e)
            {
                failed = true;
                Debug.LogWarning("SaveStore: could not read the save (left as it is): " + e.Message);
                return null;
            }
        }

        static void SetAside(string raw)
        {
            try
            {
                string bad = Path.Combine(Folder, "save.bad-" + DateTime.UtcNow.Ticks + ".json");
                File.Move(SavePath, bad);
            }
            catch (Exception e)
            {
                Debug.LogWarning("SaveStore: could not set the bad save aside: " + e.Message);
            }
        }
#endif

        public static LoadResult TryRead(out SaveData d)
        {
            d = null;
            if (!Exists) return LoadResult.None;
            string raw = ReadRaw(out bool readFailed);
            if (readFailed) return LoadResult.None; // transient: no Continue this time, the file stays for the next read
            SaveData parsed = null;
            try { if (!string.IsNullOrEmpty(raw)) parsed = JsonUtility.FromJson<SaveData>(raw); }
            catch (Exception) { parsed = null; }

            // An older version is readable but not loadable. It stays where it is (a new shift's first write replaces it),
            // so the title can say why there is no Continue.
            if (parsed != null && parsed.version >= 1 && parsed.version < MinLoadableVersion) return LoadResult.TooOld;

            if (!IsValid(parsed))
            {
                SetAside(raw);
                return LoadResult.SetAside;
            }
            // JsonUtility leaves absent lists at their defaults; a null one reads as empty, not bad.
            parsed.nodes ??= new System.Collections.Generic.List<OwnedNode>();
            parsed.pity ??= new System.Collections.Generic.List<PityEntry>();
            parsed.brokenTrees ??= new System.Collections.Generic.List<string>();
            parsed.kept ??= new System.Collections.Generic.List<KeptItem>();
            parsed.stations ??= Array.Empty<StationSave>();
            foreach (var st in parsed.stations)
            {
                if (st == null) continue;
                st.units ??= Array.Empty<int>();
                st.progress ??= Array.Empty<float>();
            }
            parsed.order ??= Array.Empty<OrderLineSave>();
            d = parsed;
            return LoadResult.Ok;
        }

        /// <summary>True when the save is of a version this code can continue and has the minimal shape.</summary>
        public static bool IsLoadable(SaveData s) => IsValid(s);

        /// <summary>Minimal shape check: a version this code reads, a night to play, a seed, and one wallet figure per resource.</summary>
        static bool IsValid(SaveData s) =>
            s != null
            && s.version >= MinLoadableVersion && s.version <= Version
            && s.nextNight >= 1
            && ulong.TryParse(s.seed, out _)
            && s.walletCurrent != null && s.walletCurrent.Length == Economy.ResourceSet.Count
            && s.walletLifetime != null && s.walletLifetime.Length == Economy.ResourceSet.Count;
    }
}
