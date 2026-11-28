using System.Collections.Generic;
using System.IO;
using System.Linq;
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Audio;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Fills <c>Assets/_Game/Resources/SoundBank.asset</c> from the slot folders under <c>Assets/_Game/Audio/</c>
    /// (owner's audition, 2026-11-23; folder names as in Docs/sound-picks.md, e.g. <c>Ovani/02 Digging/Axe chop/</c>).
    /// A slot's clips are every audio file in its folder (the filters below split a few folders by file name). Drop a
    /// new file into a slot folder (or a new folder named after a slot) and run <i>Graveyard Shift/Build Sound Bank</i>
    /// (batch: <c>-executeMethod GraveyardShift.EditorTools.SoundBankBuilder.Build</c>). Slots with no files stay silent.
    /// Also makes an empty folder for every slot under <c>Audio/Ovani/</c> so it is clear where a new sound goes.
    /// </summary>
    public static class SoundBankBuilder
    {
        public const string AudioRoot = "Assets/_Game/Audio";
        public const string SlotRoot = "Assets/_Game/Audio/Ovani";
        public const string BankPath = "Assets/_Game/Resources/SoundBank.asset";

        public sealed class Slot
        {
            public string Folder;           // "<category>/<slot>", searched under every pack folder in Audio/
            public SoundId Id;
            public string NameFilter;       // file name must contain this (case-insensitive), or null
            public string NameExclude;      // file name must not contain this, or null
            public bool Spatial = true;
            public SoundBank.Channel Channel = SoundBank.Channel.Effects;
            public float Volume = 0.8f;
            public float MinGap = 0.04f;
            public int MaxVoices = 4;
            public Vector2 Pitch = new(0.94f, 1.06f);
            public float MaxDistance = 28f;
        }

        static Slot S(string folder, SoundId id, bool spatial = true, float volume = 0.8f, float minGap = 0.04f, int voices = 4,
            SoundBank.Channel channel = SoundBank.Channel.Effects, string only = null, string not = null, float pitch = 0.06f, float maxDistance = 28f)
            => new()
            {
                Folder = folder, Id = id, Spatial = spatial, Volume = volume, MinGap = minGap, MaxVoices = voices, Channel = channel,
                NameFilter = only, NameExclude = not, Pitch = new Vector2(1f - pitch, 1f + pitch), MaxDistance = maxDistance,
            };

        const SoundBank.Channel Amb = SoundBank.Channel.Ambience, Mus = SoundBank.Channel.Music, Ui = SoundBank.Channel.Ui;

        /// <summary>Every slot: which folder feeds which sound, and how it plays.</summary>
        public static readonly Slot[] Slots =
        {
            // Player
            S("01 Player/Footsteps", SoundId.Footstep, false, 0.35f, 0.15f, 2),
            S("01 Player/Footsteps stone", SoundId.FootstepStone, false, 0.35f, 0.15f, 2),
            S("01 Player/Heavy breathing", SoundId.HeavyBreathing, false, 0.5f, 0f, 1, pitch: 0f),
            S("01 Player/Catch-breath gasp", SoundId.CatchBreath, false, 0.6f, 1f, 1),
            // Digging and working
            S("02 Digging/Swing whoosh", SoundId.SwingWhoosh, false, 0.45f, 0.08f, 2, pitch: 0.08f),
            S("02 Digging/Bare hands scooping", SoundId.HandsScoop, true, 0.85f),
            S("02 Digging/Shovel into dirt", SoundId.ShovelDig, true, 0.9f),
            S("02 Digging/Grave dug out", SoundId.GraveDugOut, true, 1f, 0.2f, 2),
            S("02 Digging/Punch on wood", SoundId.PunchWood, true, 0.8f),
            S("02 Digging/Axe chop", SoundId.AxeChop, true, 0.9f),
            S("02 Digging/Pickaxe on rock", SoundId.PickaxeRock, true, 0.85f),
            S("02 Digging/Cross splinters", SoundId.CrossBreaks, true, 0.9f, 0.1f, 2),
            S("02 Digging/Tree fall thud", SoundId.TreeFalls, true, 0.9f, 0.3f, 2, pitch: 0.04f, maxDistance: 40f),
            S("02 Digging/Ore vein breaks", SoundId.OreBreaks, true, 0.9f, 0.1f, 2),
            S("02 Digging/Tool equip", SoundId.ToolEquip, false, 0.5f, 0.1f, 1),
            // Loot
            S("03 Loot/Pick up bones", SoundId.PickUpBone, false, 0.6f, 0.05f, 2),
            S("03 Loot/Pick up metal", SoundId.PickUpMetal, false, 0.6f, 0.05f, 2),
            S("03 Loot/Pick up wood", SoundId.PickUpWood, false, 0.6f, 0.05f, 2),
            S("03 Loot/Pick up body", SoundId.PickUpBody, false, 0.7f, 0.05f, 2),
            S("03 Loot/Coin jingle", SoundId.CoinJingle, false, 0.6f, 0.05f, 2),
            S("03 Loot/Toss whoosh", SoundId.TossWhoosh, false, 0.5f, 0.08f, 2),
            S("03 Loot/Too full refuse", SoundId.TooFull, false, 0.6f, 0.25f, 1),
            S("03 Loot/Loot pops out", SoundId.LootPopsOut, true, 0.7f, 0.1f, 3),
            S("03 Loot/Loot lands", SoundId.LandBone, true, 0.55f, 0.05f, 4, only: "Drop Stone"),
            S("03 Loot/Loot lands", SoundId.LandMetal, true, 0.55f, 0.05f, 4, only: "Drop Metal"),
            S("03 Loot/Loot lands", SoundId.LandWood, true, 0.55f, 0.05f, 4, only: "Drop Wood"),
            S("03 Loot/Loot lands", SoundId.LandBody, true, 0.65f, 0.05f, 4, only: "Drop Organic"),
            S("03 Loot/Body lands", SoundId.LandBody, true, 0.65f, 0.05f, 4),
            // Portal
            S("04 Portal/Portal hum loop", SoundId.PortalHum, true, 0.45f, 0f, 1, pitch: 0f, maxDistance: 22f),
            S("04 Portal/Loot drawn in", SoundId.LootDrawnIn, true, 0.55f, 0.08f, 3),
            S("04 Portal/Deposit chime", SoundId.DepositPower, true, 0.6f, 0.08f, 3, pitch: 0.03f),
            S("04 Portal/Deposit chime", SoundId.DepositMetal, true, 0.6f, 0.08f, 3, pitch: 0.03f),
            S("04 Portal/Deposit chime", SoundId.DepositWood, true, 0.6f, 0.08f, 3, pitch: 0.03f),
            S("04 Portal/Big deposit", SoundId.BigDeposit, true, 0.8f, 1f, 1),
            S("04 Portal/Grasp pull loop", SoundId.GraspPull, false, 0.5f, 0f, 1, pitch: 0f),
            S("04 Portal/Grasp catch", SoundId.GraspCatch, false, 0.5f, 0.05f, 2),
            // Smelter
            S("05 Smelter/Furnace roar loop", SoundId.FurnaceRoar, true, 0.6f, 0f, 1, pitch: 0f, maxDistance: 18f),
            S("05 Smelter/Ore goes in", SoundId.OreIn, true, 0.7f, 0.1f, 2),
            S("05 Smelter/Ingot hiss", SoundId.IngotHiss, true, 0.7f, 0.1f, 2),
            S("05 Smelter/Bellows", SoundId.Bellows, true, 0.6f, 0.6f, 1),
            // Minions
            S("06 Minions/Skeleton rises", SoundId.SkeletonRises, true, 0.6f, 0.15f, 3),
            S("06 Minions/Skeleton rises (earth)", SoundId.SkeletonRises, true, 0.6f, 0.15f, 3),
            S("06 Minions/Skeleton clacks", SoundId.SkeletonClack, true, 0.25f, 0.1f, 3),
            S("06 Minions/Zombie groan", SoundId.ZombieGroan, true, 0.6f, 2f, 2),
            S("06 Minions/Zombie shuffle", SoundId.ZombieShuffle, true, 0.3f, 0.2f, 3),
            // Graves (crowds: a rolling wave, not a wall)
            S("07 Graves/Grave summoned", SoundId.GraveSummoned, true, 0.35f, 0.12f, 3, maxDistance: 35f),
            S("07 Graves/Grave banished", SoundId.GraveBanished, true, 0.35f, 0.12f, 3, maxDistance: 35f),
            S("06 Minions/Minion sinks", SoundId.MinionSinks, true, 0.5f, 0.12f, 3, maxDistance: 35f),
            // Night flow
            S("08 Night flow/Nightfall sting", SoundId.NightfallSting, false, 0.8f, 2f, 1, pitch: 0f),
            S("08 Night flow/Clock ticking", SoundId.ClockTick, false, 0.6f, 0.5f, 1, pitch: 0f),
            S("08 Night flow/Overtime bell", SoundId.OvertimeBell, false, 0.8f, 2f, 1, pitch: 0f),
            S("08 Night flow/Minions clock off", SoundId.MinionsClockOff, false, 0.6f, 10f, 1, pitch: 0f),
            S("08 Night flow/Back in the workshop", SoundId.BackInWorkshop, false, 0.8f, 1f, 1),
            // Workshop
            S("09 Workshop/Paper unfold", SoundId.PaperUnfold, false, 0.7f, 0.2f, 1, Ui, not: "Open Journal"),
            S("09 Workshop/Paper unfold", SoundId.TreeOpen, false, 0.7f, 0.2f, 1, Ui, only: "Open Journal"),
            S("09 Workshop/Tree open close", SoundId.TreeClose, false, 0.7f, 0.2f, 1, Ui),
            S("09 Workshop/Paper fold", SoundId.PaperFold, false, 0.7f, 0.2f, 1, Ui),
            S("09 Workshop/Stamp thunk", SoundId.StampThunk, false, 0.7f, 0.2f, 1, Ui),
            S("09 Workshop/Buy", SoundId.Buy, false, 0.7f, 0.05f, 2, Ui),
            S("09 Workshop/Cant afford", SoundId.CantAfford, false, 0.6f, 0.2f, 1, Ui),
            S("09 Workshop/Node hover tick", SoundId.NodeHover, false, 0.35f, 0.05f, 1, Ui),
            // UI
            S("10 UI/Hover", SoundId.UiHover, false, 0.35f, 0.05f, 1, Ui, pitch: 0.03f),
            S("10 UI/Click", SoundId.UiClick, false, 0.55f, 0.05f, 1, Ui, pitch: 0f),
            S("10 UI/Back", SoundId.UiBack, false, 0.55f, 0.05f, 1, Ui),
            S("10 UI/Slider tick", SoundId.SliderTick, false, 0.35f, 0.06f, 1, Ui),
            S("10 UI/Game saved", SoundId.GameSaved, false, 0.5f, 1f, 1, Ui),
            // Ambience
            S("11 Ambience/Graveyard night", SoundId.AmbNight, false, 0.55f, 0f, 1, Amb, not: "Crickets", pitch: 0f),
            S("11 Ambience/Graveyard night", SoundId.AmbNightCrickets, false, 0.3f, 0f, 1, Amb, only: "Crickets", pitch: 0f),
            S("11 Ambience/Workshop", SoundId.WorkshopDrip, false, 0.5f, 1f, 1, Amb),
            S("11 Ambience/Workshop loop", SoundId.AmbWorkshop, false, 0.5f, 0f, 1, Amb, pitch: 0f),
            S("11 Ambience/Mine", SoundId.AmbMine, false, 0.5f, 0f, 1, Amb, pitch: 0f),
            S("11 Ambience/Forest", SoundId.AmbForest, false, 0.5f, 0f, 1, Amb, pitch: 0f),
            S("11 Ambience/Wind gusts", SoundId.WindGust, false, 0.6f, 3f, 1, Amb),
            // Music: night and overtime are the same track (Intensity 1 for the night, Main for overtime)
            S("12 Music/Title", SoundId.MusicTitle, false, 0.6f, 0f, 1, Mus, pitch: 0f),
            S("12 Music/Night and Overtime", SoundId.MusicNight, false, 0.5f, 0f, 1, Mus, only: "Intensity 1", pitch: 0f),
            S("12 Music/Night and Overtime", SoundId.MusicOvertime, false, 0.55f, 0f, 1, Mus, only: "Main", pitch: 0f),
            // A single-mix night track (owner's audition, 2026-11-27): plays through the night and overtime alike
            S("12 Music/Night", SoundId.MusicNight, false, 0.5f, 0f, 1, Mus, pitch: 0f),
            S("12 Music/Night", SoundId.MusicOvertime, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("12 Music/Workshop day", SoundId.MusicWorkshop, false, 0.45f, 0f, 1, Mus, pitch: 0f),
            S("12 Music/Win", SoundId.MusicWin, false, 0.65f, 0f, 1, Mus, pitch: 0f),
            S("12 Music/End of demo", SoundId.MusicDemoEnd, false, 0.65f, 0f, 1, Mus, pitch: 0f),
            // The intro: the radio's stations (loops, played through IntroCues' radio) and the crash's beats
            S("16 Intro/Radio static", SoundId.IntroRadioStatic, false, 0.35f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Radio jazz", SoundId.IntroRadioJazz, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Radio squirrel", SoundId.IntroRadioSquirrel, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            // More stations to flick through (owner's audition, 2026-11-27): 20 s clips, played by IntroCues once it maps them
            S("16 Intro/Radio coffee", SoundId.IntroRadioCoffee, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Radio funk", SoundId.IntroRadioFunk, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Radio easy", SoundId.IntroRadioEasy, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Radio 8bit", SoundId.IntroRadio8Bit, false, 0.55f, 0f, 1, Mus, pitch: 0f),
            S("16 Intro/Squirrel alert", SoundId.IntroAlert, false, 0.8f, 0.5f, 1, pitch: 0f),
            S("16 Intro/Tyre squeal", SoundId.IntroTyreScreech, false, 0.85f, 0.5f, 1, pitch: 0f),
            S("16 Intro/Crash", SoundId.IntroCrash, false, 1f, 0.5f, 1, pitch: 0f),
            S("16 Intro/Swoosh", SoundId.IntroSwoosh, false, 0.7f, 0.5f, 1, pitch: 0f),
            S("16 Intro/Tunnel rush", SoundId.IntroTunnelRush, false, 0.7f, 0.5f, 1, pitch: 0f),
        };

        static readonly string[] AudioExtensions = { ".wav", ".ogg", ".mp3", ".aif", ".aiff", ".flac" };

        [MenuItem("Graveyard Shift/Build Sound Bank")]
        public static void Build()
        {
            MakeSlotFolders();
            AssetDatabase.Refresh();
            var bank = AssetDatabase.LoadAssetAtPath<SoundBank>(BankPath);
            if (bank == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BankPath));
                bank = ScriptableObject.CreateInstance<SoundBank>();
                AssetDatabase.CreateAsset(bank, BankPath);
            }
            bank.entries = BuildEntries(FindClip);
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            int filled = bank.entries.Count(e => e.HasClips);
            Debug.Log($"[SoundBankBuilder] {bank.entries.Count} sounds, {filled} with clips, {bank.entries.Sum(e => e.clips.Length)} clips.");
        }

        /// <summary>The bank's entries: one per sound id, merging every slot that feeds it. Testable with a fake clip finder.</summary>
        public static List<SoundBank.Entry> BuildEntries(System.Func<string, IEnumerable<(string name, AudioClip clip)>> clipsIn)
        {
            var byId = new Dictionary<SoundId, SoundBank.Entry>();
            var order = new List<SoundId>();
            foreach (var slot in Slots)
            {
                if (!byId.TryGetValue(slot.Id, out var e))
                {
                    e = new SoundBank.Entry
                    {
                        id = slot.Id, volume = slot.Volume, pitch = slot.Pitch, spatial = slot.Spatial, channel = slot.Channel,
                        minGap = slot.MinGap, maxVoices = slot.MaxVoices, maxDistance = slot.MaxDistance,
                    };
                    byId[slot.Id] = e;
                    order.Add(slot.Id);
                }
                var add = clipsIn(slot.Folder)
                    .Where(c => slot.NameFilter == null || c.name.IndexOf(slot.NameFilter, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    .Where(c => slot.NameExclude == null || c.name.IndexOf(slot.NameExclude, System.StringComparison.OrdinalIgnoreCase) < 0)
                    .Select(c => c.clip);
                e.clips = e.clips.Concat(add).Where(c => c != null).Distinct().ToArray();
            }
            return order.Select(id => byId[id]).ToList();
        }

        /// <summary>Every clip in a slot folder, under any pack folder of Audio/ (Ovani/ today; another licensed pack later).</summary>
        static IEnumerable<(string, AudioClip)> FindClip(string slotFolder)
        {
            if (!Directory.Exists(AudioRoot)) yield break;
            foreach (var pack in Directory.GetDirectories(AudioRoot))
            {
                var dir = Path.Combine(pack, slotFolder);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir).OrderBy(f => f, System.StringComparer.Ordinal))
                {
                    if (!AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                    var path = f.Replace('\\', '/');
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null) yield return (Path.GetFileNameWithoutExtension(path), clip);
                }
            }
        }

        static void MakeSlotFolders()
        {
            foreach (var slot in Slots) Directory.CreateDirectory(Path.Combine(SlotRoot, slot.Folder));
        }
    }

    /// <summary>
    /// Import settings for everything under <c>Assets/_Game/Audio/</c>: short sounds mono and decompressed on load (they
    /// play in 3D and must land on the frame); music and the long ambience loops stereo and streamed (no big decode in
    /// memory, quick scene loads). Vorbis for both; WebGL re-encodes to AAC itself.
    /// </summary>
    public sealed class GameAudioImport : AssetPostprocessor
    {
        static readonly string[] Streamed = { "/12 Music/", "/16 Intro/Radio jazz/", "/16 Intro/Radio squirrel/", "/11 Ambience/Graveyard night/", "/11 Ambience/Mine/", "/11 Ambience/Forest/", "/11 Ambience/Workshop loop/" };

        public static bool IsStreamed(string path) => Streamed.Any(s => path.Replace('\\', '/').Contains(s));

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(SoundBankBuilder.AudioRoot + "/")) return;
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            if (IsStreamed(assetPath))
            {
                importer.forceToMono = false;
                importer.loadInBackground = true;
                settings.loadType = AudioClipLoadType.Streaming;
                settings.quality = 0.5f;
                settings.preloadAudioData = false;
            }
            else
            {
                importer.forceToMono = true;
                importer.loadInBackground = false;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.quality = 0.6f;
                settings.preloadAudioData = true;
            }
            importer.defaultSampleSettings = settings;
        }
    }
}
