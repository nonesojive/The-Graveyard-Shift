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
        /// <summary>
        /// The squirrel darts into the lane (owner playtest 2026-11-27: "the time from when the squirrel comes out to
        /// when it alerts to when the car swerves away is too long"). Seen at 10.0 s, the alert ("!" and its sound)
        /// 0.45 s later, the swerve 0.55 s after that; the crash stays on <see cref="CutTime"/>. It was 8 / 10 / 11 s.
        /// </summary>
        public const float SquirrelStart = 10f;
        /// <summary>The alert: the "!" and the squirrel-alert sound.</summary>
        public const float SurpriseStart = 10.45f;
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

        /// <summary>
        /// The radio's schedule (owner playtest 2026-11-27: two stations and a long final static; cycle more stations):
        /// at each <see cref="Flips"/> time the dial moves to the matching <see cref="FlipStations"/> index
        /// (<see cref="RadioDisplay.Stations"/>: 0 jazz, 1 static, 2 Squirrel Facts, 3 coffee, 4 funk, 5 easy, 6 8-bit).
        /// About 0.35 s of static between stations; Squirrel Facts is on from 9.35 s, through the squirrel's appearance
        /// (<see cref="SquirrelStart"/>), the alert and the swerve, and goes to static 0.15 s before the crash.
        /// </summary>
        public static readonly float[] Flips =
            { 3.0f, 3.35f, 4.2f, 4.55f, 5.4f, 5.75f, 6.6f, 6.95f, 7.8f, 8.15f, 9.0f, 9.35f, 11.85f };
        public static readonly int[] FlipStations =
            { 1, 3, 1, 4, 1, 5, 1, 6, 1, 0, 1, 2, 1 };

        /// <summary>
        /// The tunnel's rush (owner playtest 2026-11-27: "some kind of sound for the light tunnel"): from the pinpoint
        /// (<see cref="PinpointStart"/>) through the tunnel and its loop until the flash. True for the times it plays.
        /// </summary>
        public static bool RushOn(float t) => t >= PinpointStart && t < FlashStart;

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
            int station = 0;
            for (int i = 0; i < Flips.Length && t >= Flips[i]; i++) station = FlipStations[i];
            return station;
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
