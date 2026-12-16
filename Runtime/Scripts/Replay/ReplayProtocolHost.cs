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
        private bool _reportedPlaying;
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
            Detach();
            _control = control;
            _isLoaded = true;
            _isClosed = false;
            _hasEnded = false;
            control.Ended += OnEnded;
            _sendReport(_writer.WriteLoaded(control));
            SendPosition(false);
            var queued = _queuedCommands.ToArray();
            _queuedCommands.Clear();
            foreach (var command in queued)
                Execute(command);
        }

        /// <summary>Ends the run before it began. Ignored once <c>loaded</c> went out.</summary>
        public void GiveUp(string reason)
        {
            if (_isLoaded || _isClosed)
                return;
            _isClosed = true;
            _queuedCommands.Clear();
            _logger.WithMethodName().LogWarning($"Giving up the replay: {reason}");
            _sendReport(_writer.WriteGaveUp(reason));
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
            if (!_isLoaded)
            {
                if (_queuedCommands.Count < MaxQueuedCommands)
                    _queuedCommands.Add(command);
                return;
            }
            Execute(command);
        }

        /// <summary>Call every frame: sends the position every 250 ms of real time while playing, and once when playback has stopped.</summary>
        public void Update()
        {
            if (_control == null || !_isLoaded)
                return;
            if (_control.IsPlaying)
            {
                if (_getSeconds() - _lastPositionSeconds >= PositionIntervalSeconds)
                    SendPosition(false);
            }
            else if (_reportedPlaying)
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
            var reason = Run(control, command);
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
            if (Math.Floor(to) != to || Math.Abs(to) > 9007199254740991d)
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

        private void SendPosition(bool moved)
        {
            var control = _control!;
            _sendReport(_writer.WritePosition(control, moved));
            _lastPositionSeconds = _getSeconds();
            _reportedAt = control.At;
            _reportedPlaying = control.IsPlaying;
            _reportedSpeed = control.Speed;
        }
    }
}
