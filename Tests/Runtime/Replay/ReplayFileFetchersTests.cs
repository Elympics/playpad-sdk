#nullable enable
using System;
using System.Collections;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Replay;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests.Replay
{
    public class ReplayFileFetchersTests
    {
        [TestCase(new byte[] { 0x1F, 0x8B }, true, TestName = "Gzip magic")]
        [TestCase(new byte[] { 0x1F, 0x8B, 0x08 }, true, TestName = "Gzip magic with more bytes")]
        [TestCase(new byte[] { 0x1F }, false, TestName = "One byte")]
        [TestCase(new byte[0], false, TestName = "Empty")]
        [TestCase(new byte[] { 0x8B, 0x1F }, false, TestName = "Magic reversed")]
        public void IsGzipped_ChecksTheTwoMagicBytes(byte[] bytes, bool expected) =>
            Assert.AreEqual(expected, ReplayFileFetchers.IsGzipped(bytes));

        [UnityTest]
        public IEnumerator FetchAsync_NonHttpUrl_ThrowsBeforeAnyRequest() => UniTask.ToCoroutine(async () =>
        {
            try
            {
                _ = await new WebRequestReplayFileFetcher().FetchAsync("blob:x", default);
                Assert.Fail("expected InvalidOperationException");
            }
            catch (InvalidOperationException)
            {
            }
        });
    }
}
