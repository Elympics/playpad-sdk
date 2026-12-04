#if UNITY_EDITOR
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js
{
    /// <summary>PlayerPrefs keys of the authorization saved by the removed browser extension transport; nothing reads them.</summary>
    internal static class LegacyExtensionAuthentication
    {
        internal static readonly string[] Keys =
        {
            "PlayPadAuthorizationGameId",
            "PlayPadAuthorizationGameVersionId",
            "PlayPadAuthorizationDeveloperToken",
            "PlayPadAuthorizationExpiration",
        };

        internal static void DeleteSavedKeys()
        {
            var hasDeletedKey = false;
            foreach (var key in Keys)
            {
                if (!PlayerPrefs.HasKey(key))
                    continue;
                PlayerPrefs.DeleteKey(key);
                hasDeletedKey = true;
            }
            if (hasDeletedKey)
                PlayerPrefs.Save();
        }
    }
}
#endif
