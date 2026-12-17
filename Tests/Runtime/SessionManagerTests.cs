using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using Elympics.Models.Authentication;
using ElympicsPlayPad.ExternalCommunicators;
using ElympicsPlayPad.ExternalCommunicators.Authentication;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Extensions;
using ElympicsPlayPad.ExternalCommunicators.Authentication.Models;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.GameStatus.Models;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Replay;
using ElympicsPlayPad.Session;
using ElympicsPlayPad.Session.Exceptions;
using ElympicsPlayPad.Tests.Lobby.Common;
using ElympicsPlayPad.Tests.Runtime.Mocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using NSubstitute.ClearExtensions;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests
{
    public class SessionManagerTests : ElympicsMonoProviderBaseTest
    {
        private SessionManager _sut;
        private PlayPadCommunicator _communicator;
        private static readonly IExternalAuthenticator AuthMock = Substitute.For<IExternalAuthenticator>();
        private static readonly IExternalGameStatusCommunicator GameMock = Substitute.For<IExternalGameStatusCommunicator>();
        private static readonly IPlayPadMessagingSystem PlaypadCommunicatorMock = Substitute.For<IPlayPadMessagingSystem>();
        protected override string SceneName => "ElympicsSessionManagerTestScene";
        protected override bool RequiresTestConfig => true;

        private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private const string DefaultEnvironment = "Dev";
        private const string DefaultClosestRegion = "warsaw";

        #region PlayStatusDefaults

        private const PlayStatus Status = PlayStatus.Play;
        private const string Label = "TestPlay";

        #endregion

        private const string FakeJwt = @"{
   ""header"": {
     ""alg"": ""RS256"",
     ""typ"": ""JWT""
   },
   ""payload"": {
     ""nameid"": ""057f2883-b4b4-4cc6-895f-e1332da86567"",
     ""auth-type"": ""client-secret"",
     ""nbf"": 1718803982,
     ""exp"": 111,
     ""iat"": 1718803982
   },
   ""signature"": ""rX85CHYGCpo2V1J6hXRj0rRySi-n7qxjiuwS98P9zS6W-hfKHKsApWJQeLUZ4_0DCUr8AE-YdkbYESKwv6Jl5OuyHDH4QCIVuTkCVrbT4duCiopitcVqwNubQARpTc7lApDAxihAtmdVUuUwz26po2ntlgv-p_JdHqN1g5Uk3vr9miKDdBzvSwSWwN1NP2cGEvzqlAs3wHtw4GYZChX_RugjM-vppuovQMOkwxJ7IvQXV7kb00ucpj71u9EmTmQFN9RMnB8b4c5K7-kXCM-_L2PNAC6MZX2-OExNWklQtqTUD3oF-dJFRH4Hew_ZEgt_SBw37NWN1NSfT2q1wnXh0TDpFPPnZSqYUGNYl7mhOlLrPWNi5e4dpiawy-23760qDmj4kriyqOPcVCzWTbmcvcEe-ktwBIo9MNwYZvQCFJ7yZfsdVTlw7WdBO9_Kf6JZNVZ7Rc6jjCN3OPmCJShTLg7GbiHOp9Bl8637mXXV7GwTzqZxoyAvU9ysRyRXC3kMkUEew0oyAr8eCXU1k-8DIiK_AYdzAUIqSfgV74MwONqQtmrxbGx8kw_l4D15ha7vOMI0QoN9Tu62ElFBgwk2j-1ysH7_7D_sx-9wYD-gUUaOIgL2e71cLzxzzQ0RJYh984BE6RawW4-mzjiR3J8g9NYPRhT-911w-F_HGRTXCZ4""
 }";

        private string _jwtEncoded;
        private AuthFactory _originalAuthFactory;
        private string _originalGameModeVariable;

        [OneTimeSetUp]
        protected override void OneTimeSetUp()
        {
            base.OneTimeSetUp();
            _jwtEncoded = EncodeJwtFromJson(FakeJwt);
        }

        [UnitySetUp]
        protected IEnumerator SetUp()
        {
            yield return LoadTestScene();
            yield return WaitUntilOrFail(() => PlayPadCommunicator.Instance != null, nameof(PlayPadCommunicator));
            // From the second test on, the scene's communicator is a duplicate of the surviving one and is about to be destroyed.
            _communicator = PlayPadCommunicator.Instance;
            _sut = _communicator!.GetComponent<SessionManager>();
            Assert.NotNull(_communicator);
            MockExternalCommunicator(_communicator, PlayPadCommunicator.ExternalAuthenticatorFieldName, AuthMock);
            MockExternalCommunicator(_communicator, PlayPadCommunicator.GameStatusCommunicatorFieldName, GameMock);
            MockIPlaypadCommunicator(_sut, PlaypadCommunicatorMock);
            _ = PlaypadCommunicatorMock.Connect().Returns(UniTask.CompletedTask);
            Assert.NotNull(_sut);
            _sut.Reset();
            _originalAuthFactory = (AuthFactory)typeof(SessionManager).GetField("_authFactory", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_sut);
            _originalGameModeVariable = Environment.GetEnvironmentVariable(GameModeOverride.EnvironmentVariableName);
            Environment.SetEnvironmentVariable(GameModeOverride.EnvironmentVariableName, null);
        }

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_ClientSecret() => UniTask.ToCoroutine(async () =>
        {
            // Prepare
            _ = AuthMock.InitializationMessage(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                .Returns(UniTask.FromResult(new HandshakeInfo(false,
                    Capabilities.Ethereum,
                    DefaultEnvironment,
                    DefaultClosestRegion,
                    FeatureAccess.Authentication,
                    new UserPrefsInfo(new[] { "en" }),
                    LaunchMode.Lobby | LaunchMode.Gameplay)));

            _ = AuthMock.Authenticate().Returns(UniTask.FromResult(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret)));

            var currentPlayStatus = new PlayStatusInfo
            {
                PlayStatus = PlayStatus.Play,
                LabelInfo = Label,
            };
            _ = GameMock.CanPlayGame(Arg.Any<bool>())
                .Returns(UniTask.FromResult(currentPlayStatus));
            _ = GameMock.CurrentPlayStatus
                .Returns(currentPlayStatus);

            // Test
            await _sut.AuthenticateFromExternalAndConnect();

            // Assert
            Assert.IsNotNull(_sut.CurrentSession);
            var currSess = _sut.CurrentSession.Value;
            Assert.IsNotNull(currSess.AuthData);
            Assert.IsTrue(AuthType.ClientSecret == currSess.AuthData.AuthType);
            Assert.IsTrue(Capabilities.Ethereum == currSess.Capabilities);
            Assert.AreEqual(DefaultEnvironment, currSess.Environment);
            Assert.IsNull(currSess.AccountWallet);
            Assert.IsNull(currSess.SignWallet);
            Assert.AreEqual(DefaultClosestRegion, currSess.ClosestRegion);
            Assert.True(currSess.Features.HasOnlyAuthentication());
            Assert.AreEqual((int)Status, (int)PlayPadCommunicator.Instance!.GameStatusCommunicator!.CurrentPlayStatus.PlayStatus);
        });

        [UnityTest]
        public IEnumerator ReAuthenticateOnRegionChanged() => UniTask.ToCoroutine(async () =>
        {
            // Prepare
            _ = AuthMock.InitializationMessage(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                .Returns(UniTask.FromResult(new HandshakeInfo(false,
                    Capabilities.Ethereum,
                    DefaultEnvironment,
                    DefaultClosestRegion,
                    FeatureAccess.Authentication,
                    new UserPrefsInfo(new[] { "en" }),
                    LaunchMode.Lobby | LaunchMode.Gameplay)));

            _ = AuthMock.Authenticate().Returns(UniTask.FromResult(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret)));

            // Test
            await _sut.AuthenticateFromExternalAndConnect();
            var sessionInfoUpdated = false;
            var sessionInfoFinished = false;
            _sut.StartSessionInfoUpdate += () => sessionInfoUpdated = true;
            _sut.FinishSessionInfoUpdate += () => sessionInfoFinished = true;
            const string newRegion = "tokio";
            AuthMock.RegionUpdated += Raise.Event<Action<string>>(newRegion);
            await UniTask.WaitUntil(() => sessionInfoFinished);

            // Assert
            Assert.IsTrue(sessionInfoUpdated);
            Assert.IsTrue(sessionInfoFinished);
            Assert.AreSame(newRegion, _sut.CurrentSession?.ClosestRegion);
        });

        [UnityTest]
        public IEnumerator ReAuthenticateOnRegionChange_ManyRequests() => UniTask.ToCoroutine(async () =>
        {
            // Prepare
            _ = AuthMock.InitializationMessage(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                .Returns(UniTask.FromResult(new HandshakeInfo(false,
                    Capabilities.Ethereum,
                    DefaultEnvironment,
                    DefaultClosestRegion,
                    FeatureAccess.Authentication,
                    new UserPrefsInfo(new[] { "en" }),
                    LaunchMode.Lobby | LaunchMode.Gameplay)));

            _ = AuthMock.Authenticate().Returns(UniTask.FromResult(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret)));

            // Test
            await _sut.AuthenticateFromExternalAndConnect();
            var sessionInfoFinishedCount = 0;
            _sut.FinishSessionInfoUpdate += () => sessionInfoFinishedCount++;
            const string newRegion = "tokio";
            const string newRegion2 = "warsaw";
            const string newRegion3 = "dallas";
            AuthMock.RegionUpdated += Raise.Event<Action<string>>(newRegion);
            await UniTask.Delay(TimeSpan.FromSeconds(0.2));
            AuthMock.RegionUpdated += Raise.Event<Action<string>>(newRegion2);
            AuthMock.RegionUpdated += Raise.Event<Action<string>>(newRegion3);

            await UniTask.WaitUntil(() => sessionInfoFinishedCount == 2, PlayerLoopTiming.Update, new CancellationTokenSource(TimeSpan.FromSeconds(4)).Token);

            // Assert
            Assert.AreSame(newRegion3, _sut.CurrentSession?.ClosestRegion);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_OfflineGameMode_StopsBeforeAuthentication() => UniTask.ToCoroutine(async () =>
        {
            // The empty factory throws on any provider lookup, and LaunchMode.None makes creating an initialization strategy throw.
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);
            SetupHandshakeResult(" onboarding ", LaunchMode.None);
            var finishedCount = 0;
            _sut.FinishSessionInfoUpdate += () => finishedCount++;

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.IsTrue(_sut.IsOffline);
            Assert.AreEqual("onboarding", _sut.GameMode);
            Assert.IsTrue(((ISessionManager)_sut).IsOffline);
            Assert.AreEqual("onboarding", ((ISessionManager)_sut).GameMode);
            Assert.AreEqual(1, finishedCount);
            _ = AuthMock.DidNotReceiveWithAnyArgs().Authenticate();
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_ReplayGameMode_StartsTheReplayOnce() => UniTask.ToCoroutine(async () =>
        {
            var starter = Substitute.For<IReplayStarter>();
            _ = starter.StartReplayAsync(default).ReturnsForAnyArgs(UniTask.CompletedTask);
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock, starter);
            SetupHandshakeResult("replay", LaunchMode.Gameplay);

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.AreEqual("replay", _sut.GameMode);
            Assert.IsTrue(_sut.IsOffline);
            _ = starter.ReceivedWithAnyArgs(1).StartReplayAsync(default);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_OtherOfflineGameMode_DoesNotStartTheReplay() => UniTask.ToCoroutine(async () =>
        {
            var starter = Substitute.For<IReplayStarter>();
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock, starter);
            SetupHandshakeResult("onboarding", LaunchMode.Gameplay);

            await _sut.AuthenticateFromExternalAndConnect();

            _ = starter.DidNotReceiveWithAnyArgs().StartReplayAsync(default);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_OfflineGameMode_SetsUnauthorizedSessionFromHandshake() => UniTask.ToCoroutine(async () =>
        {
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);
            SetupHandshakeResult("onboarding", LaunchMode.Gameplay);
            SessionInfo? sessionAtFinish = null;
            _sut.FinishSessionInfoUpdate += () => sessionAtFinish = _sut.CurrentSession;

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.IsTrue(sessionAtFinish.HasValue);
            var session = sessionAtFinish!.Value;
            CollectionAssert.AreEqual(HandshakeLanguages, session.UserPrefs.Languages);
            Assert.AreEqual(DefaultEnvironment, session.Environment);
            Assert.AreEqual(DefaultClosestRegion, session.ClosestRegion);
            Assert.AreEqual(LaunchMode.Gameplay, session.LaunchMode);
            Assert.AreEqual(Capabilities.Ethereum, session.Capabilities);
            Assert.AreEqual(FeatureAccess.Authentication, session.Features);
            Assert.IsFalse(session.IsMobile);
            Assert.IsFalse(session.IsAuthorized());
            Assert.IsFalse(session.IsWallet());
            Assert.AreEqual(Guid.Empty, session.AuthData.UserId);
            Assert.AreEqual(string.Empty, session.AuthData.JwtToken);
            Assert.AreEqual(AuthType.None, session.AuthData.AuthType);
            Assert.IsNull(session.AccountWallet);
            Assert.IsNull(session.SignWallet);
            Assert.IsNull(session.TonWalletAddress);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_OfflineGameMode_IgnoresHostAuthAndRegionUpdates() => UniTask.ToCoroutine(async () =>
        {
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);
            SetupHandshakeResult("onboarding", LaunchMode.Gameplay);
            await _sut.AuthenticateFromExternalAndConnect();
            var updateStarted = false;
            _sut.StartSessionInfoUpdate += () => updateStarted = true;

            AuthMock.AuthenticationUpdated += Raise.Event<Action<AuthData>>(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret));
            AuthMock.RegionUpdated += Raise.Event<Action<string>>("tokio");
            await UniTask.DelayFrame(5);

            Assert.IsFalse(updateStarted);
            Assert.IsFalse(_sut.CurrentSession!.Value.IsAuthorized());
            Assert.IsNull(GetPrivateField("_newAuthDataRequest"));
            Assert.IsNull(GetPrivateField("_newRegionChange"));
            Assert.AreEqual(DefaultClosestRegion, _sut.CurrentSession.Value.ClosestRegion);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_OfflineGameModeWithEmptyRegion_UsesFallbackRegion() => UniTask.ToCoroutine(async () =>
        {
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);
            SetupHandshakeResult("onboarding", LaunchMode.Gameplay, closestRegion: "");
            const string fallbackRegion = "tokio";
            typeof(SessionManager).GetField("fallbackRegion", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(_sut, fallbackRegion);

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.AreEqual(fallbackRegion, _sut.CurrentSession!.Value.ClosestRegion);
        });

        [UnityTest]
        public IEnumerator Reset_AfterOnlineRun_StopsHandlingHostUpdates() => UniTask.ToCoroutine(async () =>
        {
            SetupHandshakeResult("standard", LaunchMode.Lobby | LaunchMode.Gameplay);
            SetupStandardFlowMocks();
            await _sut.AuthenticateFromExternalAndConnect();
            _sut.Reset();
            var updateStarted = false;
            _sut.StartSessionInfoUpdate += () => updateStarted = true;

            AuthMock.AuthenticationUpdated += Raise.Event<Action<AuthData>>(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret));
            await UniTask.DelayFrame(5);

            Assert.IsFalse(updateStarted);
        });

        private object GetPrivateField(string name)
        {
            var field = typeof(SessionManager).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, name);
            return field.GetValue(_sut);
        }

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_SecondCallAfterOfflineGameMode_Throws() => UniTask.ToCoroutine(async () =>
        {
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);
            SetupHandshakeResult("onboarding_ghost", LaunchMode.Gameplay);
            await _sut.AuthenticateFromExternalAndConnect();

            var exception = await AsyncAsserts.AssertThrowsAsync<SessionmanagerException>(_sut.AuthenticateFromExternalAndConnect);
            StringAssert.Contains("already initialized", exception.Message);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_StandardGameModeValue_Authenticates() => UniTask.ToCoroutine(async () =>
        {
            SetupHandshakeResult("standard", LaunchMode.Lobby | LaunchMode.Gameplay);
            SetupStandardFlowMocks();

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.IsFalse(_sut.IsOffline);
            Assert.IsNull(_sut.GameMode);
            Assert.IsNotNull(_sut.CurrentSession);
            CollectionAssert.AreEqual(HandshakeLanguages, _sut.CurrentSession!.Value.UserPrefs.Languages);
            _ = AuthMock.Received(1).Authenticate();
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_GameModeOverride_ReplacesHandshakeMode() => UniTask.ToCoroutine(async () =>
        {
            SetupHandshakeResult(null, LaunchMode.None);
            Environment.SetEnvironmentVariable(GameModeOverride.EnvironmentVariableName, "onboarding");
            _sut.Init(new AuthFactory(), PlaypadCommunicatorMock);

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.IsTrue(_sut.IsOffline);
            Assert.AreEqual("onboarding", _sut.GameMode);
        });

        [UnityTest]
        public IEnumerator AuthenticateFromExternalAndConnect_GameModeOverrideStandard_ReplacesOfflineHandshakeMode() => UniTask.ToCoroutine(async () =>
        {
            SetupHandshakeResult("onboarding", LaunchMode.Lobby | LaunchMode.Gameplay);
            SetupStandardFlowMocks();
            Environment.SetEnvironmentVariable(GameModeOverride.EnvironmentVariableName, "standard");

            await _sut.AuthenticateFromExternalAndConnect();

            Assert.IsFalse(_sut.IsOffline);
            Assert.IsNotNull(_sut.CurrentSession);
        });

        private void SetupHandshakeResult(string gameMode, LaunchMode launchMode, string closestRegion = DefaultClosestRegion) =>
            _ = AuthMock.InitializationMessage(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                .Returns(UniTask.FromResult(new HandshakeInfo(false,
                    Capabilities.Ethereum,
                    DefaultEnvironment,
                    closestRegion,
                    FeatureAccess.Authentication,
                    new UserPrefsInfo(HandshakeLanguages),
                    launchMode,
                    gameMode)));

        private static readonly string[] HandshakeLanguages = { "pl", "en-US" };

        private void SetupStandardFlowMocks()
        {
            _ = AuthMock.Authenticate().Returns(UniTask.FromResult(new AuthData(UserId, _jwtEncoded, AuthType.ClientSecret)));
            var playStatus = new PlayStatusInfo
            {
                PlayStatus = Status,
                LabelInfo = Label,
            };
            _ = GameMock.CanPlayGame(Arg.Any<bool>()).Returns(UniTask.FromResult(playStatus));
            _ = GameMock.CurrentPlayStatus.Returns(playStatus);
        }

        private static string EncodeJwtFromJson(string json)
        {
            var jwtObject = JObject.Parse(json);

            var expireTime = DateTime.UtcNow.AddHours(1);
            var epochTimeSpan = expireTime - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var epochTime = (long)epochTimeSpan.TotalSeconds;
            var header = jwtObject["header"]!.ToString(Formatting.None);
            jwtObject!["payload"]!["exp"] = epochTime;
            var payload = jwtObject["payload"]!.ToString(Formatting.None);
            var signature = jwtObject["signature"]!.ToString();

            var encodedHeader = Base64UrlEncode(Encoding.UTF8.GetBytes(header));
            var encodedPayload = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
            var encodedSignature = Base64UrlEncode(Encoding.UTF8.GetBytes(signature));

            return $"{encodedHeader}.{encodedPayload}.{encodedSignature}";
        }

        private static string Base64UrlEncode(byte[] input)
        {
            var output = Convert.ToBase64String(input);
            output = output.Replace('+', '-'); // Replace '+' with '-'
            output = output.Replace('/', '_'); // Replace '/' with '_'
            output = output.TrimEnd('='); // Remove any trailing '='
            return output;
        }

        private static void MockExternalCommunicator<T>(PlayPadCommunicator playPad, string externalCommunicatorName, T mock)
        {
            var externalCommunicator = playPad.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(x => x.Name == externalCommunicatorName);
            Assert.NotNull(playPad);
            externalCommunicator!.SetValue(playPad, mock);
        }

        private static void MockIPlaypadCommunicator(SessionManager sessionManager, IPlayPadMessagingSystem messagingSystem)
        {
            var field = typeof(SessionManager).GetField(SessionManager.PlayPadMessagingSystem, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            field!.SetValue(sessionManager, messagingSystem);
        }

        [TearDown]
        protected void ResetSut()
        {
            AuthMock.ClearSubstitute();
            GameMock.ClearSubstitute();
            AuthMock.ClearSubstitute();
            GameMock.ClearSubstitute();
            _sut.Reset();
            _sut.Init(_originalAuthFactory, PlaypadCommunicatorMock);
            Environment.SetEnvironmentVariable(GameModeOverride.EnvironmentVariableName, _originalGameModeVariable);
        }
    }
}
