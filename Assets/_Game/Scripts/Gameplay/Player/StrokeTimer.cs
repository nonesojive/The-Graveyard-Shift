namespace GraveyardShift.Gameplay.Player
{
    /// <summary>
    /// One tool stroke at a time (owner, 2026-11-18: "the shovel goes up slightly then thunks into the dirt removing a
    /// chunk"): a wind-up, the blow, and the recovery. Holding the button keeps the strokes coming; letting go before
    /// the blow cancels the stroke, after it lets the stroke finish. Plain C#, tested.
    /// Phase runs 0..1 through a stroke (-1 = idle); the blow lands at <see cref="Impact"/>.
    /// <para>
    /// Frame-rate independent (post-playtest fix, 2026-11-21): when a held stroke finishes, the overshoot carries into
    /// the next one (<c>Phase -= 1</c>), so strokes take exactly 1 / rate at any frame rate. One tick advances at
    /// most one whole stroke (so at most one blow lands per frame: <see cref="Tick"/> returns a bool, and a blow is
    /// a hit with its own raycast and effects); any time past that is owed and paid on the following frames while
    /// the button stays held (capped at <see cref="MaxOwedStrokes"/>, dropped on let-go or cancel). Over a hold the
    /// blow count is the same at 15 or 144 fps, even when a frame is longer than a stroke.
    /// </para>
    /// </summary>
    public sealed class StrokeTimer
    {
        /// <summary>End of the wind-up (the tool is up).</summary>
        public const float WindupEnd = 0.45f;
        /// <summary>The blow lands here.</summary>
        public const float Impact = 0.6f;
        /// <summary>The most stroke time carried past a capped frame (a long hitch never turns into a burst of blows).</summary>
        public const float MaxOwedStrokes = 2f;

        public float Phase { get; private set; } = -1f;
        public bool Active => Phase >= 0f;

        // Stroke progress past the one-stroke-per-tick cap, paid on later ticks while holding.
        float _owed;

        /// <summary>
        /// Advances the stroke. <paramref name="holding"/>: the button is down and there is something to work.
        /// <paramref name="strokesPerSecond"/>: how fast the strokes come. Returns true on the frame the blow lands.
        /// </summary>
        public bool Tick(float dt, bool holding, float strokesPerSecond)
        {
            if (Phase < 0f)
            {
                _owed = 0f;
                if (!holding) return false;
                Phase = 0f;
            }
            if (!holding)
            {
                _owed = 0f;
                if (Phase < Impact)
                {
                    Phase = -1f; // let go during the wind-up: no blow
                    return false;
                }
            }
            float advance = dt * (strokesPerSecond > 0f ? strokesPerSecond : 1f) + _owed;
            _owed = 0f;
            if (advance > 1f)
            {
                // At most one stroke a tick, so at most one blow (impacts are a whole stroke apart).
                _owed = System.Math.Min(advance - 1f, MaxOwedStrokes);
                advance = 1f;
            }
            if (advance < 0f) advance = 0f;
            float before = Phase;
            float after = before + advance;
            // This stroke's blow, or (holding, carried into the next stroke) the next stroke's blow.
            bool impact = (before < Impact && after >= Impact) || (holding && after >= 1f + Impact);
            if (after >= 1f)
            {
                if (holding) Phase = after - 1f; // carry the overshoot
                else { Phase = -1f; _owed = 0f; }
            }
            else Phase = after;
            return impact;
        }

        public void Cancel()
        {
            Phase = -1f;
            _owed = 0f;
        }
    }
}
