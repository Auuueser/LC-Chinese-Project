using System;

namespace V81TestChn;

internal static class PlayerLevelLocalizationService
{
    internal static bool TryTranslateRankName(string? source, out string localized)
    {
        localized = source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        localized = source.Trim() switch
        {
            "Intern" or "\u5b9e\u4e60\u5458\u5de5" or "\u5b9e\u4e60\u751f" or "\u5be6\u7fd2\u751f" => "\u5b9e\u4e60\u751f",
            "Part-timer" or "\u517c\u804c\u5458\u5de5" or "\u517c\u8077\u54e1\u5de5" => "\u517c\u804c\u5458\u5de5",
            "Employee" or "\u96c7\u5458" or "\u6b63\u5f0f\u5458\u5de5" or "\u6b63\u5f0f\u54e1\u5de5" => "\u6b63\u5f0f\u5458\u5de5",
            "Leader" or "\u961f\u957f" or "\u9886\u961f" or "\u9818\u968a" => "\u9886\u961f",
            "Boss" or "\u8001\u677f" or "\u9886\u5bfc" or "\u9818\u5c0e" => "\u9886\u5bfc",
            _ => string.Empty
        };
        if (localized.Length == 0)
        {
            return false;
        }

        localized = TraditionalChineseOutputAdapter.ConvertForActiveLocale(localized);
        return true;
    }
}
