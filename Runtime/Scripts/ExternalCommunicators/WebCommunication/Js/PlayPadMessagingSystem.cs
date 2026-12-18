#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using Elympics.Core.Logger;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.VoidMessages;
using ElympicsPlayPad.Protocol.WebMessages;
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js
{
    internal class PlayPadMessagingSystem : MonoBehaviour, IPlayPadMessagingSystem
    {
        public event Action<WebMessage>? WebObjectReceived;
        internal const string ProtocolVersion = "0.3.0";
        private IPlayPadCommunicator playpadCommunicator = null!;
        private PlayPadMessageFactory _messageFactory = null!;
        private RequestMessageDispatcher _dispatcher = null!;
        private int _requestCounter;
        private readonly Dictionary<string, List<IWebMessageReceiver>> _webMessageReceivers = new();

        public void Init(PlayPadCommunicatorFactory factory) => Init(factory.GetPlayPadCommunicator());

        internal void Init(IPlayPadCommunicator communicator)
        {
            _messageFactory = new PlayPadMessageFactory();
            _dispatcher = new RequestMessageDispatcher();
            playpadCommunicator = communicator;
            playpadCommunicator.WebMessageReceived += OnWebMessageReceived;
            // Web requests have no handler of their own yet, so they are dispatched like web messages.
            playpadCommunicator.WebRequestMessageReceived += OnWebMessageReceived;
            playpadCommunicator.ResponseMessageReceived += OnResponseMessageReceived;
        }

        public async UniTask<TReturn> SendRequestMessage<TInput, TReturn>(string messageType, TInput? payload, CancellationToken ct, TimeSpan? timeout = null)
            where TInput : struct
            where TReturn : struct
        {
            var ticket = _requestCounter;
            ++_requestCounter;
            var message = _messageFactory.GenerateRequestMessageJson(ticket, messageType, payload);
            ElympicsLogger.LogInfo($"Send Request {messageType} message: {HostMessageLogRedaction.Redact(message)}");
            _dispatcher.RegisterTicket(ticket, messageType, timeout);
            playpadCommunicator.SendRequestMessage(PlayPadHandlers.HandleMessage, message);
            return await _dispatcher.RequestUniTaskOrThrow<TReturn>(ticket, ct);
        }

        public void SendVoidMessage<TInput>(string messageType, TInput? payload = null)
            where TInput : struct
        {
            var message = _messageFactory.GetVoidMessageJson(messageType, payload);
            if (!BlockEventLog(messageType))
                ElympicsLogger.LogInfo($"Send Void {messageType} message: {HostMessageLogRedaction.Redact(message)}");

            playpadCommunicator.SendRequestMessage(PlayPadHandlers.VoidMessage, message);
        }

        public void SendVoidMessageStringified(string messageType, string payload)
        {
            var message = $"{{\"{nameof(VoidMessage<string>.type)}\":\"{messageType}\", \"{nameof(VoidMessage<string>.payload)}\":{payload}}}";
            if (!BlockEventLog(messageType))
                ElympicsLogger.LogInfo($"Send Void {messageType} message: {HostMessageLogRedaction.Redact(message)}");

            playpadCommunicator.SendRequestMessage(PlayPadHandlers.VoidMessage, message);
        }

        private static bool BlockEventLog(string type) =>
            type.Equals(VoidMessageTypes.BreadcrumbMessage) || type.Equals(VoidMessageTypes.NetworkStatusMessage) || type.Equals(VoidMessageTypes.HeartbeatMessage) || type.Equals(VoidMessageTypes.ReplayReport);

        private static bool BlockIncomingEventLog(string? type) => type == WebMessageTypes.ReplayCommand;

        public void RegisterIWebEventReceiver(IWebMessageReceiver receiver, string messageType) => RegisterHandler(receiver, messageType);

        public void RegisterIWebEventReceiver(IWebMessageReceiver receiver, params string[] messageTypes)
        {
            foreach (var messageType in messageTypes)
                RegisterHandler(receiver, messageType);
        }

        public void UnregisterIWebEventReceiver(IWebMessageReceiver receiver, string messageType)
        {
            if (_webMessageReceivers.TryGetValue(messageType, out var list))
                _ = list.Remove(receiver);
        }
        public UniTask Connect() => playpadCommunicator.Connect();
        public void Deinit()
        {
            playpadCommunicator.Dispose();
            playpadCommunicator.WebMessageReceived -= OnWebMessageReceived;
            playpadCommunicator.WebRequestMessageReceived -= OnWebMessageReceived;
            playpadCommunicator.ResponseMessageReceived -= OnResponseMessageReceived;

        }

        private void OnResponseMessageReceived(string messageJson)
        {
            try
            {
                _dispatcher.OnResponseObjectReceived(messageJson);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
        private void OnWebMessageReceived(string jsonMessage)
        {
            WebMessage? message = null;
            try
            {
                message = JsonUtility.FromJson<WebMessage>(jsonMessage);
                if (!BlockIncomingEventLog(message.type))
                    ElympicsLogger.LogInfo($"Received WebMessage message: {HostMessageLogRedaction.Redact(jsonMessage)}");
                WebObjectReceived?.Invoke(message);
                if (_webMessageReceivers.TryGetValue(message.type, out var listeners))
                    listeners?.ForEach(x => x?.OnWebMessage(message));
            }
            catch (Exception e)
            {
                if (message == null)
                    ElympicsLogger.LogInfo($"Received WebMessage message: {HostMessageLogRedaction.Redact(jsonMessage)}");
                Debug.LogException(e);
            }
        }

        private void RegisterHandler(IWebMessageReceiver receiver, string messageType)
        {
            if (_webMessageReceivers.TryGetValue(messageType, out var list))
                list.Add(receiver);
            else
                _webMessageReceivers.Add(messageType,
                    new List<IWebMessageReceiver>()
                    {
                        receiver
                    });
        }
    }
}
