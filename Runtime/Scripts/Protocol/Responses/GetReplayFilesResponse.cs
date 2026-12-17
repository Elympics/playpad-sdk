using System;

namespace ElympicsPlayPad.Protocol.Responses
{
    /// <summary>A response whose fields default to something other than 0, which JsonUtility can't do for a struct.</summary>
    internal interface IResponseWithDefaults
    {
        /// <returns>A boxed copy of this response with its defaults set.</returns>
        object CreateWithDefaults();
    }

    /// <summary>What the host answers to <see cref="RequestResponseMessageTypes.GetReplayFiles"/>.</summary>
    [Serializable]
    internal struct GetReplayFilesResponse : IResponseWithDefaults
    {
        /// <summary>The value of <see cref="shownPlayerIndex"/> that means "not set".</summary>
        internal const int NoPlayerIndex = -1;

        /// <summary>An http(s) or blob: URL of the frames file, possibly gzipped.</summary>
        public string framesFile;

        /// <summary>Optional. The user ID of the player the replay is watched as. Anything but a GUID counts as unset.</summary>
        public string shownUserId;

        /// <summary>Optional. The index of the player the replay is watched as when <see cref="shownUserId"/> doesn't pick one. Missing or negative means not set.</summary>
        public int shownPlayerIndex;

        /// <summary>The replay control protocol versions the host speaks.</summary>
        public int[] protocolVersions;

        public object CreateWithDefaults() => new GetReplayFilesResponse { shownPlayerIndex = NoPlayerIndex };
    }
}
