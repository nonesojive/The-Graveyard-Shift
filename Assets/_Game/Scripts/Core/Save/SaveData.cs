using System;
using System.Collections.Generic;

namespace GraveyardShift.Core.Save
{
    [Serializable] public sealed class OwnedNode { public string id; public int level; }
    [Serializable] public sealed class PityEntry { public string graveType; public float chance; }
    [Serializable]
    public sealed class KeptItem
    {
        public string loot; public float x, y, z; public bool still;
        /// <summary>Coffins a kept coffin crate carries; 0 (a save without the field) reads as 1.</summary>
        public int coffins;
        public int CoffinCount => coffins < 1 ? 1 : coffins;
    }
    /// <summary>
    /// One crafting station's stock and jobs, keyed by its def id (kiln, smelter, sawmill, nailpress, bench). <see cref="units"/> is
    /// the stock per input, <see cref="progress"/> each slot's job (negative = idle). Written with contents only while the
    /// station's keep node is owned (without it dawn empties the station anyway, so it is saved empty).
    /// </summary>
    [Serializable] public sealed class StationSave { public string id; public int[] units = Array.Empty<int>(); public float[] progress = Array.Empty<float>(); }

    /// <summary>One line of the saved shift order: <see cref="material"/> is a MaterialKind as an int.</summary>
    [Serializable] public sealed class OrderLineSave { public int material; public double wanted, delivered; }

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
        /// <summary>
        /// The production depot's stock (piece 4, Task 10): one loot asset name per piece ("name#n" for a crate of n coffins).
        /// A save without the field reads as an empty depot.
        /// </summary>
        public List<string> depot = new List<string>();
        /// <summary>Every station's state by id (crafting stations, piece 3); a save without the field loads every station empty. Unknown ids are ignored on load.</summary>
        public StationSave[] stations = Array.Empty<StationSave>();
        /// <summary>
        /// <c>minionsLastNight</c> was last night's staff count (the nightly crew). Unused since piece 2 (Raise Dead retired
        /// the crew): nothing writes or reads it; it stays so older saves load. The welcomed minion types are <see cref="hiredTypes"/>.
        /// </summary>
        public int lastTip, minionsLastNight;
        /// <summary>
        /// The minion types the newsletter has already welcomed, a bit mask keyed on the role (bit <c>1 &lt;&lt; (int)MinionRole</c>),
        /// so reordering the Q cycle never changes what a saved bit means. A save without the field reads 0, and the next
        /// report welcomes the types already owned once.
        /// </summary>
        public int hiredTypes;
        /// <summary>Coffins shipped toward the Coffin Contract; a save without the field reads as 0.</summary>
        public long contract;
        /// <summary>The Necromancer has announced the bulk order (the paper's bench-night message); an older save reads false.</summary>
        public bool benchAnnounced;
        /// <summary>
        /// The first-use prompts the player has used once (their Loc keys, e.g. "prompt.raise"), so one never comes back after
        /// a Continue (powers, piece 2). Additive: an older version-2 save reads it as an empty list, no version bump.
        /// </summary>
        public List<string> promptsUsed = new List<string>();
        /// <summary>The promotion ladder: the rank held and the marks toward the next one (core-loop rebuild, save version 2).</summary>
        public int rank, marks;
        /// <summary>The shift order for the next night to play (empty = none: Nights 0 and 1, or a save written between nights).</summary>
        public OrderLineSave[] order = Array.Empty<OrderLineSave>();
        /// <summary>The saved order's bonus.</summary>
        public double orderBonus;
        /// <summary>The rank the saved order was rolled for (it can differ from the rank held).</summary>
        public int orderRank;

        public ulong Seed
        {
            get => ulong.TryParse(seed, out var v) ? v : 0UL;
            set => seed = value.ToString();
        }
    }
}
