using System;
using System.Collections.Generic;
using GraveyardShift.Core.Audio;
using UnityEngine;

namespace GraveyardShift.Gameplay.Audio
{
    /// <summary>
    /// Which clips play for each <see cref="SoundId"/>, and how (volume, pitch spread, 3D or not, how often). Built by
    /// <c>SoundBankBuilder</c> from the slot folders under <c>Assets/_Game/Audio/</c> and loaded from Resources at run
    /// time. The bought Ovani clips are git-ignored, so in a fresh clone their references are missing and those
    /// sounds are silent; <see cref="Entry.Pick"/> skips missing clips.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Sound Bank", fileName = "SoundBank")]
    public sealed class SoundBank : ScriptableObject
    {
        public const string ResourcePath = "SoundBank";

        public enum Channel { Effects = 0, Ambience = 1, Music = 2, Ui = 3 }

        [Serializable]
        public sealed class Entry
        {
            public SoundId id;
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1f)] public float volume = 0.8f;
            [Tooltip("Random pitch, min and max (1 = as recorded).")]
            public Vector2 pitch = new(0.94f, 1.06f);
            [Tooltip("Placed in the world (3D, fades with distance); otherwise heard flat, as if in your head.")]
            public bool spatial = true;
            public Channel channel = Channel.Effects;
            [Tooltip("At least this many seconds between two plays of this sound (crowds: twenty graves rising at once).")]
            public float minGap = 0.04f;
            [Tooltip("At most this many of this sound at once.")]
            public int maxVoices = 4;
            [Tooltip("3D: full volume within this distance.")]
            public float minDistance = 2f;
            [Tooltip("3D: silent beyond this distance.")]
            public float maxDistance = 28f;

            [NonSerialized] int _last = -1;

            public bool HasClips
            {
                get
                {
                    if (clips == null) return false;
                    foreach (var c in clips) if (c != null) return true;
                    return false;
                }
            }

            /// <summary>A clip, never the same one twice in a row when there are two or more; null when none is loaded.</summary>
            public AudioClip Pick(Func<float> next01)
            {
                if (clips == null || clips.Length == 0) return null;
                int n = clips.Length;
                int start = (int)(next01() * n) % n;
                if (n > 1 && start == _last) start = (start + 1) % n;
                for (int k = 0; k < n; k++)
                {
                    int i = (start + k) % n;
                    if (clips[i] == null) continue;
                    _last = i;
                    return clips[i];
                }
                return null;
            }
        }

        public List<Entry> entries = new();

        Dictionary<SoundId, Entry> _byId;

        public Entry Get(SoundId id)
        {
            if (_byId == null || _byId.Count != entries.Count)
            {
                _byId = new Dictionary<SoundId, Entry>(entries.Count);
                foreach (var e in entries)
                    if (e != null) _byId[e.id] = e;
            }
            return _byId.TryGetValue(id, out var found) ? found : null;
        }

        void OnValidate() => _byId = null;
    }
}
