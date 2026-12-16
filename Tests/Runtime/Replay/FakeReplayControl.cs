#nullable enable
using System;
using System.Collections.Generic;
using Elympics.SnapshotAnalysis;
using ElympicsPlayPad.Replay;

namespace ElympicsPlayPad.Tests.Replay
{
    /// <summary>A scriptable stand-in for the SDK's replay controller: records the calls and lets a test set what it reports.</summary>
    internal sealed class FakeReplayControl : IReplayControl
    {
        public long FirstTick { get; set; } = 10;
        public long LastTick { get; set; } = 110;
        public long? CutTick { get; set; }
        public long? MarkTick { get; set; } = 20;
        public double TickMs { get; set; } = 1000d / 60d;
        public double FirstProgress { get; set; } = -0.125;
        public ReplayFacts Facts { get; set; } = new("game-1", "match-1", "", "1.2.3", "00000000-0000-0000-0000-000000000001");

        public long At { get; set; } = 20;
        public bool IsPlaying { get; set; }
        public double Speed { get; set; } = 1;
        public bool IsDrawing { get; set; } = true;
        public double Progress { get; set; }
        public bool IsReleased { get; set; }
        public Exception? PlayException { get; set; }
        public Action? OnPlay { get; set; }

        public string? PlayRefusal { get; set; }
        public string? MoveRefusal { get; set; }
        public bool HasMoved { get; set; }
        public List<string> Calls { get; } = new();

        public event Action<ReplayEndReason, long>? Ended;

        public string? Play()
        {
            Calls.Add("play");
            OnPlay?.Invoke();
            if (PlayException != null)
                throw PlayException;
            if (PlayRefusal != null)
                return PlayRefusal;
            IsPlaying = true;
            return null;
        }

        public string? Stop()
        {
            Calls.Add("stop");
            IsPlaying = false;
            return null;
        }

        public string? SetSpeed(double speed)
        {
            Calls.Add(FormattableString.Invariant($"speed {speed}"));
            Speed = speed;
            return null;
        }

        public string? MoveTo(long tick)
        {
            Calls.Add($"moveTo {tick}");
            if (MoveRefusal != null)
                return MoveRefusal;
            At = tick;
            HasMoved = true;
            return null;
        }

        public string? MoveToProgress(double progress)
        {
            Calls.Add(FormattableString.Invariant($"moveToProgress {progress}"));
            if (MoveRefusal != null)
                return MoveRefusal;
            At = FirstTick + (long)(progress * 100);
            HasMoved = true;
            return null;
        }

        public bool ConsumeMoved()
        {
            var moved = HasMoved;
            HasMoved = false;
            return moved;
        }

        public void RaiseEnded(ReplayEndReason reason, long at)
        {
            IsPlaying = false;
            At = at;
            Ended?.Invoke(reason, at);
        }
    }
}
