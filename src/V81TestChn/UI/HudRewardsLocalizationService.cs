using System;
using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static class HudRewardsLocalizationService
{
    internal static void SetCollectedPlayerHeader(TMP_Text header, string source)
    {
        // DisplayNewScrapFound reuses these slots for both identities and items.
        // Register before TMP sees the name, and keep it protected during later HUD scans.
        UiTextRoleRegistry.Preserve(header);
        header.text = FormatCollectedPlayerHeader(source);
        FontFallbackService.ApplyFallback(header, header.text);
    }

    internal static string FormatCollectedPlayerHeader(string source)
    {
        const string suffix = " collected!";
        return source.EndsWith(suffix, StringComparison.Ordinal)
            ? source[..^suffix.Length] + TraditionalChineseOutputAdapter.ConvertForActiveLocale("已收集！")
            : source;
    }

    internal static void SetCollectedItemHeader(TMP_Text header, string source)
    {
        UiTextRoleRegistry.Release(header);
        header.text = source;
    }

    public static void ApplyCreditsEarning(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return;
        }

        ApplyTargetedDirectTextTranslation(hud.moneyRewardsTotalText, reason, DynamicTextDomain.HudRewards);
        ApplyTargetedDirectTextTranslation(hud.moneyRewardsListText, reason, DynamicTextDomain.HudRewards);
        var root = hud.moneyRewardsAnimator == null ? hud.moneyRewardsTotalText?.transform.parent?.gameObject : hud.moneyRewardsAnimator.gameObject;
        TargetedUiTranslator.TranslateRoot(root, reason);
    }

    public static void ApplyNewScrapFound(HUDManager? hud, string reason)
    {
        TargetedUiTranslator.TranslateHudScrapItemBoxes(hud, reason);
    }

    private static bool ApplyTargetedDirectTextTranslation(TMP_Text? text, string reason, DynamicTextDomain domain)
    {
        if (text == null)
        {
            return false;
        }

        var original = text.text;
        var translated = TargetedUiTranslator.TranslateDynamicTargeted(original, domain);
        if (string.Equals(original, translated, StringComparison.Ordinal))
        {
            FontFallbackService.ApplyFallback(text, original);
            RuntimeTextCollector.Record(text, original);
            return false;
        }

        text.text = translated;
        FontFallbackService.ApplyFallback(text, translated);
        Plugin.ReportTranslationHit();
        return true;
    }
}
