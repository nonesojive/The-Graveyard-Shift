using System;

namespace GraveyardShift.Gameplay.Feedback
{
    /// <summary>
    /// One piece of player feedback (owner, 2026-11-25: a feedback button for the public itch.io build, later Steam):
    /// what the player wrote, and the context the game adds by itself so nobody has to ask "where were you?". Plain
    /// fields, so <c>JsonUtility</c> writes it as is; the Google Sheet's script turns each field into a column.
    /// Nothing personal is collected: contact is whatever the player chooses to type, and may be empty.
    /// </summary>
    [Serializable]
    public sealed class FeedbackEntry
    {
        /// <summary>Bumped when the fields change, so the sheet's script can tell old rows from new.</summary>
        public const int CurrentFormat = 1;

        public int format = CurrentFormat;
        public string id;          // a GUID: the sheet ignores a second copy of the same one (a retry after a lost reply)
        public string createdUtc;  // ISO 8601
        // What the player wrote.
        public int rating;         // 1-5, 0 = not given
        public string category;    // Bug, Balance, Confusing, Idea, Other
        public string text;
        public string contact;
        // The game's context.
        public string version;
        public string edition;     // Demo or Full
        public string platform;    // WindowsPlayer, WebGLPlayer, ...
        public string os;
        public string gpu;
        public string screen;
        public string quality;
        public float fps;          // the last second's average
        public string scene;
        public int night;
        public string phase;
        public float playMinutes;
        public int owned;          // upgrade nodes owned
        public double power, metal, wood, lifetimePower;
        public string position;    // "x,y,z"
        public string where;       // yard, district, workshop, title
        public bool hasScreenshot;
        // Only in what is sent (never in the local copy, which keeps the picture as its own .jpg).
        public string screenshotJpgBase64;
    }
}
