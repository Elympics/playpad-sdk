using System;

namespace ElympicsPlayPad.Protocol.Responses
{
    /// <summary>What the host answers to <see cref="RequestResponseMessageTypes.GetReplayFiles"/>.</summary>
    [Serializable]
    internal struct GetReplayFilesResponse
    {
        /// <summary>An http(s) or blob: URL of the frames file, possibly gzipped.</summary>
        public string framesFile;

        /// <summary>The user ID of the player the replay is watched as.</summary>
        public string shownUserId;

        /// <summary>The replay control protocol versions the host speaks.</summary>
        public int[] protocolVersions;
    }
}
