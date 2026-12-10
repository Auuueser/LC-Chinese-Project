using System;
using System.Text;

namespace V81TestChn;

internal static partial class TranslationService
{
    internal static class PlanetInfoDynamicTranslator
    {
        public static bool CanHandleCheap(string? source) => LooksLikePlanetInfoTextCheap(source);

        public static bool Translate(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            return !string.IsNullOrWhiteSpace(source) && TranslateLineCore(source, allowStandaloneRiskLevel: true, out translated);
        }

        public static bool TranslateFast(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source) || !CanHandleCheap(source))
            {
                return false;
            }

            var newlineIndex = source.IndexOf('\n');
            if (newlineIndex < 0)
            {
                return TranslateLineFast(source, out translated);
            }

            var changed = false;
            var builder = new StringBuilder(source.Length + 16);
            var start = 0;
            while (start <= source.Length)
            {
                var nextNewline = source.IndexOf('\n', start);
                var end = nextNewline < 0 ? source.Length : nextNewline;
                var line = source[start..end];
                var hasCarriageReturn = line.EndsWith("\r", StringComparison.Ordinal);
                var content = hasCarriageReturn ? line[..^1] : line;
                if (TranslateLineFast(content, out var rewrittenLine))
                {
                    builder.Append(rewrittenLine);
                    if (hasCarriageReturn)
                    {
                        builder.Append('\r');
                    }

                    changed = true;
                }
                else
                {
                    builder.Append(line);
                }

                if (nextNewline < 0)
                {
                    break;
                }

                builder.Append('\n');
                start = nextNewline + 1;
            }

            if (!changed)
            {
                return false;
            }

            translated = builder.ToString();
            return true;
        }

        public static bool TranslateLine(string source, out string translated)
        {
            return TranslateLineCore(source, allowStandaloneRiskLevel: false, out translated);
        }

        private static bool TranslateLineCore(string source, bool allowStandaloneRiskLevel, out string translated)
        {
            translated = source;
            var trimmed = StripRichTextTags(source).Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }

            if (TryTranslateRiskLevelText(trimmed, allowStandaloneRiskLevel, out var riskLevel))
            {
                var leadingLength = source.Length - source.TrimStart().Length;
                translated = (leadingLength > 0 ? source[..leadingLength] : string.Empty) + riskLevel;
                return true;
            }
            if (TryTranslateAuthoredField(trimmed, out var field))
            {
                translated = source[..(source.Length - source.TrimStart().Length)] + field;
                return true;
            }

            foreach (var (englishLabel, chineseLabel, translateValue) in new[]
                     {
                         ("CELESTIAL BODY:", "\u5929\u4f53\uff1a", false),
                         ("CELESTIAL_BODY:", "\u5929\u4f53\uff1a", false),
                         ("\u5929\u4f53:", "\u5929\u4f53\uff1a", false),
                         ("\u5929\u4f53\uff1a", "\u5929\u4f53\uff1a", false),
                         ("POPULATION:", "\u4eba\u53e3\uff1a", true),
                         ("\u4eba\u53e3:", "\u4eba\u53e3\uff1a", true),
                         ("\u4eba\u53e3\uff1a", "\u4eba\u53e3\uff1a", true),
                         ("CONDITIONS:", "\u73af\u5883\uff1a", true),
                         ("\u73af\u5883:", "\u73af\u5883\uff1a", true),
                         ("\u73af\u5883\uff1a", "\u73af\u5883\uff1a", true),
                         ("FAUNA:", "\u751f\u6001\uff1a", true),
                         ("\u751f\u6001:", "\u751f\u6001\uff1a", true),
                         ("\u751f\u6001\uff1a", "\u751f\u6001\uff1a", true)
                     })
            {
                if (!trimmed.StartsWith(englishLabel, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = trimmed[englishLabel.Length..].Trim();
                translated = value.Length == 0
                    ? chineseLabel
                    : $"{chineseLabel}{(translateValue ? TranslateKnownValue(value) : FormatDestination(value, bilingual: false))}";
                return true;
            }

            if (!allowStandaloneRiskLevel && !CanHandleCheap(trimmed)) return false;
            var knownValue = TranslateKnownValueFast(trimmed);
            if (!string.Equals(knownValue, trimmed, StringComparison.Ordinal))
            {
                var leadingLength = source.Length - source.TrimStart().Length;
                translated = leadingLength > 0 ? source[..leadingLength] + knownValue : knownValue;
                return true;
            }

            return false;
        }

        public static string TranslateKnownValue(string value)
        {
            var known = TranslateKnownValueFast(value);
            if (!string.Equals(known, value, StringComparison.Ordinal)) return known;
            if (TryTranslateRegex(value, out var regex) &&
                !string.Equals(regex, value, StringComparison.Ordinal))
            {
                return SanitizeTranslatedText(regex);
            }

            if (TryTranslateKnownPlanetName(value, out var planetName))
            {
                return planetName;
            }

            return value;
        }

        private static bool TranslateLineFast(string source, out string translated)
        {
            translated = source;
            var leadingLength = source.Length - source.TrimStart().Length;
            var leading = leadingLength > 0 ? source[..leadingLength] : string.Empty;
            var trimmed = StripRichTextTagsCheap(source).Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }

            if (TryTranslateRiskLevelText(trimmed, allowStandaloneRiskLevel: false, out var riskLevel))
            {
                translated = leading + riskLevel;
                return true;
            }
            if (TryTranslateAuthoredField(trimmed, out var field))
            {
                translated = leading + field;
                return true;
            }

            var rewritten = source;
            var matched =
                TryRewrite("CELESTIAL BODY:", "\u5929\u4f53\uff1a", translateValue: false) ||
                TryRewrite("CELESTIAL_BODY:", "\u5929\u4f53\uff1a", translateValue: false) ||
                TryRewrite("\u5929\u4f53:", "\u5929\u4f53\uff1a", translateValue: false) ||
                TryRewrite("\u5929\u4f53\uff1a", "\u5929\u4f53\uff1a", translateValue: false) ||
                TryRewrite("POPULATION:", "\u4eba\u53e3\uff1a", translateValue: true) ||
                TryRewrite("\u4eba\u53e3:", "\u4eba\u53e3\uff1a", translateValue: true) ||
                TryRewrite("\u4eba\u53e3\uff1a", "\u4eba\u53e3\uff1a", translateValue: true) ||
                TryRewrite("CONDITIONS:", "\u73af\u5883\uff1a", translateValue: true) ||
                TryRewrite("\u73af\u5883:", "\u73af\u5883\uff1a", translateValue: true) ||
                TryRewrite("\u73af\u5883\uff1a", "\u73af\u5883\uff1a", translateValue: true) ||
                TryRewrite("FAUNA:", "\u751f\u6001\uff1a", translateValue: true) ||
                TryRewrite("\u751f\u6001:", "\u751f\u6001\uff1a", translateValue: true) ||
                TryRewrite("\u751f\u6001\uff1a", "\u751f\u6001\uff1a", translateValue: true);
            if (!matched && TryTranslateKnownValueFastLine())
            {
                translated = rewritten;
                return true;
            }

            translated = rewritten;
            return matched;

            bool TryTranslateKnownValueFastLine()
            {
                var value = TranslateKnownValueFast(trimmed);
                if (string.Equals(value, trimmed, StringComparison.Ordinal))
                {
                    return false;
                }

                rewritten = leading + value;
                return true;
            }

            bool TryRewrite(string label, string localizedLabel, bool translateValue)
            {
                if (!trimmed.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var value = trimmed[label.Length..].Trim();
                rewritten = value.Length == 0
                    ? leading + localizedLabel
                    : leading + localizedLabel + (translateValue ? TranslateKnownValueFast(value) : FormatDestination(value, bilingual: false));
                return true;
            }
        }

        private static string TranslateKnownValueFast(string value)
        {
            // Normalize the game's few alternate spellings to the same dictionary key.
            var key = NormalizeLoose(value) switch
            {
                "Where the Company resides" or "Where the Company resices" or "Where the Company resices." => "Where the Company resides.",
                "Ecosystem supports territorial behavior." => "Ecosystem supports territorial behaviour.",
                "保险柜" => "Safe",
                var normalized => normalized
            };
            return TryTranslateContextualExact("planet.info", key, out var translated) ? translated : value;
        }

        internal static bool TryTranslateAuthoredField(string line, out string translated)
        {
            translated = line;
            return (line.StartsWith("CONDITIONS:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("FAUNA:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("POPULATION:", StringComparison.OrdinalIgnoreCase)) &&
                   TryTranslateFastExact(line, out translated);
        }
        private static bool TryTranslateRiskLevelText(string text, bool allowStandaloneRiskLevel, out string translated)
        {
            translated = text;
            foreach (var label in new[]
                     {
                         "HAZARD LEVEL:",
                         "Hazard level:",
                         "RISK LEVEL:",
                         "Risk level:",
                         "\u5371\u9669\u7b49\u7ea7:",
                         "\u5371\u9669\u7b49\u7ea7\uff1a",
                         "\u98ce\u9669\u7ea7\u522b:",
                         "\u98ce\u9669\u7ea7\u522b\uff1a"
                     })
            {
                if (!text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = text[label.Length..].Trim();
                translated = value.Length == 0
                    ? "\u5371\u9669\u7b49\u7ea7\uff1a"
                    : "\u5371\u9669\u7b49\u7ea7\uff1a" + FormatRiskLevelValue(value);
                return true;
            }

            return allowStandaloneRiskLevel && TryFormatStandaloneRiskLevel(text, out translated);
        }

        private static bool TryFormatStandaloneRiskLevel(string text, out string translated)
        {
            translated = text;
            if (text.Length != 1 || text[0] is not ('A' or 'B' or 'C' or 'D' or 'S'))
            {
                return false;
            }

            translated = FormatRiskLevelValue(text);
            return !string.Equals(translated, text, StringComparison.Ordinal);
        }

        private static string FormatRiskLevelValue(string value)
        {
            var normalized = NormalizeLoose(value);
            if (string.Equals(normalized, "Safe", StringComparison.OrdinalIgnoreCase) &&
                TryTranslateContextualExact("planet.info", normalized, out var contextualRisk))
            {
                return contextualRisk;
            }

            if (string.Equals(normalized, "Safe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalized, "\u5b89\u5168", StringComparison.Ordinal) ||
                string.Equals(normalized, "\u4fdd\u9669\u67dc", StringComparison.Ordinal))
            {
                return "\u5b89\u5168";
            }

            return normalized.ToUpperInvariant() switch
            {
                "A" => "\uff21",
                "B" => "\uff22",
                "C" => "\uff23",
                "D" => "\uff24",
                "S" => "\uff33",
                _ => value
            };
        }

    }
}
