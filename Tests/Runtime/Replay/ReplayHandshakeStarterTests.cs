#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication;
using ElympicsPlayPad.ExternalCommunicators.WebCommunication.Js;
using ElympicsPlayPad.Protocol;
using ElympicsPlayPad.Protocol.Responses;
using ElympicsPlayPad.Replay;
using NSubstitute;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests.Replay
{
    public class ReplayHandshakeStarterTests
    {
        private const string UserId = "3f2b8c5e-1d4a-4c9e-9b7a-0a1b2c3d4e5f";

        private readonly List<string> _reports = new();
        private IPlayPadMessagingSystem _messaging = null!;
        private IReplayFileFetcher _fetcher = null!;
        private IReplayLauncher _launcher = null!;
        private ReplayHandshakeStarter _sut = null!;
        private ReplayProtocolHost _host = null!;

        [SetUp]
        public void SetUp()
        {
            _reports.Clear();
            _messaging = Substitute.For<IPlayPadMessagingSystem>();
            _fetcher = Substitute.For<IReplayFileFetcher>();
            _launcher = Substitute.For<IReplayLauncher>();
            _host = new ReplayProtocolHost(_reports.Add, () => 0);
            _sut = new ReplayHandshakeStarter(_messaging, _fetcher, _launcher, _host);
            _ = _fetcher.FetchAsync(default!, default).ReturnsForAnyArgs(UniTask.FromResult(new byte[] { 1, 2, 3 }));
            _ = _launcher.LaunchAsync(default!, default, default, default).ReturnsForAnyArgs(UniTask.FromResult<string?>(null));
        }

        [TearDown]
        public void TearDown() => _host.Dispose();

        /// <param name="shownPlayerIndex">A raw JSON member such as <c>"shownPlayerIndex":2</c>, or empty to leave the key out.</param>
        private void SetupFiles(string? framesFile = "https://files/frames.bin", string? shownUserId = UserId, int[]? protocolVersions = null, string shownPlayerIndex = "") =>
            SetupAnswer(JsonUtility.FromJson<GetReplayFilesResponse>(CreateFilesJson(shownUserId, shownPlayerIndex, framesFile, protocolVersions)));

        private static string CreateFilesJson(string? shownUserId, string shownPlayerIndex, string? framesFile = "https://files/frames.bin", int[]? protocolVersions = null)
        {
            var members = new List<string>();
            if (framesFile != null)
                members.Add($"\"framesFile\":\"{framesFile}\"");
            if (shownUserId != null)
                members.Add($"\"shownUserId\":\"{shownUserId}\"");
            if (shownPlayerIndex.Length > 0)
                members.Add(shownPlayerIndex);
            members.Add($"\"protocolVersions\":[{string.Join(",", protocolVersions ?? new[] { 1, 3 })}]");
            return "{" + string.Join(",", members) + "}";
        }

        private void SetupAnswer(GetReplayFilesResponse answer) =>
            _messaging.SendRequestMessage<EmptyPayload, GetReplayFilesResponse>(default!, default, default, default).ReturnsForAnyArgs(UniTask.FromResult(answer));

        private static string CreateGaveUp(string reason) => $"{{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":null,\"reason\":\"{reason}\"}}";

        [UnityTest]
        public IEnumerator StartReplayAsync_Success_DownloadsLaunchesPausedPathAndReportsNothingItself() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();

            await _sut.StartReplayAsync(CancellationToken.None);

            _ = await _messaging.Received(1).SendRequestMessage<EmptyPayload, GetReplayFilesResponse>(RequestResponseMessageTypes.GetReplayFiles, null, Arg.Any<CancellationToken>(), ReplayHandshakeStarter.FilesTimeout);
            _ = await _fetcher.Received(1).FetchAsync("https://files/frames.bin", Arg.Any<CancellationToken>());
            _ = await _launcher.Received(1).LaunchAsync(Arg.Is<byte[]>(bytes => bytes.Length == 3), Guid.Parse(UserId), null, Arg.Any<CancellationToken>());
            Assert.IsEmpty(_reports, "the launched replay reports itself");
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_RequestFails_GivesUpWithTheError() => UniTask.ToCoroutine(async () =>
        {
            _ = _messaging.SendRequestMessage<EmptyPayload, GetReplayFilesResponse>(default!, default, default, default).ReturnsForAnyArgs(_ => UniTask.FromException<GetReplayFilesResponse>(new InvalidOperationException("404")));

            await _sut.StartReplayAsync(CancellationToken.None);

            Assert.AreEqual(new[] { CreateGaveUp("The host gave no replay files: 404") }, _reports);
            _ = _fetcher.DidNotReceiveWithAnyArgs().FetchAsync(default!, default);
        });

        [TestCase(null, "The host sent no framesFile.", TestName = "No framesFile")]
        [TestCase("", "The host sent no framesFile.", TestName = "Empty framesFile")]
        public void StartReplayAsync_IncompleteAnswer_GivesUpAndDownloadsNothing(string? framesFile, string reason)
        {
            SetupFiles(framesFile);

            _sut.StartReplayAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(new[] { CreateGaveUp(reason) }, _reports);
            _ = _fetcher.DidNotReceiveWithAnyArgs().FetchAsync(default!, default);
            _ = _launcher.DidNotReceiveWithAnyArgs().LaunchAsync(default!, default, default, default);
        }

        [TestCase(null, null, TestName = "Missing user ID")]
        [TestCase("", null, TestName = "Empty user ID")]
        [TestCase("  ", null, TestName = "Blank user ID")]
        [TestCase(UserId, UserId, TestName = "GUID user ID")]
        public void StartReplayAsync_ShownUserId_ReachesTheLauncherWithoutWarning(string? shownUserId, string? expected)
        {
            SetupFiles(shownUserId: shownUserId);

            var warnings = CaptureWarningsAsync(() => _sut.StartReplayAsync(CancellationToken.None)).GetAwaiter().GetResult();

            AssertLaunched(expected == null ? null : Guid.Parse(expected), null);
            Assert.IsEmpty(warnings);
        }

        [TestCase("0")]
        [TestCase("1")]
        [TestCase("abc")]
        public void StartReplayAsync_ShownUserIdThatIsNotAGuid_WarnsAndLaunchesWithoutUserId(string shownUserId)
        {
            SetupFiles(shownUserId: shownUserId, shownPlayerIndex: "\"shownPlayerIndex\":2");

            var warnings = CaptureWarningsAsync(() => _sut.StartReplayAsync(CancellationToken.None)).GetAwaiter().GetResult();

            AssertLaunched(null, 2);
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains($"shownUserId \"{shownUserId}\" is not a user ID", warnings[0]);
        }

        [TestCase("\"shownPlayerIndex\":0", 0, TestName = "Index 0")]
        [TestCase("\"shownPlayerIndex\":2", 2, TestName = "Index 2")]
        [TestCase("\"shownPlayerIndex\":-1", null, TestName = "Index -1")]
        [TestCase("\"shownPlayerIndex\":-5", null, TestName = "Index -5")]
        [TestCase("\"shownPlayerIndex\":null", null, TestName = "Index null")]
        [TestCase("\"shownPlayerIndex\":\"\"", null, TestName = "Index blank")]
        [TestCase("", null, TestName = "Index missing")]
        public void StartReplayAsync_ShownPlayerIndexInJson_ReachesTheLauncherUnlessUnsetWithoutWarning(string indexMember, int? expected)
        {
            SetupFiles(shownUserId: null, shownPlayerIndex: indexMember);

            var warnings = CaptureWarningsAsync(() => _sut.StartReplayAsync(CancellationToken.None)).GetAwaiter().GetResult();

            AssertLaunched(null, expected);
            Assert.IsEmpty(warnings);
        }

        [TestCase("\"shownPlayerIndex\":true", "true", TestName = "Index true")]
        [TestCase("\"shownPlayerIndex\":\"abc\"", "abc", TestName = "Index abc")]
        [TestCase("\"shownPlayerIndex\":1.5", "1.500000", TestName = "Index fraction")]
        [TestCase("\"shownPlayerIndex\":99999999999", "99999999999", TestName = "Index overflow")]
        public void StartReplayAsync_ShownPlayerIndexThatIsNotAnInteger_WarnsAndLaunchesWithoutIndex(string indexMember, string shown)
        {
            SetupFiles(shownUserId: null, shownPlayerIndex: indexMember);

            var warnings = CaptureWarningsAsync(() => _sut.StartReplayAsync(CancellationToken.None)).GetAwaiter().GetResult();

            AssertLaunched(null, null);
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains($"shownPlayerIndex \"{shown}\" is not a player index", warnings[0]);
        }

        [UnityTest]
        public IEnumerator StartReplayAsync_UserIdAndIndex_BothReachTheLauncher() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles(shownPlayerIndex: "\"shownPlayerIndex\":1");

            await _sut.StartReplayAsync(CancellationToken.None);

            AssertLaunched(Guid.Parse(UserId), 1);
        });

        [TestCase("\"shownPlayerIndex\":2", "2")]
        [TestCase("\"shownPlayerIndex\":-1", "-1")]
        [TestCase("\"shownPlayerIndex\":null", "")]
        [TestCase("", null)]
        public void FromJson_ShownPlayerIndexLiteral_ArrivesAsItsDigitsOrEmpty(string indexMember, string? expected)
        {
            var files = JsonUtility.FromJson<GetReplayFilesResponse>(CreateFilesJson(UserId, indexMember));

            Assert.AreEqual("https://files/frames.bin", files.framesFile);
            Assert.AreEqual(UserId, files.shownUserId);
            Assert.AreEqual(expected, files.shownPlayerIndex);
            CollectionAssert.AreEqual(new[] { 1, 3 }, files.protocolVersions);
        }

        /// <summary>Subscribes before the call and awaits the whole call, because the starter logs after the files response arrives.</summary>
        private static async UniTask<List<string>> CaptureWarningsAsync(Func<UniTask> action)
        {
            var warnings = new List<string>();
            void RecordWarning(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Warning)
                    warnings.Add(condition);
            }

            Application.logMessageReceived += RecordWarning;
            try
            {
                await action();
            }
            finally
            {
                Application.logMessageReceived -= RecordWarning;
            }
            return warnings;
        }

        private void AssertLaunched(Guid? userId, int? playerIndex)
        {
            _ = _fetcher.Received(1).FetchAsync("https://files/frames.bin", Arg.Any<CancellationToken>());
            _ = _launcher.Received(1).LaunchAsync(Arg.Any<byte[]>(), userId, playerIndex, Arg.Any<CancellationToken>());
            Assert.IsEmpty(_reports, "nothing gives up over the shown user");
        }

        [TestCase(new int[0], TestName = "Empty protocol list")]
        [TestCase(new[] { 1, 2 }, TestName = "Only older protocols")]
        [TestCase(new[] { 4 }, TestName = "Only newer protocols")]
        public void StartReplayAsync_HostWithoutProtocol3_GivesUp(int[] versions)
        {
            SetupFiles(protocolVersions: versions);

            _sut.StartReplayAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(new[] { CreateGaveUp("The host doesn't speak replay control protocol 3.") }, _reports);
            _ = _fetcher.DidNotReceiveWithAnyArgs().FetchAsync(default!, default);
        }

        [Test]
        public void StartReplayAsync_AnswerWithoutProtocolVersions_GivesUp()
        {
            SetupAnswer(new GetReplayFilesResponse { framesFile = "https://files/frames.bin", shownUserId = UserId, protocolVersions = null });

            _sut.StartReplayAsync(CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(new[] { CreateGaveUp("The host doesn't speak replay control protocol 3.") }, _reports);
            _ = _fetcher.DidNotReceiveWithAnyArgs().FetchAsync(default!, default);
        }

        [UnityTest]
        public IEnumerator StartReplayAsync_DownloadFails_GivesUp() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();
            _ = _fetcher.FetchAsync(default!, default).ReturnsForAnyArgs(_ => UniTask.FromException<byte[]>(new InvalidOperationException("HTTP 403")));

            await _sut.StartReplayAsync(CancellationToken.None);

            Assert.AreEqual(new[] { CreateGaveUp("Could not download the replay file: HTTP 403") }, _reports);
            _ = _launcher.DidNotReceiveWithAnyArgs().LaunchAsync(default!, default, default, default);
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_DownloadNeverCompletes_GivesUpWhenTheTimeoutRuns() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();
            _ = _fetcher.FetchAsync(default!, default).ReturnsForAnyArgs(call => UniTask.Never<byte[]>(call.ArgAt<CancellationToken>(1)));
            var sut = new ReplayHandshakeStarter(_messaging, _fetcher, _launcher, _host, TimeSpan.FromMilliseconds(50));

            await sut.StartReplayAsync(CancellationToken.None);

            Assert.AreEqual(new[] { CreateGaveUp("Downloading the frames file timed out") }, _reports);
            _ = _launcher.DidNotReceiveWithAnyArgs().LaunchAsync(default!, default, default, default);
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_LaunchFails_GivesUpWithTheLauncherReason() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();
            _ = _launcher.LaunchAsync(default!, default, default, default).ReturnsForAnyArgs(UniTask.FromResult<string?>("The replay is empty."));

            await _sut.StartReplayAsync(CancellationToken.None);

            Assert.AreEqual(new[] { CreateGaveUp("The replay is empty.") }, _reports);
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_LauncherThrows_GivesUp() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();
            _ = _launcher.LaunchAsync(default!, default, default, default).ReturnsForAnyArgs(_ => UniTask.FromException<string?>(new InvalidOperationException("boom")));
            LogAssert.ignoreFailingMessages = true;
            try
            {
                await _sut.StartReplayAsync(CancellationToken.None);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
            Assert.AreEqual(new[] { CreateGaveUp("Could not start the replay: boom") }, _reports);
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_CancelledByTheCallerDuringTheDownload_ThrowsWithoutGivingUp() => UniTask.ToCoroutine(async () =>
        {
            SetupFiles();
            using var cts = new CancellationTokenSource();
            _ = _fetcher.FetchAsync(default!, default).ReturnsForAnyArgs(call =>
            {
                cts.Cancel();
                return UniTask.Never<byte[]>(call.ArgAt<CancellationToken>(1));
            });

            try
            {
                await _sut.StartReplayAsync(cts.Token);
                Assert.Fail("expected cancellation");
            }
            catch (OperationCanceledException)
            {
            }

            Assert.IsEmpty(_reports);
        });

        [UnityTest]
        public IEnumerator StartReplayAsync_Cancelled_ThrowsWithoutGivingUp() => UniTask.ToCoroutine(async () =>
        {
            _ = _messaging.SendRequestMessage<EmptyPayload, GetReplayFilesResponse>(default!, default, default, default).ReturnsForAnyArgs(_ => UniTask.FromException<GetReplayFilesResponse>(new OperationCanceledException()));

            try
            {
                await _sut.StartReplayAsync(CancellationToken.None);
                Assert.Fail("expected cancellation");
            }
            catch (OperationCanceledException)
            {
            }

            Assert.IsEmpty(_reports);
        });
    }
}
