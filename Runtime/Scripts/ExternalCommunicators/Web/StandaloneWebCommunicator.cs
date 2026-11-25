using System;
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.Web
{
    internal class StandaloneWebCommunicator : IExternalWebCommunicator
    {
        public void OpenUrl(Uri uri)
        {
            if (uri is null)
                throw new ArgumentNullException(nameof(uri));
            if (!uri.IsAbsoluteUri)
                throw new ArgumentException("The provided url must be absolute.", nameof(uri));

            Application.OpenURL(uri.AbsoluteUri);
        }
    }
}
