#nullable enable
using System;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.WebMessages;

namespace ElympicsPlayPad.Replay
{
    /// <summary>
    /// Connects <see cref="ReplayProtocolHost"/> to the page and to the SDK: commands come in as <c>ReplayCommand</c> web events,
    /// reports go out as <c>ReplayReport</c> void messages, and a replay run is picked up from <see cref="ReplayController"/>,
    /// whichever way it was launched (URL parameter or the handshake).
    /// </summary>
    internal sealed class ReplayProtocolService : IWebMessageReceiver, IDisposable
    {
        private readonly IPlayPadMessagingSystem _messaging;

        public ReplayProtocolHost Host { get; }
        public ReplayHandshakeStarter Starter { get; }

        public ReplayProtocolService(IPlayPadMessagingSystem messaging, IReplayFileFetcher fetcher, IReplayLauncher launcher, Func<double> getSeconds)
        {
            _messaging = messaging;
            Host = new ReplayProtocolHost(json => messaging.SendVoidMessageStringified(VoidMessageTypes.ReplayReport, json), getSeconds);
            Starter = new ReplayHandshakeStarter(messaging, fetcher, launcher, Host);
            messaging.RegisterIWebEventReceiver(this, WebMessageTypes.ReplayCommand);
            ReplayController.Started += OnStarted;
            ReplayController.FailedToStart += Host.GiveUp;
            if (ReplayController.Current is { } running)
                OnStarted(running);
        }

        public void OnWebMessage(WebMessage message) => Host.HandleCommand(message.message);

        public void Update() => Host.Update();

        public void Dispose()
        {
            ReplayController.Started -= OnStarted;
            ReplayController.FailedToStart -= Host.GiveUp;
            _messaging.UnregisterIWebEventReceiver(this, WebMessageTypes.ReplayCommand);
            Host.Dispose();
        }

        private void OnStarted(ReplayController controller) => Host.Attach(new ReplayControlAdapter(controller));
    }
}
