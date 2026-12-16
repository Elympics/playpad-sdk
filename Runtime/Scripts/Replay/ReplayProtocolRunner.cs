#nullable enable
using UnityEngine;

namespace ElympicsPlayPad.Replay
{
    /// <summary>Gives <see cref="ReplayProtocolService"/> a tick every frame, for the position stream.</summary>
    internal sealed class ReplayProtocolRunner : MonoBehaviour
    {
        private ReplayProtocolService? _service;

        public void Init(ReplayProtocolService service) => _service = service;

        private void Update() => _service?.Update();
    }
}
