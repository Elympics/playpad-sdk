#nullable enable

using ElympicsPlayPad.Editor.Build;
using NUnit.Framework;
using UnityEngine;

namespace ElympicsPlayPad.Editor.Tests
{
    public class TestPlayPadPostProcessBuild
    {
        [Test]
        public void CreateMetaJson_ListsTheReplayControlProtocolsTheGameSpeaks()
        {
            var json = PostBuild.CreateMetaJson("0.32.0", "1.0.0");

            StringAssert.Contains("\"replayControlProtocols\":[3]", json);
            StringAssert.Contains("\"sdkVersion\":\"0.32.0\"", json);
            StringAssert.Contains("\"gameVersion\":\"1.0.0\"", json);
        }

        [Test]
        public void CreateMetaJson_ReadsBackWithTheProtocolList()
        {
            var meta = JsonUtility.FromJson<PlayPadMeta>(PostBuild.CreateMetaJson("0.32.0", "1.0.0"));

            CollectionAssert.AreEqual(new[] { 3 }, meta.replayControlProtocols);
        }
    }
}
