using System;
using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static class HudEndGameLocalizationService
{
    private const string PilotComputerLocalizedText = "\u5bfc\u822a\u7535\u8111";

    public static void ApplyPlayersFiredAfterDeadline(string reason)
    {
        ApplyPlayersFiredScreen(HUDManager.Instance, reason);
    }

    public static void ApplyNewDeadline(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return;
        }

        var root = hud.reachedProfitQuotaAnimator == null ? null : hud.reachedProfitQuotaAnimator.gameObject;
        TargetedUiTranslator.TranslateRoot(root, reason);
        DirectTextLocalizationService.ApplyComposite(hud.reachedProfitQuotaBonusText, reason);
        ApplyVoteAndDeadlineText(hud, reason);
    }

    public static void ApplyVoteAndDeadlineText(HUDManager? hud, string reason)
    {
        TargetedUiTranslator.TranslateHudVoteAndDeadlineText(hud, reason);
    }

    public static void ApplyDialogueSegments(DialogueSegment[]? dialogueArray, string reason)
    {
        if (dialogueArray == null)
        {
            return;
        }

        var pilotComputerText = TraditionalChineseOutputAdapter.ConvertForActiveLocale(PilotComputerLocalizedText);
        foreach (var segment in dialogueArray)
        {
            if (segment == null)
            {
                continue;
            }

            var isPilot = IsPilotComputerHeader(segment.speakerText, pilotComputerText) ||
                          (string.IsNullOrWhiteSpace(segment.speakerText) && LooksLikePilotComputerBody(segment.bodyText));
            TryTranslateDialogueSegmentText(ref segment.speakerText);
            TryTranslateDialogueSegmentText(ref segment.bodyText);

            if (isPilot && (string.IsNullOrWhiteSpace(segment.speakerText) || IsPilotComputerHeader(segment.speakerText, pilotComputerText)))
            {
                segment.speakerText = pilotComputerText;
            }
        }
    }

    public static void ApplyDialogueHud(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return;
        }

        TryTranslateDialogueText(hud.dialogeBoxHeaderText, reason, isHeader: true);
        TryTranslateDialogueText(hud.dialogeBoxText, reason, isHeader: false);
        NormalizePilotComputerHeader(hud, reason);
    }

    public static void TryNormalizeDialogueBoxText(TMP_Text? text, string reason)
    {
        var hud = HUDManager.Instance;
        if (hud == null ||
            text == null ||
            (!ReferenceEquals(text, hud.dialogeBoxHeaderText) && !ReferenceEquals(text, hud.dialogeBoxText)))
        {
            return;
        }

        var isHeader = ReferenceEquals(text, hud.dialogeBoxHeaderText);
        TryTranslateDialogueText(text, reason, isHeader);
        // Vanilla assigns the header first. The body still belongs to the previous speaker at that point.
        if (!isHeader) NormalizePilotComputerHeader(hud, reason);
    }

    private static void TryTranslateDialogueSegmentText(ref string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if ((TranslationService.TryTranslate(value, out var translated) ||
             TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, value, out translated)) &&
            !string.Equals(translated, value, StringComparison.Ordinal))
        {
            value = translated;
        }
    }

    private static void TryTranslateDialogueText(TMP_Text? text, string reason, bool isHeader)
    {
        if (text == null || string.IsNullOrWhiteSpace(text.text))
        {
            return;
        }

        var current = text.text;
        if ((TranslationService.TryTranslate(current, out var translated) ||
             TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, current, out translated)) &&
            !string.Equals(translated, current, StringComparison.Ordinal))
        {
            text.text = translated;
            current = translated;
            Plugin.ReportTranslationHit();
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{reason}] target=DialogueBox action=applied name={text.name} text={translated}");
        }

        if (isHeader)
        {
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        FontFallbackService.ApplyFallback(text, current);
    }

    private static void NormalizePilotComputerHeader(HUDManager hud, string reason)
    {
        var header = hud.dialogeBoxHeaderText;
        var body = hud.dialogeBoxText?.text;
        if (header == null || !LooksLikePilotComputerBody(body))
        {
            return;
        }

        var pilotComputerText = TraditionalChineseOutputAdapter.ConvertForActiveLocale(PilotComputerLocalizedText);
        var current = header.text?.Trim();
        if (!string.IsNullOrWhiteSpace(current) && !IsPilotComputerHeader(current, pilotComputerText))
        {
            return;
        }

        if (!string.Equals(header.text, pilotComputerText, StringComparison.Ordinal))
        {
            header.text = pilotComputerText;
        }

        header.gameObject.SetActive(true);
        header.enabled = true;
        header.enableWordWrapping = false;
        header.overflowMode = TextOverflowModes.Overflow;
        FontFallbackService.ApplyFallback(header, pilotComputerText);
        Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{reason}] target=DialogueBoxHeader action=pilot-computer text={header.text}");
    }

    private static bool IsPilotComputerHeader(string? value, string activePilotComputerText)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return string.Equals(trimmed, "PILOT COMPUTER", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, PilotComputerLocalizedText, StringComparison.Ordinal) ||
               string.Equals(trimmed, activePilotComputerText, StringComparison.Ordinal) ||
               string.Equals(TerminalInputRules.NormalizeTraditionalChineseInput(trimmed), PilotComputerLocalizedText, StringComparison.Ordinal);
    }

    internal static bool LooksLikePilotComputerBody(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        const string farewell = "The Company must minimize risk of damage to proprietary hardware. Goodbye!";
        var body = value.Trim();
        if (body.Equals(farewell, StringComparison.OrdinalIgnoreCase) ||
            (body.StartsWith("公司", StringComparison.Ordinal) &&
             TranslationService.TryTranslateFastExact(farewell, out var localizedFarewell) &&
             body.Equals(localizedFarewell, StringComparison.Ordinal))) return true;

        var text = TerminalInputRules.NormalizeTraditionalChineseInput(body);
        return (text.IndexOf("No response from crew", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("Emergency code", StringComparison.OrdinalIgnoreCase) >= 0) ||
               ((text.IndexOf("\u672a\u6536\u5230\u8239\u5458\u56de\u5e94", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u672a\u6536\u5230\u8fd4\u822a\u8239\u5458\u56de\u5e94", StringComparison.Ordinal) >= 0) &&
                (text.IndexOf("\u7d27\u6025\u4ee3\u7801", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u7d27\u6025\u7a0b\u5e8f\u7801", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u5c1a\u672a\u8fd4\u822a", StringComparison.Ordinal) >= 0)) ||
               (text.IndexOf("closest safe spaceport", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("items", StringComparison.OrdinalIgnoreCase) >= 0) ||
               (text.IndexOf("\u6700\u8fd1\u7684\u5b89\u5168\u592a\u7a7a\u6e2f", StringComparison.Ordinal) >= 0 &&
                (text.IndexOf("\u7269\u54c1\u5df2\u4e22\u5931", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u7269\u54c1\u5df2\u9057\u5931", StringComparison.Ordinal) >= 0)) ||
               (text.IndexOf("vote", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("autopilot", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("leave early", StringComparison.OrdinalIgnoreCase) >= 0) ||
               (text.IndexOf("\u6295\u7968", StringComparison.Ordinal) >= 0 &&
                text.IndexOf("\u81ea\u52a8\u9a7e\u9a76", StringComparison.Ordinal) >= 0 &&
                (text.IndexOf("\u63d0\u524d\u79bb\u5f00", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u63d0\u65e9\u79bb\u5f00", StringComparison.Ordinal) >= 0)) ||
               (text.IndexOf("autopilot ship will leave at midnight", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("return quickly", StringComparison.OrdinalIgnoreCase) >= 0) ||
               (text.IndexOf("\u81ea\u52a8\u9a7e\u9a76\u98de\u8239\u5c06\u5728\u5348\u591c\u79bb\u5f00", StringComparison.Ordinal) >= 0 &&
                (text.IndexOf("\u8bf7\u5c3d\u5feb\u8fd4\u56de", StringComparison.Ordinal) >= 0 ||
                 text.IndexOf("\u8bf7\u5118\u5feb\u8fd4\u56de", StringComparison.Ordinal) >= 0)) ||
               (text.IndexOf("autopilot is leaving due to dangerous conditions", StringComparison.OrdinalIgnoreCase) >= 0) ||
               (text.IndexOf("\u81ea\u52a8\u9a7e\u9a76", StringComparison.Ordinal) >= 0 &&
                text.IndexOf("\u73af\u5883\u5371\u9669", StringComparison.Ordinal) >= 0) ||
               (text.IndexOf("full carrying capacity", StringComparison.OrdinalIgnoreCase) >= 0 &&
                text.IndexOf("cannot leave", StringComparison.OrdinalIgnoreCase) >= 0) ||
               (text.IndexOf("\u6700\u5927\u8f7d\u91cd\u4e0a\u9650", StringComparison.Ordinal) >= 0 &&
                text.IndexOf("\u65e0\u6cd5\u8d77\u98de", StringComparison.Ordinal) >= 0);
    }

    public static bool TranslateShipLeaveEarlyWarning(string? source, out string translated)
    {
        return TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, source, out translated);
    }

    public static void ApplySpectateUi(HUDManager? hud, string reason)
    {
        EndGameLocalizationService.ApplySpectateUiLocalization(hud, reason);
    }

    public static void ApplyHudEndGame(HUDManager? hud, string reason)
    {
        EndGameLocalizationService.ApplyHudEndGameLocalization(hud, reason);
    }

    public static void ApplyPlayersFiredScreen(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return;
        }

        TargetedUiTranslator.TranslateHudPlayersFiredScreen(hud, reason);
        EndGameLocalizationService.ApplyPlayersFiredStatsLocalization(hud, reason);
    }

    public static void TryNormalizePlayersFiredText(TMP_Text? text, string reason)
    {
        EndGameLocalizationService.TryNormalizePlayersFiredText(text, reason);
    }

    public static void ApplyChallengeSlot(ChallengeLeaderboardSlot? slot, string reason)
    {
        EndGameLocalizationService.ApplyChallengeSlotLocalization(slot, reason);
    }

    public static bool TryTranslateEndOfRunStatsText(TMP_Text text, ref string value, string reason)
    {
        if (!ReferenceEquals(text, HUDManager.Instance?.EndOfRunStatsText))
        {
            return false;
        }

        FontFallbackService.ApplyFallback(text, value);
        if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, value, out var translated) &&
            !string.Equals(translated, value, StringComparison.Ordinal))
        {
            value = translated;
            FontFallbackService.ApplyFallback(text, translated);
            Plugin.ReportTranslationHit();
        }
        else
        {
            RuntimeTextCollector.Record(text, value);
        }

        return true;
    }

    public static void TryRewriteSpectateDeadValue(TMP_Text? text, ref string value, string reason)
    {
        EndGameLocalizationService.TryRewriteSpectateDeadValue(text, ref value, reason);
    }

    public static void TryLocalizeSpectateDeadLabel(TMP_Text? text, string reason)
    {
        EndGameLocalizationService.TryLocalizeSpectateDeadLabel(text, reason);
    }

}
