#nullable enable
using System;
using System.Collections.Generic;
using Elympics.Core.Logger;
using Elympics.SnapshotAnalysis;

namespace ElympicsPlayPad.Replay
{
    /// <summary>
    /// The game's side of replay control protocol 3: reports the replay's state to the host page and answers its commands.
    /// Reports leave through the <c>sendReport</c> callback as JSON payloads. Main thread only.
    /// </summary>
    internal sealed class ReplayProtocolHost : IDisposable
    {
        private const double PositionIntervalSeconds = 0.25;
        private const int MaxQueuedCommands = 256;
        private const string ReleasedReason = "the replay is closed";
        private const string QueueFullReason = "too many commands before loaded";

        private readonly Action<string> _sendReport;
        private readonly Func<double> _getSeconds;
        private readonly ReplayReportWriter _writer = new();
        private readonly List<ReplayCommand> _queuedCommands = new();
        private readonly LoggerConfig _logger = ElympicsLogger.WithPlayPadSdkService().WithClass(typeof(ReplayProtocolHost));

        private IReplayControl? _control;
        private bool _isLoaded;
        private bool _isClosed;
        private bool _hasEnded;
        private double _lastPositionSeconds;
        private long _reportedAt;
        private long? _lastKnownAt;
        private bool _reportedPlaying;
        private bool _reportedDrawing;
        private bool _isReleased;
        private double _reportedSpeed;

        /// <param name="sendReport">Gets the JSON payload of each report.</param>
        /// <param name="getSeconds">Real time in seconds, for the position stream.</param>
        public ReplayProtocolHost(Action<string> sendReport, Func<double> getSeconds)
        {
            _sendReport = sendReport;
            _getSeconds = getSeconds;
        }

        /// <summary>Starts a run: reports <c>loaded</c> and the opening position, then answers the commands that arrived meanwhile.</summary>
        public void Attach(IReplayControl control)
        {
            if (_isClosed)
            {
                _logger.WithMethodName().LogWarning("Ignoring a replay launch: the run was already given up.");
                return;
            }
            Detach();
            _control = control;
            _isLoaded = true;
            _isReleased = false;
            _hasEnded = false;
            control.Ended += OnEnded;
            _sendReport(_writer.WriteLoaded(control));
            SendPosition(false);
            var queued = _queuedCommands.ToArray();
            _queuedCommands.Clear();
            foreach (var command in queued)
            {
                if (_control == null)
                    _sendReport(_writer.WriteRefused(command.N, ReleasedReason));
                else
                    Execute(command);
            }
        }

        /// <summary>
        /// Ends the host's run with <c>gave-up</c>, once, and for good: a later <see cref="Attach"/> is ignored, because after <c>ended gave-up</c>
        /// the page treats the run as closed and a handshake session has one launch. After <c>loaded</c> it reports the tick the run stopped at.
        /// It sends nothing if the run already ended.
        /// </summary>
        public void GiveUp(string reason)
        {
            if (_isClosed)
                return;
            _isClosed = true;
            _queuedCommands.Clear();
            _logger.WithMethodName().LogWarning($"Giving up the replay: {reason}");
            var alreadyEnded = _hasEnded;
            var at = _control != null && _isLoaded ? _control.At : _lastKnownAt;
            Detach();
            if (!alreadyEnded)
                _sendReport(_writer.WriteGaveUp(reason, at));
        }

        /// <summary>Handles the <c>message</c> of a <c>ReplayCommand</c> web event.</summary>
        public void HandleCommand(string? json)
        {
            if (_isClosed)
                return;
            if (!ReplayCommandParser.TryParse(json, out var command, out var error))
            {
                _logger.WithMethodName().LogWarning($"Ignoring a replay command: {error}.");
                return;
            }
            if (_isReleased)
            {
                _sendReport(_writer.WriteRefused(command.N, ReleasedReason));
                return;
            }
            if (!_isLoaded)
            {
                if (_queuedCommands.Count < MaxQueuedCommands)
                    _queuedCommands.Add(command);
                else
                    _sendReport(_writer.WriteRefused(command.N, QueueFullReason));
                return;
            }
            Execute(command);
        }

        /// <summary>Call every frame: sends the position every 250 ms of real time while playing; while not playing, once after each change of tick or drawing state (the stop included).</summary>
        public void Update()
        {
            if (_control == null || !_isLoaded)
                return;
            if (_control.IsReleased)
            {
                ReleaseRun();
                return;
            }
            if (_control.IsPlaying)
            {
                if (_getSeconds() - _lastPositionSeconds >= PositionIntervalSeconds)
                    SendPosition(false);
            }
            else if (_reportedPlaying || _control.IsDrawing != _reportedDrawing || _control.At != _reportedAt)
                SendPosition(false);
        }

        public void Dispose() => Detach();

        private void Detach()
        {
            if (_control != null)
                _control.Ended -= OnEnded;
            _control = null;
            _isLoaded = false;
        }

        private void Execute(ReplayCommand command)
        {
            var control = _control!;
            if (control.IsReleased)
            {
                ReleaseRun();
                _sendReport(_writer.WriteRefused(command.N, ReleasedReason));
                return;
            }
            var reason = TryRun(control, command);
            if (reason != null)
            {
                _sendReport(_writer.WriteRefused(command.N, reason));
                return;
            }
            _sendReport(_writer.WriteDone(command.N));
            var moved = control.ConsumeMoved();
            if (moved || control.At != _reportedAt || control.IsPlaying != _reportedPlaying || control.Speed != _reportedSpeed)
                SendPosition(moved);
        }

        private string? TryRun(IReplayControl control, ReplayCommand command)
        {
            try
            {
                return Run(control, command);
            }
            catch (Exception e)
            {
                _logger.WithMethodName().LogException(e);
                return e.Message;
            }
        }

        private void ReleaseRun()
        {
            if (_reportedPlaying)
                SendPosition(false, true);
            Detach();
            _isReleased = true;
        }

        private static string? Run(IReplayControl control, ReplayCommand command)
        {
            return command.Kind switch
            {
                "play" => control.Play(),
                "stop" => control.Stop(),
                "speed" => command.Speed == ReplayValueKind.Number
                                        ? control.SetSpeed(command.SpeedValue)
                                        : "speed must be a number",
                "move" => RunMove(control, command),
                _ => $"unknown command kind \"{command.Kind}\"",
            };
        }

        private static string? RunMove(IReplayControl control, ReplayCommand command)
        {
            var hasTo = command.To != ReplayValueKind.Absent;
            var hasProgress = command.Progress != ReplayValueKind.Absent;
            if (hasTo == hasProgress)
                return "move needs exactly one of to and progress";
            if (hasProgress)
                return command.Progress == ReplayValueKind.Number
                    ? control.MoveToProgress(command.ProgressValue)
                    : "progress must be a number";
            if (command.To != ReplayValueKind.Number)
                return "to must be a number";
            var to = command.ToValue;
            if (Math.Floor(to) != to || Math.Abs(to) > ReplayCommandParser.MaxSafeInteger)
                return "to must be a whole tick number";
            return control.MoveTo((long)to);
        }

        private void OnEnded(ReplayEndReason reason, long at)
        {
            if (_hasEnded || _control == null)
                return;
            _hasEnded = true;
            _sendReport(_writer.WriteEnded(reason, at));
            SendPosition(false);
        }

        private void SendPosition(bool moved, bool forceStopped = false)
        {
            var control = _control!;
            _sendReport(_writer.WritePosition(control, moved, forceStopped));
            _lastPositionSeconds = _getSeconds();
            _reportedAt = control.At;
            _lastKnownAt = control.At;
            _reportedPlaying = !forceStopped && control.IsPlaying;
            _reportedSpeed = control.Speed;
            _reportedDrawing = control.IsDrawing;
        }
    }
}
