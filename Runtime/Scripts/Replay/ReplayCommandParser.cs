#nullable enable
using System;
using System.Globalization;
using System.Text;

namespace ElympicsPlayPad.Replay
{
    /// <summary>The kind of value a key holds in a command.</summary>
    internal enum ReplayValueKind
    {
        Absent,
        Number,
        /// <summary>A string, boolean, null, object or array.</summary>
        Other,
    }

    /// <summary>A parsed <c>ReplayCommand</c> message. Only <see cref="N"/> and <see cref="Kind"/> are checked here, the rest by the host.</summary>
    internal readonly struct ReplayCommand
    {
        public long N { get; }
        /// <summary>Null when <c>kind</c> is missing or isn't a string.</summary>
        public string? Kind { get; }
        public ReplayValueKind To { get; }
        public double ToValue { get; }
        public ReplayValueKind Speed { get; }
        public double SpeedValue { get; }
        public ReplayValueKind Progress { get; }
        public double ProgressValue { get; }

        public ReplayCommand(long n, string? kind, ReplayValueKind to, double toValue, ReplayValueKind speed, double speedValue, ReplayValueKind progress, double progressValue)
        {
            N = n;
            Kind = kind;
            To = to;
            ToValue = toValue;
            Speed = speed;
            SpeedValue = speedValue;
            Progress = progress;
            ProgressValue = progressValue;
        }
    }

    /// <summary>
    /// Reads <c>{n, kind, to?, speed?, progress?}</c>. JsonUtility can't tell an absent key from a zero or a whole number from a fraction,
    /// and the protocol cares about both, so this scans the one flat object itself.
    /// </summary>
    internal static class ReplayCommandParser
    {
        internal const double MaxSafeInteger = 9007199254740991d;

        /// <summary>False when the text isn't an object or <c>n</c> isn't a whole number of at least 1: there is nothing to answer then.</summary>
        public static bool TryParse(string? json, out ReplayCommand command, out string error)
        {
            command = default;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "the command is empty";
                return false;
            }

            var position = 0;
            var nKind = ReplayValueKind.Absent;
            var nValue = 0d;
            string? kind = null;
            var toKind = ReplayValueKind.Absent;
            var toValue = 0d;
            var speedKind = ReplayValueKind.Absent;
            var speedValue = 0d;
            var progressKind = ReplayValueKind.Absent;
            var progressValue = 0d;

            SkipWhitespace(json, ref position);
            if (!Consume(json, ref position, '{'))
            {
                error = "the command is not a JSON object";
                return false;
            }
            SkipWhitespace(json, ref position);
            if (!Consume(json, ref position, '}'))
            {
                while (true)
                {
                    SkipWhitespace(json, ref position);
                    if (!TryReadString(json, ref position, out var key))
                    {
                        error = "the command is not valid JSON";
                        return false;
                    }
                    SkipWhitespace(json, ref position);
                    if (!Consume(json, ref position, ':'))
                    {
                        error = "the command is not valid JSON";
                        return false;
                    }
                    SkipWhitespace(json, ref position);
                    if (!TryReadValue(json, ref position, out var valueKind, out var number, out var text))
                    {
                        error = "the command is not valid JSON";
                        return false;
                    }
                    switch (key)
                    {
                        case "n":
                            nKind = valueKind;
                            nValue = number;
                            break;
                        case "kind":
                            kind = text;
                            break;
                        case "to":
                            toKind = valueKind;
                            toValue = number;
                            break;
                        case "speed":
                            speedKind = valueKind;
                            speedValue = number;
                            break;
                        case "progress":
                            progressKind = valueKind;
                            progressValue = number;
                            break;
                        default:
                            break;
                    }
                    SkipWhitespace(json, ref position);
                    if (Consume(json, ref position, ','))
                        continue;
                    if (Consume(json, ref position, '}'))
                        break;
                    error = "the command is not valid JSON";
                    return false;
                }
            }

            if (nKind != ReplayValueKind.Number || nValue < 1 || nValue > MaxSafeInteger || Math.Floor(nValue) != nValue)
            {
                error = "n is not a whole number of at least 1";
                return false;
            }
            command = new ReplayCommand((long)nValue, kind, toKind, toValue, speedKind, speedValue, progressKind, progressValue);
            return true;
        }

        private static void SkipWhitespace(string text, ref int position)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
                ++position;
        }

        private static bool Consume(string text, ref int position, char expected)
        {
            if (position >= text.Length || text[position] != expected)
                return false;
            ++position;
            return true;
        }

        private static bool TryReadValue(string text, ref int position, out ReplayValueKind kind, out double number, out string? stringValue)
        {
            kind = ReplayValueKind.Other;
            number = 0;
            stringValue = null;
            if (position >= text.Length)
                return false;
            var c = text[position];
            if (c == '"')
                return TryReadString(text, ref position, out stringValue);
            if (c is '{' or '[')
                return TrySkipNested(text, ref position);
            var start = position;
            while (position < text.Length && text[position] != ',' && text[position] != '}' && text[position] != ']' && !char.IsWhiteSpace(text[position]))
                ++position;
            if (position == start)
                return false;
            var token = text[start..position];
            if (token is "true" or "false" or "null")
                return true;
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || double.IsNaN(number) || double.IsInfinity(number))
                return false;
            kind = ReplayValueKind.Number;
            return true;
        }

        private static bool TrySkipNested(string text, ref int position)
        {
            var depth = 0;
            while (position < text.Length)
            {
                var c = text[position];
                if (c == '"')
                {
                    if (!TryReadString(text, ref position, out _))
                        return false;
                    continue;
                }
                ++position;
                if (c is '{' or '[')
                    ++depth;
                else if (c is '}' or ']' && --depth == 0)
                    return true;
            }
            return false;
        }

        private static bool TryReadString(string text, ref int position, out string value)
        {
            value = string.Empty;
            if (!Consume(text, ref position, '"'))
                return false;
            StringBuilder? builder = null;
            var start = position;
            while (position < text.Length)
            {
                var c = text[position];
                if (c == '"')
                {
                    value = builder == null ? text[start..position] : builder.Append(text, start, position - start).ToString();
                    ++position;
                    return true;
                }
                if (c != '\\')
                {
                    ++position;
                    continue;
                }
                builder ??= new StringBuilder();
                _ = builder.Append(text, start, position - start);
                ++position;
                if (position >= text.Length)
                    return false;
                var escaped = text[position];
                switch (escaped)
                {
                    case 'n':
                        _ = builder.Append('\n');
                        break;
                    case 'r':
                        _ = builder.Append('\r');
                        break;
                    case 't':
                        _ = builder.Append('\t');
                        break;
                    case 'b':
                        _ = builder.Append('\b');
                        break;
                    case 'f':
                        _ = builder.Append('\f');
                        break;
                    case 'u':
                        if (position + 4 >= text.Length || !int.TryParse(text.AsSpan(position + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            return false;
                        _ = builder.Append((char)code);
                        position += 4;
                        break;
                    default:
                        _ = builder.Append(escaped);
                        break;
                }
                ++position;
                start = position;
            }
            return false;
        }
    }
}
