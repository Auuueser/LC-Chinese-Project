using System;
using System.Text;

namespace V81TestChn;

internal static partial class TranslationService
{
    internal static class WeightUnitTranslator
    {
        public static bool CanHandleCheap(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var stripped = StripRichTextTagsCheap(source).Trim();
            if (stripped.Equals("lb", StringComparison.OrdinalIgnoreCase) ||
                stripped.Equals("lbs", StringComparison.OrdinalIgnoreCase) ||
                stripped.Equals("kg", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var unitLength = stripped.EndsWith("lbs", StringComparison.OrdinalIgnoreCase)
                ? 3
                : stripped.EndsWith("lb", StringComparison.OrdinalIgnoreCase) ||
                  stripped.EndsWith("kg", StringComparison.OrdinalIgnoreCase)
                    ? 2
                    : 0;
            if (unitLength == 0)
            {
                return false;
            }

            var number = stripped[..^unitLength].Trim();
            return LooksLikeSimpleNumber(number);
        }

        public static bool Translate(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrEmpty(source) || !CanHandleCheap(source))
            {
                return false;
            }

            translated = Normalize(source);
            return !string.Equals(translated, source, StringComparison.Ordinal);
        }

        public static string Normalize(string? source)
        {
            if (string.IsNullOrEmpty(source))
            {
                return source ?? string.Empty;
            }

            StringBuilder? builder = null;
            for (var i = 0; i < source.Length;)
            {
                if (TryGetUnitReplacement(source, i, out var unitLength, out var replacement) &&
                    !HasAsciiLetterBefore(source, i) &&
                    !HasAsciiLetterAfter(source, i + unitLength - 1))
                {
                    builder ??= new StringBuilder(source.Length);
                    if (builder.Length == 0 && i > 0)
                    {
                        builder.Append(source, 0, i);
                    }

                    builder.Append(replacement);
                    i += unitLength;
                    continue;
                }

                builder?.Append(source[i]);
                i++;
            }

            return builder == null ? source : builder.ToString();
        }

        private static bool TryGetUnitReplacement(string source, int index, out int unitLength, out string replacement)
        {
            unitLength = 0;
            replacement = string.Empty;
            if (index + 1 >= source.Length)
            {
                return false;
            }

            var first = source[index];
            var second = source[index + 1];
            if ((first == 'l' || first == 'L') && (second == 'b' || second == 'B'))
            {
                if (index + 2 < source.Length && (source[index + 2] == 's' || source[index + 2] == 'S'))
                {
                    unitLength = 3;
                }
                else
                {
                    unitLength = 2;
                }

                replacement = "\u78c5";
                return true;
            }

            if ((first == 'k' || first == 'K') && (second == 'g' || second == 'G'))
            {
                unitLength = 2;
                replacement = "\u5343\u514b";
                return true;
            }

            return false;
        }

        private static bool LooksLikeSimpleNumber(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var sawDigit = false;
            var sawDot = false;
            for (var i = 0; i < value.Length; i++)
            {
                var ch = value[i];
                if ((ch == '+' || ch == '-') && i == 0)
                {
                    continue;
                }

                if (ch == '.' && !sawDot)
                {
                    sawDot = true;
                    continue;
                }

                if (!char.IsDigit(ch))
                {
                    return false;
                }

                sawDigit = true;
            }

            return sawDigit;
        }
    }
}
