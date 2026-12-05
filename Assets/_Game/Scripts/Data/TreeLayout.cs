using System;
using System.Collections.Generic;
using GraveyardShift.Core.Progression;
using UnityEngine;

namespace GraveyardShift.Data
{
    /// <summary>
    /// The upgrade web's saved layout (core-loop rebuild): where every node sits and which nodes are linked. The content
    /// build writes it from <see cref="TreeWebLayout"/>; the owner can hand-edit it and tick <c>pinned</c> on an entry or a
    /// link to keep it through the next build. <see cref="Merge"/> is plain C# (no AssetDatabase) so it can be tested.
    /// </summary>
    public class TreeLayout : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string id;
            public Vector2Int cell;
            public bool pinned;
        }

        [Serializable]
        public struct LinkEntry
        {
            public string a, b;
            public bool pinned;
        }

        public List<Entry> entries = new();
        public List<LinkEntry> links = new();

        /// <summary>The pinned cells of the live nodes, for <see cref="TreeWebLayout.Build"/>.</summary>
        public Dictionary<string, (int x, int y)> PinnedCells(ICollection<string> liveIds)
        {
            var d = new Dictionary<string, (int x, int y)>();
            foreach (var e in entries)
                if (e.pinned && liveIds.Contains(e.id)) d[e.id] = (e.cell.x, e.cell.y);
            return d;
        }

        /// <summary>
        /// Replaces every unpinned entry and link with the generated ones and keeps the pinned ones. Entries and links
        /// whose id is not in <paramref name="liveIds"/> are dropped; a pinned entry that <see cref="WebResult.RejectedPins"/> names
        /// (its cell was taken) is not kept either, it takes the generated cell and is no longer pinned; each pinned one dropped is listed in
        /// <paramref name="orphans"/> (an entry by its id, a link as "a|b").
        /// </summary>
        public void Merge(WebResult generated, ICollection<string> liveIds, out List<string> orphans)
        {
            orphans = new List<string>();
            var keptEntries = new List<Entry>();
            var pinnedIds = new HashSet<string>();
            foreach (var e in entries)
            {
                if (!e.pinned) continue;
                if (!liveIds.Contains(e.id)) { orphans.Add(e.id); continue; }
                if (generated.RejectedPins.Contains(e.id)) continue; // Build could not honour it: the generated cell is used
                if (pinnedIds.Add(e.id)) keptEntries.Add(e);
            }
            var ids = new List<string>(generated.Cells.Keys);
            ids.Sort(string.CompareOrdinal);
            foreach (var id in ids)
            {
                if (pinnedIds.Contains(id) || !liveIds.Contains(id)) continue;
                var c = generated.Cells[id];
                keptEntries.Add(new Entry { id = id, cell = new Vector2Int(c.x, c.y), pinned = false });
            }

            var keptLinks = new List<LinkEntry>();
            var seen = new HashSet<(string, string)>();
            foreach (var l in links)
            {
                if (!l.pinned) continue;
                if (!liveIds.Contains(l.a) || !liveIds.Contains(l.b)) { orphans.Add(l.a + "|" + l.b); continue; }
                if (seen.Add(LinkKey(l.a, l.b))) keptLinks.Add(l);
            }
            foreach (var (a, b) in generated.Links)
            {
                if (!liveIds.Contains(a) || !liveIds.Contains(b)) continue;
                if (seen.Add(LinkKey(a, b))) keptLinks.Add(new LinkEntry { a = a, b = b, pinned = false });
            }
            entries = keptEntries;
            links = keptLinks;
        }

        static (string, string) LinkKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
    }
}
