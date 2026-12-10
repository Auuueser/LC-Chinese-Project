using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace V81TestChn;

internal static class TraditionalChineseOutputAdapter
{
    private const int MaxCacheEntries = 2048;
    private const int MaxRichTextTagLength = 96;
    private static readonly object CacheLock = new();
    private static readonly BoundedCache<string, string> ConvertedCache = new(MaxCacheEntries, StringComparer.Ordinal);
    private static volatile RuleSet? _activeRules;

    private sealed class LocaleRulesFile
    {
        public int schema_version { get; set; }
        public string? locale { get; set; }
        public List<List<string>>? phrases { get; set; }
        public Dictionary<string, string>? chars { get; set; }
    }

    private readonly struct PhraseRule
    {
        public PhraseRule(string source, string target)
        {
            Source = source;
            Target = target;
        }

        public string Source { get; }
        public string Target { get; }
    }

    private sealed class RuleSet
    {
        public RuleSet(
            string localeCode,
            Dictionary<char, PhraseRule[]> phrasesByFirstChar,
            Dictionary<char, char> charMap,
            int phraseCount)
        {
            LocaleCode = localeCode;
            PhrasesByFirstChar = phrasesByFirstChar;
            CharMap = charMap;
            PhraseCount = phraseCount;
        }

        public string LocaleCode { get; }
        public Dictionary<char, PhraseRule[]> PhrasesByFirstChar { get; }
        public Dictionary<char, char> CharMap { get; }
        public int PhraseCount { get; }
    }

    public static bool HasLoadedRules => _activeRules != null;
    public static string? LoadedLocaleCode => _activeRules?.LocaleCode;

    public static void ClearCache()
    {
        lock (CacheLock)
        {
            ConvertedCache.Clear();
        }
    }

    public static void Load(string pluginDir)
    {
        ClearCache();
        if (!LocaleService.IsTraditionalChinese || string.IsNullOrWhiteSpace(pluginDir))
        {
            _activeRules = null;
            return;
        }

        foreach (var path in LocaleService.ResolveLocaleRulesPaths(pluginDir))
        {
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                var data = JsonConvert.DeserializeObject<LocaleRulesFile>(json);
                if (data == null)
                {
                    continue;
                }

                var ruleSet = BuildRuleSet(data);
                _activeRules = ruleSet;
                Plugin.Log?.LogInfo(
                    $"TraditionalChineseOutputAdapter loaded {ruleSet.PhraseCount} phrase + {ruleSet.CharMap.Count} char rules for '{ruleSet.LocaleCode}' from '{path}'.");
                return;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning(
                    $"TraditionalChineseOutputAdapter failed reading '{path}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        _activeRules = null;
        Plugin.Log?.LogWarning(
            $"TraditionalChineseOutputAdapter could not find locale rules for '{LocaleService.CurrentLocaleCode}'.");
    }

    public static string ConvertForActiveLocale(string text)
    {
        var rules = _activeRules;
        if (!LocaleService.IsTraditionalChinese || string.IsNullOrEmpty(text) || rules == null)
        {
            return text;
        }

        if (!ContainsCjk(text))
        {
            return text;
        }

        lock (CacheLock)
        {
            if (ConvertedCache.TryGetValue(text, out var cached))
            {
                return cached;
            }
        }

        var converted = ConvertCore(text, rules);

        lock (CacheLock)
        {
            ConvertedCache.Set(text, converted, MaxCacheEntries);
        }

        return converted;
    }

    private static RuleSet BuildRuleSet(LocaleRulesFile data)
    {
        var phraseBuckets = new Dictionary<char, List<PhraseRule>>();
        var charMap = new Dictionary<char, char>();
        var phraseCount = 0;

        if (data.phrases != null)
        {
            foreach (var pair in data.phrases)
            {
                if (pair == null || pair.Count < 2)
                {
                    continue;
                }

                var source = pair[0];
                var target = pair[1];
                if (string.IsNullOrEmpty(source) || target == null)
                {
                    continue;
                }

                AddPhraseRule(phraseBuckets, source, target);
                phraseCount++;
            }
        }

        if (data.chars != null)
        {
            foreach (var pair in data.chars)
            {
                if (string.IsNullOrEmpty(pair.Key) || string.IsNullOrEmpty(pair.Value))
                {
                    continue;
                }

                if (pair.Key.Length == 1 && pair.Value.Length == 1)
                {
                    charMap[pair.Key[0]] = pair.Value[0];
                }
                else
                {
                    AddPhraseRule(phraseBuckets, pair.Key, pair.Value);
                    phraseCount++;
                }
            }
        }

        var phrasesByFirstChar = new Dictionary<char, PhraseRule[]>(phraseBuckets.Count);
        foreach (var bucket in phraseBuckets)
        {
            bucket.Value.Sort(static (left, right) =>
            {
                var lengthComparison = right.Source.Length.CompareTo(left.Source.Length);
                return lengthComparison != 0
                    ? lengthComparison
                    : string.CompareOrdinal(left.Source, right.Source);
            });
            phrasesByFirstChar.Add(bucket.Key, bucket.Value.ToArray());
        }

        var localeCode = string.IsNullOrWhiteSpace(data.locale)
            ? LocaleService.CurrentLocaleCode
            : data.locale.Trim();
        return new RuleSet(localeCode, phrasesByFirstChar, charMap, phraseCount);
    }

    private static void AddPhraseRule(Dictionary<char, List<PhraseRule>> buckets, string source, string target)
    {
        var leading = source[0];
        if (!buckets.TryGetValue(leading, out var list))
        {
            list = new List<PhraseRule>(4);
            buckets.Add(leading, list);
        }

        list.Add(new PhraseRule(source, target));
    }

    private static string ConvertCore(string text, RuleSet rules)
    {
        StringBuilder? builder = null;
        var length = text.Length;
        var i = 0;

        while (i < length)
        {
            var ch = text[i];

            if (ch == '<' && TryFindRichTextTagEnd(text, i, out var tagEnd))
            {
                if (builder != null)
                {
                    builder.Append(text, i, tagEnd - i);
                }

                i = tagEnd;
                continue;
            }

            if (ch == '[' && TryFindAsciiBracketPlaceholderEnd(text, i, out var bracketEnd))
            {
                if (builder != null)
                {
                    builder.Append(text, i, bracketEnd - i);
                }

                i = bracketEnd;
                continue;
            }

            if (rules.PhrasesByFirstChar.TryGetValue(ch, out var candidates) &&
                TryMatchPhrase(text, i, candidates, out var matchedPhrase))
            {
                if (!string.Equals(matchedPhrase.Source, matchedPhrase.Target, StringComparison.Ordinal))
                {
                    builder ??= AllocateBuilder(text, i);
                    builder.Append(matchedPhrase.Target);
                }
                else if (builder != null)
                {
                    builder.Append(text, i, matchedPhrase.Source.Length);
                }

                i += matchedPhrase.Source.Length;
                continue;
            }

            if (rules.CharMap.TryGetValue(ch, out var mapped) && mapped != ch)
            {
                builder ??= AllocateBuilder(text, i);
                builder.Append(mapped);
            }
            else if (builder != null)
            {
                builder.Append(ch);
            }

            i++;
        }

        return builder?.ToString() ?? text;
    }

    private static StringBuilder AllocateBuilder(string text, int copiedLength)
    {
        var builder = new StringBuilder(text.Length + 16);
        if (copiedLength > 0)
        {
            builder.Append(text, 0, copiedLength);
        }

        return builder;
    }

    private static bool TryMatchPhrase(string text, int index, PhraseRule[] candidates, out PhraseRule matched)
    {
        var remaining = text.Length - index;
        for (var i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            var sourceLength = candidate.Source.Length;
            if (sourceLength > remaining)
            {
                continue;
            }

            if (string.CompareOrdinal(text, index, candidate.Source, 0, sourceLength) == 0)
            {
                matched = candidate;
                return true;
            }
        }

        matched = default;
        return false;
    }

    private static bool TryFindRichTextTagEnd(string text, int startIndex, out int endExclusive)
    {
        endExclusive = startIndex;
        var length = text.Length;
        if (startIndex + 2 >= length)
        {
            return false;
        }

        var next = text[startIndex + 1];
        if (!IsAsciiLetter(next) && next != '/')
        {
            return false;
        }

        var limit = Math.Min(length, startIndex + MaxRichTextTagLength);
        for (var i = startIndex + 2; i < limit; i++)
        {
            var ch = text[i];
            if (ch == '>')
            {
                endExclusive = i + 1;
                return true;
            }

            if (ch == '<' || ch == '\r' || ch == '\n')
            {
                return false;
            }
        }

        return false;
    }

    private static bool TryFindAsciiBracketPlaceholderEnd(string text, int startIndex, out int endExclusive)
    {
        endExclusive = startIndex;
        var length = text.Length;
        if (startIndex + 2 >= length)
        {
            return false;
        }

        var limit = Math.Min(length, startIndex + MaxRichTextTagLength);
        for (var i = startIndex + 1; i < limit; i++)
        {
            var ch = text[i];
            if (ch == ']')
            {
                if (i == startIndex + 1)
                {
                    return false;
                }

                endExclusive = i + 1;
                return true;
            }

            if (ch >= 128 || ch == '[' || ch == '\r' || ch == '\n')
            {
                return false;
            }
        }

        return false;
    }

    private static bool ContainsCjk(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if ((ch >= '\u3400' && ch <= '\u9FFF') ||
                (ch >= '\uF900' && ch <= '\uFAFF'))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAsciiLetter(char ch)
    {
        return (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z');
    }
}
