namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// One tool stroke at a time (owner, 2026-11-18: "the shovel goes up slightly then thunks into the dirt removing a
    /// chunk"): a wind-up, the blow, and the recovery. Holding the button keeps the strokes coming; letting go before
    /// the blow cancels the stroke, after it lets the stroke finish. Plain C#, tested.
    /// Phase runs 0..1 through a stroke (-1 = idle); the blow lands at <see cref="Impact"/>.
    /// </summary>
    public sealed class StrokeTimer
    {
        /// <summary>End of the wind-up (the tool is up).</summary>
        public const float WindupEnd = 0.45f;
        /// <summary>The blow lands here.</summary>
        public const float Impact = 0.6f;

        public float Phase { get; private set; } = -1f;
        public bool Active => Phase >= 0f;

        /// <summary>
        /// Advances the stroke. <paramref name="holding"/>: the button is down and there is something to work.
        /// <paramref name="strokesPerSecond"/>: how fast the strokes come. Returns true on the frame the blow lands.
        /// </summary>
        public bool Tick(float dt, bool holding, float strokesPerSecond)
        {
            if (Phase < 0f)
            {
                if (!holding) return false;
                Phase = 0f;
            }
            if (!holding && Phase < Impact)
            {
                Phase = -1f; // let go during the wind-up: no blow
                return false;
            }
            float before = Phase;
            Phase += dt * (strokesPerSecond > 0f ? strokesPerSecond : 1f);
            bool impact = before < Impact && Phase >= Impact;
            if (Phase >= 1f) Phase = holding ? 0f : -1f;
            return impact;
        }

        public void Cancel() => Phase = -1f;
    }
}
