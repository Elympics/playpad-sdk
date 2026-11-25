#nullable enable

using System.Collections;
using ElympicsPlayPad.ExternalCommunicators;
using ElympicsPlayPad.ExternalCommunicators.Authentication;
using ElympicsPlayPad.ExternalCommunicators.GameStatus;
using ElympicsPlayPad.ExternalCommunicators.Lobby;
using ElympicsPlayPad.ExternalCommunicators.Ui;
using ElympicsPlayPad.ExternalCommunicators.Web;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Tests.Runtime.Mocks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests
{
    public class TestPlayPadCommunicatorFallback : ElympicsTestConfigProviderBase
    {
        private const string PrefabPath = "Packages/com.daftmobile.elympics-playpad/Runtime/Prefabs/PlayPadCommunicator.prefab";
        private GameObject? _holder;
        private PlayPadMockConfiguration? _mockConfiguration;
        private GameObject? _mocks;

        protected override bool RequiresTestConfig => true;

        [UnitySetUp]
        protected IEnumerator RemoveSurvivingCommunicator()
        {
            if (PlayPadCommunicator.Instance != null)
                Object.DestroyImmediate(PlayPadCommunicator.Instance.gameObject);
            PlayPadCommunicator.Instance = null;
            yield return null;
        }

        [TearDown]
        protected void TearDown()
        {
            if (PlayPadCommunicator.Instance != null)
                Object.DestroyImmediate(PlayPadCommunicator.Instance.gameObject);
            PlayPadCommunicator.Instance = null;
            foreach (var key in LegacyExtensionAuthentication.Keys)
                PlayerPrefs.DeleteKey(key);
            if (_holder != null)
                Object.Destroy(_holder);
            if (_mocks != null)
                Object.Destroy(_mocks);
            if (_mockConfiguration != null)
                Object.Destroy(_mockConfiguration);
        }

        [UnityTest]
        public IEnumerator EveryCommunicatorFallsBackToTheStandaloneOneWithoutAMockConfiguration()
        {
            yield return InstantiatePrefab(useMockConfiguration: false);

            var sut = PlayPadCommunicator.Instance!;
            Assert.That(sut.ExternalAuthenticator, Is.InstanceOf<StandaloneAuthenticationCommunicator>());
            Assert.That(sut.GameStatusCommunicator, Is.InstanceOf<StandaloneGameStatusCommunicator>());
            Assert.That(sut.ExternalUiCommunicator, Is.InstanceOf<StandaloneExternalUiCommunicator>());
            Assert.That(sut.LobbyCommunicator, Is.InstanceOf<StandaloneLobbyCommunicator>());
            Assert.That(sut.ExternalWebCommunicator, Is.InstanceOf<StandaloneWebCommunicator>());
        }

        [UnityTest]
        public IEnumerator MockConfigurationCommunicatorsWinAndTheRestFallBack()
        {
            _mocks = new GameObject("PlayPadMocks");
            var gameStatus = _mocks.AddComponent<StubGameStatusCommunicator>();
            _mockConfiguration = ScriptableObject.CreateInstance<PlayPadMockConfiguration>();
            _mockConfiguration.useCustomStandaloneGameStatusCommunicator = true;
            _mockConfiguration.customGameStatusCommunicator = gameStatus;

            yield return InstantiatePrefab(useMockConfiguration: true);

            var sut = PlayPadCommunicator.Instance!;
            Assert.That(sut.GameStatusCommunicator, Is.SameAs(gameStatus));
            Assert.That(sut.ExternalAuthenticator, Is.InstanceOf<StandaloneAuthenticationCommunicator>());
            Assert.That(sut.ExternalUiCommunicator, Is.InstanceOf<StandaloneExternalUiCommunicator>());
            Assert.That(sut.LobbyCommunicator, Is.InstanceOf<StandaloneLobbyCommunicator>());
        }

        [UnityTest]
        public IEnumerator DisabledMockConfigurationIsIgnored()
        {
            _mocks = new GameObject("PlayPadMocks");
            var lobby = _mocks.AddComponent<StubLobbyCommunicator>();
            _mockConfiguration = ScriptableObject.CreateInstance<PlayPadMockConfiguration>();
            _mockConfiguration.useCustomLobbyCommunicator = true;
            _mockConfiguration.customLobbyExternalCommunicator = lobby;

            yield return InstantiatePrefab(useMockConfiguration: false);

            Assert.That(PlayPadCommunicator.Instance!.LobbyCommunicator, Is.InstanceOf<StandaloneLobbyCommunicator>());
        }

        [UnityTest]
        public IEnumerator StartupDeletesTheExtensionAuthenticationKeys()
        {
            foreach (var key in LegacyExtensionAuthentication.Keys)
                PlayerPrefs.SetString(key, "stale");

            yield return InstantiatePrefab(useMockConfiguration: false);

            foreach (var key in LegacyExtensionAuthentication.Keys)
                Assert.That(PlayerPrefs.HasKey(key), Is.False, key);
        }

        private IEnumerator InstantiatePrefab(bool useMockConfiguration)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null);

            _holder = new GameObject("PlayPadCommunicatorHolder");
            _holder.SetActive(false);
            var instance = Object.Instantiate(prefab, _holder.transform);
            var serialized = new SerializedObject(instance.GetComponent<PlayPadCommunicator>());
            serialized.FindProperty("useMockConfiguration").boolValue = useMockConfiguration;
            serialized.FindProperty("mockConfiguration").objectReferenceValue = _mockConfiguration;
            _ = serialized.ApplyModifiedPropertiesWithoutUndo();

            _holder.SetActive(true);
            yield return null;

            Assert.That(PlayPadCommunicator.Instance, Is.Not.Null);
        }
    }
}
