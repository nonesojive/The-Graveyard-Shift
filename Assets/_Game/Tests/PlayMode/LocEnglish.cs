using GraveyardShift.Core.Localization;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The PlayMode tests run in English whatever language this PC is set to (the game boots in the system's language
    /// when it ships a table for it), so their text checks do not depend on the machine. A test that switches language
    /// puts English back in its own TearDown.
    /// </summary>
    [SetUpFixture]
    public class LocEnglish
    {
        [OneTimeSetUp]
        public void English() => Loc.SetLanguage(Languages.English);
    }
}
