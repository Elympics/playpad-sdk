using System;

namespace ElympicsPlayPad.Editor.Build
{
    [Serializable]
    public struct PlayPadMeta
    {
        public string sdkVersion;
        public string protocolVersion;
        public string gameVersion;
        public int[] replayControlProtocols;
    }
}
