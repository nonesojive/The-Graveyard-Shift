using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Save
{
    [Serializable] public sealed class OwnedNode { public string id; public int level; }
    [Serializable] public sealed class PityEntry { public string graveType; public float chance; }
    [Serializable] public sealed class KeptItem { public string loot; public float x, y, z; public bool still; }
    [Serializable] public sealed class SmelterState { public int ore, fuel; public float[] crucibles = Array.Empty<float>(); }

    /// <summary>
    /// One run, as the one save slot holds it. Plain fields only, so JsonUtility can write it. The run seed is a
    /// string in <see cref="seed"/> (a ulong above 2^53 loses digits as a JSON number) and a ulong through <see cref="Seed"/>.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        /// <summary>0 until written: SaveStore.Write stamps it, and a file with no version key reads as 0 (invalid).</summary>
        public int version;
        public string edition;
        public string seed = "0";
        public int nextNight;
        public double playSeconds;
        public bool tutorialDone;
        /// <summary>The Night 0 sticker's name; a save without it reads as <see cref="Onboarding.PlayerName.Default"/>.</summary>
        public string playerName = "";
        /// <summary>Gary has greeted the player at the counter (the shop's first visit).</summary>
        public bool garyGreeted;
        /// <summary>Indexed by (int)Resource.</summary>
        public double[] walletCurrent = Array.Empty<double>(), walletLifetime = Array.Empty<double>();
        public List<OwnedNode> nodes = new List<OwnedNode>();
        public List<PityEntry> pity = new List<PityEntry>();
        public List<string> brokenTrees = new List<string>();
        public List<KeptItem> kept = new List<KeptItem>();
        public SmelterState smelter = new SmelterState();
        public int lastTip, minionsLastNight;

        public ulong Seed
        {
            get => ulong.TryParse(seed, out var v) ? v : 0UL;
            set => seed = value.ToString();
        }
    }
}
