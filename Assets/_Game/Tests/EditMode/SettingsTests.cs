using System.Collections.Generic;
using System.Reflection;
using GraveyardShift.Core.Audio;
using GraveyardShift.Gameplay.Player;
using GraveyardShift.Gameplay.Settings;
using GraveyardShift.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.Tests
{
    /// <summary>The settings model: defaults, persistence, the audio bus, comfort switches and the brightness apply.</summary>
    public class SettingsTests
    {
        [SetUp]
        public void SetUp() => GameSettings.ResetToDefaults();

        [TearDown]
        public void TearDown() => GameSettings.ResetToDefaults();

        [Test]
        public void Defaults_MatchTheSpec()
        {
            // Defaults read from a clean PlayerPrefs, as on a first launch.
            GameSettings.ResetToDefaults();
            GameSettings.ReloadFromPrefs();
            AudioBus.ReloadFromPrefs();
            Assert.AreEqual(1f, GameSettings.MouseSensitivity);
            Assert.AreEqual(75f, GameSettings.FieldOfView);
            Assert.IsFalse(GameSettings.InvertY);
            Assert.AreEqual(0f, GameSettings.Brightness);
            Assert.IsTrue(GameSettings.CameraShake);
            Assert.IsTrue(GameSettings.ViewSway);
            Assert.IsTrue(GameSettings.VSync);
            Assert.AreEqual(0, GameSettings.FrameCap, "0 = off");
            Assert.AreEqual("", GameSettings.BindingOverridesJson);
            Assert.IsFalse(GameSettings.DisplayChosen, "until the player chooses, the build's own window stands");
            foreach (AudioBus.Channel c in System.Enum.GetValues(typeof(AudioBus.Channel)))
                Assert.AreEqual(1f, AudioBus.Get(c), c.ToString());
        }

        [Test]
        public void Settings_SurviveARestart()
        {
            GameSettings.MouseSensitivity = 2.5f;
            GameSettings.FieldOfView = 90f;
            GameSettings.InvertY = true;
            GameSettings.Brightness = -0.4f;
            GameSettings.CameraShake = false;
            GameSettings.ViewSway = false;
            GameSettings.VSync = false;
            GameSettings.FrameCap = 144;
            GameSettings.DisplayMode = FullScreenMode.Windowed;
            GameSettings.ResolutionIndex = 3;
            GameSettings.BindingOverridesJson = "{\"overrides\":[]}";
            AudioBus.Set(AudioBus.Channel.Master, 0.5f);
            AudioBus.Set(AudioBus.Channel.Music, 0.25f);

            // A restart: the statics are gone, PlayerPrefs stays.
            GameSettings.ReloadFromPrefs();
            AudioBus.ReloadFromPrefs();

            Assert.AreEqual(2.5f, GameSettings.MouseSensitivity);
            Assert.AreEqual(90f, GameSettings.FieldOfView);
            Assert.IsTrue(GameSettings.InvertY);
            Assert.AreEqual(-0.4f, GameSettings.Brightness, 1e-5f);
            Assert.IsFalse(GameSettings.CameraShake);
            Assert.IsFalse(GameSettings.ViewSway);
            Assert.IsFalse(GameSettings.VSync);
            Assert.AreEqual(144, GameSettings.FrameCap);
            Assert.AreEqual(FullScreenMode.Windowed, GameSettings.DisplayMode);
            Assert.AreEqual(3, GameSettings.ResolutionIndex);
            Assert.IsTrue(GameSettings.DisplayChosen);
            Assert.AreEqual("{\"overrides\":[]}", GameSettings.BindingOverridesJson);
            Assert.AreEqual(0.5f, AudioBus.Get(AudioBus.Channel.Master), 1e-5f);
            Assert.AreEqual(0.25f, AudioBus.Get(AudioBus.Channel.Music), 1e-5f);
            Assert.AreEqual(1f, AudioBus.Get(AudioBus.Channel.Effects));
        }

        [Test]
        public void Values_AreClampedToTheirRanges()
        {
            GameSettings.Brightness = 5f;
            Assert.AreEqual(1f, GameSettings.Brightness);
            GameSettings.Brightness = -5f;
            Assert.AreEqual(-1f, GameSettings.Brightness);
            GameSettings.FrameCap = 5;
            Assert.AreEqual(GameSettings.MinFrameCap, GameSettings.FrameCap);
            GameSettings.FrameCap = -3;
            Assert.AreEqual(0, GameSettings.FrameCap);
            AudioBus.Set(AudioBus.Channel.Effects, 3f);
            Assert.AreEqual(1f, AudioBus.Get(AudioBus.Channel.Effects));
            AudioBus.Set(AudioBus.Channel.Effects, -1f);
            Assert.AreEqual(0f, AudioBus.Get(AudioBus.Channel.Effects));
        }

        [Test]
        public void AudioBus_VolumeIsTheChannelsOwnLevel_MasterIsAppliedOnceOnTheListener()
        {
            AudioBus.Set(AudioBus.Channel.Master, 0.5f);
            AudioBus.Set(AudioBus.Channel.Music, 0.8f);
            AudioBus.Set(AudioBus.Channel.Effects, 1f);
            AudioBus.Set(AudioBus.Channel.Ambience, 0.2f);
            Assert.AreEqual(0.5f, AudioBus.Volume(AudioBus.Channel.Master), 1e-5f);
            Assert.AreEqual(0.8f, AudioBus.Volume(AudioBus.Channel.Music), 1e-5f, "master is not multiplied in (AudioListener.volume carries it)");
            Assert.AreEqual(1f, AudioBus.Volume(AudioBus.Channel.Effects), 1e-5f);
            Assert.AreEqual(0.2f, AudioBus.Volume(AudioBus.Channel.Ambience), 1e-5f);
            AudioBus.Set(AudioBus.Channel.Master, 0f);
            Assert.AreEqual(0.8f, AudioBus.Volume(AudioBus.Channel.Music), 1e-5f);
        }

        [Test]
        public void ChangeEvents_FireOnWrites()
        {
            int settings = 0, bus = 0;
            void OnSettings() => settings++;
            void OnBus() => bus++;
            GameSettings.Changed += OnSettings;
            AudioBus.Changed += OnBus;
            try
            {
                GameSettings.Brightness = 0.2f;
                AudioBus.Set(AudioBus.Channel.Music, 0.3f);
            }
            finally { GameSettings.Changed -= OnSettings; AudioBus.Changed -= OnBus; }
            Assert.AreEqual(1, settings);
            Assert.AreEqual(1, bus);
        }

        [Test]
        public void DisplaySettings_ApplyOnWindowsPlayersOnly()
        {
            Assert.IsTrue(SettingsApplier.AppliesDisplayOn(RuntimePlatform.WindowsPlayer, false, false));
            Assert.IsFalse(SettingsApplier.AppliesDisplayOn(RuntimePlatform.WebGLPlayer, false, false), "the browser keeps its own vsync and frame rate");
            Assert.IsFalse(SettingsApplier.AppliesDisplayOn(RuntimePlatform.WindowsPlayer, true, false), "not in the editor");
            Assert.IsFalse(SettingsApplier.AppliesDisplayOn(RuntimePlatform.WindowsPlayer, false, true), "not in batch mode");
        }
        [Test]
        public void CameraShakeOff_KickDoesNothing()
        {
            var go = new GameObject("motor", typeof(CharacterController));
            try
            {
                var motor = go.AddComponent<FirstPersonMotor>();
                GameSettings.CameraShake = false;
                motor.Kick(2f);
                Assert.IsFalse(motor.KickActive, "with shake off a blow doesn't nod the camera");
                GameSettings.CameraShake = true;
                motor.Kick(2f);
                Assert.IsTrue(motor.KickActive, "with shake on it does");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Brightness_AddsToTheGradesOwnExposure_OnTheInstanceNotTheAsset()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.15f);
            var go = new GameObject("vol");
            try
            {
                var vol = go.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;

                SettingsApplier.ApplyBrightnessTo(vol, 0f);
                Assert.IsFalse(vol.HasInstantiatedProfile(), "at 0 the shared profile already is the look: no instance");

                SettingsApplier.ApplyBrightnessTo(vol, 0.5f);
                Assert.IsTrue(vol.profile.TryGet<ColorAdjustments>(out var ca));
                Assert.AreEqual(0.65f, ca.postExposure.value, 1e-5f);
                SettingsApplier.ApplyBrightnessTo(vol, -1f);
                Assert.IsTrue(vol.profile.TryGet(out ca));
                Assert.AreEqual(-0.85f, ca.postExposure.value, 1e-5f, "it does not compound");
                Assert.AreEqual(0.15f, grade.postExposure.value, 1e-5f, "the shared asset is untouched");

                Assert.AreSame(vol, SettingsApplier.FindGlobalVolume());
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(profile); }
        }

        [Test]
        public void Brightness_AddsAColorAdjustmentsWhenTheProfileHasNone()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var go = new GameObject("vol");
            try
            {
                var vol = go.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
                SettingsApplier.ApplyBrightnessTo(vol, 0.3f);
                Assert.IsTrue(vol.profile.TryGet<ColorAdjustments>(out var ca));
                Assert.AreEqual(0.3f, ca.postExposure.value, 1e-5f);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(profile); }
        }

        // ── the adapter and the HUD read actions, not devices ──

        static readonly string[] KeyGetters =
            { "get_eKey", "get_fKey", "get_digit1Key", "get_digit2Key", "get_digit3Key", "get_digit4Key", "get_escapeKey" };

        [Test]
        public void PlayerInput_ReadsActionsNotKeys()
        {
            var found = new List<string>();
            foreach (var n in CalledMethodNames(typeof(PlayerInputAdapter)))
                if (System.Array.IndexOf(KeyGetters, n) >= 0) found.Add(n);
            Assert.IsEmpty(found, "PlayerInputAdapter still reads a key straight from the keyboard: " + string.Join(", ", found));
            // The wheel and the Grasp are actions too.
            foreach (var n in CalledMethodNames(typeof(PlayerInputAdapter)))
                Assert.AreNotEqual("get_scroll", n, "the mouse wheel must come from the CycleTool action");
        }

        [Test]
        public void Hud_ReadsEscAndEThroughActions()
        {
            var found = new List<string>();
            foreach (var n in CalledMethodNames(typeof(GreyboxHud)))
                if (n == "get_escapeKey" || n == "get_eKey") found.Add(n);
            Assert.IsEmpty(found, "GreyboxHud still reads Esc or E straight from the keyboard: " + string.Join(", ", found));
        }

        /// <summary>Names of every method a type's own code calls (call/callvirt operands), nested types and lambdas included.</summary>
        static IEnumerable<string> CalledMethodNames(System.Type type)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var types = new List<System.Type> { type };
            for (int i = 0; i < types.Count; i++) types.AddRange(types[i].GetNestedTypes(all));
            foreach (var t in types)
            {
                var methods = new List<MethodBase>(t.GetMethods(all));
                methods.AddRange(t.GetConstructors(all));
                foreach (var m in methods)
                {
                    var il = m.GetMethodBody()?.GetILAsByteArray();
                    if (il == null) continue;
                    // call = 0x28, callvirt = 0x6F, then a 4-byte method token (table 0x06 MethodDef or 0x0A MemberRef, 0x2B MethodSpec).
                    // A false 0x28 inside another operand fails ResolveMethod and is skipped.
                    for (int i = 0; i + 4 < il.Length; i++)
                    {
                        if (il[i] != 0x28 && il[i] != 0x6F) continue;
                        byte table = il[i + 4];
                        if (table != 0x06 && table != 0x0A && table != 0x2B) continue;
                        int token = System.BitConverter.ToInt32(il, i + 1);
                        string name = null;
                        try { name = m.Module.ResolveMethod(token, t.IsGenericType ? t.GetGenericArguments() : null, null)?.Name; } catch { }
                        if (name != null) yield return name;
                    }
                }
            }
        }
    }
}

