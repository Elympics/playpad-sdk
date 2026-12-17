#nullable enable
using System.Collections.Generic;
using System.Linq;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.Replay;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace ElympicsPlayPad.Tests.Replay
{
    internal class ReplayProtocolHostTests
    {
        private readonly List<string> _reports = new();
        private double _seconds;
        private FakeReplayControl _control = null!;
        private ReplayProtocolHost _sut = null!;

        [SetUp]
        public void SetUp()
        {
            _reports.Clear();
            _seconds = 100;
            _control = new FakeReplayControl();
            _sut = new ReplayProtocolHost(_reports.Add, () => _seconds);
        }

        [TearDown]
        public void TearDown() => _sut.Dispose();

        private static string CreateCommand(int n, string kind, string extra = "") => $"{{\"n\":{n},\"kind\":\"{kind}\"{extra}}}";

        private string CreatePosition(long at, bool playing, double speed = 1, bool moved = false, double progress = 0, bool drawing = true) =>
            System.FormattableString.Invariant($"{{\"kind\":\"position\",\"at\":{at},\"playing\":{(playing ? "true" : "false")},\"speed\":{speed},\"drawing\":{(drawing ? "true" : "false")},\"progress\":{progress}{(moved ? ",\"moved\":true" : "")}}}");

        [Test]
        public void Attach_ReportsLoadedThenThePositionAtTheOpeningTick()
        {
            _sut.Attach(_control);

            Assert.AreEqual(2, _reports.Count);
            StringAssert.StartsWith("{\"kind\":\"loaded\",\"version\":3,", _reports[0]);
            Assert.AreEqual(CreatePosition(20, false), _reports[1]);
        }

        [Test]
        public void Attach_AnswersCommandsThatArrivedBeforeLoadedAfterIt()
        {
            _sut.HandleCommand(CreateCommand(1, "play"));
            _sut.HandleCommand(CreateCommand(2, "speed", ",\"speed\":2"));
            Assert.IsEmpty(_reports, "nothing goes out before loaded");

            _sut.Attach(_control);

            Assert.AreEqual(6, _reports.Count);
            StringAssert.StartsWith("{\"kind\":\"loaded\"", _reports[0]);
            Assert.AreEqual(CreatePosition(20, false), _reports[1]);
            Assert.AreEqual("{\"kind\":\"done\",\"n\":1}", _reports[2]);
            Assert.AreEqual(CreatePosition(20, true), _reports[3]);
            Assert.AreEqual("{\"kind\":\"done\",\"n\":2}", _reports[4]);
            Assert.AreEqual(CreatePosition(20, true, 2), _reports[5]);
            Assert.AreEqual(new[] { "play", "speed 2" }, _control.Calls);
        }

        [Test]
        public void HandleCommand_Play_ReportsDoneThenAPositionBecausePlayingChanged()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(1, "play"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":1}", CreatePosition(20, true) }, _reports);
        }

        [Test]
        public void HandleCommand_StopWhileStopped_ReportsOnlyDone()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(4, "stop"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":4}" }, _reports);
        }

        [Test]
        public void HandleCommand_SpeedToTheSameValue_ReportsOnlyDone()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(1, "speed", ",\"speed\":1"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":1}" }, _reports);
        }

        [Test]
        public void HandleCommand_SpeedChange_ReportsDoneThenPositionWithTheNewSpeed()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(2, "speed", ",\"speed\":0.5"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":2}", CreatePosition(20, false, 0.5) }, _reports);
        }

        [Test]
        public void HandleCommand_MoveTo_ReportsDoneThenPositionWithMovedTrue()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(3, "move", ",\"to\":50"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":3}", CreatePosition(50, false, moved: true) }, _reports);
            Assert.AreEqual(new[] { "moveTo 50" }, _control.Calls);
        }

        [Test]
        public void HandleCommand_MoveToTheCurrentTick_ReportsPositionWithMovedBecauseTheMoveRan()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(3, "move", ",\"to\":20"));

            Assert.AreEqual(new[] { "{\"kind\":\"done\",\"n\":3}", CreatePosition(20, false, moved: true) }, _reports);
        }

        [Test]
        public void HandleCommand_MoveToZero_PassesTheZeroOn()
        {
            _sut.Attach(_control);
            _reports.Clear();
            _control.MoveRefusal = "tick 0 is outside 10..110";

            _sut.HandleCommand(CreateCommand(3, "move", ",\"to\":0"));

            Assert.AreEqual(new[] { "moveTo 0" }, _control.Calls);
            Assert.AreEqual(new[] { "{\"kind\":\"refused\",\"n\":3,\"reason\":\"tick 0 is outside 10..110\"}" }, _reports);
        }

        [Test]
        public void HandleCommand_MoveByProgress_MovesByProgress()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(5, "move", ",\"progress\":0.5"));

            Assert.AreEqual(new[] { "moveToProgress 0.5" }, _control.Calls);
            Assert.AreEqual("{\"kind\":\"done\",\"n\":5}", _reports[0]);
            StringAssert.EndsWith(",\"moved\":true}", _reports[1]);
        }

        [Test]
        public void HandleCommand_MoveByProgressZero_IsNotMistakenForAbsent()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(5, "move", ",\"progress\":0"));

            Assert.AreEqual(new[] { "moveToProgress 0" }, _control.Calls);
        }

        [TestCase(",\"to\":50,\"progress\":0.5", TestName = "both to and progress")]
        [TestCase("", TestName = "neither to nor progress")]
        [TestCase(",\"to\":null", TestName = "to null")]
        [TestCase(",\"to\":\"50\"", TestName = "to string")]
        [TestCase(",\"to\":50.5", TestName = "to fractional")]
        [TestCase(",\"progress\":\"0.5\"", TestName = "progress string")]
        public void HandleCommand_BadMove_IsRefusedWithoutMovingAndWithoutAPosition(string extra)
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(6, "move", extra));

            Assert.IsEmpty(_control.Calls);
            Assert.AreEqual(1, _reports.Count);
            StringAssert.StartsWith("{\"kind\":\"refused\",\"n\":6,\"reason\":\"", _reports[0]);
        }

        [Test]
        public void HandleCommand_MoveToBeyondTheSafeIntegerRange_IsRefusedAsNotAWholeTickNumber()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(6, "move", ",\"to\":1e300"));

            Assert.IsEmpty(_control.Calls);
            Assert.AreEqual(new[] { "{\"kind\":\"refused\",\"n\":6,\"reason\":\"to must be a whole tick number\"}" }, _reports);
        }

        [Test]
        public void HandleCommand_SpeedWithoutAValue_IsRefused()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(7, "speed"));

            Assert.IsEmpty(_control.Calls);
            Assert.AreEqual("{\"kind\":\"refused\",\"n\":7,\"reason\":\"speed must be a number\"}", _reports.Single());
        }

        [Test]
        public void HandleCommand_UnknownKind_IsRefused()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _sut.HandleCommand(CreateCommand(8, "step"));

            Assert.AreEqual("{\"kind\":\"refused\",\"n\":8,\"reason\":\"unknown command kind \\\"step\\\"\"}", _reports.Single());
        }

        [Test]
        public void HandleCommand_PlayRefusedByTheController_ReportsTheReasonAndNoPosition()
        {
            _sut.Attach(_control);
            _reports.Clear();
            _control.PlayRefusal = "at the end; move back first";

            _sut.HandleCommand(CreateCommand(9, "play"));

            Assert.AreEqual("{\"kind\":\"refused\",\"n\":9,\"reason\":\"at the end; move back first\"}", _reports.Single());
        }

        [Test]
        public void HandleCommand_BadN_IsDroppedWithoutAnyReport()
        {
            _sut.Attach(_control);
            _reports.Clear();

            LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("Ignoring a replay command"));
            _sut.HandleCommand("{\"n\":0,\"kind\":\"play\"}");

            Assert.IsEmpty(_reports);
            Assert.IsEmpty(_control.Calls);
        }

        [Test]
        public void Update_WhilePlaying_ReportsAPositionEvery250MillisecondsOfRealTimeOnly()
        {
            _sut.Attach(_control);
            _control.IsPlaying = true;
            _sut.Update();
            _reports.Clear();

            _seconds += 0.125;
            _sut.Update();
            Assert.IsEmpty(_reports);

            _seconds += 0.125;
            _control.At = 25;
            _sut.Update();
            Assert.AreEqual(new[] { CreatePosition(25, true) }, _reports);

            _seconds += 0.0625;
            _sut.Update();
            Assert.AreEqual(1, _reports.Count, "per tick or frame is too often");

            _seconds += 0.1875;
            _control.At = 40;
            _sut.Update();
            Assert.AreEqual(CreatePosition(40, true), _reports[1]);
        }

        [Test]
        public void Update_WhenPlaybackStopsOnItsOwn_ReportsOneStopPosition()
        {
            _sut.Attach(_control);
            _ = _control.Play();
            _sut.HandleCommand(CreateCommand(1, "play"));
            _reports.Clear();

            _control.IsPlaying = false;
            _sut.Update();
            _sut.Update();

            Assert.AreEqual(new[] { CreatePosition(20, false) }, _reports);
        }

        [Test]
        public void Update_WhileStopped_ReportsNothing()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _seconds += 10;
            _sut.Update();

            Assert.IsEmpty(_reports);
        }

        [Test]
        public void Update_BeforeLoaded_DoesNothing()
        {
            _seconds += 10;
            _sut.Update();

            Assert.IsEmpty(_reports);
        }

        [TestCase(ReplayEndReason.Last, "last")]
        [TestCase(ReplayEndReason.Cut, "cut")]
        public void Ended_ReportsEndedOnceThenAStoppedPosition(ReplayEndReason reason, string why)
        {
            _sut.Attach(_control);
            _control.IsPlaying = true;
            _reports.Clear();

            _control.RaiseEnded(reason, 110);
            _control.RaiseEnded(reason, 110);
            _sut.Update();

            Assert.AreEqual(new[] { $"{{\"kind\":\"ended\",\"why\":\"{why}\",\"at\":110}}", CreatePosition(110, false) }, _reports);
        }

        [Test]
        public void Attach_ARunAfterAnEndedOne_ReportsItsOwnEnd()
        {
            _sut.Attach(_control);
            _control.RaiseEnded(ReplayEndReason.Last, 110);
            var second = new FakeReplayControl();
            _sut.Attach(second);
            _reports.Clear();

            second.RaiseEnded(ReplayEndReason.Last, 110);

            Assert.AreEqual(2, _reports.Count);
            StringAssert.StartsWith("{\"kind\":\"ended\"", _reports[0]);
        }

        [Test]
        public void GiveUp_BeforeLoaded_ReportsGaveUpAndIgnoresCommands()
        {
            _sut.HandleCommand(CreateCommand(1, "play"));

            _sut.GiveUp("no file \"x\"");
            _sut.GiveUp("again");
            _sut.HandleCommand(CreateCommand(2, "play"));

            Assert.AreEqual(new[] { "{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":null,\"reason\":\"no file \\\"x\\\"\"}" }, _reports);
        }

        [Test]
        public void Attach_AfterGiveUp_IsIgnored()
        {
            _sut.GiveUp("no file");
            _reports.Clear();

            _sut.Attach(_control);
            _sut.HandleCommand(CreateCommand(1, "play"));

            Assert.IsEmpty(_reports);
            Assert.IsEmpty(_control.Calls);
        }

        [Test]
        public void GiveUp_AfterLoaded_ReportsGaveUpAtTheCurrentTickOnceAndClosesTheRun()
        {
            _sut.Attach(_control);
            _control.IsPlaying = true;
            _control.At = 55;
            _reports.Clear();

            _sut.GiveUp("late");
            _sut.GiveUp("later");
            _seconds += 10;
            _sut.Update();
            _sut.HandleCommand(CreateCommand(1, "play"));

            Assert.AreEqual(new[] { "{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":55,\"reason\":\"late\"}" }, _reports);
        }

        [Test]
        public void GiveUp_AfterTheControllerWasReleased_ReportsTheLastKnownTick()
        {
            _sut.Attach(_control);
            _control.At = 55;
            _sut.Update();
            _control.IsReleased = true;
            _sut.Update();
            _reports.Clear();

            _sut.GiveUp("late");

            Assert.AreEqual(new[] { "{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":55,\"reason\":\"late\"}" }, _reports);
        }

        [Test]
        public void HandleCommand_BeyondTheQueueLimitBeforeLoaded_IsRefused()
        {
            for (var n = 1; n <= 256; n++)
                _sut.HandleCommand(CreateCommand(n, "play"));

            _sut.HandleCommand(CreateCommand(257, "play"));

            Assert.AreEqual(new[] { "{\"kind\":\"refused\",\"n\":257,\"reason\":\"too many commands before loaded\"}" }, _reports);
        }

        [Test]
        public void GiveUp_AfterTheRunEnded_ReportsNothingMore()
        {
            _sut.Attach(_control);
            _control.RaiseEnded(ReplayEndReason.Last, 110);
            _reports.Clear();

            _sut.GiveUp("late");

            Assert.IsEmpty(_reports);
        }

        [Test]
        public void GiveUp_AfterTheRunEndedAndTheControllerWasReleased_ReportsNothingMore()
        {
            _sut.Attach(_control);
            _control.RaiseEnded(ReplayEndReason.Last, 110);
            _control.IsReleased = true;
            _sut.Update();
            _reports.Clear();

            _sut.GiveUp("late");

            Assert.IsEmpty(_reports);
        }

        [Test]
        public void Update_WhenTheControllerIsReleasedWhilePlaying_ReportsOneStoppedPositionThenRefusesCommands()
        {
            _sut.Attach(_control);
            _sut.HandleCommand(CreateCommand(1, "play"));
            _reports.Clear();

            _control.IsReleased = true;
            _seconds += 10;
            _sut.Update();
            _sut.Update();
            _sut.HandleCommand(CreateCommand(2, "stop"));

            Assert.AreEqual(new[] { CreatePosition(20, false), "{\"kind\":\"refused\",\"n\":2,\"reason\":\"the replay is closed\"}" }, _reports);
            Assert.AreEqual(new[] { "play" }, _control.Calls);
        }

        [Test]
        public void Attach_WhenTheControllerIsReleasedDuringAQueuedCommand_RefusesTheRest()
        {
            _sut.HandleCommand(CreateCommand(1, "play"));
            _sut.HandleCommand(CreateCommand(2, "stop"));
            _sut.HandleCommand(CreateCommand(3, "stop"));
            _control.OnPlay = () => _control.IsReleased = true;

            _sut.Attach(_control);

            Assert.AreEqual(new[] { "play" }, _control.Calls);
            Assert.AreEqual(new[]
            {
                "{\"kind\":\"done\",\"n\":1}",
                CreatePosition(20, true),
                CreatePosition(20, false),
                "{\"kind\":\"refused\",\"n\":2,\"reason\":\"the replay is closed\"}",
                "{\"kind\":\"refused\",\"n\":3,\"reason\":\"the replay is closed\"}",
            }, _reports.Skip(2).ToArray());
        }

        [Test]
        public void Update_WhenTheControllerIsReleasedWhileStopped_ReportsNothing()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _control.IsReleased = true;
            _sut.Update();

            Assert.IsEmpty(_reports);
        }

        [Test]
        public void HandleCommand_AfterTheControllerWasReleased_IsRefusedWithoutRunning()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _control.IsReleased = true;
            _sut.HandleCommand(CreateCommand(1, "play"));

            Assert.AreEqual(new[] { "{\"kind\":\"refused\",\"n\":1,\"reason\":\"the replay is closed\"}" }, _reports);
            Assert.IsEmpty(_control.Calls);
        }

        [Test]
        public void Update_WhilePausedAndDrawingChanges_ReportsOnePositionPerChange()
        {
            _control.IsDrawing = false;
            _sut.Attach(_control);
            Assert.AreEqual(CreatePosition(20, false, drawing: false), _reports[1]);
            _reports.Clear();

            _sut.Update();
            _control.IsDrawing = true;
            _sut.Update();
            _sut.Update();

            Assert.AreEqual(new[] { CreatePosition(20, false) }, _reports);
        }

        [Test]
        public void Update_WhilePausedAndTheTickMoves_ReportsThePosition()
        {
            _sut.Attach(_control);
            _reports.Clear();

            _control.At = 30;
            _sut.Update();

            Assert.AreEqual(new[] { CreatePosition(30, false) }, _reports);
        }

        [Test]
        public void HandleCommand_WhenTheControllerThrows_IsRefusedWithTheMessage()
        {
            _sut.Attach(_control);
            _reports.Clear();
            _control.PlayException = new System.InvalidOperationException("boom");
            LogAssert.ignoreFailingMessages = true;
            try
            {
                _sut.HandleCommand(CreateCommand(1, "play"));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
            Assert.AreEqual(new[] { "{\"kind\":\"refused\",\"n\":1,\"reason\":\"boom\"}" }, _reports);
        }

        [Test]
        public void GiveUp_NeverSendsLoaded()
        {
            _sut.GiveUp("no file");

            Assert.IsFalse(_reports.Any(report => report.Contains("\"kind\":\"loaded\"")));
        }
    }
}
