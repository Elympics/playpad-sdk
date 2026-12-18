#nullable enable
using ElympicsPlayPad.Replay;
using NUnit.Framework;

namespace ElympicsPlayPad.Tests.Replay
{
    public class ReplayCommandParserTests
    {
        [Test]
        public void TryParse_Play_ReadsNAndKindAndNoOptionalKeys()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":1,\"kind\":\"play\"}", out var command, out _));

            Assert.AreEqual(1, command.N);
            Assert.AreEqual("play", command.Kind);
            Assert.AreEqual(ReplayValueKind.Absent, command.To);
            Assert.AreEqual(ReplayValueKind.Absent, command.Speed);
            Assert.AreEqual(ReplayValueKind.Absent, command.Progress);
        }

        [Test]
        public void TryParse_MoveToZero_SeesToAsPresent()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":2,\"kind\":\"move\",\"to\":0}", out var command, out _));

            Assert.AreEqual(ReplayValueKind.Number, command.To);
            Assert.AreEqual(0, command.ToValue);
            Assert.AreEqual(ReplayValueKind.Absent, command.Progress);
        }

        [Test]
        public void TryParse_ProgressAndSpeed_ArePresentWithTheirValues()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse(" { \"progress\" : -0.5 , \"speed\":0.25,\"n\": 12 ,\"kind\":\"move\"} ", out var command, out _));

            Assert.AreEqual(12, command.N);
            Assert.AreEqual(ReplayValueKind.Number, command.Progress);
            Assert.AreEqual(-0.5, command.ProgressValue);
            Assert.AreEqual(0.25, command.SpeedValue);
        }

        [Test]
        public void TryParse_NullStringOrArrayValues_AreOtherNotAbsent()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":1,\"kind\":\"move\",\"to\":null,\"speed\":\"2\",\"progress\":[1,{\"a\":\"]\"}]}", out var command, out _));

            Assert.AreEqual(ReplayValueKind.Other, command.To);
            Assert.AreEqual(ReplayValueKind.Other, command.Speed);
            Assert.AreEqual(ReplayValueKind.Other, command.Progress);
        }

        [Test]
        public void TryParse_KindNotAString_GivesNullKind()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":1,\"kind\":5}", out var command, out _));

            Assert.IsNull(command.Kind);
        }

        [Test]
        public void TryParse_EscapedKind_IsUnescaped()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":1,\"kind\":\"pl\\u0061y\\n\"}", out var command, out _));

            Assert.AreEqual("play\n", command.Kind);
        }

        [Test]
        public void TryParse_UnknownKeys_AreSkipped()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"extra\":{\"n\":9},\"n\":4,\"kind\":\"stop\",\"flag\":true}", out var command, out _));

            Assert.AreEqual(4, command.N);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("play")]
        [TestCase("[1]")]
        [TestCase("{\"n\":1,\"kind\":\"play\"")]
        [TestCase("{\"n\":1 \"kind\":\"play\"}")]
        [TestCase("{\"n\":,\"kind\":\"play\"}")]
        [TestCase("{\"n\":1,\"kind\":\"pla")]
        [TestCase("{\"n\":abc,\"kind\":\"play\"}")]
        public void TryParse_NotAValidObject_Fails(string? json) =>
            Assert.IsFalse(ReplayCommandParser.TryParse(json, out _, out var error), error);

        [TestCase("{\"kind\":\"play\"}", TestName = "n missing")]
        [TestCase("{\"n\":0,\"kind\":\"play\"}", TestName = "n zero")]
        [TestCase("{\"n\":-3,\"kind\":\"play\"}", TestName = "n negative")]
        [TestCase("{\"n\":1.5,\"kind\":\"play\"}", TestName = "n fractional")]
        [TestCase("{\"n\":\"1\",\"kind\":\"play\"}", TestName = "n string")]
        [TestCase("{\"n\":null,\"kind\":\"play\"}", TestName = "n null")]
        [TestCase("{\"n\":1e300,\"kind\":\"play\"}", TestName = "n too large")]
        public void TryParse_BadN_FailsWithAnError(string json)
        {
            Assert.IsFalse(ReplayCommandParser.TryParse(json, out _, out var error));
            StringAssert.Contains("n is not a whole number", error);
        }

        [Test]
        public void TryParse_WholeNumberWithExponent_IsAccepted()
        {
            Assert.IsTrue(ReplayCommandParser.TryParse("{\"n\":2e0,\"kind\":\"play\"}", out var command, out _));

            Assert.AreEqual(2, command.N);
        }
    }
}
