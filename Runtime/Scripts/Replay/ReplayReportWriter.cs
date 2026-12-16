#nullable enable
using System.Globalization;
using System.Text;
using Elympics.SnapshotAnalysis;

namespace ElympicsPlayPad.Replay
{
    /// <summary>
    /// Builds the JSON payloads of replay control protocol 3 reports by hand, because JsonUtility can't write a null,
    /// omit a field, or write a tick as a whole number. One reused buffer; main thread only.
    /// </summary>
    internal sealed class ReplayReportWriter
    {
        internal const int ProtocolVersion = 3;

        private readonly StringBuilder _builder = new(512);

        public string WriteLoaded(IReplayControl control)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"loaded\",\"version\":").Append(ProtocolVersion)
                .Append(",\"unit\":\"tick\",\"commands\":[\"play\",\"stop\",\"move\",\"speed\"],\"first\":");
            AppendInteger(control.FirstTick);
            _ = _builder.Append(",\"last\":");
            AppendInteger(control.LastTick);
            _ = _builder.Append(",\"mark\":");
            AppendNullableInteger(control.MarkTick);
            _ = _builder.Append(",\"cut\":");
            AppendNullableInteger(control.CutTick);
            _ = _builder.Append(",\"tickMs\":");
            AppendNumber(control.TickMs);
            _ = _builder.Append(",\"facts\":{\"gameId\":");
            AppendString(control.Facts.GameId);
            _ = _builder.Append(",\"matchId\":");
            AppendString(control.Facts.MatchId);
            _ = _builder.Append(",\"versionId\":");
            AppendString(control.Facts.VersionId);
            _ = _builder.Append(",\"versionName\":");
            AppendString(control.Facts.VersionName);
            _ = _builder.Append(",\"shownUserId\":");
            AppendString(control.Facts.ShownUserId);
            _ = _builder.Append("},\"firstProgress\":");
            AppendNumber(control.FirstProgress);
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        /// <param name="moved">Written only as <c>true</c>: a move ran since the last position.</param>
        public string WritePosition(IReplayControl control, bool moved, bool forceStopped = false)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"position\",\"at\":");
            AppendInteger(control.At);
            _ = _builder.Append(",\"playing\":").Append(!forceStopped && control.IsPlaying ? "true" : "false")
                .Append(",\"speed\":");
            AppendNumber(control.Speed);
            _ = _builder.Append(",\"drawing\":").Append(control.IsDrawing ? "true" : "false")
                .Append(",\"progress\":");
            AppendNumber(control.Progress);
            if (moved)
                _ = _builder.Append(",\"moved\":true");
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        public string WriteDone(long n)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"done\",\"n\":");
            AppendInteger(n);
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        public string WriteRefused(long n, string reason)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"refused\",\"n\":");
            AppendInteger(n);
            _ = _builder.Append(",\"reason\":");
            AppendString(reason);
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        public string WriteEnded(ReplayEndReason reason, long at)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"ended\",\"why\":\"").Append(reason == ReplayEndReason.Cut ? "cut" : "last").Append("\",\"at\":");
            AppendInteger(at);
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        public string WriteGaveUp(string reason, long? at = null)
        {
            _ = _builder.Clear();
            _ = _builder.Append("{\"kind\":\"ended\",\"why\":\"gave-up\",\"at\":");
            AppendNullableInteger(at);
            _ = _builder.Append(",\"reason\":");
            AppendString(reason);
            _ = _builder.Append('}');
            return _builder.ToString();
        }

        private void AppendInteger(long value) => _builder.Append(value.ToString(CultureInfo.InvariantCulture));

        private void AppendNullableInteger(long? value)
        {
            if (value is { } integer)
                AppendInteger(integer);
            else
                _ = _builder.Append("null");
        }

        /// <summary>A JSON number: invariant culture, and 0 for NaN or infinity, which JSON can't hold.</summary>
        private void AppendNumber(double value) =>
            _builder.Append(double.IsNaN(value) || double.IsInfinity(value) ? "0" : value.ToString("R", CultureInfo.InvariantCulture));

        private void AppendString(string? text)
        {
            _ = _builder.Append('"');
            if (text != null)
            {
                foreach (var c in text)
                {
                    _ = c switch
                    {
                        '"' => _builder.Append("\\\""),
                        '\\' => _builder.Append("\\\\"),
                        '\n' => _builder.Append("\\n"),
                        '\r' => _builder.Append("\\r"),
                        '\t' => _builder.Append("\\t"),
                        < ' ' => _builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                        _ => _builder.Append(c),
                    };
                }
            }
            _ = _builder.Append('"');
        }
    }
}
