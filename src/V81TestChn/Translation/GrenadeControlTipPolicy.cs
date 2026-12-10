using System;

namespace V81TestChn;

internal static class GrenadeControlTipPolicy
{
    public static bool MayBeGrenadeControlTip(string? source)
    {
        if (string.IsNullOrWhiteSpace(source) || source!.Length > 160) return false;
        var text = source.AsSpan().TrimStart();
        return text[0] is 'U' or 'u' or 'P' or 'p' or 'T' or 't' or '使' or '拔' or '拉' or '投' or '扔';
    }

    public static bool TryTranslate(string? source, bool pinPulled, out string translated) =>
        TryTranslate(source, pinPulled, isHomemadeFlashbang: false, out translated);

    public static bool TryTranslate(string? source, bool pinPulled, bool isHomemadeFlashbang, out string translated)
    {
        translated = source ?? string.Empty;
        if (!MayBeGrenadeControlTip(source)) return false;
        var text = source.AsSpan().Trim();
        var colon = text.IndexOf(':');
        if (colon < 0) colon = text.IndexOf('：');
        if (colon <= 0 || !IsGrenadeAction(text.Slice(0, colon).Trim())) return false;

        var binding = text.Slice(colon + 1).Trim();
        if (binding.Length < 3 || binding[0] != '[') return false;
        var close = binding.IndexOf(']');
        if (close <= 1 || binding.IndexOf('\n') >= 0 || binding.IndexOf('\r') >= 0) return false;
        var suffix = binding.Slice(close + 1).Trim();
        if (!suffix.IsEmpty && !suffix.Equals("(Hold)".AsSpan(), StringComparison.OrdinalIgnoreCase) &&
            !suffix.SequenceEqual("（长按）".AsSpan()) && !suffix.SequenceEqual("(长按)".AsSpan()) &&
            !suffix.SequenceEqual("（長按）".AsSpan()) && !suffix.SequenceEqual("(長按)".AsSpan())) return false;

        var action = TraditionalChineseOutputAdapter.ConvertForActiveLocale(
            pinPulled && !isHomemadeFlashbang ? "投掷眩晕手雷" : "拔出拉环");
        // Do not allocate or rewrite an already correct prompt on repeated writes.
        if (!text.Slice(0, colon).Trim().SequenceEqual(action.AsSpan()))
        {
            translated = action + "：" + binding.ToString();
            translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale(translated);
        }
        return true;
    }

    private static bool IsGrenadeAction(ReadOnlySpan<char> action) =>
        action.Equals("Use grenade".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.Equals("Use DIY-Flashbang".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.Equals("Pull pin".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.Equals("Throw grenade".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.Equals("Throw DIY-Flashbang".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.Equals("扔出 grenade".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
        action.SequenceEqual("使用眩晕手雷".AsSpan()) || action.SequenceEqual("投掷眩晕手雷".AsSpan()) ||
        action.SequenceEqual("使用眩暈手雷".AsSpan()) || action.SequenceEqual("投擲眩暈手雷".AsSpan()) ||
        action.SequenceEqual("使用眩暈手榴彈".AsSpan()) || action.SequenceEqual("投擲眩暈手榴彈".AsSpan()) ||
        action.SequenceEqual("使用自制闪光弹".AsSpan()) || action.SequenceEqual("投掷自制闪光弹".AsSpan()) ||
        action.SequenceEqual("使用自製閃光彈".AsSpan()) || action.SequenceEqual("投擲自製閃光彈".AsSpan()) ||
        action.SequenceEqual("使用手雷".AsSpan()) || action.SequenceEqual("使用雷".AsSpan()) ||
        action.SequenceEqual("使用手榴彈".AsSpan()) || action.SequenceEqual("投擲手榴彈".AsSpan()) ||
        action.SequenceEqual("使用闪光弹".AsSpan()) || action.SequenceEqual("使用闪光震撼弹".AsSpan()) ||
        action.SequenceEqual("使用閃光彈".AsSpan()) || action.SequenceEqual("使用閃光震撼彈".AsSpan()) ||
        action.SequenceEqual("拔出拉环".AsSpan()) || action.SequenceEqual("拔出保险销".AsSpan()) ||
        action.SequenceEqual("拔出拉環".AsSpan()) || action.SequenceEqual("拔出保險銷".AsSpan()) ||
        action.SequenceEqual("拉保险针".AsSpan()) || action.SequenceEqual("投掷手雷".AsSpan()) ||
        action.SequenceEqual("拉保險針".AsSpan()) || action.SequenceEqual("投擲手雷".AsSpan()) ||
        action.SequenceEqual("投掷雷".AsSpan()) || action.SequenceEqual("投掷闪光弹".AsSpan()) ||
        action.SequenceEqual("投擲雷".AsSpan()) || action.SequenceEqual("投擲閃光彈".AsSpan()) ||
        action.SequenceEqual("投掷闪光震撼弹".AsSpan()) || action.SequenceEqual("投擲閃光震撼彈".AsSpan());
}
