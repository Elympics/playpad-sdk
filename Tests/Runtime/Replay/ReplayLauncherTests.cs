#nullable enable
using System;
using System.Collections;
using System.Threading;
using Elympics.Cysharp.Threading.Tasks;
using ElympicsPlayPad.Replay;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests.Replay
{
    public class ReplayLauncherTests
    {
        [UnityTest]
        public IEnumerator LaunchAsync_BytesThatAreNotAReplayFile_ReturnsWhyItCouldNotBeRead() => UniTask.ToCoroutine(async () =>
        {
            var sut = new ReplayLauncher(null!, "game");

            var reason = await sut.LaunchAsync(new byte[] { 1, 2, 3 }, Guid.NewGuid(), null, CancellationToken.None);

            StringAssert.StartsWith("Could not read the replay file:", reason);
        });
    }
}
