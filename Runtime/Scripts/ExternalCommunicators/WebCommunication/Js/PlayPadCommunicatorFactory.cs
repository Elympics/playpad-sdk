using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js
{
    internal class PlayPadCommunicatorFactory : MonoBehaviour
    {
        public IPlayPadCommunicator GetPlayPadCommunicator()
        {
#if UNITY_EDITOR
            return new NoOpPlayPadCommunicator();
#else
            var jsCommunicator = GetComponent<JsCommunicator>();
            if (!jsCommunicator)
                throw new System.NullReferenceException($"Cannot find component of type {nameof(JsCommunicator)} on GameObject {gameObject.name}");
            return jsCommunicator;
#endif
        }
    }
}
