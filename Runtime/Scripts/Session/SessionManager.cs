#nullable enable
using System;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using Elympics;
using Elympics.Core.Logger;
using Elympics.Models.Authentication;
using ElympicsPlayPad.ExternalCommunicators;
using ElympicsPlayPad.ExternalCommunicators.Authentication;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Extensions;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Models;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Replay;
using ElympicsPlayPad.Session.Exceptions;
using ElympicsPlayPad.Session.Strategies;
using ElympicsPlayPad.Utility;
using ElympicsPlayPad.Utils;
using JetBrains.Annotations;
using UnityEngine;
#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
using ElympicsPlayPad.Wrappers;
#endif

namespace ElympicsPlayPad.Session
{
    [DefaultExecutionOrder(ElympicsLobbyExecutionOrders.SessionManager)]
    public class SessionManager : MonoBehaviour, ISessionManager
    {
        [PublicAPI]
        public event Action? StartSessionInfoUpdate;

        [PublicAPI]
        public event Action? FinishSessionInfoUpdate;

        [PublicAPI]
        public SessionInfo? CurrentSession { get; private set; }

        [PublicAPI]
        public bool ConnectedWithPlayPad => instance != null;

        /// <inheritdoc/>
        [PublicAPI]
        public bool IsOffline { get; private set; }

        /// <inheritdoc/>
        [PublicAPI]
        public string? GameMode { get; private set; }

        private static readonly AuthData OfflineAuthData = new(Guid.Empty, string.Empty, AuthType.None);

        [SerializeField] private string fallbackRegion = ElympicsRegions.Warsaw;

        private static SessionManager? instance;
        private string? _region;
        private ISessionManagerAuthProvider? _authProvider;
        private AuthFactory? _authFactory;
        private SessionManagerInitializationStrategy? _initializationStrategy;
        private static IExternalAuthenticator ExternalAuthenticator => PlayPadCommunicator.Instance!.ExternalAuthenticator!;
        private static IExternalGameStatusCommunicator GameStatusCommunicator => PlayPadCommunicator.Instance!.GameStatusCommunicator!;
        private static IExternalLobbyCommunicator LobbyCommunicator => PlayPadCommunicator.Instance!.LobbyCommunicator!;

        private readonly LoggerConfig _logger = ElympicsLogger.WithPlayPadSdkService()
            .WithClass(typeof(SessionManager))
            .WithMonitoringEnabled();

        private AuthData? _newAuthDataRequest;
        private string? _newRegionChange;
        private IPlayPadMessagingSystem? _playpadMessagingSystem;
        private IReplayStarter? _replayStarter;

        private CancellationTokenSource _sessionManagerToken = new();

        internal void Init(AuthFactory authFactory, IPlayPadMessagingSystem playPadCommunicator, IReplayStarter? replayStarter = null)
        {
            _authFactory = authFactory;
            _playpadMessagingSystem = playPadCommunicator;
            _replayStarter = replayStarter;
        }

        private SessionManagerInitializationStrategy CreateInitializationStrategy(LaunchMode launchMode)
        {
            if (launchMode.HasOnlyGamePlay())
                return new SessionManagerPlatformInitializationStrategy(LobbyCommunicator, GameStatusCommunicator);
            if (launchMode.HasLobby())
                return new SessionManagerPlayPadInitializationStrategy(GameStatusCommunicator);

            throw new SessionmanagerException($"Unknown launchMode: {launchMode}");
        }

        /// <summary>
        /// Request PlayPad for authentication.
        /// Initialize Tournament if available.
        /// In an offline game mode it stops after the handshake, without authenticating (see <see cref="IsOffline"/>).
        /// </summary>
        [PublicAPI]
        public async UniTask AuthenticateFromExternalAndConnect()
        {
            var logger = _logger.WithMethodName();
            if (instance != null)
                throw new SessionmanagerException("Session Manager already initialized.");

            if (instance == null)
            {
                ExternalAuthenticator.AuthenticationUpdated += OnAuthDataChanged;
                ExternalAuthenticator.RegionUpdated += OnRegionUpdated;

                if (_playpadMessagingSystem is not null)
                    await _playpadMessagingSystem.Connect();
                StartSessionInfoUpdate?.Invoke();
                var handshake = await SetupHandshake();
                ElympicsLogger.State.SetRegion(handshake.ClosestRegion);
                ElympicsLogger.State.SetPlayPadVersion(ExternalCommunicators.WebCommunication.Js.PlayPadMessagingSystem.ProtocolVersion);
                ElympicsLogger.State.SetPlayPadCapabilities(handshake.Capabilities.ToString());
                ElympicsLogger.State.SetPlayPadFeatureAccess(handshake.FeatureAccess.ToString());
                var gameModeOverride = GameModeOverride.Read();
                var gameMode = GameModes.Normalize(string.IsNullOrWhiteSpace(gameModeOverride) ? handshake.GameMode : gameModeOverride);
                logger.LogInfo($"Handshake info received: IsMobile={handshake.IsMobile}, Environment={handshake.Environment}, LaunchMode={handshake.LaunchMode}, GameMode={gameMode ?? GameModes.Standard}");
                if (gameMode is not null)
                {
                    StartOfflineSession(handshake, gameMode, logger);
                    return;
                }
                _initializationStrategy = CreateInitializationStrategy(handshake.LaunchMode);
                _authProvider = _authFactory?.GetAuthProvider(handshake.LaunchMode);
                _region = await GetClosestRegion(handshake.ClosestRegion);
                var authData = await Authenticate();
#if UNITY_EDITOR || !UNITY_WEBGL || ELYMPICS_PLAYPAD_KEEP_LOBBY
                var nickname = (_authProvider as IElympicsLobbyWrapper)?.ElympicsUser?.Nickname;
#else
                string? nickname = null;
#endif
                ElympicsLogger.State.SetUserId(authData.UserId);
                ElympicsLogger.State.SetAuthType(authData.AuthType);
                ElympicsLogger.State.SetNickname(nickname);
                logger.LogInfo($"Authentication succeeded: AuthType={authData.AuthType}, UserId={authData.UserId}, Nickname={nickname}");
                await _initializationStrategy.InitializePostAuthenticationAsync(handshake, authData, _sessionManagerToken.Token);
                SetupSession(handshake, _region, authData);
                FinishSessionInfoUpdate?.Invoke();
                instance = this;
                AuthChangeRequestDispatcher(_sessionManagerToken.Token).Forget(e => logger.LogException(e));
            }
            else
                Destroy(gameObject);
        }

        private void StartOfflineSession(HandshakeInfo handshake, string gameMode, LoggerConfig logger)
        {
            GameMode = gameMode;
            IsOffline = true;
            // No network offline, so an empty host region falls back to the configured one instead of being pinged.
            // Not authenticated: AuthType.None makes IsAuthorized() false. No wallets, since there is no JWT to read them from.
            CurrentSession = new SessionInfo(OfflineAuthData,
                null,
                null,
                handshake.Capabilities,
                handshake.Environment,
                handshake.IsMobile,
                string.IsNullOrEmpty(handshake.ClosestRegion) ? fallbackRegion : handshake.ClosestRegion,
                handshake.FeatureAccess,
                null,
                handshake.UserPrefs,
                handshake.LaunchMode);
            logger.LogInfo($"Offline game mode {gameMode}: skipping authentication.");
            FinishSessionInfoUpdate?.Invoke();
            instance = this;
            if (gameMode == GameModes.Replay && _replayStarter != null)
                _replayStarter.StartReplayAsync(_sessionManagerToken.Token).Forget(e =>
                {
                    if (e is not OperationCanceledException)
                        logger.LogException(e);
                });
        }

        private async UniTask<HandshakeInfo> SetupHandshake()
        {
            var sdkVersion = ElympicsConfig.SdkVersion;
            var lobbyPackageVersion = PlayPadSdkVersionRetriever.GetVersionStringFromAssembly();
            var config = ElympicsConfig.LoadCurrentElympicsGameConfig()!;
            var gameName = config.GameName;
            var gameId = config.GameId;
            var versionName = config.GameVersion;
            return await ExternalAuthenticator.InitializationMessage(gameId, gameName, versionName, sdkVersion, lobbyPackageVersion);
        }

        private async UniTask<AuthData> Authenticate()
        {
            var logger = _logger.WithMethodName();
            var result = await ExternalAuthenticator.Authenticate() ?? throw logger.LogExceptionAndReturn(new SessionManagerAuthException($"External authenticator did not return AuthData."));
            try
            {
                await AuthWithCached(result, _region);
                return result;
            }
            catch (Exception e)
            {
                throw logger.LogExceptionAndReturn(new SessionManagerFatalError(e.Message));
            }
        }

        private void SetupSession(HandshakeInfo handshake, string region, AuthData authData)
        {
            var (accountWallet, signWallet, tonWallet) = WalletAddress.ExtractWalletAddresses(authData);
            CurrentSession = new SessionInfo(authData,
                accountWallet,
                signWallet,
                handshake.Capabilities,
                handshake.Environment,
                handshake.IsMobile,
                region,
                handshake.FeatureAccess,
                tonWallet,
                handshake.UserPrefs,
                handshake.LaunchMode);
        }

        private void SetupSession(AuthData authData, string? region, SessionInfo currentSession)
        {
            ThrowIfCurrentSessionNull("Something went wrong. There should be existing current session");

            var (accountWallet, signWallet, tonWallet) = WalletAddress.ExtractWalletAddresses(authData);
            CurrentSession = new SessionInfo(authData,
                accountWallet,
                signWallet,
                currentSession.Capabilities,
                currentSession.Environment,
                currentSession.IsMobile,
                region,
                currentSession.Features,
                tonWallet,
                currentSession.UserPrefs,
                currentSession.LaunchMode);
        }

        private async UniTask<string> GetClosestRegion(string externalClosestRegion)
        {
            if (!string.IsNullOrEmpty(externalClosestRegion))
                return externalClosestRegion;

            Debug.LogWarning($"External closest region is null.");
            var closestRegion = await FindClosestRegion();
            if (!string.IsNullOrEmpty(closestRegion))
                return closestRegion;
            Debug.LogWarning($"Custom region search failed to find closest region. Using fallback region \"{fallbackRegion}\".");
            return fallbackRegion;
        }

        private static async UniTask<string> FindClosestRegion()
        {
            try
            {
                var availableRegions = await ElympicsRegions.GetAvailableRegionModels();
                if (availableRegions == null || availableRegions.Count == 0)
                    return string.Empty;

                var closestRegion = string.Empty;
                try
                {
                    (closestRegion, _) = await ElympicsCloudPing.ChooseClosestRegion(availableRegions);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
                return closestRegion;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return string.Empty;
            }
        }

        private async UniTask AuthWithCached(AuthData cachedData, string? region)
        {
            if (_authProvider is null)
                throw new InvalidOperationException($"{nameof(_authProvider)} is null");
            try
            {
                if (_authProvider.IsAuthenticated)
                    _authProvider.SignOut();

                await _authProvider.Authenticate(cachedData, region);
            }
            catch (Exception e)
            {
                throw new SessionManagerAuthException($"Couldn't login using cached data. Reason: {Environment.NewLine} {e.Message}");
            }
        }


        private void OnAuthDataChanged(AuthData data)
        {
            // Offline there is no authenticated session to update.
            if (IsOffline)
                return;
            _newAuthDataRequest = data;
        }

        private UniTask OnAuthChangedWithRegionAsync(AuthData authData, string newRegion)
        {
            _region = newRegion;
            return OnAuthDataChangedAsync(authData);
        }

        private async UniTask OnAuthDataChangedAsync(AuthData data)
        {
            StartSessionInfoUpdate?.Invoke();
            ThrowIfCurrentSessionNull("No initial authentication was performed. Can't re-authenticate.");
            try
            {
                await AuthWithCached(data, _region);
                SetupSession(data, _region, CurrentSession!.Value);
            }
            finally
            {
                FinishSessionInfoUpdate?.Invoke();
            }
        }

        private void OnRegionUpdated(string newRegion)
        {
            if (IsOffline)
                return;
            _newRegionChange = newRegion;
        }

        private async UniTask OnRegionUpdatedAsync(string newRegion)
        {
            ThrowIfCurrentSessionNull("No initial authentication was performed. Can't re-authenticate.");

            _region = newRegion;
            StartSessionInfoUpdate?.Invoke();
            try
            {
                await AuthWithCached(CurrentSession!.Value.AuthData, _region);
                SetupSession(CurrentSession.Value.AuthData, _region, CurrentSession.Value);
            }
            finally
            {
                FinishSessionInfoUpdate?.Invoke();
            }
        }

        private async UniTask AuthChangeRequestDispatcher(CancellationToken token)
        {
            while (true)
            {
                if (token.IsCancellationRequested)
                    return;

                try
                {
                    var currentAuthData = _newAuthDataRequest;
                    var currentRegion = _newRegionChange;
                    _newAuthDataRequest = null;
                    _newRegionChange = null;

                    if (currentAuthData != null && !string.IsNullOrEmpty(currentRegion))
                        await OnAuthChangedWithRegionAsync(currentAuthData, currentRegion);
                    else if (currentAuthData != null)
                        await OnAuthDataChangedAsync(currentAuthData);
                    else if (!string.IsNullOrEmpty(currentRegion))
                        await OnRegionUpdatedAsync(currentRegion);
                }
                catch (Exception e)
                {
                    var logger = _logger.WithMethodName();
                    logger.LogException(e);
                }
                finally
                {
                    await UniTask.Yield();
                }
            }
        }

        private void ThrowIfCurrentSessionNull(string message)
        {
            if (!CurrentSession.HasValue)
                throw new SessionmanagerException(message);
        }

        private void OnDestroy()
        {
            _sessionManagerToken.Cancel();
            ExternalAuthenticator.AuthenticationUpdated -= OnAuthDataChanged;
        }

        internal void Reset()
        {
            // Stops the update dispatcher of an earlier online run, so a reused instance doesn't process updates meant for the next run.
            _sessionManagerToken.Cancel();
            _sessionManagerToken = new CancellationTokenSource();
            _newAuthDataRequest = null;
            _newRegionChange = null;
            instance = null;
            CurrentSession = null;
            IsOffline = false;
            GameMode = null;
            _authProvider?.SignOut();
        }

        internal static string PlayPadMessagingSystem => nameof(_playpadMessagingSystem);
    }
}
