using System;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace V81TestChn;

internal static partial class TranslationService
{
    internal static class EndGameDynamicTranslator
    {
        public static bool CanHandleCheap(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            return LooksLikeEndgameStatTextCheap(source) ||
                   LooksLikeVoteTextCheap(source) ||
                   LooksLikeDaysLeftTextCheap(source) ||
                   LooksLikeShipLeaveEarlyWarningTextCheap(source) ||
                   source.IndexOf("Notes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Spectating", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Dead", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Deceased", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Missing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Days on the job", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Scrap value collected", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Deaths", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("Steps taken", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("overtime bonus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("total credits", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   source.IndexOf("YOU ARE FIRED", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool Translate(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            return TranslatePlayerNotes(source, out translated) ||
                   TranslateStatLine(source, out translated) ||
                   TranslatePlayersFired(source, out translated) ||
                   HudDynamicTranslator.TranslateShipLeaveEarlyWarning(source, out translated) ||
                   HudDynamicTranslator.TranslateVotes(source, out translated) ||
                   HudDynamicTranslator.TranslateDaysLeft(source, out translated);
        }

        internal const string LazyEmployee = "最懒惰的员工";
        internal const string ProfitableEmployee = "最会赚钱的员工";
        internal const string ParanoidEmployee = "最多疑的员工";
        internal const string InjuredEmployee = "受伤最多的员工";

        private static readonly Dictionary<string, string> PlayerNoteTokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Most lazy employee"] = LazyEmployee,
            ["The laziest employee"] = LazyEmployee,
            ["Most profitable"] = ProfitableEmployee,
            ["Most paranoid employee"] = ParanoidEmployee,
            ["The most paranoid employee"] = ParanoidEmployee,
            ["Sustained the most injuries"] = InjuredEmployee,
            ["Sustained the most injurie"] = InjuredEmployee,
            ["Dislikes smoke"] = "讨厌烟雾",
            ["The least likely to die next time"] = "下次最有可能生还",
            ["I think this one's a serial killer"] = "我觉得这家伙是个连环杀手",
            ["Go! Freaky on a Friday night"] = "周五夜晚尽情疯狂",
            // Repair only known legacy awards inside a recognized notes block.
            ["最懒员工"] = LazyEmployee,
            ["最多疑员工"] = ParanoidEmployee,
            ["最偏执的员工"] = ParanoidEmployee,
            ["受伤最多"] = InjuredEmployee,
            ["受伤严重的员工"] = InjuredEmployee
        };

        internal static bool IsPlayerNotesHeader(ReadOnlySpan<char> source)
        {
            var header = source.Trim();
            return header.Equals("Notes:", StringComparison.OrdinalIgnoreCase) ||
                   header.Equals("Notes：", StringComparison.OrdinalIgnoreCase) ||
                   header.SequenceEqual("备注：") || header.SequenceEqual("备注:") ||
                   header.SequenceEqual("记录：") || header.SequenceEqual("记录:") ||
                   header.SequenceEqual("注记列表：") || header.SequenceEqual("注记列表:") ||
                   header.SequenceEqual("笔记：") || header.SequenceEqual("笔记:");
        }

        public static bool TranslatePlayerNotes(string source, out string translated)
        {
            translated = source;
            var newline = source.IndexOf('\n');
            var firstLine = newline < 0 ? source.AsSpan() : source.AsSpan(0, newline);
            if (!IsPlayerNotesHeader(firstLine))
            {
                if (newline >= 0 || source.Length > 128) return false;
                translated = TranslatePlayerNoteLine(source, allowLegacyChinese: false);
                return !string.Equals(source, translated, StringComparison.Ordinal);
            }

            // Claim the whole notes block, even when already translated. Generic
            // substring translation must not rewrite unknown mod-supplied lines.
            var lines = source.Split('\n');
            var builder = new StringBuilder(source.Length + 16);
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) builder.Append('\n');
                var cr = lines[i].EndsWith("\r", StringComparison.Ordinal);
                var content = cr ? lines[i][..^1] : lines[i];
                builder.Append(i == 0 ? "备注：" : TranslatePlayerNoteLine(content, allowLegacyChinese: true));
                if (cr) builder.Append('\r');
            }
            translated = builder.ToString();
            return true;
        }

        private static string TranslatePlayerNoteLine(string line, bool allowLegacyChinese)
        {
            var start = line.TrimStart();
            var note = start.StartsWith("*", StringComparison.Ordinal) ? start[1..].TrimStart() : start;
            if (note.Length > 128) return line;
            var normalized = note.TrimEnd().TrimEnd('.');
            if (!allowLegacyChinese && normalized.Length > 0 && normalized[0] > 127) return line;
            if (!PlayerNoteTokens.TryGetValue(normalized, out var localized)) return line;
            var prefixLength = line.Length - note.Length;
            // Keep the original star, indentation and trailing whitespace.
            return line[..prefixLength] + localized + note[note.TrimEnd().Length..];
        }

        public static bool TranslateStatLine(string source, out string translated)
        {
            translated = source;
            var trimmed = source.Trim();

            var casualtiesMatch = SafeRegexMatch(
                trimmed,
                @"^(?<count>\d+)\s+(?:casualties|\u4eba\u4f24\u4ea1)\s*[:\uff1a]\s*(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (casualtiesMatch.Success)
            {
                translated = $"{casualtiesMatch.Groups["count"].Value} \u4eba\u4f24\u4ea1\uff1a{casualtiesMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var bodiesMatch = SafeRegexMatch(
                trimmed,
                @"^(?<open>[<\(\uff08])(?<count>\d+)\s+bod(?:y|ies)\s+recovered(?<close>[>\)\uff09])$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (bodiesMatch.Success)
            {
                var count = bodiesMatch.Groups["count"].Value;
                translated = bodiesMatch.Groups["open"].Value == "<" || bodiesMatch.Groups["close"].Value == ">"
                    ? $"<\u5df2\u56de\u6536 {count} \u5177\u9057\u4f53>"
                    : $"\uff08\u5df2\u56de\u6536 {count} \u5177\u9057\u4f53\uff09";
                return true;
            }

            var bareBodiesMatch = SafeRegexMatch(
                trimmed,
                @"^(?<count>\d+)\s+bod(?:y|ies)\s+recovered$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (bareBodiesMatch.Success)
            {
                translated = $"\u5df2\u56de\u6536 {bareBodiesMatch.Groups["count"].Value} \u5177\u9057\u4f53";
                return true;
            }

            var dueMatch = SafeRegexMatch(
                trimmed,
                @"^DUE:\s*(?<amount>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (dueMatch.Success)
            {
                translated = $"\u5e94\u4ed8\uff1a{dueMatch.Groups["amount"].Value.Trim()}";
                return true;
            }

            var daysWorkedMatch = SafeRegexMatch(
                trimmed,
                @"^Days on the job\s*:\s*(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (daysWorkedMatch.Success)
            {
                translated = $"\u5de5\u4f5c\u5929\u6570\uff1a{daysWorkedMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var scrapValueMatch = SafeRegexMatch(
                trimmed,
                @"^Scrap value collected\s*:\s*(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (scrapValueMatch.Success)
            {
                translated = $"\u6536\u96c6\u5e9f\u6599\u4ef7\u503c\uff1a{scrapValueMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var deathsMatch = SafeRegexMatch(
                trimmed,
                @"^Deaths\s*:\s*(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (deathsMatch.Success)
            {
                translated = $"\u6b7b\u4ea1\u6b21\u6570\uff1a{deathsMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var stepsMatch = SafeRegexMatch(
                trimmed,
                @"^Steps taken\s*:\s*(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (stepsMatch.Success)
            {
                translated = $"\u884c\u8d70\u6b65\u6570\uff1a{stepsMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var overtimeMatch = SafeRegexMatch(
                trimmed,
                @"^Your\s+current\s+overtime\s+bonus\s+is\s+(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (overtimeMatch.Success)
            {
                translated = $"\u5f53\u524d\u52a0\u73ed\u5956\u91d1\u4e3a {overtimeMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            var totalCreditsMatch = SafeRegexMatch(
                trimmed,
                @"^Your\s+new\s+total\s+credits\s+will\s+be\s+(?<value>.+)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (totalCreditsMatch.Success)
            {
                translated = $"\u65b0\u7684\u603b\u4fe1\u7528\u70b9\u5c06\u4e3a {totalCreditsMatch.Groups["value"].Value.Trim()}";
                return true;
            }

            return false;
        }

        public static bool TranslatePlayersFired(string source, out string translated)
        {
            translated = source;
            var trimmed = source.Trim();
            if (string.Equals(trimmed, "YOU ARE FIRED.", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "YOU ARE FIRED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "\u4f60\u88ab\u89e3\u96c7\u4e86\uff01", StringComparison.Ordinal) ||
                string.Equals(trimmed, "\u4f60\u5df2\u88ab\u516c\u53f8\u89e3\u96c7\u3002", StringComparison.Ordinal))
            {
                translated = "\u4f60\u5df2\u88ab\u516c\u53f8\u89e3\u96c7";
                return true;
            }

            var normalizedReason = trimmed.TrimEnd('.', '\u3002', '!', '\uff01');
            if (string.Equals(normalizedReason, "You did not meet the profit quota before the deadline", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalizedReason, "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u6307\u6807", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u914d\u989d", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u4f60\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u5b8c\u6210\u5229\u6da6\u6307\u6807", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u4f60\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u5b8c\u6210\u5229\u6da6\u914d\u989d", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u60a8\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u5b8c\u6210\u5229\u6da6\u6307\u6807", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u60a8\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u5b8c\u6210\u5229\u6da6\u914d\u989d", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u8fbe\u6210\u76ee\u6807\u91d1\u989d", StringComparison.Ordinal) ||
                string.Equals(normalizedReason, "\u4f60\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u8fbe\u6210\u76ee\u6807\u91d1\u989d", StringComparison.Ordinal))
            {
                translated = "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u914d\u989d";
                return true;
            }

            return false;
        }

        public static bool TranslatePlayerStatus(string source, out string translated)
        {
            translated = source;
            var trimmed = source.Trim();
            if (TryUnwrapOuterRichTextTags(trimmed, out var openTags, out var inner, out var closeTags))
            {
                if (!TranslatePlayerStatusCore(inner, out var innerTranslated))
                {
                    return false;
                }

                translated = openTags + innerTranslated + closeTags;
                return true;
            }

            return TranslatePlayerStatusCore(trimmed, out translated);
        }

        private static bool TranslatePlayerStatusCore(string trimmed, out string translated)
        {
            translated = trimmed;
            if (TranslateSpectatingStatus(trimmed, out translated))
            {
                return true;
            }

            if (TranslateStatusToken(trimmed, out translated))
            {
                return true;
            }

            var match = SafeRegexMatch(
                trimmed,
                @"^(?<name>[\s\S]+?)(?<sep>\r?\n|\s+)\(?(?<status>Dead|Deceased|Missing)\)?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success || !TranslateStatusToken(match.Groups["status"].Value, out var status))
            {
                return false;
            }

            translated = match.Groups["name"].Value.TrimEnd() + match.Groups["sep"].Value + (status.StartsWith("（", StringComparison.Ordinal) ? status : "（" + status + "）");
            return true;
        }

        private static bool TranslateSpectatingStatus(string source, out string translated)
        {
            translated = source;
            var parenMatch = SafeRegexMatch(
                source,
                @"^[\(\uff08]\s*Spectating\s*[:\uff1a]\s*(?<name>.*?)\s*[\)\uff09](?:\s*(?<suffix>\[[^\]]+\]))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (parenMatch.Success)
            {
                var name = parenMatch.Groups["name"].Value.Trim();
                var value = FormatSpectatingName(name);
                translated = $"\uff08{value}\uff09";
                var suffix = parenMatch.Groups["suffix"].Value;
                if (suffix.Length > 0)
                {
                    translated += " " + suffix;
                }

                return true;
            }

            var angleMatch = SafeRegexMatch(
                source,
                @"^<\s*Spectating\s*[:\uff1a]\s*(?<name>.*?)\s*>(?:\s*(?<suffix>\[[^\]]+\]))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (angleMatch.Success)
            {
                var name = angleMatch.Groups["name"].Value.Trim();
                var value = FormatSpectatingName(name);
                translated = $"<{value}>";
                var suffix = angleMatch.Groups["suffix"].Value;
                if (suffix.Length > 0)
                {
                    translated += " " + suffix;
                }

                return true;
            }

            var bareMatch = SafeRegexMatch(
                source,
                @"^Spectating\s*[:\uff1a]\s*(?<name>.*?)(?:\s*(?<suffix>\[[^\]]+\]))?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!bareMatch.Success)
            {
                return false;
            }

            var bareName = bareMatch.Groups["name"].Value.Trim();
            translated = FormatSpectatingName(bareName);
            var bareSuffix = bareMatch.Groups["suffix"].Value;
            if (bareSuffix.Length > 0)
            {
                translated += " " + bareSuffix;
            }

            return true;
        }

        private static string FormatSpectatingName(string name)
        {
            var label = TraditionalChineseOutputAdapter.ConvertForActiveLocale("正在观战");
            return name.Length == 0 ? label : label + "：" + name;
        }

        private static bool TranslateStatusToken(string source, out string translated)
        {
            var token = source.Trim();
            var bracketed = token.Length > 2 && token[0] == '(' && token[^1] == ')';
            if (bracketed) token = token[1..^1];
            translated = token.Equals("Dead", StringComparison.OrdinalIgnoreCase) ? "\u5df2\u6b7b\u4ea1" :
                         token.Equals("Deceased", StringComparison.OrdinalIgnoreCase) ? "\u6b7b\u4ea1" :
                         token.Equals("Missing", StringComparison.OrdinalIgnoreCase) ? "\u5931\u8e2a" : string.Empty;
            translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale(translated);
            if (bracketed && translated.Length > 0) translated = "\uff08" + translated + "\uff09";
            return translated.Length > 0;
        }
    }
}
