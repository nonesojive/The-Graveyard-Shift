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
            { "Hips", new[] { "hips", "Hips", "pelvis", "mixamorig:Hips" } },
            { "Spine", new[] { "spine", "Spine", "mixamorig:Spine" } },
            { "Chest", new[] { "chest", "Chest", "mixamorig:Spine1" } },
            { "Head", new[] { "head", "Head", "mixamorig:Head" } },
            { "LeftUpperArm", new[] { "upperarm.l", "LeftUpperArm", "mixamorig:LeftArm" } },
            { "LeftLowerArm", new[] { "lowerarm.l", "LeftLowerArm", "mixamorig:LeftForeArm" } },
            { "LeftHand", new[] { "wrist.l", "hand.l", "LeftHand", "mixamorig:LeftHand" } },
            { "RightUpperArm", new[] { "upperarm.r", "RightUpperArm", "mixamorig:RightArm" } },
            { "RightLowerArm", new[] { "lowerarm.r", "RightLowerArm", "mixamorig:RightForeArm" } },
            { "RightHand", new[] { "wrist.r", "hand.r", "RightHand", "mixamorig:RightHand" } },
            { "LeftUpperLeg", new[] { "upperleg.l", "LeftUpperLeg", "mixamorig:LeftUpLeg" } },
            { "LeftLowerLeg", new[] { "lowerleg.l", "LeftLowerLeg", "mixamorig:LeftLeg" } },
            { "LeftFoot", new[] { "foot.l", "LeftFoot", "mixamorig:LeftFoot" } },
            { "LeftToes", new[] { "toes.l", "LeftToes", "mixamorig:LeftToeBase" } },
            { "RightUpperLeg", new[] { "upperleg.r", "RightUpperLeg", "mixamorig:RightUpLeg" } },
            { "RightLowerLeg", new[] { "lowerleg.r", "RightLowerLeg", "mixamorig:RightLeg" } },
            { "RightFoot", new[] { "foot.r", "RightFoot", "mixamorig:RightFoot" } },
            { "RightToes", new[] { "toes.r", "RightToes", "mixamorig:RightToeBase" } },
            // Only Mixamo-style rigs (Mixamo's auto-rigger, also offered inside Tripo) carry these.
            { "UpperChest", new[] { "mixamorig:Spine2" } },
            { "Neck", new[] { "mixamorig:Neck" } },
            { "LeftShoulder", new[] { "mixamorig:LeftShoulder" } },
            { "RightShoulder", new[] { "mixamorig:RightShoulder" } },
            { "Left Thumb Proximal", new[] { "mixamorig:LeftHandThumb1" } },
            { "Left Thumb Intermediate", new[] { "mixamorig:LeftHandThumb2" } },
            { "Left Thumb Distal", new[] { "mixamorig:LeftHandThumb3" } },
            { "Left Index Proximal", new[] { "mixamorig:LeftHandIndex1" } },
            { "Left Index Intermediate", new[] { "mixamorig:LeftHandIndex2" } },
            { "Left Index Distal", new[] { "mixamorig:LeftHandIndex3" } },
            { "Left Middle Proximal", new[] { "mixamorig:LeftHandMiddle1" } },
            { "Left Middle Intermediate", new[] { "mixamorig:LeftHandMiddle2" } },
            { "Left Middle Distal", new[] { "mixamorig:LeftHandMiddle3" } },
            { "Left Ring Proximal", new[] { "mixamorig:LeftHandRing1" } },
            { "Left Ring Intermediate", new[] { "mixamorig:LeftHandRing2" } },
            { "Left Ring Distal", new[] { "mixamorig:LeftHandRing3" } },
            { "Left Little Proximal", new[] { "mixamorig:LeftHandPinky1" } },
            { "Left Little Intermediate", new[] { "mixamorig:LeftHandPinky2" } },
            { "Left Little Distal", new[] { "mixamorig:LeftHandPinky3" } },
            { "Right Thumb Proximal", new[] { "mixamorig:RightHandThumb1" } },
            { "Right Thumb Intermediate", new[] { "mixamorig:RightHandThumb2" } },
            { "Right Thumb Distal", new[] { "mixamorig:RightHandThumb3" } },
            { "Right Index Proximal", new[] { "mixamorig:RightHandIndex1" } },
            { "Right Index Intermediate", new[] { "mixamorig:RightHandIndex2" } },
            { "Right Index Distal", new[] { "mixamorig:RightHandIndex3" } },
            { "Right Middle Proximal", new[] { "mixamorig:RightHandMiddle1" } },
            { "Right Middle Intermediate", new[] { "mixamorig:RightHandMiddle2" } },
            { "Right Middle Distal", new[] { "mixamorig:RightHandMiddle3" } },
            { "Right Ring Proximal", new[] { "mixamorig:RightHandRing1" } },
            { "Right Ring Intermediate", new[] { "mixamorig:RightHandRing2" } },
            { "Right Ring Distal", new[] { "mixamorig:RightHandRing3" } },
            { "Right Little Proximal", new[] { "mixamorig:RightHandPinky1" } },
            { "Right Little Intermediate", new[] { "mixamorig:RightHandPinky2" } },
            { "Right Little Distal", new[] { "mixamorig:RightHandPinky3" } },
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
