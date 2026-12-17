#nullable enable
using System.Collections.Generic;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.WebMessages;
using ElympicsPlayPad.Replay;
using NSubstitute;
using NUnit.Framework;

namespace ElympicsPlayPad.Tests.Replay
{
    public class ReplayProtocolServiceTests
    {
        private IPlayPadMessagingSystem _messaging = null!;
        private ReplayProtocolService _sut = null!;
        private readonly List<string> _reports = new();

        [SetUp]
        public void SetUp()
        {
            ReplayController.ResetStatics();
            _reports.Clear();
            _messaging = Substitute.For<IPlayPadMessagingSystem>();
            _messaging.When(messaging => messaging.SendVoidMessageStringified(VoidMessageTypes.ReplayReport, Arg.Any<string>()))
                .Do(call => _reports.Add(call.ArgAt<string>(1)));
            _sut = new ReplayProtocolService(_messaging, Substitute.For<IReplayFileFetcher>(), Substitute.For<IReplayLauncher>(), () => 0);
        }

        [TearDown]
        public void TearDown()
        {
            _sut.Dispose();
            ReplayController.ResetStatics();
        }

        [Test]
        public void Constructor_ListensForReplayCommands() =>
            _messaging.Received(1).RegisterIWebEventReceiver(_sut, WebMessageTypes.ReplayCommand);

        [Test]
        public void FailedToStart_FromTheSdk_ReportsGaveUpOnTheReplayReportChannel()
        {
            ReplayController.RaiseFailedToStart("the replay file is empty");

            Assert.AreEqual(new[] { "{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":null,\"reason\":\"the replay file is empty\"}" }, _reports);
        }

        [Test]
        public void Dispose_StopsListeningToTheSdk()
        {
            _sut.Dispose();

            ReplayController.RaiseFailedToStart("late");

            Assert.IsEmpty(_reports);
        }

        [Test]
        public void Dispose_UnregistersTheReplayCommandReceiver()
        {
            _sut.Dispose();

            _messaging.Received(1).UnregisterIWebEventReceiver(_sut, WebMessageTypes.ReplayCommand);
        }

        [Test]
        public void OnWebMessage_ReplayCommand_ReachesTheAttachedHost()
        {
            var fake = new FakeReplayControl();
            _sut.Host.Attach(fake);

            _sut.OnWebMessage(new WebMessage { type = WebMessageTypes.ReplayCommand, message = "{\"n\":1,\"kind\":\"play\"}" });

            CollectionAssert.AreEqual(new[] { "play" }, fake.Calls);
        }
    }
}
