using UnityEngine;

namespace GraveyardShift.Intro
{
    /// <summary>The intro's beats, in order (spec "The intro scene", the beat table).</summary>
    public enum IntroBeat { FadeIn, Radio, Squirrel, Surprise, Swerve, Black, Pinpoint, Tunnel, Flash }

    /// <summary>
    /// The intro's clock as plain logic (intro/onboarding Task 10): which beat a time is in, what the full-screen effect
    /// shows (black, the light's radius, the tunnel, the white flash), which radio station is on, and how the clock
    /// advances: the tunnel (18.5-22.5 s) loops back to 19.5 s until the Graveyard's load is ready, and the yard activates
    /// under full white at <see cref="ActivateAt"/>. <see cref="IntroSequence"/> drives the scene from these.
    /// </summary>
    public static class IntroBeats
    {
        /// <summary>
        /// The beat that used to sit between the car meeting the tree and the cut (owner playtest 2026-11-22: "takes a
        /// beat and feels off"). The cut is now on the impact frame and everything after it plays this much earlier.
        /// </summary>
        public const float RemovedBeat = 0.5f;
        public const float Length = 25f - RemovedBeat;
        public const float FadeEnd = 2f;
        public const float RadioStart = 2f;
        public const float SquirrelStart = 8f;
        public const float SurpriseStart = 10f;
        public const float SwerveStart = 11f;
        /// <summary>The crash: the car's nose meets the tree on this frame; cut to black, the crash cue, and the Graveyard starts loading.</summary>
        public const float CutTime = 12.5f - RemovedBeat;
        public const float PinpointStart = 15f - RemovedBeat;
        public const float TunnelStart = 19f - RemovedBeat;
        /// <summary>Where a tunnel that is still waiting for the load loops back to (past the light's blend into it).</summary>
        public const float TunnelLoopStart = 20f - RemovedBeat;
        public const float FlashStart = 23f - RemovedBeat;
        /// <summary>The flash is full white here; the yard activates under it.</summary>
        public const float ActivateAt = 23.4f - RemovedBeat;

        /// <summary>The station flips (2-8 s): <see cref="RadioDisplay.Stations"/> index by time.</summary>
        public const float Flip1 = 3.0f, Flip2 = 3.6f, Flip3 = 6.4f;

        const float PinpointRadius = 0.004f, FullRadius = 1.3f, OverRadius = 1.8f;

        public static IntroBeat At(float t)
        {
            if (t < FadeEnd) return IntroBeat.FadeIn;
            if (t < SquirrelStart) return IntroBeat.Radio;
            if (t < SurpriseStart) return IntroBeat.Squirrel;
            if (t < SwerveStart) return IntroBeat.Surprise;
            if (t < CutTime) return IntroBeat.Swerve;
            if (t < PinpointStart) return IntroBeat.Black;
            if (t < TunnelStart) return IntroBeat.Pinpoint;
            if (t < FlashStart) return IntroBeat.Tunnel;
            return IntroBeat.Flash;
        }

        public static int StationAt(float t)
        {
            if (t < Flip1) return 0;
            if (t < Flip2) return 1;
            if (t < Flip3) return 2;
            return 3;
        }

        /// <summary>How much of the screen is black outside the light: the fade in, then the crash from <see cref="CutTime"/> on.</summary>
        public static float Black(float t)
        {
            if (t < FadeEnd) return 1f - Mathf.SmoothStep(0f, 1f, t / FadeEnd);
            return t < CutTime ? 0f : 1f;
        }

        /// <summary>The light's radius in screen heights: a pinpoint at <see cref="PinpointStart"/> growing (exponentially) to fill the screen by <see cref="TunnelStart"/>.</summary>
        public static float LightRadius(float t)
        {
            if (t < PinpointStart) return 0f;
            if (t >= TunnelStart) return Mathf.Lerp(FullRadius, OverRadius, Mathf.Clamp01(t - TunnelStart));
            float u = (t - PinpointStart) / (TunnelStart - PinpointStart);
            return PinpointRadius * Mathf.Pow(FullRadius / PinpointRadius, u);
        }

        /// <summary>How much of the light is the tunnel (it opens inside the light from 1 s before <see cref="TunnelStart"/>).</summary>
        public static float Tunnel(float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TunnelStart - 1f, TunnelStart + 0.6f, t));

        /// <summary>The tunnel's speed, as a factor of its full rush (it gathers pace as the light opens).</summary>
        public static float TunnelSpeed(float t) => Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TunnelStart - 2f, TunnelStart + 0.5f, t)));

        public static float Flash(float t)
        {
            if (t < FlashStart) return 0f;
            float u = Mathf.Clamp01((t - FlashStart) / (ActivateAt - FlashStart));
            return u * u;
        }

        /// <summary>
        /// The clock one frame on. Reaching the tunnel's end with the load not ready loops back to
        /// <see cref="TunnelLoopStart"/>, so the tunnel plays at least its own length and as long as the load needs;
        /// <paramref name="activate"/> is true once the flash is full white and the load is ready.
        /// </summary>
        public static float Advance(float t, float dt, bool loadReady, out bool activate)
        {
            float next = t + Mathf.Max(0f, dt);
            if (!loadReady && t < FlashStart && next >= FlashStart)
            {
                next -= FlashStart - TunnelLoopStart;
                if (next >= FlashStart) next = TunnelLoopStart; // a huge dt
            }
            if (!loadReady && next > ActivateAt) next = ActivateAt; // only a skip can be here unready
            activate = loadReady && next >= ActivateAt;
            return Mathf.Min(next, Length);
        }
    }
}
