// AssetForge 0.1.0. Do not edit; rerun: forge install-unity
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AssetForge.Editor
{
    /// <summary>
    /// Bone names AssetForge can map onto Unity's Humanoid, for skeletons it did not build itself.
    /// Unity guesses the mapping from bone names and can get it wrong: on rigs with a 'root' bone
    /// above 'hips' it puts Hips on the root, which throws away the hip motion of every clip.
    /// Where a skeleton uses these common names, they are mapped outright.
    /// </summary>
    internal static class Bones
    {
        /// Fewer mapped bones than this is not a whole body.
        internal const int MinimumMapped = 15;

        internal static readonly Dictionary<string, string[]> KnownNames = new Dictionary<string, string[]>
        {
            { "Hips", new[] { "hips", "Hips", "pelvis" } },
            { "Spine", new[] { "spine", "Spine" } },
            { "Chest", new[] { "chest", "Chest" } },
            { "Head", new[] { "head", "Head" } },
            { "LeftUpperArm", new[] { "upperarm.l", "LeftUpperArm" } },
            { "LeftLowerArm", new[] { "lowerarm.l", "LeftLowerArm" } },
            { "LeftHand", new[] { "wrist.l", "hand.l", "LeftHand" } },
            { "RightUpperArm", new[] { "upperarm.r", "RightUpperArm" } },
            { "RightLowerArm", new[] { "lowerarm.r", "RightLowerArm" } },
            { "RightHand", new[] { "wrist.r", "hand.r", "RightHand" } },
            { "LeftUpperLeg", new[] { "upperleg.l", "LeftUpperLeg" } },
            { "LeftLowerLeg", new[] { "lowerleg.l", "LeftLowerLeg" } },
            { "LeftFoot", new[] { "foot.l", "LeftFoot" } },
            { "LeftToes", new[] { "toes.l", "LeftToes" } },
            { "RightUpperLeg", new[] { "upperleg.r", "RightUpperLeg" } },
            { "RightLowerLeg", new[] { "lowerleg.r", "RightLowerLeg" } },
            { "RightFoot", new[] { "foot.r", "RightFoot" } },
            { "RightToes", new[] { "toes.r", "RightToes" } },
        };

        /// The human bones this model's skeleton covers, by known name.
        internal static List<HumanBone> Map(ModelImporter importer)
        {
            var present = new HashSet<string>(importer.humanDescription.skeleton.Select(b => b.name));
            var mapped = new List<HumanBone>();
            foreach (var pair in KnownNames)
            {
                var bone = pair.Value.FirstOrDefault(present.Contains);
                if (bone == null) continue;
                var human = new HumanBone { humanName = pair.Key, boneName = bone };
                human.limit.useDefaultValues = true;
                mapped.Add(human);
            }
            return mapped;
        }

        /// Replace Unity's guess with the known-name map and reimport. Returns the map, or null
        /// when the names cover less than a whole body (the importer is then left as it was).
        internal static List<HumanBone> Remap(ModelImporter importer)
        {
            var mapped = Map(importer);
            if (mapped.Count < MinimumMapped) return null;
            var description = importer.humanDescription;
            description.human = mapped.ToArray();
            importer.humanDescription = description;
            importer.SaveAndReimport();
            return mapped;
        }
    }
}
