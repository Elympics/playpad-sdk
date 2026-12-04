#nullable enable
using System;
using System.Collections;
using System.Threading;
using Elympics;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Auth;
using ElympicsPlayPad.Auth.Models;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests
{
    public class TestPlatformGuestAuthClient
    {
        private ElympicsWebClient _originalWebClient = null!;
        private FakeWebClient _web = null!;
        private PlatformGuestAuthClient _sut = null!;

        [SetUp]
        public void SetUp()
        {
            _originalWebClient = ElympicsWebClient.Instance;
            _web = new FakeWebClient();
            ElympicsWebClient.Instance = _web;
            _sut = new PlatformGuestAuthClient("https://platform.test/api/");
        }

        [TearDown]
        public void TearDown() => ElympicsWebClient.Instance = _originalWebClient;

        [UnityTest]
        public IEnumerator CreateGuestPostsToTheShadowRouteWithoutABody() => UniTask.ToCoroutine(async () =>
        {
            _web.ResponseJson = "{\"accessToken\":\"access\",\"refreshToken\":\"refresh\",\"firstLogin\":true}";

            var result = await _sut.CreateGuestAsync();

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.AccessToken, Is.EqualTo("access"));
            Assert.That(result.Value.RefreshToken, Is.EqualTo("refresh"));
            Assert.That(_web.Method, Is.EqualTo("POST"));
            Assert.That(_web.Url, Is.EqualTo("https://platform.test/api/auth/v2/shadow"));
            Assert.That(_web.Body, Is.Null);
        });

        [UnityTest]
        public IEnumerator RefreshPostsTheRefreshTokenToTheRefreshRoute() => UniTask.ToCoroutine(async () =>
        {
            _web.ResponseJson = "{\"accessToken\":\"new-access\",\"refreshToken\":\"new-refresh\",\"firstLogin\":false}";

            var result = await _sut.RefreshAsync("old-refresh");

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RefreshToken, Is.EqualTo("new-refresh"));
            Assert.That(_web.Url, Is.EqualTo("https://platform.test/api/auth/v2/refresh"));
            Assert.That(JsonUtility.ToJson(_web.Body), Is.EqualTo("{\"refreshToken\":\"old-refresh\"}"));
        });

        [UnityTest]
        public IEnumerator RejectHttp401() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("401 - HTTP/1.1 401 Unauthorized\n{\"detail\":\"token-in-body\"}");

            var result = await _sut.RefreshAsync("used-refresh");

            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Rejected));
            StringAssert.DoesNotContain("token-in-body", result.Error.Reason);
        });

        [UnityTest]
        public IEnumerator KeepTheTransportErrorButNotTheBodyWithoutAResponse() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("0 - Cannot resolve destination host\nsecret-in-body");

            var result = await _sut.RefreshAsync("refresh");

            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Unavailable));
            Assert.That(result.Error.Reason, Is.EqualTo("HTTP 0 (Cannot resolve destination host)."));
        });

        [TestCase("401 - Unauthorized", true, true)]
        [TestCase("400 - Bad Request", true, true)]
        [TestCase("403 - Forbidden", true, true)]
        [TestCase("404 - Not Found", true, true)]
        [TestCase("408 - Request Timeout", true, false)]
        [TestCase("429 - Too Many Requests", true, false)]
        [TestCase("500 - Internal Server Error", true, false)]
        [TestCase("503 - Service Unavailable", true, false)]
        [TestCase("Cannot resolve destination host", true, false)]
        [TestCase("", true, false)]
        [TestCase("401 - Unauthorized", false, true)]
        [TestCase("403 - Forbidden", false, false)]
        [TestCase("400 - Bad Request", false, false)]
        [TestCase("+400 - Bad Request", true, false)]
        [TestCase("-400 - Bad Request", true, false)]
        [TestCase("4 00 - Bad Request", true, false)]
        public void ClassifyFailuresByStatusAndRequest(string message, bool isRefresh, bool expectedRejected) =>
            Assert.That(PlatformGuestAuthClient.ClassifyFailure(message, isRefresh), Is.EqualTo(expectedRejected ? GuestAuthFailure.Rejected : GuestAuthFailure.Unavailable));

        [UnityTest]
        public IEnumerator RejectHttp400OnRefreshWithASafeReason() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("400 - HTTP/1.1 400 Bad Request\n{\"detail\":\"token-in-body\"}");

            var result = await _sut.RefreshAsync("used-refresh");

            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Rejected));
            Assert.That(result.Error.Reason, Is.EqualTo("HTTP 400."));
        });

        [UnityTest]
        public IEnumerator TreatOtherStatusesAsUnavailable() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("500 - HTTP/1.1 500 Internal Server Error\nbody");

            var result = await _sut.CreateGuestAsync();

            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Unavailable));
            Assert.That(result.Error.Reason, Is.EqualTo("HTTP 500."));
        });

        [UnityTest]
        public IEnumerator GiveAGenericReasonForANonNumericStatus() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("+400 - body-with-secret");

            var result = await _sut.CreateGuestAsync();

            Assert.That(result.Error.Reason, Is.EqualTo("Request failed."));
        });

        [UnityTest]
        public IEnumerator TreatANetworkErrorAsUnavailable() => UniTask.ToCoroutine(async () =>
        {
            _web.Error = new ElympicsException("0 - Cannot connect to destination host\n");

            var result = await _sut.CreateGuestAsync();

            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Unavailable));
        });

        [UnityTest]
        public IEnumerator TreatAResponseWithoutTokensAsUnavailable() => UniTask.ToCoroutine(async () =>
        {
            _web.ResponseJson = "{}";

            var result = await _sut.CreateGuestAsync();

            Assert.That(result.Error.Failure, Is.EqualTo(GuestAuthFailure.Unavailable));
        });

        private sealed class FakeWebClient : ElympicsWebClient
        {
            public string ResponseJson { get; set; } = "{}";
            public Exception? Error { get; set; }
            public string? Method { get; private set; }
            public string? Url { get; private set; }
            public object? Body { get; private set; }

            protected override void SendRequest<T>(string method, string url, object? jsonBody = null, string? authorization = null,
                Action<Result<T, Exception>>? callback = null, CancellationToken ct = default)
            {
                Method = method;
                Url = url;
                Body = jsonBody;
                callback?.Invoke(Error != null
                    ? Result<T, Exception>.Failure(Error)
                    : Result<T, Exception>.Success(JsonUtility.FromJson<T>(ResponseJson)));
            }
        }
    }
}
