#nullable enable
using System;
using Elympics.SnapshotAnalysis;

namespace ElympicsPlayPad.Replay
{
    /// <summary>What <see cref="ReplayProtocolHost"/> needs from the SDK's replay controller. A seam, so tests can drive a fake.</summary>
    internal interface IReplayControl
    {
        long FirstTick { get; }
        long LastTick { get; }
        long? CutTick { get; }
        long? MarkTick { get; }
        double TickMs { get; }
        double FirstProgress { get; }
        ReplayFacts Facts { get; }

        long At { get; }
        bool IsPlaying { get; }
        double Speed { get; }
        bool IsDrawing { get; }
        double Progress { get; }

        /// <summary>True once the SDK dropped the controller (the match was torn down). It reports nothing then.</summary>
        bool IsReleased { get; }

        /// <summary>Raised each time playback reaches the end; the host forwards only the first. Playback has stopped by then.</summary>
        event Action<ReplayEndReason, long>? Ended;

        /// <remarks>Each command returns null when done, else the reason it was refused.</remarks>
        string? Play();
        string? Stop();
        string? SetSpeed(double speed);
        string? MoveTo(long tick);
        string? MoveToProgress(double progress);

        /// <summary>True once after each move that ran.</summary>
        bool ConsumeMoved();
    }

    internal sealed class ReplayControlAdapter : IReplayControl
    {
        private readonly ReplayController _controller;

        public ReplayControlAdapter(ReplayController controller) => _controller = controller;

        public long FirstTick => _controller.FirstTick;
        public long LastTick => _controller.LastTick;
        public long? CutTick => _controller.CutTick;
        public long? MarkTick => _controller.MarkTick;
        public double TickMs => _controller.TickMs;
        public double FirstProgress => _controller.FirstProgress;
        public ReplayFacts Facts => _controller.Facts;
        public long At => _controller.At;
        public bool IsPlaying => _controller.IsPlaying;
        public double Speed => _controller.Speed;
        public bool IsDrawing => _controller.IsDrawing;
        public double Progress => _controller.Progress;
        public bool IsReleased => ReplayController.Current != _controller;

        public event Action<ReplayEndReason, long>? Ended
        {
            add => _controller.Ended += value;
            remove => _controller.Ended -= value;
        }

        public string? Play() => _controller.Play();
        public string? Stop() => _controller.Stop();
        public string? SetSpeed(double speed) => _controller.SetSpeed(speed);
        public string? MoveTo(long tick) => _controller.MoveTo(tick);
        public string? MoveToProgress(double progress) => _controller.MoveToProgress(progress);
        public bool ConsumeMoved() => _controller.ConsumeMoved();
    }
}
