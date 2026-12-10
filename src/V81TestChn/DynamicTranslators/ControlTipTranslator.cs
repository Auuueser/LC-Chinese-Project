using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace V81TestChn;

internal static partial class TranslationService
{
    public static string TranslateHeldItemControlTip(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return source ?? string.Empty;
        }

        var normalized = NormalizeHeldItemControlTipBinding(source);
        if (HudInteractionLocalizationService.TryTranslateHeldItemContextualControlTip(normalized, out var translated) ||
            ControlTipTranslator.Translate(normalized, out translated))
        {
            return LocaleService.IsTraditionalChinese
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(translated)
                : translated;
        }

        return normalized;
    }

    private static readonly HashSet<string> VanillaRmbTypoActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Fire",
        "Open gift",
        "Place on door",
        "Play music",
        "Play with toy",
        "Pop up ladder",
        "Pull pin",
        "Scan for threat",
        "Send voice",
        "Spray",
        "Squeeze",
        "Stab",
        "Swing",
        "Swing hammer",
        "Swing shovel",
        "Swing sign",
        "Take TZP",
        "Throw",
        "Throw DIY-Flashbang",
        "Throw grenade",
        "Toggle laser",
        "Toggle light",
        "Toggle music",
        "Toss egg",
        "Turn on booster",
        "Update map",
        "Use airhorn",
        "Use binoculars",
        "Use cash register",
        "Use DIY-Flashbang",
        "Use grenade",
        "Use hairdryer",
        "Use horn",
        "Use item",
        "Use jetpack",
        "Use key",
        "Use remote",
        "Wear mask"
    };

    private static string NormalizeHeldItemControlTipBinding(string source)
    {
        if (source.IndexOf("RMB", StringComparison.OrdinalIgnoreCase) < 0 &&
            source.IndexOf("\u53f3\u952e", StringComparison.Ordinal) < 0)
        {
            return source;
        }

        if (source.IndexOf('\n') < 0 && source.IndexOf('|') < 0)
        {
            return NormalizeHeldItemControlTipSegmentBinding(source);
        }

        var lines = source.Split('\n');
        var changed = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var hasCr = line.EndsWith("\r", StringComparison.Ordinal);
            var content = hasCr ? line[..^1] : line;
            var rewrittenLine = NormalizeHeldItemControlTipLineBinding(content);
            if (!string.Equals(rewrittenLine, content, StringComparison.Ordinal))
            {
                lines[i] = hasCr ? rewrittenLine + "\r" : rewrittenLine;
                changed = true;
            }
        }

        return changed ? string.Join("\n", lines) : source;
    }

    private static string NormalizeHeldItemControlTipLineBinding(string line)
    {
        if (line.IndexOf('|') < 0)
        {
            return NormalizeHeldItemControlTipSegmentBinding(line);
        }

        var parts = line.Split('|');
        var changed = false;
        for (var i = 0; i < parts.Length; i++)
        {
            var rewrittenPart = NormalizeHeldItemControlTipSegmentBinding(parts[i]);
            if (!string.Equals(rewrittenPart, parts[i], StringComparison.Ordinal))
            {
                parts[i] = rewrittenPart;
                changed = true;
            }
        }

        return changed ? string.Join("|", parts) : line;
    }

    private static string NormalizeHeldItemControlTipSegmentBinding(string segment)
    {
        if (segment.IndexOf("RMB", StringComparison.OrdinalIgnoreCase) < 0 &&
            segment.IndexOf("\u53f3\u952e", StringComparison.Ordinal) < 0)
        {
            return segment;
        }

        var plain = StripRichTextTagsCheap(segment).Trim();
        var colonIndex = plain.IndexOf(':');
        if (colonIndex < 0)
        {
            colonIndex = plain.IndexOf('\uff1a');
        }

        if (colonIndex <= 0)
        {
            return segment;
        }

        var action = SafeRegexReplace(plain[..colonIndex], @"\s+", " ", RegexOptions.CultureInvariant).Trim();
        if (action.EndsWith(" hold", StringComparison.OrdinalIgnoreCase))
        {
            action = action[..^" hold".Length].TrimEnd();
        }

        if (!VanillaRmbTypoActions.Contains(action))
        {
            return segment;
        }

        return SafeRegexReplace(
            segment,
            @"\[\s*\[\s*(?:RMB|\u9f20\u6807\u53f3\u952e|\u53f3\u952e)\s*\](?:\s*\])?|\[\s*(?:RMB|\u9f20\u6807\u53f3\u952e|\u53f3\u952e)\s*\]",
            "[LMB]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static bool TryUnwrapOuterRichTextTags(string source, out string openTags, out string inner, out string closeTags)
    {
        openTags = string.Empty;
        inner = source;
        closeTags = string.Empty;

        var start = 0;
        var end = source.Length;
        var unwrappedAny = false;

        while (start < end)
        {
            var trimmedStart = start;
            while (trimmedStart < end && char.IsWhiteSpace(source[trimmedStart]))
            {
                trimmedStart++;
            }

            var trimmedEnd = end;
            while (trimmedEnd > trimmedStart && char.IsWhiteSpace(source[trimmedEnd - 1]))
            {
                trimmedEnd--;
            }

            if (trimmedEnd - trimmedStart < 7 || source[trimmedStart] != '<' || source[trimmedEnd - 1] != '>')
            {
                break;
            }

            var openEnd = source.IndexOf('>', trimmedStart + 1, trimmedEnd - trimmedStart - 1);
            if (openEnd <= trimmedStart + 1 || openEnd >= trimmedEnd - 3)
            {
                break;
            }

            var tagNameEnd = trimmedStart + 1;
            while (tagNameEnd < openEnd && source[tagNameEnd] != '=')
            {
                tagNameEnd++;
            }

            var tagNameLength = tagNameEnd - (trimmedStart + 1);
            if (!IsSimpleRichTextTagName(source, trimmedStart + 1, tagNameLength))
            {
                break;
            }

            var closeLength = tagNameLength + 3;
            var closeStart = trimmedEnd - closeLength;
            if (closeStart <= openEnd ||
                source[closeStart] != '<' ||
                source[closeStart + 1] != '/' ||
                source[trimmedEnd - 1] != '>' ||
                string.Compare(source, closeStart + 2, source, trimmedStart + 1, tagNameLength, StringComparison.OrdinalIgnoreCase) != 0)
            {
                break;
            }

            if (!IsOuterRichTextTagBalanced(source, openEnd + 1, closeStart, trimmedStart + 1, tagNameLength))
            {
                break;
            }

            start = openEnd + 1;
            end = closeStart;
            unwrappedAny = true;
        }

        if (!unwrappedAny)
        {
            return false;
        }

        while (start < end && char.IsWhiteSpace(source[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(source[end - 1]))
        {
            end--;
        }

        if (start >= end)
        {
            return false;
        }

        openTags = source[..start];
        inner = source[start..end];
        closeTags = source[end..];
        return true;
    }

    private static bool IsSimpleRichTextTagName(string source, int start, int length)
    {
        if (length <= 0 || length > 16)
        {
            return false;
        }

        if (!IsAsciiLetter(source[start]))
        {
            return false;
        }

        for (var i = 1; i < length; i++)
        {
            var ch = source[start + i];
            if (!IsAsciiLetter(ch) && !char.IsDigit(ch) && ch != '-')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOuterRichTextTagBalanced(string source, int bodyStart, int bodyEnd, int tagNameStart, int tagNameLength)
    {
        var depth = 1;
        var i = bodyStart;
        while (i < bodyEnd)
        {
            var lt = source.IndexOf('<', i, bodyEnd - i);
            if (lt < 0)
            {
                return true;
            }

            var gt = source.IndexOf('>', lt + 1, bodyEnd - lt - 1);
            if (gt < 0)
            {
                return true;
            }

            if (lt + 1 < gt && source[lt + 1] == '/')
            {
                var closeNameLength = gt - (lt + 2);
                if (closeNameLength == tagNameLength &&
                    string.Compare(source, lt + 2, source, tagNameStart, tagNameLength, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    depth--;
                    if (depth == 0)
                    {
                        return false;
                    }
                }
            }
            else if (lt + 1 + tagNameLength <= gt &&
                     string.Compare(source, lt + 1, source, tagNameStart, tagNameLength, StringComparison.OrdinalIgnoreCase) == 0)
            {
                var boundary = source[lt + 1 + tagNameLength];
                if (boundary == '>' || boundary == '=')
                {
                    depth++;
                }
            }

            i = gt + 1;
        }

        return true;
    }

    internal static class ControlTipTranslator
    {
        public static bool CanHandleCheap(string? source) =>
            LooksLikeControlTipTextCheap(source) ||
            LooksLikeSuitChangePromptCheap(source);

        public static bool Translate(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var trimmed = source.Trim();
            if (TryUnwrapOuterRichTextTags(trimmed, out var openTags, out var inner, out var closeTags))
            {
                if (!TranslateCore(inner, out var translatedInner))
                {
                    translated = source;
                    return false;
                }

                translated = openTags + translatedInner + closeTags;
                return true;
            }

            if (TranslateCore(trimmed, out translated))
            {
                return true;
            }

            translated = source;
            return false;
        }

        private static bool TranslateCore(string trimmed, out string translated)
        {
            translated = trimmed;
            if (TranslateSuitChangePrompt(trimmed, out translated))
            {
                return true;
            }

            if (TryTranslateControlTipLines(trimmed, out translated))
            {
                return true;
            }

            var cooldownMatch = SafeRegexMatch(
                trimmed,
                @"^\[\s*Cooldown\s*[:\uff1a]\s*(?<seconds>\d+)\s*sec\.?\s*\]$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (cooldownMatch.Success)
            {
                translated = $"[\u51b7\u5374\uff1a{cooldownMatch.Groups["seconds"].Value} \u79d2]";
                return true;
            }

            var lockPickingMatch = SafeRegexMatch(
                trimmed,
                @"^Picking\s+lock\s*:\s*(?<seconds>\d+(?:\.\d+)?)\s+sec(?:ond)?s?\.?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (lockPickingMatch.Success)
            {
                translated = $"\u6b63\u5728\u5f00\u9501\uff1a{lockPickingMatch.Groups["seconds"].Value} \u79d2";
                return true;
            }

            if (TryTranslateBracketedControlStatus(trimmed, out translated))
            {
                return true;
            }

            if (TryTranslateKeyFirstControlTip(trimmed, out translated))
            {
                return true;
            }

            if (TryTranslateControlTipSegments(trimmed, out translated))
            {
                return true;
            }

            // Known actions take precedence over generic "Throw <item>" parsing.
            // Otherwise "grenade" is treated as an untranslated item name.
            var actionMatch = SafeRegexMatch(
                trimmed,
                @"^(?<action>.+?)\s*[:\uff1a]\s*(?<key>\[[^\]]+\])(?<suffix>.*)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (actionMatch.Success)
            {
                var action = NormalizeAction(actionMatch.Groups["action"].Value, out var actionImpliesHold);
                if (ControlTipActionEntries.TryGetValue(action, out var localizedAction))
                {
                    var key = actionMatch.Groups["key"].Value.Trim();
                    var suffix = NormalizeSuffix(actionMatch.Groups["suffix"].Value, actionImpliesHold);
                    translated = $"{localizedAction}\uff1a{key}{suffix}";
                    return true;
                }
            }

            var dropMatch = SafeRegexMatch(
                trimmed,
                @"^Drop\s+(?<item>.+?)\s*[:\uff1a]\s*(?<key>\[[^\]]+\])$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (dropMatch.Success)
            {
                var item = GetHudItemName(dropMatch.Groups["item"].Value.Trim());
                translated = $"\u4e22\u5f03 {item}\uff1a{dropMatch.Groups["key"].Value.Trim()}";
                return true;
            }

            var throwMatch = SafeRegexMatch(
                trimmed,
                @"^Throw\s+(?<item>.+?)\s*[:\uff1a]\s*(?<key>\[[^\]]+\])$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (throwMatch.Success)
            {
                var item = GetHudItemName(throwMatch.Groups["item"].Value.Trim());
                translated = $"\u6254\u51fa {item}\uff1a{throwMatch.Groups["key"].Value.Trim()}";
                return true;
            }

            return !actionMatch.Success && TranslateLooseControlAction(trimmed, out translated);
        }

        private static bool TryTranslateControlTipSegments(string trimmed, out string translated)
        {
            translated = trimmed;
            if (trimmed.IndexOf('|') < 0)
            {
                return false;
            }

            var parts = trimmed.Split('|');
            var changed = false;
            for (var i = 0; i < parts.Length; i++)
            {
                var segment = parts[i].Trim();
                parts[i] = segment;
                if (segment.Length == 0 || segment.IndexOf('|') >= 0)
                {
                    continue;
                }

                if (!Translate(segment, out var translatedSegment) ||
                    string.Equals(segment, translatedSegment, StringComparison.Ordinal))
                {
                    continue;
                }

                parts[i] = translatedSegment;
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            translated = string.Join("   |   ", parts);
            return true;
        }

        private static bool TryTranslateControlTipLines(string trimmed, out string translated)
        {
            translated = trimmed;
            if (trimmed.IndexOf('\n') < 0)
            {
                return false;
            }

            var lines = trimmed.Split('\n');
            var changed = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                if (!Translate(line, out var translatedLine) ||
                    string.Equals(line, translatedLine, StringComparison.Ordinal))
                {
                    continue;
                }

                lines[i] = translatedLine;
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            translated = string.Join("\n", lines);
            return true;
        }

        private static bool TryTranslateBracketedControlStatus(string trimmed, out string translated)
        {
            translated = trimmed;
            if (trimmed.Length < 3 || trimmed[0] != '[' || trimmed[^1] != ']')
            {
                return false;
            }

            var body = trimmed[1..^1].Trim();
            if (!ControlTipActionEntries.TryGetValue(body, out var localized))
            {
                return false;
            }

            translated = $"[{localized}]";
            return true;
        }

        private static bool TryTranslateKeyFirstControlTip(string trimmed, out string translated)
        {
            translated = trimmed;
            var match = SafeRegexMatch(
                trimmed,
                @"^(?<key>\[[^\]]+\])\s+(?<action>[^:\uff1a]+?)\s*$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
            {
                return false;
            }

            var action = NormalizeAction(match.Groups["action"].Value, out var actionImpliesHold);
            if (!ControlTipActionEntries.TryGetValue(action, out var localizedAction))
            {
                return false;
            }

            translated = match.Groups["key"].Value.Trim() + " " + localizedAction + (actionImpliesHold ? "\uff08\u957f\u6309\uff09" : string.Empty);
            return true;
        }

        private static bool TranslateLooseControlAction(string trimmed, out string translated)
        {
            translated = trimmed;
            var actionMatch = SafeRegexMatch(
                trimmed,
                @"^(?<action>[^:\uff1a]+)\s*[:\uff1a]\s*(?<value>.+?)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!actionMatch.Success)
            {
                return false;
            }

            var action = NormalizeAction(actionMatch.Groups["action"].Value, out var actionImpliesHold);
            if (!ControlTipActionEntries.TryGetValue(action, out var localizedAction))
            {
                return false;
            }

            var rawValue = actionMatch.Groups["value"].Value;
            if (!LooksLikeLooseControlValue(rawValue))
            {
                return false;
            }

            var value = NormalizeLooseControlValue(rawValue, actionImpliesHold);
            if (value.Length == 0)
            {
                return false;
            }

            translated = $"{localizedAction}\uff1a{value}";
            return true;
        }

        private static bool LooksLikeLooseControlValue(string rawValue)
        {
            var normalized = SafeRegexReplace(rawValue ?? string.Empty, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
            if (normalized.Length == 0 || normalized.Length > 64)
            {
                return false;
            }

            if (normalized.StartsWith("Hold ", StringComparison.OrdinalIgnoreCase))
            {
                return LooksLikeLooseBindingTarget(normalized["Hold ".Length..].Trim());
            }

            if (normalized.StartsWith("Toggle ", StringComparison.OrdinalIgnoreCase))
            {
                return LooksLikeLooseBindingTarget(normalized["Toggle ".Length..].Trim());
            }

            return LooksLikeLooseBindingTarget(normalized);
        }

        private static bool LooksLikeLooseBindingTarget(string target)
        {
            if (target.Length == 0)
            {
                return false;
            }

            if (target.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                target.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                AllDigits(target))
            {
                return false;
            }

            var openBracket = target.IndexOf('[');
            if (openBracket >= 0 && target.IndexOf(']', openBracket + 1) > openBracket + 1)
            {
                return true;
            }

            return SafeRegexMatch(
                target,
                @"^(?:(?:Left|Right)?(?:Ctrl|Control|Shift|Alt)\s*\+\s*)*(?:LMB|RMB|MMB|Space|Tab|Enter|Return|Esc|Escape|Backspace|Delete|Insert|Home|End|PageUp|PageDown|CapsLock|(?:Left|Right)(?:Shift|Ctrl|Control|Alt|Click|Mouse|Button|Trigger|Stick)|Scroll(?:\s+Mouse|\s+Wheel)?|Mouse\s*\d+|F(?:1[0-2]|[1-9])|[LR]-?(?:Trigger|Bumper|Stick)|[A-Z])$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Success;
        }

        private static bool TranslateSuitChangePrompt(string source, out string translated)
        {
            translated = source;
            var match = SafeRegexMatch(
                StripRichTextTags(source).Trim(),
                @"^(?:Change|\u66f4\u6362\u670d\u88c5)\s*[:\uff1a]\s*(?<suit>.+?)\s*$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success)
            {
                return false;
            }

            var suit = match.Groups["suit"].Value.Trim();
            if (suit.Length == 0)
            {
                return false;
            }

            translated = $"\u66f4\u6362\u670d\u88c5\uff1a{BuildTerminalLocalizedItemName(suit)}";
            return true;
        }

        public static bool TranslateStandalone(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var normalized = NormalizeAction(StripRichTextTags(source), out var actionImpliesHold);
            if (!ControlTipActionEntries.TryGetValue(normalized, out translated))
            {
                return false;
            }

            if (actionImpliesHold)
            {
                translated += "\uff08\u957f\u6309\uff09";
            }

            return true;
        }

        public static bool TranslateStandaloneFast(string? source, out string translated)
        {
            translated = source ?? string.Empty;
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var action = StripRichTextTagsCheap(source).Trim();
            if (action.Length == 0)
            {
                return false;
            }

            var actionImpliesHold = false;
            if (action.EndsWith(" hold", StringComparison.OrdinalIgnoreCase))
            {
                actionImpliesHold = true;
                action = action[..^" hold".Length].TrimEnd();
            }

            if (!ControlTipActionEntries.TryGetValue(action, out translated))
            {
                return false;
            }

            if (actionImpliesHold)
            {
                translated += "\uff08\u957f\u6309\uff09";
            }

            return true;
        }

        private static bool LooksLikeSuitChangePromptCheap(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return false;
            }

            var text = StripRichTextTagsCheap(source).TrimStart();
            return text.StartsWith("Change:", StringComparison.OrdinalIgnoreCase) ||
                   text.StartsWith("Change\uff1a", StringComparison.OrdinalIgnoreCase) ||
                   text.StartsWith("\u66f4\u6362\u670d\u88c5:", StringComparison.Ordinal) ||
                   text.StartsWith("\u66f4\u6362\u670d\u88c5\uff1a", StringComparison.Ordinal);
        }

        private static string NormalizeAction(string action, out bool impliesHold)
        {
            impliesHold = false;
            var normalized = SafeRegexReplace(action, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
            if (normalized.EndsWith(" hold", StringComparison.OrdinalIgnoreCase))
            {
                impliesHold = true;
                normalized = normalized[..^" hold".Length].TrimEnd();
            }

            return normalized;
        }

        private static string NormalizeSuffix(string suffix, bool actionImpliesHold)
        {
            var normalized = SafeRegexReplace(suffix ?? string.Empty, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
            if (actionImpliesHold ||
                normalized.Contains("Hold", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("\u957f\u6309", StringComparison.Ordinal))
            {
                return "\uff08\u957f\u6309\uff09";
            }

            return normalized.Length == 0 ? string.Empty : $" {normalized}";
        }

        private static string NormalizeLooseControlValue(string value, bool actionImpliesHold)
        {
            var normalized = SafeRegexReplace(value ?? string.Empty, @"\s+", " ", RegexOptions.CultureInvariant).Trim();
            if (normalized.Length == 0)
            {
                return string.Empty;
            }

            if (normalized.StartsWith("Hold ", StringComparison.OrdinalIgnoreCase))
            {
                return "\u6309\u4f4f " + normalized["Hold ".Length..].Trim();
            }

            if (normalized.StartsWith("Toggle ", StringComparison.OrdinalIgnoreCase))
            {
                return "\u5207\u6362 " + normalized["Toggle ".Length..].Trim();
            }

            return actionImpliesHold ? "\u6309\u4f4f " + normalized : normalized;
        }
    }
}
