using System;

namespace ElympicsPlayPad.Protocol.Responses
{
    /// <summary>What the host answers to <see cref="RequestResponseMessageTypes.GetReplayFiles"/>.</summary>
    [Serializable]
    internal struct GetReplayFilesResponse
    {
        /// <summary>An http(s) or blob: URL of the frames file, possibly gzipped.</summary>
        public string framesFile;

        /// <summary>Optional. The user ID of the player the replay is watched as. Anything but a GUID counts as unset.</summary>
        public string shownUserId;

        /// <summary>
        /// Optional. The index of the player the replay is watched as when <see cref="shownUserId"/> doesn't pick one.
        /// A string, because JsonUtility reads null, booleans and garbage into an int as 0, which would pick player 0.
        /// A JSON number arrives as its digits. Missing, null, blank or negative means not set; anything but an integer is ignored with a warning.
        /// </summary>
        public string shownPlayerIndex;

        /// <summary>The replay control protocol versions the host speaks.</summary>
        public int[] protocolVersions;
    }
}
