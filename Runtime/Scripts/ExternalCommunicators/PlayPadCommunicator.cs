#nullable enable
using System;
using Elympics;
using Elympics.Core.Logger;
using ElympicsPlayPad.ExternalCommunicators.Authentication;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Models;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.Internal;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.Sentry;
using ElympicsPlayPad.ExternalCommunicators.Ui;
using ElympicsPlayPad.ExternalCommunicators.Utility;
using ElympicsPlayPad.ExternalCommunicators.Web;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Replay;
using ElympicsPlayPad.Session;
using ElympicsPlayPad.Utility;
using ElympicsPlayPad.Wrappers;
using JetBrains.Annotations;
using UnityEngine;

namespace ElympicsPlayPad.ExternalCommunicators
{
    [RequireComponent(typeof(JsCommunicator))]
    [RequireComponent(typeof(SessionManager))]
    [DefaultExecutionOrder(ElympicsLobbyExecutionOrders.ExternalCommunicator)]
    public class PlayPadCommunicator : MonoBehaviour
    {
        /// <summary>Singleton instance of this component.</summary>
        /// <remarks>This field is set in the <see cref="Awake"/> method, so before that method executes value of this field is null.</remarks>
        [PublicAPI] public static PlayPadCommunicator? Instance;

        /// <summary>Gives direct access to methods and events related to authentication and regions.</summary>
        /// <remarks>Most of the time it's better to use <see cref="SessionManager"/> instead of directly accessing this field.</remarks>
        [PublicAPI] public IExternalAuthenticator? ExternalAuthenticator;

        /// <summary>Allows for easy fetching of playability status and starting matches in tournaments.</summary>
        [PublicAPI] public IExternalGameStatusCommunicator? GameStatusCommunicator;

        /// <summary>Contains methods for opening PlayPad modal windows over the game.</summary>
        [PublicAPI] public IExternalUiCommunicator? ExternalUiCommunicator;

        [PublicAPI]
        public IExternalWebCommunicator? ExternalWebCommunicator;

        [PublicAPI]
        public IExternalLobbyCommunicator? LobbyCommunicator;

        [NonSerialized]
        [PublicAPI]
        public ISessionManager SessionManager = null!;

#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
        /// <summary>Elympics lobby: authentication, the lobby connection and Rooms. WebGL builds have it only with ELYMPICS_PLAYPAD_KEEP_LOBBY.</summary>
        [PublicAPI]
        public IElympicsLobbyWrapper Lobby { get; private set; } = null!;
#endif

        private PlayPadCommunicatorInternal _communicatorInternal = null!;
        private PlayPadMessagingSystem _playPadMessagingSystem = null!;
        private ReplayProtocolService? _replayService;
        private WebGLFunctionalities? _webGLFunctionalities;
        private WebGLExternalSentryCommunicator? _sentry;
        private IHeartbeatCommunicator? _heartbeat;

        /// <summary>True in the Editor and in players built with ELYMPICS_DISABLE_PLAYPAD, which have no PlayPad host page.</summary>
        private static bool CanMockPlayPad =>
#if UNITY_EDITOR || ELYMPICS_DISABLE_PLAYPAD
            true;
#else
            false;
#endif

        private void Awake()
        {
            if (!Instance)
            {
                if (transform.parent != null)
                    transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
                ElympicsLogger.State.SetPlayPadVersion(PlayPadMessagingSystem.ProtocolVersion);
#if UNITY_EDITOR
                LegacyExtensionAuthentication.DeleteSavedKeys();
#endif
                _playPadMessagingSystem = GetComponent<PlayPadMessagingSystem>();
                if (!_playPadMessagingSystem)
                    throw new ArgumentNullException(nameof(_playPadMessagingSystem), $"Couldn't find {nameof(PlayPadMessagingSystem)} component on gameObject {gameObject.name}");
                var playpadCommunicationFactory = GetComponent<PlayPadCommunicatorFactory>();
                if (!playpadCommunicationFactory)
                    throw new ArgumentNullException($"Couldn't find {nameof(PlayPadCommunicatorFactory)} component on gameObject {gameObject.name}");
                _playPadMessagingSystem.Init(playpadCommunicationFactory);

#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
                Lobby = GetComponent<IElympicsLobbyWrapper>() ?? throw new ArgumentNullException(nameof(_playPadMessagingSystem), $"Couldn't find {nameof(IElympicsLobbyWrapper)} component on gameObject {gameObject.name}");
#endif

                var gameConfig = ElympicsConfig.LoadCurrentElympicsGameConfig();
                if (!gameConfig)
                    throw new ArgumentNullException(nameof(gameConfig),
                        "Elympics Game Config is missing. Please make sure you have an ElympicsGameConfig asset in your project and it is properly configured.");

                var sessionManager = GetComponent<SessionManager>();
                if (sessionManager == null)
                    throw new ArgumentNullException(nameof(sessionManager), $"Couldn't find {nameof(sessionManager)} component on gameObject {gameObject.name}");

                var launcher = ElympicsMatchLauncher.Instance;
                _communicatorInternal = new PlayPadCommunicatorInternal(gameConfig!.GameId, launcher);

                var authFactory = new AuthFactory();
#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
                authFactory.RegisterAuthProvider(Lobby, LaunchMode.Lobby | LaunchMode.Gameplay);
#endif
                authFactory.RegisterAuthProvider(_communicatorInternal, LaunchMode.Gameplay);
                _replayService = new ReplayProtocolService(_playPadMessagingSystem, ReplayFileFetchers.CreateDefault(), new ReplayLauncher(launcher, gameConfig!.GameId), () => Time.realtimeSinceStartupAsDouble);
                gameObject.AddComponent<ReplayProtocolRunner>().Init(_replayService);
                sessionManager.Init(authFactory, _playPadMessagingSystem, _replayService.Starter);
                SessionManager = sessionManager;

                _webGLFunctionalities = new WebGLFunctionalities(_playPadMessagingSystem);
                if (CanMockPlayPad)
                    CreateStandaloneCommunicators();
                else
                    CreateWebGLCommunicators(sessionManager, launcher);
                Instance = this;
            }
            else
            {
                ElympicsLogger.LogInfo($"Destroying a second {nameof(PlayPadCommunicator)} in scene {gameObject.scene.name} (for example the lobby scene reloaded after a match): the first one stays for the whole session. "
                    + $"References to this copy, its {nameof(SessionManager)} included, stop working. "
                    + $"Use {nameof(PlayPadCommunicator)}.{nameof(Instance)} and {nameof(PlayPadCommunicator)}.{nameof(Instance)}.{nameof(SessionManager)} instead.");
                Destroy(gameObject);
            }
        }

        private void CreateWebGLCommunicators(SessionManager sessionManager, ElympicsMatchLauncher launcher)
        {
            _heartbeat = new WebGLHeartbeatCommunicator(_playPadMessagingSystem);
            ExternalAuthenticator = new WebGLExternalAuthenticator(_playPadMessagingSystem, sessionManager, _heartbeat);
            GameStatusCommunicator = new WebGLGameStatusCommunicator(_playPadMessagingSystem, launcher);
            ExternalUiCommunicator = new WebGLExternalUiCommunicator(_playPadMessagingSystem);
            LobbyCommunicator = new WebGLExternalLobby(_playPadMessagingSystem, _communicatorInternal);
            ExternalWebCommunicator = new WebGLWebCommunicator(_playPadMessagingSystem);
            _sentry = new WebGLExternalSentryCommunicator(_playPadMessagingSystem, launcher);
        }

        /// <summary>No PlayPad host page exists here: use the mock configuration's communicators and built-in standalone ones for the rest.</summary>
        private void CreateStandaloneCommunicators()
        {
            ExternalAuthenticator = UseMockAuth
                ? mockConfiguration!.customAuthenticatorCommunicator
                : gameObject.AddComponent<StandaloneAuthenticationCommunicator>();
            GameStatusCommunicator = UseMockGameStatus
                ? mockConfiguration!.customGameStatusCommunicator
                : gameObject.AddComponent<StandaloneGameStatusCommunicator>();
            ExternalUiCommunicator = UseMockExternalUi
                ? mockConfiguration!.customExternalUiCommunicator
                : gameObject.AddComponent<StandaloneExternalUiCommunicator>();
            LobbyCommunicator = UseMockLobby
                ? mockConfiguration!.customLobbyExternalCommunicator
                : gameObject.AddComponent<StandaloneLobbyCommunicator>();
            ExternalWebCommunicator = new StandaloneWebCommunicator();
        }

        [Header("Custom implementations of communicators (works only in Editor and with ELYMPICS_DISABLE_PLAYPAD)")]
        [SerializeField] private bool useMockConfiguration;

        [SerializeField] private PlayPadMockConfiguration? mockConfiguration;


        private void OnDestroy()
        {
            if (_playPadMessagingSystem)
                _playPadMessagingSystem.Deinit();
            _replayService?.Dispose();
            _webGLFunctionalities?.Dispose();
            GameStatusCommunicator?.Dispose();
            _heartbeat?.Dispose();
            _sentry?.Dispose();
            (LobbyCommunicator as IDisposable)?.Dispose();
        }

        private bool UseMockAuth => useMockConfiguration
            && mockConfiguration
            && mockConfiguration!.useStandaloneAuthenticationCommunicator
            && mockConfiguration!.customAuthenticatorCommunicator
            && CanMockPlayPad;

        private bool UseMockGameStatus => useMockConfiguration
            && mockConfiguration
            && mockConfiguration!.useCustomStandaloneGameStatusCommunicator
            && mockConfiguration!.customGameStatusCommunicator
            && CanMockPlayPad;

        private bool UseMockExternalUi => useMockConfiguration
            && mockConfiguration
            && mockConfiguration!.useCustomStandaloneExternalUiCommunicator
            && mockConfiguration!.customExternalUiCommunicator
            && CanMockPlayPad;

        private bool UseMockLobby => useMockConfiguration
            && mockConfiguration
            && mockConfiguration!.useCustomLobbyCommunicator
            && mockConfiguration!.customLobbyExternalCommunicator
            && CanMockPlayPad;

        #region internal

        internal const string ExternalAuthenticatorFieldName = nameof(ExternalAuthenticator);
        internal const string GameStatusCommunicatorFieldName = nameof(GameStatusCommunicator);

        #endregion
    }
}
