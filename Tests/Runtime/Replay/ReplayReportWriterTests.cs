#nullable enable
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.Replay;
using NUnit.Framework;
using UnityEngine;

namespace ElympicsPlayPad.Tests.Replay
{
    internal class ReplayReportWriterTests
    {
        private readonly ReplayReportWriter _writer = new();

        [Test]
        public void WriteLoaded_WithMarkAndNoCut_WritesNullCutAndIntegerTicks()
        {
            var json = _writer.WriteLoaded(new FakeReplayControl());

            Assert.AreEqual(
                "{\"kind\":\"loaded\",\"version\":3,\"unit\":\"tick\",\"commands\":[\"play\",\"stop\",\"move\",\"speed\"],\"first\":10,\"last\":110,\"mark\":20,\"cut\":null,"
                + "\"tickMs\":16.666666666666668,\"facts\":{\"gameId\":\"game-1\",\"matchId\":\"match-1\",\"versionId\":\"\",\"versionName\":\"1.2.3\",\"shownUserId\":\"00000000-0000-0000-0000-000000000001\"},"
                + "\"firstProgress\":-0.125}",
                json);
        }

        [Test]
        public void WriteLoaded_WithCutAndNoMark_WritesNullMarkAndTheCut()
        {
            var json = _writer.WriteLoaded(new FakeReplayControl { MarkTick = null, CutTick = 110, FirstProgress = 0 });

            StringAssert.Contains("\"mark\":null,\"cut\":110,", json);
            StringAssert.Contains("\"firstProgress\":0}", json);
        }

        [System.Serializable]
        private class RefusedReport
        {
            public string reason = "";
        }

        [Test]
        public void WriteRefused_WithEveryControlCharacterQuoteAndBackslash_ParsesBackUnchanged()
        {
            var sb = new System.Text.StringBuilder("\"\\");
            for (var c = '\u0001'; c < ' '; c++)
                _ = sb.Append(c);
            var reason = sb.ToString();

            var parsed = JsonUtility.FromJson<RefusedReport>(_writer.WriteRefused(1, reason));

            Assert.AreEqual(reason, parsed.reason);
        }

        [Test]
        public void WriteRefused_WithANulCharacter_EscapesIt() =>
            StringAssert.Contains("\"reason\":\"a\\u0000b\"", _writer.WriteRefused(1, "a\u0000b"));

        [Test]
        public void WriteLoaded_EscapesFactStrings()
        {
            var control = new FakeReplayControl { Facts = new ReplayFacts("a\"b", "c\\d", "", "e\nf\u0001", "g") };

            var json = _writer.WriteLoaded(control);

            StringAssert.Contains("\"gameId\":\"a\\\"b\",\"matchId\":\"c\\\\d\",\"versionId\":\"\",\"versionName\":\"e\\nf\\u0001\"", json);
        }

        [Test]
        public void WritePosition_PlayingAtFraction_WritesNumbersWithoutMoved()
        {
            var control = new FakeReplayControl { At = 42, IsPlaying = true, Speed = 0.25, IsDrawing = false, Progress = 0.5 };

            Assert.AreEqual("{\"kind\":\"position\",\"at\":42,\"playing\":true,\"speed\":0.25,\"drawing\":false,\"progress\":0.5}", _writer.WritePosition(control, false));
        }

        [Test]
        public void WritePosition_AfterAMove_WritesMovedTrue()
        {
            var json = _writer.WritePosition(new FakeReplayControl { At = 30, Speed = 2 }, true);

            Assert.AreEqual("{\"kind\":\"position\",\"at\":30,\"playing\":false,\"speed\":2,\"drawing\":true,\"progress\":0,\"moved\":true}", json);
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void WritePosition_NonFiniteProgress_WritesZero(double progress) =>
            StringAssert.Contains("\"progress\":0}", _writer.WritePosition(new FakeReplayControl { Progress = progress }, false));

        [Test]
        public void WriteDone_WritesAnIntegerN() =>
            Assert.AreEqual("{\"kind\":\"done\",\"n\":7}", _writer.WriteDone(7));

        [Test]
        public void WriteRefused_WritesNAndTheEscapedReason() =>
            Assert.AreEqual("{\"kind\":\"refused\",\"n\":3,\"reason\":\"tick \\\"9\\\" is outside\"}", _writer.WriteRefused(3, "tick \"9\" is outside"));

        [TestCase(ReplayEndReason.Last, "last")]
        [TestCase(ReplayEndReason.Cut, "cut")]
        public void WriteEnded_WritesTheReasonAndTheTick(ReplayEndReason reason, string why) =>
            Assert.AreEqual($"{{\"kind\":\"ended\",\"why\":\"{why}\",\"at\":110}}", _writer.WriteEnded(reason, 110));

        [Test]
        public void WriteGaveUp_WritesNullAtAndTheReason() =>
            Assert.AreEqual("{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":null,\"reason\":\"no file\"}", _writer.WriteGaveUp("no file"));
    }
}
