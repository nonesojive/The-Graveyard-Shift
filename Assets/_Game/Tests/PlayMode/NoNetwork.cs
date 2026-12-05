using GraveyardShift.Gameplay.Feedback;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// No PlayMode test may reach the network. The shipped <c>FeedbackConfig</c> holds the owner's real sheet address, so
    /// the feedback endpoint is set to "no address" for the whole assembly: <see cref="FeedbackService.Submit"/> then keeps
    /// the entry locally and posts nothing, and the retry at launch has nothing to send to. A test that wants a "sent"
    /// answer installs its own <see cref="FeedbackService.FakeSend"/> (which takes precedence over any address) and
    /// never touches the endpoint. Chosen over a global failing <c>FakeSend</c> because a fake that fails would turn every
    /// form that is submitted on purpose (the Send button in a UI test) into a failure; no address makes a real post
    /// impossible and leaves those tests as they are. Entering Play mode resets it to the config's, so the editor
    /// never keeps this.
    /// </summary>
    [SetUpFixture]
    public class NoNetwork
    {
        [OneTimeSetUp]
        public void NoAddress() => FeedbackService.OverrideEndpoint = "";

        [OneTimeTearDown]
        public void Back() => FeedbackService.OverrideEndpoint = null;
    }
}
