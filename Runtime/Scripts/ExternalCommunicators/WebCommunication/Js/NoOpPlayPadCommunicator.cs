#nullable enable
#pragma warning disable 67 // The Editor has no PlayPad host, so nothing is ever received.
using System;
using Elympics.Cysharp.Threading.Tasks;

namespace ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js
{
#if UNITY_EDITOR
    /// <summary>The Editor has no PlayPad host page: messages go nowhere and the built-in standalone communicators answer instead.</summary>
    internal class NoOpPlayPadCommunicator : IPlayPadCommunicator
    {
        public event Action<string>? ResponseMessageReceived;
        public event Action<string>? WebMessageReceived;
        public event Action<string>? WebRequestMessageReceived;

        public void SendRequestMessage(string messageType, string jsonMessage)
        { }

        public UniTask Connect() => UniTask.CompletedTask;

        public void Dispose()
        { }
    }
#endif
}
