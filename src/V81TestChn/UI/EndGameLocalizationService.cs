using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

internal static class EndGameLocalizationService
{
    private const string DeadLocalizedText = "\uff08\u5df2\u6b7b\u4ea1\uff09";
    private const string DeceasedLocalizedText = "\u6b7b\u4ea1";
    private const string MissingLocalizedText = "\u5931\u8e2a";
    private const string EndGameHeaderLocalizedText = "\u7ee9\u6548\u62a5\u544a";
    private const string PlayersFiredTitleLocalizedText = "\u4f60\u5df2\u88ab\u516c\u53f8\u89e3\u96c7";
    private const string PlayersFiredReasonLocalizedText = "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u914d\u989d";
    private const string TextureSubfolder = "textures";
    private const string EndgameAllPlayersDeadTextureFile = "EndgameAllPlayersDeadOverlay.png";
    private const string EndgameStatsBoxesTextureFile = "EndgameStatsBoxesLocalized.png";
    private const string EndgameStatsDeceasedTextureFile = "EndgameStatsDeceased.png";
    private const string EndgameStatsMissingTextureFile = "EndgameStatsMissing.png";
    private const long MaxTextureBytes = 8L * 1024L * 1024L;
    private const long MaxTexturePixels = 4096L * 4096L;
    private static string? _textureDirectory;
    private static readonly Dictionary<string, Sprite?> SpriteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<Sprite> RetiredSprites = new();
    private static LocalizationLocale _cachedTextureLocale = LocalizationLocale.ZhCN;

    public static void Initialize(string pluginDir)
    {
        _textureDirectory = Path.Combine(pluginDir, TextureSubfolder);
        _cachedTextureLocale = LocaleService.CurrentLocale;
        LocaleService.LocaleChanged -= OnLocaleChanged;
        LocaleService.LocaleChanged += OnLocaleChanged;
    }

    public static void Shutdown()
    {
        LocaleService.LocaleChanged -= OnLocaleChanged;
        ClearCachedSprites();
        DestroyRetiredSprites();
        _textureDirectory = null;
    }

    private static void OnLocaleChanged(LocalizationLocale locale)
    {
        if (_cachedTextureLocale == locale)
        {
            return;
        }

        RetireCachedSprites();
        _cachedTextureLocale = locale;
    }

    public static void ApplyHudEndGameLocalization(HUDManager? hudManager, string stage)
    {
        if (hudManager?.statsUIElements == null)
        {
            return;
        }

        CleanupLegacyEndGameOverlays(hudManager.statsUIElements);
        LocalizeEndGameHeader(hudManager.statsUIElements, stage);
        LocalizePenaltyTexts(hudManager.statsUIElements, stage);
        LocalizePlayerNotesTexts(hudManager.statsUIElements, stage);
        LocalizeRuntimeDeadTexts(hudManager, stage);
        LocalizePlayerStateBadges(hudManager.statsUIElements, stage);
        LocalizeAllPlayersDeadOverlayImage(hudManager.statsUIElements, stage);
        LocalizeStatsBoxesImage(hudManager.statsUIElements, stage);
    }

    public static void ApplySpectateUiLocalization(HUDManager? hudManager, string stage)
    {
        if (hudManager == null)
        {
            return;
        }

        LocalizeSpectateDeadTexts(hudManager, stage);
        LocalizeSpectateBoxTexts(hudManager, stage);
        TryLocalizeSpectatingPlayerText(hudManager.spectatingPlayerText, stage);
    }

    public static void ApplyPlayersFiredStatsLocalization(HUDManager? hudManager, string stage)
    {
        if (hudManager == null)
        {
            return;
        }

        TryApplyKnownDynamicText(hudManager.EndOfRunStatsText, stage, "PlayersFiredStatsText");
        NormalizePlayersFiredScreenLayout(hudManager, stage);
        if (hudManager.playersFiredAnimator == null)
        {
            return;
        }

        foreach (var text in hudManager.playersFiredAnimator.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null ||
                ReferenceEquals(text, hudManager.EndOfRunStatsText) ||
                !LooksLikePlayersFiredStatsText(text.text))
            {
                continue;
            }

            TryApplyKnownDynamicText(text, stage, "PlayersFiredStatsFallback");
        }

        NormalizePlayersFiredScreenLayout(hudManager, stage);
    }

    public static void ApplyChallengeResultsLocalization(HUDManager? hudManager, string stage)
    {
        var elements = hudManager?.statsUIElements;
        var collected = elements?.challengeCollectedText;
        if (elements == null || collected == null)
        {
            return;
        }

        var source = collected.text?.Trim() ?? string.Empty;
        const string suffix = " Collected";
        if (source.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            var amount = source.Substring(0, source.Length - suffix.Length).Trim();
            if (amount.Length > 0)
            {
                ApplyLocalizedText(collected, $"\u5df2\u6536\u96c6\uff1a{amount}", stage, "ChallengeCollected");
            }
        }

        var root = collected.canvas != null ? collected.canvas.transform : collected.transform.parent;
        if (root == null)
        {
            return;
        }

        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            var trimmed = text.text?.Trim() ?? string.Empty;
            var localized = trimmed switch
            {
                "CHALLENGE RESULTS:" => "\u6311\u6218\u7ed3\u7b97\uff1a",
                "Your rank:" => "\u4f60\u7684\u6392\u540d\uff1a",
                "(See how you compare to friends in the main menu leaderboard!)" => "\uff08\u53ef\u5728\u4e3b\u83dc\u5355\u6392\u884c\u699c\u4e2d\u67e5\u770b\u4f60\u4e0e\u597d\u53cb\u7684\u6392\u540d\u5bf9\u6bd4\uff09",
                _ => string.Empty
            };
            if (localized.Length > 0)
            {
                ApplyLocalizedText(text, localized, stage, "ChallengeFixedLabel");
            }
        }
    }

    public static void TryNormalizePlayersFiredText(TMP_Text? text, string stage)
    {
        if (text == null)
        {
            return;
        }

        var hudManager = HUDManager.Instance;
        if (hudManager != null &&
            !ReferenceEquals(text, hudManager.EndOfRunStatsText) &&
            (hudManager.playersFiredAnimator == null || !text.transform.IsChildOf(hudManager.playersFiredAnimator.transform)))
        {
            return;
        }

        NormalizePlayersFiredText(text, stage, new HashSet<int>());
    }

    public static void ApplyChallengeSlotLocalization(ChallengeLeaderboardSlot? slot, string stage)
    {
        if (slot?.scrapCollectedText == null)
        {
            return;
        }

        var text = slot.scrapCollectedText;
        var trimmed = text.text?.Trim() ?? string.Empty;
        var localized = string.Empty;
        const string collectedSuffix = " Collected";
        if (trimmed.EndsWith(collectedSuffix, StringComparison.OrdinalIgnoreCase))
        {
            var amount = trimmed.Substring(0, trimmed.Length - collectedSuffix.Length).Trim();
            if (amount.Length > 0)
            {
                localized = $"\u5df2\u6536\u96c6\uff1a{amount}";
            }
        }
        else if (string.Equals(trimmed, "Deceased", StringComparison.OrdinalIgnoreCase))
        {
            localized = DeceasedLocalizedText;
        }
        else if (string.Equals(trimmed, "(Removed score)", StringComparison.OrdinalIgnoreCase))
        {
            localized = "\uff08\u6210\u7ee9\u5df2\u79fb\u9664\uff09";
        }

        if (localized.Length > 0)
        {
            localized = TraditionalChineseOutputAdapter.ConvertForActiveLocale(localized);
            text.text = localized;
            FontFallbackService.ApplyFallback(text, localized);
            ApplySingleLineCompactLayout(text, 0.62f);
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=ChallengeLeaderboard action=applied value={text.text}");
        }
    }

    internal static void ApplySingleLineCompactLayout(TMP_Text? text, float minimumScale = 0.62f)
    {
        if (text == null)
        {
            return;
        }

        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        var maximum = text.fontSize > 0f ? text.fontSize : text.fontSizeMax;
        if (maximum <= 0f)
        {
            return;
        }

        text.enableAutoSizing = true;
        text.fontSizeMax = maximum;
        text.fontSizeMin = Math.Max(6f, maximum * minimumScale);
    }

    private static void LocalizeRuntimeDeadTexts(HUDManager hudManager, string stage)
    {
        foreach (var text in hudManager.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null || string.IsNullOrWhiteSpace(text.text))
            {
                continue;
            }

            var trimmed = text.text.Trim();
            if (IsKnownPlayerUsernameText(trimmed))
            {
                continue;
            }

            if (string.Equals(trimmed, "(Dead)", StringComparison.OrdinalIgnoreCase))
            {
                ApplyLocalizedText(text, DeadLocalizedText, stage, "EndGameDeadLabel");
            }
            else if (string.Equals(trimmed, "Deceased", StringComparison.OrdinalIgnoreCase))
            {
                ApplyLocalizedText(text, DeceasedLocalizedText, stage, "EndGameDeceasedLabel");
            }
            else if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, text.text, out var rewritten))
            {
                ApplyDisplayText(text, rewritten, stage, "EndGameStatusLabel");
            }
        }
    }

    private static void LocalizePenaltyTexts(EndOfGameStatUIElements elements, string stage)
    {
        TryApplyKnownDynamicText(elements.penaltyAddition, stage, "EndGamePenaltyAddition");
        TryApplyKnownDynamicText(elements.penaltyTotal, stage, "EndGamePenaltyTotal");
    }

    private static void LocalizePlayerNotesTexts(EndOfGameStatUIElements elements, string stage)
    {
        if (elements.playerNotesText == null)
        {
            return;
        }

        foreach (var text in elements.playerNotesText)
        {
            TryApplyKnownDynamicText(text, stage, "EndGamePlayerNotes");
        }
    }

    private static void LocalizeEndGameHeader(EndOfGameStatUIElements elements, string stage)
    {
        var root = elements.gradeLetter?.canvas?.transform ?? elements.quotaNumerator?.canvas?.transform;
        if (root == null)
        {
            return;
        }

        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null || !IsEndGameHeaderText(text))
            {
                continue;
            }

            var headerText = TraditionalChineseOutputAdapter.ConvertForActiveLocale(EndGameHeaderLocalizedText);
            text.gameObject.SetActive(true);
            text.enabled = true;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.text = headerText;
            if (text.color.a < 0.9f)
            {
                var color = text.color;
                color.a = 1f;
                text.color = color;
            }

            FontFallbackService.ApplyFallback(text, headerText);
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=EndGameHeader action=applied path={BuildPath(text.transform)} text={text.text}");
            return;
        }
    }

    private static bool IsEndGameHeaderText(TMP_Text text)
    {
        var path = BuildPath(text.transform);
        if (string.Equals(text.name, "HeaderText", StringComparison.OrdinalIgnoreCase) &&
            path.IndexOf("/EndgameStats/Text/HeaderText", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        var trimmed = text.text?.Trim();
        return string.Equals(trimmed, "PERFORMANCE REPORT", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "\u5de5\u4f5c\u7ee9\u6548\u62a5\u544a", StringComparison.Ordinal) ||
               string.Equals(trimmed, EndGameHeaderLocalizedText, StringComparison.Ordinal) ||
               string.Equals(trimmed, TraditionalChineseOutputAdapter.ConvertForActiveLocale(EndGameHeaderLocalizedText), StringComparison.Ordinal);
    }

    private static void NormalizePlayersFiredScreenLayout(HUDManager hudManager, string stage)
    {
        var seen = new HashSet<int>();
        NormalizePlayersFiredText(hudManager.EndOfRunStatsText, stage, seen);

        if (hudManager.playersFiredAnimator == null)
        {
            return;
        }

        foreach (var text in hudManager.playersFiredAnimator.GetComponentsInChildren<TMP_Text>(true))
        {
            NormalizePlayersFiredText(text, stage, seen);
        }
    }

    private static void NormalizePlayersFiredText(TMP_Text? text, string stage, HashSet<int> seen)
    {
        if (text == null || !seen.Add(text.GetInstanceID()))
        {
            return;
        }

        var trimmed = text.text?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return;
        }

        if (LooksLikePlayersFiredTitle(trimmed))
        {
            ApplyPlayersFiredTextLayout(text, PlayersFiredTitleLocalizedText, stage, "PlayersFiredTitle", 1900f, 180f, 32f, 72f);
            return;
        }

        if (LooksLikePlayersFiredReason(trimmed))
        {
            ApplyPlayersFiredTextLayout(text, PlayersFiredReasonLocalizedText, stage, "PlayersFiredReason", 1900f, 110f, 22f, 40f);
        }
    }

    private static bool LooksLikePlayersFiredTitle(string trimmed)
    {
        return string.Equals(trimmed, "YOU ARE FIRED.", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "YOU ARE FIRED", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "\u4f60\u88ab\u89e3\u96c7\u4e86\uff01", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u4f60\u5df2\u88ab\u516c\u53f8\u89e3\u96c7\u3002", StringComparison.Ordinal) ||
               string.Equals(trimmed, PlayersFiredTitleLocalizedText, StringComparison.Ordinal) ||
               string.Equals(trimmed, TraditionalChineseOutputAdapter.ConvertForActiveLocale(PlayersFiredTitleLocalizedText), StringComparison.Ordinal);
    }

    private static bool LooksLikePlayersFiredReason(string trimmed)
    {
        return string.Equals(trimmed, "You did not meet the profit quota before the deadline.", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "You did not meet the profit quota before the deadline", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, PlayersFiredReasonLocalizedText, StringComparison.Ordinal) ||
               string.Equals(trimmed, TraditionalChineseOutputAdapter.ConvertForActiveLocale(PlayersFiredReasonLocalizedText), StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u914d\u989d\u3002", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u6307\u6807", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u672a\u80fd\u6309\u671f\u5b8c\u6210\u5229\u6da6\u6307\u6807\u3002", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u4f60\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u8fbe\u6210\u5229\u6da6\u914d\u989d\u3002", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u4f60\u672a\u80fd\u5728\u622a\u6b62\u65e5\u671f\u524d\u8fbe\u6210\u5229\u6da6\u6307\u6807\u3002", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u4f60\u672a\u80fd\u5728\u671f\u9650\u524d\u5b8c\u6210\u76ee\u6807\u91d1\u989d\u3002", StringComparison.Ordinal);
    }

    private static void ApplyPlayersFiredTextLayout(
        TMP_Text text,
        string localized,
        string stage,
        string target,
        float minWidth,
        float minHeight,
        float minFontSize,
        float maxFontSize)
    {
        localized = TraditionalChineseOutputAdapter.ConvertForActiveLocale(localized);
        if (!string.Equals(text.text, localized, StringComparison.Ordinal))
        {
            text.text = localized;
        }
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = minFontSize;
        text.fontSizeMax = maxFontSize;
        text.fontSize = Mathf.Clamp(text.fontSize, text.fontSizeMin, text.fontSizeMax);

        var rectTransform = text.rectTransform;
        if (rectTransform != null)
        {
            CenterPlayersFiredRectTransform(rectTransform, minWidth, minHeight);
        }

        FontFallbackService.ApplyFallback(text, localized);
        Plugin.LogRuntimeLocalizationEvent(
            $"NativeRelay[{stage}] target={target} action=layout-applied path={BuildPath(text.transform)} " +
            $"font={text.fontSize:0.#}/{text.fontSizeMin:0.#}-{text.fontSizeMax:0.#} text={text.text}");
    }

    private static void CenterPlayersFiredRectTransform(RectTransform rectTransform, float minWidth, float minHeight)
    {
        rectTransform.anchorMin = new Vector2(0.5f, rectTransform.anchorMin.y);
        rectTransform.anchorMax = new Vector2(0.5f, rectTransform.anchorMax.y);
        rectTransform.pivot = new Vector2(0.5f, rectTransform.pivot.y);
        rectTransform.anchoredPosition = new Vector2(0f, rectTransform.anchoredPosition.y);
        rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Max(rectTransform.rect.width, minWidth));
        rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(rectTransform.rect.height, minHeight));
    }

    private static void TryApplyKnownDynamicText(TMP_Text? text, string stage, string target)
    {
        if (text == null || string.IsNullOrWhiteSpace(text.text))
        {
            return;
        }

        if (!TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.EndGame, text.text, out var rewritten))
        {
            return;
        }

        ApplyDisplayText(text, rewritten, stage, target);
    }

    private static bool LooksLikePlayersFiredStatsText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value.IndexOf("Days on the job", StringComparison.OrdinalIgnoreCase) >= 0 ||
               value.IndexOf("Scrap value collected", StringComparison.OrdinalIgnoreCase) >= 0 ||
               value.IndexOf("Deaths", StringComparison.OrdinalIgnoreCase) >= 0 ||
               value.IndexOf("Steps taken", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static void TryRewriteSpectateDeadValue(TMP_Text? text, ref string value, string stage)
    {
        if (text == null || string.IsNullOrWhiteSpace(value) || !IsSpectateDeadLabel(text.transform))
        {
            return;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "(Dead)", StringComparison.OrdinalIgnoreCase))
        {
            value = TraditionalChineseOutputAdapter.ConvertForActiveLocale(DeadLocalizedText);
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=SpectateDeadLabel action=rewrite path={BuildPath(text.transform)} value={value}");
        }
        else if (string.Equals(trimmed, "Deceased", StringComparison.OrdinalIgnoreCase))
        {
            value = TraditionalChineseOutputAdapter.ConvertForActiveLocale(DeceasedLocalizedText);
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=SpectateDeceasedLabel action=rewrite path={BuildPath(text.transform)} value={value}");
        }
        else if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.SpectateStatus, value, out var rewritten))
        {
            value = rewritten;
            Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=SpectateStatusLabel action=rewrite path={BuildPath(text.transform)} value={value}");
        }
    }

    public static void TryLocalizeSpectateDeadLabel(TMP_Text? text, string stage)
    {
        if (text == null || string.IsNullOrWhiteSpace(text.text) || !IsSpectateDeadLabel(text.transform))
        {
            return;
        }

        var trimmed = text.text.Trim();
        if (string.Equals(trimmed, "(Dead)", StringComparison.OrdinalIgnoreCase))
        {
            ApplyLocalizedText(text, DeadLocalizedText, stage, "SpectateDeadLabel");
        }
        else if (string.Equals(trimmed, "Deceased", StringComparison.OrdinalIgnoreCase))
        {
            ApplyLocalizedText(text, DeceasedLocalizedText, stage, "SpectateDeceasedLabel");
        }
        else if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.SpectateStatus, text.text, out var rewritten))
        {
            ApplyDisplayText(text, rewritten, stage, "SpectateStatusLabel");
        }
    }

    public static void TryLocalizeSpectatingPlayerText(TMP_Text? text, string stage)
    {
        if (text == null || string.IsNullOrWhiteSpace(text.text))
        {
            return;
        }

        if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.SpectateStatus, text.text, out var rewritten))
        {
            ApplyDisplayText(text, rewritten, stage, "SpectatingPlayerText");
        }
    }

    private static void LocalizeSpectateDeadTexts(HUDManager hudManager, string stage)
    {
        foreach (var text in hudManager.GetComponentsInChildren<TMP_Text>(true))
        {
            TryLocalizeSpectateDeadLabel(text, stage);
        }
    }

    private static void LocalizeSpectateBoxTexts(HUDManager hudManager, string stage)
    {
        if (hudManager.SpectateBoxesContainer == null)
        {
            return;
        }

        foreach (var text in hudManager.SpectateBoxesContainer.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null || string.IsNullOrWhiteSpace(text.text) || !IsSpectateDeadLabel(text.transform))
            {
                continue;
            }

            var trimmed = text.text.Trim();
            if (IsKnownPlayerUsernameText(trimmed))
            {
                continue;
            }

            if (string.Equals(trimmed, "(Dead)", StringComparison.OrdinalIgnoreCase))
            {
                ApplyLocalizedText(text, DeadLocalizedText, stage, "SpectateBoxDeadLabel");
            }
            else if (string.Equals(trimmed, "Deceased", StringComparison.OrdinalIgnoreCase))
            {
                ApplyLocalizedText(text, DeceasedLocalizedText, stage, "SpectateBoxDeceasedLabel");
            }
            else if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.SpectateStatus, text.text, out var rewritten))
            {
                ApplyDisplayText(text, rewritten, stage, "SpectateBoxStatusLabel");
            }
        }
    }

    private static void LocalizePlayerStateBadges(EndOfGameStatUIElements elements, string stage)
    {
        var template = PickTemplate(elements);
        if (elements.playerStates == null)
        {
            return;
        }

        foreach (var stateImage in elements.playerStates)
        {
            if (stateImage == null)
            {
                continue;
            }

            if (!stateImage.enabled || stateImage.sprite == null)
            {
                SetOverlayActive(stateImage.transform, "__V81_EndgameStateOverlay", false);
                continue;
            }

            if (ReferenceEquals(stateImage.sprite, elements.deceasedIcon))
            {
                if (TryApplyLocalizedStateSprite(stateImage, EndgameStatsDeceasedTextureFile, stage, "deceased"))
                {
                    continue;
                }

                stateImage.enabled = false;
                var label = EnsureOverlayLabel(
                    stateImage.transform,
                    "__V81_EndgameStateOverlay",
                    template,
                    new Vector2(220f, 90f),
                    Vector2.zero,
                    DeceasedLocalizedText,
                    24f,
                    new Color(1f, 0.22f, 0.22f, 1f),
                    TextAlignmentOptions.Center);
                label.gameObject.SetActive(true);
                Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=EndGameState action=fallback-label state=deceased path={BuildPath(stateImage.transform)}");
                continue;
            }

            if (ReferenceEquals(stateImage.sprite, elements.missingIcon))
            {
                if (TryApplyLocalizedStateSprite(stateImage, EndgameStatsMissingTextureFile, stage, "missing"))
                {
                    continue;
                }

                stateImage.enabled = false;
                var label = EnsureOverlayLabel(
                    stateImage.transform,
                    "__V81_EndgameStateOverlay",
                    template,
                    new Vector2(220f, 90f),
                    Vector2.zero,
                    MissingLocalizedText,
                    24f,
                    new Color(1f, 0.22f, 0.22f, 1f),
                    TextAlignmentOptions.Center);
                label.gameObject.SetActive(true);
                Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target=EndGameState action=fallback-label state=missing path={BuildPath(stateImage.transform)}");
                continue;
            }

            SetOverlayActive(stateImage.transform, "__V81_EndgameStateOverlay", false);
        }
    }

    private static void LocalizeAllPlayersDeadOverlayImage(EndOfGameStatUIElements elements, string stage)
    {
        var overlay = elements.allPlayersDeadOverlay;
        if (overlay == null)
        {
            return;
        }

        if (!overlay.enabled)
        {
            DestroyChildIfExists(overlay.transform, "__V81_EndgameNoSurvivorsOverlay");
            DestroyChildIfExists(overlay.transform, "__V81_EndgameAllPlayersDeadTexture");
            return;
        }

        DestroyChildIfExists(overlay.transform, "__V81_EndgameNoSurvivorsOverlay");
        DestroyChildIfExists(overlay.transform, "__V81_EndgameAllScrapLostOverlay");
        DestroyChildIfExists(overlay.transform, "__V81_EndgameAllPlayersDeadTexture");

        var originalSprite = overlay.sprite;
        var originalType = overlay.type;
        var originalPreserveAspect = overlay.preserveAspect;
        var sprite = LoadSprite(EndgameAllPlayersDeadTextureFile, originalSprite);
        if (sprite == null)
        {
            Plugin.Log.LogWarning($"NativeRelay[{stage}] target=EndGameOverlay action=texture-missing file={EndgameAllPlayersDeadTextureFile}");
            return;
        }

        overlay.sprite = sprite;
        overlay.preserveAspect = originalPreserveAspect;
        overlay.type = originalType;
        overlay.color = Color.white;

        Plugin.LogRuntimeLocalizationEvent(
            $"NativeRelay[{stage}] target=EndGameOverlay action=applied path={BuildPath(overlay.transform)} " +
            $"type={overlay.type} preserveAspect={overlay.preserveAspect} imageRect={DescribeRect(overlay.rectTransform.rect)} " +
            $"templateSprite={DescribeSprite(originalSprite)} localizedSprite={DescribeSprite(sprite)}");
    }

    private static void LocalizeStatsBoxesImage(EndOfGameStatUIElements elements, string stage)
    {
        var image = FindStatsBoxesImage(elements);
        if (image == null)
        {
            return;
        }

        DestroyChildIfExists(image.transform, "__V81_EndgameGradeLabel");
        DestroyChildIfExists(image.transform, "__V81_EndgameGradeTexture");
        DestroyChildIfExists(image.transform, "__V81_EndgameCollectedTexture");

        var originalSprite = image.sprite;
        var originalType = image.type;
        var originalPreserveAspect = image.preserveAspect;
        var sprite = LoadSprite(EndgameStatsBoxesTextureFile, originalSprite);
        if (sprite == null)
        {
            Plugin.Log.LogWarning($"NativeRelay[{stage}] target=EndGameStatsBoxes action=texture-missing file={EndgameStatsBoxesTextureFile}");
            return;
        }

        image.sprite = sprite;
        image.preserveAspect = originalPreserveAspect;
        image.type = originalType;
        image.color = Color.white;
        Plugin.LogRuntimeLocalizationEvent(
            $"NativeRelay[{stage}] target=EndGameStatsBoxes action=applied path={BuildPath(image.transform)} " +
            $"type={image.type} preserveAspect={image.preserveAspect} imageRect={DescribeRect(image.rectTransform.rect)} " +
            $"templateSprite={DescribeSprite(originalSprite)} localizedSprite={DescribeSprite(sprite)}");
    }

    private static TMP_Text? PickTemplate(EndOfGameStatUIElements elements)
    {
        return elements.playerNamesText?.FirstOrDefault(text => text != null) ?? elements.gradeLetter;
    }

    private static Image? FindStatsBoxesImage(EndOfGameStatUIElements elements)
    {
        Image? bestCandidate = null;
        var bestScore = int.MinValue;
        ConsiderCandidate(ref bestCandidate, ref bestScore, FindBestImageOnAncestorChain(elements.quotaNumerator?.transform, elements), elements);
        ConsiderCandidate(ref bestCandidate, ref bestScore, FindBestImageOnAncestorChain(elements.gradeLetter?.transform, elements), elements);

        var root = elements.gradeLetter?.canvas?.transform ?? elements.quotaNumerator?.canvas?.transform;
        if (root != null)
        {
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (image == null || ReferenceEquals(image, elements.allPlayersDeadOverlay))
                {
                    continue;
                }

                var spriteName = image.sprite?.name;
                if (!string.IsNullOrWhiteSpace(spriteName) &&
                    spriteName.IndexOf("endgameStatsBoxes", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return image;
                }

                ConsiderCandidate(ref bestCandidate, ref bestScore, image, elements);
            }

            if (bestCandidate != null)
            {
                Plugin.LogRuntimeLocalizationEvent($"NativeRelay[EndGameStatsBoxes] action=fallback-candidate path={BuildPath(bestCandidate.transform)} score={bestScore} sprite={bestCandidate.sprite?.name ?? "<null>"}");
                return bestCandidate;
            }
        }

        return elements.quotaNumerator?.transform.parent?.GetComponent<Image>()
            ?? elements.gradeLetter?.transform.parent?.GetComponent<Image>();
    }

    private static Image? FindBestImageOnAncestorChain(Transform? start, EndOfGameStatUIElements elements)
    {
        var current = start;
        Image? bestCandidate = null;
        var bestScore = int.MinValue;
        while (current != null)
        {
            var image = current.GetComponent<Image>();
            if (image != null &&
                !ReferenceEquals(image, elements.allPlayersDeadOverlay) &&
                image.sprite != null)
            {
                var score = ScoreStatsBoxesCandidate(image, elements);
                Plugin.LogRuntimeLocalizationEvent($"NativeRelay[EndGameStatsBoxes] action=ancestor-candidate path={BuildPath(image.transform)} sprite={image.sprite.name} score={score}");
                if (score > bestScore)
                {
                    bestScore = score;
                    bestCandidate = image;
                }
            }

            current = current.parent;
        }

        return bestCandidate;
    }

    private static void ConsiderCandidate(ref Image? bestCandidate, ref int bestScore, Image? image, EndOfGameStatUIElements elements)
    {
        if (image == null)
        {
            return;
        }

        var score = ScoreStatsBoxesCandidate(image, elements);
        if (score > bestScore)
        {
            bestScore = score;
            bestCandidate = image;
        }
    }

    private static int ScoreStatsBoxesCandidate(Image image, EndOfGameStatUIElements elements)
    {
        var score = 0;
        var spriteName = image.sprite?.name ?? string.Empty;
        var path = BuildPath(image.transform);
        var rect = image.rectTransform.rect;

        if (spriteName.IndexOf("statsboxes", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            score += 1000;
        }

        if (spriteName.IndexOf("endgamestats", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            score += 120;
        }

        if (spriteName.IndexOf("statsbg", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            score -= 120;
        }

        if (path.IndexOf("/EndgameStats/", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            score += 40;
        }

        if (path.IndexOf("/Text/", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            score += 60;
        }

        if (rect.width >= 400f && rect.height >= 180f)
        {
            score += 25;
        }

        if (rect.width >= 700f && rect.height >= 500f)
        {
            score += 25;
        }

        if (image.transform == elements.quotaNumerator?.transform.parent)
        {
            score += 180;
        }

        if (image.transform == elements.gradeLetter?.transform.parent)
        {
            score += 180;
        }

        if (elements.quotaNumerator != null && image.rectTransform.rect.width > elements.quotaNumerator.rectTransform.rect.width * 2f)
        {
            score += 70;
        }

        if (elements.gradeLetter != null && image.rectTransform.rect.height > elements.gradeLetter.rectTransform.rect.height * 2f)
        {
            score += 40;
        }

        return score;
    }

    private static void CleanupLegacyEndGameOverlays(EndOfGameStatUIElements elements)
    {
        var root = elements.gradeLetter?.canvas?.transform ?? elements.quotaNumerator?.canvas?.transform;
        if (root == null)
        {
            return;
        }

        var legacyNames = new[]
        {
            "__V81_EndgameNoSurvivorsOverlay",
            "__V81_EndgameAllScrapLostOverlay",
            "__V81_EndgameAllPlayersDeadTexture",
            "__V81_EndgameGradeLabel",
            "__V81_EndgameGradeTexture",
            "__V81_EndgameCollectedTexture"
        };

        foreach (var transform in root.GetComponentsInChildren<Transform>(true))
        {
            if (transform == null)
            {
                continue;
            }

            if (legacyNames.Contains(transform.name, StringComparer.Ordinal))
            {
                UnityEngine.Object.Destroy(transform.gameObject);
            }
        }
    }

    private static TextMeshProUGUI EnsureOverlayLabel(
        Transform parent,
        string objectName,
        TMP_Text? template,
        Vector2 sizeDelta,
        Vector2 anchoredPosition,
        string localizedText,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        var existing = parent.Find(objectName);
        TextMeshProUGUI label;
        if (existing == null)
        {
            var overlayObject = new GameObject(objectName, typeof(RectTransform));
            overlayObject.transform.SetParent(parent, false);
            label = overlayObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
        }
        else
        {
            label = existing.GetComponent<TextMeshProUGUI>() ?? existing.gameObject.AddComponent<TextMeshProUGUI>();
        }

        var rectTransform = label.rectTransform;
        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.sizeDelta = sizeDelta;
        rectTransform.anchoredPosition = anchoredPosition;

        if (template != null)
        {
            label.font = template.font;
            label.fontSharedMaterial = template.fontSharedMaterial;
            label.characterSpacing = template.characterSpacing;
            label.wordSpacing = template.wordSpacing;
            label.lineSpacing = template.lineSpacing;
        }

        localizedText = TraditionalChineseOutputAdapter.ConvertForActiveLocale(localizedText);
        label.fontSize = fontSize;
        label.alignment = alignment;
        label.enableWordWrapping = false;
        label.color = color;
        label.text = localizedText;
        FontFallbackService.ApplyFallback(label, localizedText);
        return label;
    }

    private static void SetOverlayActive(Transform parent, string objectName, bool active)
    {
        var child = parent.Find(objectName);
        if (child != null)
        {
            child.gameObject.SetActive(active);
        }
    }

    private static void DestroyChildIfExists(Transform parent, string objectName)
    {
        var child = parent.Find(objectName);
        if (child != null)
        {
            UnityEngine.Object.Destroy(child.gameObject);
        }
    }

    private static void ApplyLocalizedText(TMP_Text text, string localized, string stage, string target)
    {
        ApplyDisplayText(text, TraditionalChineseOutputAdapter.ConvertForActiveLocale(localized), stage, target);
    }

    private static void ApplyDisplayText(TMP_Text text, string localized, string stage, string target)
    {
        if (!string.Equals(text.text, localized, StringComparison.Ordinal))
        {
            text.text = localized;
        }

        FontFallbackService.ApplyFallback(text, localized);
        Plugin.LogRuntimeLocalizationEvent($"NativeRelay[{stage}] target={target} action=applied path={BuildPath(text.transform)} text={text.text}");
    }

    private static bool TryApplyLocalizedStateSprite(Image stateImage, string textureFileName, string stage, string state)
    {
        var originalSprite = stateImage.sprite;
        var originalType = stateImage.type;
        var originalPreserveAspect = stateImage.preserveAspect;
        var sprite = LoadSprite(textureFileName, originalSprite);
        if (sprite == null)
        {
            Plugin.Log.LogWarning($"NativeRelay[{stage}] target=EndGameState action=texture-missing state={state} file={textureFileName}");
            return false;
        }

        stateImage.enabled = true;
        stateImage.sprite = sprite;
        stateImage.type = originalType;
        stateImage.preserveAspect = originalPreserveAspect;
        stateImage.color = Color.white;
        SetOverlayActive(stateImage.transform, "__V81_EndgameStateOverlay", false);
        Plugin.LogRuntimeLocalizationEvent(
            $"NativeRelay[{stage}] target=EndGameState action=applied-sprite state={state} path={BuildPath(stateImage.transform)} " +
            $"type={stateImage.type} preserveAspect={stateImage.preserveAspect} imageRect={DescribeRect(stateImage.rectTransform.rect)} " +
            $"templateSprite={DescribeSprite(originalSprite)} localizedSprite={DescribeSprite(sprite)}");
        return true;
    }

    private static Sprite? LoadSprite(string fileName, Sprite? templateSprite = null)
    {
        if (_cachedTextureLocale != LocaleService.CurrentLocale)
        {
            RetireCachedSprites();
            _cachedTextureLocale = LocaleService.CurrentLocale;
        }

        var cacheKey = BuildSpriteCacheKey(fileName, templateSprite);
        if (SpriteCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        if (string.IsNullOrWhiteSpace(_textureDirectory))
        {
            return null;
        }

        var path = LocaleService.ResolveTexturePathInDirectory(_textureDirectory, fileName);
        if (!File.Exists(path))
        {
            SpriteCache[cacheKey] = null;
            return null;
        }

        Texture2D? texture = null;
        try
        {
            var fileInfo = new FileInfo(path);
            if (fileInfo.Length > MaxTextureBytes)
            {
                Plugin.Log.LogWarning($"NativeRelay[EndGameTexture] action=file-too-large file={fileName} bytes={fileInfo.Length} max={MaxTextureBytes}");
                SpriteCache[cacheKey] = null;
                return null;
            }

            var data = File.ReadAllBytes(path);
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, data, false))
            {
                UnityEngine.Object.Destroy(texture);
                texture = null;
                SpriteCache[cacheKey] = null;
                return null;
            }

            if (IsDecodedTextureTooLarge(texture))
            {
                Plugin.Log.LogWarning(
                    $"NativeRelay[EndGameTexture] action=decoded-texture-too-large file={fileName} " +
                    $"width={texture.width} height={texture.height} pixels={(long)texture.width * texture.height} maxPixels={MaxTexturePixels}");
                UnityEngine.Object.Destroy(texture);
                texture = null;
                SpriteCache[cacheKey] = null;
                return null;
            }

            texture.name = fileName;
            texture.wrapMode = TextureWrapMode.Clamp;
            var spriteSize = ResolveSpriteRectSize(templateSprite, texture.width, texture.height);
            var spriteRect = new Rect(0f, 0f, spriteSize.x, spriteSize.y);
            var pivot = ResolveSpritePivot(templateSprite, spriteRect);
            var border = ResolveSpriteBorder(templateSprite, spriteRect);
            var pixelsPerUnit = templateSprite?.pixelsPerUnit ?? 100f;
            var sprite = Sprite.Create(texture, spriteRect, pivot, pixelsPerUnit, 0u, SpriteMeshType.FullRect, border);
            sprite.name = Path.GetFileNameWithoutExtension(fileName);
            SpriteCache[cacheKey] = sprite;
            texture = null;
            return sprite;
        }
        catch (Exception ex)
        {
            if (texture != null)
            {
                UnityEngine.Object.Destroy(texture);
            }

            Plugin.Log.LogWarning($"NativeRelay[EndGameTexture] action=load-failed file={fileName} error={ex.GetType().Name}: {ex.Message}");
            SpriteCache[cacheKey] = null;
            return null;
        }
    }

    private static void ClearCachedSprites()
    {
        var destroyedSpriteIds = new HashSet<int>();
        var destroyedTextureIds = new HashSet<int>();
        foreach (var sprite in SpriteCache.Values)
        {
            if (sprite == null || !destroyedSpriteIds.Add(sprite.GetInstanceID()))
            {
                continue;
            }

            var texture = sprite.texture;
            UnityEngine.Object.Destroy(sprite);
            if (texture != null && destroyedTextureIds.Add(texture.GetInstanceID()))
            {
                UnityEngine.Object.Destroy(texture);
            }
        }

        SpriteCache.Clear();
    }

    private static void RetireCachedSprites()
    {
        foreach (var sprite in SpriteCache.Values)
        {
            if (sprite != null)
            {
                RetiredSprites.Add(sprite);
            }
        }

        SpriteCache.Clear();
    }

    private static void DestroyRetiredSprites()
    {
        var destroyedSpriteIds = new HashSet<int>();
        var destroyedTextureIds = new HashSet<int>();
        foreach (var sprite in RetiredSprites)
        {
            if (sprite == null || !destroyedSpriteIds.Add(sprite.GetInstanceID()))
            {
                continue;
            }

            var texture = sprite.texture;
            UnityEngine.Object.Destroy(sprite);
            if (texture != null && destroyedTextureIds.Add(texture.GetInstanceID()))
            {
                UnityEngine.Object.Destroy(texture);
            }
        }

        RetiredSprites.Clear();
    }

    private static bool IsDecodedTextureTooLarge(Texture2D texture)
    {
        if (texture.width <= 0 || texture.height <= 0)
        {
            return true;
        }

        return (long)texture.width * texture.height > MaxTexturePixels;
    }

    private static string BuildSpriteCacheKey(string fileName, Sprite? templateSprite)
    {
        if (templateSprite == null)
        {
            return fileName;
        }

        var rect = templateSprite.rect;
        var pivot = templateSprite.pivot;
        var border = templateSprite.border;
        return $"{fileName}|rect={Mathf.RoundToInt(rect.width)}x{Mathf.RoundToInt(rect.height)}|pivot={Mathf.RoundToInt(pivot.x)},{Mathf.RoundToInt(pivot.y)}|ppu={Mathf.RoundToInt(templateSprite.pixelsPerUnit * 1000f)}|border={Mathf.RoundToInt(border.x)},{Mathf.RoundToInt(border.y)},{Mathf.RoundToInt(border.z)},{Mathf.RoundToInt(border.w)}";
    }

    private static Vector2Int ResolveSpriteRectSize(Sprite? templateSprite, int textureWidth, int textureHeight)
    {
        if (templateSprite == null)
        {
            return new Vector2Int(textureWidth, textureHeight);
        }

        var rect = templateSprite.rect;
        var width = Mathf.Clamp(Mathf.RoundToInt(rect.width), 1, textureWidth);
        var height = Mathf.Clamp(Mathf.RoundToInt(rect.height), 1, textureHeight);
        return new Vector2Int(width, height);
    }

    private static Vector2 ResolveSpritePivot(Sprite? templateSprite, Rect spriteRect)
    {
        if (templateSprite == null || spriteRect.width <= 0f || spriteRect.height <= 0f)
        {
            return new Vector2(0.5f, 0.5f);
        }

        return new Vector2(
            Mathf.Clamp01(templateSprite.pivot.x / Mathf.Max(templateSprite.rect.width, 1f)),
            Mathf.Clamp01(templateSprite.pivot.y / Mathf.Max(templateSprite.rect.height, 1f)));
    }

    private static Vector4 ResolveSpriteBorder(Sprite? templateSprite, Rect spriteRect)
    {
        if (templateSprite == null)
        {
            return Vector4.zero;
        }

        var border = templateSprite.border;
        return new Vector4(
            Mathf.Clamp(border.x, 0f, spriteRect.width),
            Mathf.Clamp(border.y, 0f, spriteRect.height),
            Mathf.Clamp(border.z, 0f, spriteRect.width),
            Mathf.Clamp(border.w, 0f, spriteRect.height));
    }

    private static string DescribeSprite(Sprite? sprite)
    {
        if (sprite == null)
        {
            return "<null>";
        }

        return $"{sprite.name}|rect={DescribeRect(sprite.rect)}|pivot={DescribeVector2(sprite.pivot)}|ppu={sprite.pixelsPerUnit:0.###}|border={DescribeVector4(sprite.border)}";
    }

    private static string DescribeRect(Rect rect)
    {
        return $"{rect.x:0.###},{rect.y:0.###},{rect.width:0.###},{rect.height:0.###}";
    }

    private static string DescribeVector2(Vector2 vector)
    {
        return $"{vector.x:0.###},{vector.y:0.###}";
    }

    private static string DescribeVector4(Vector4 vector)
    {
        return $"{vector.x:0.###},{vector.y:0.###},{vector.z:0.###},{vector.w:0.###}";
    }

    private static string BuildPath(Transform? transform)
    {
        if (transform == null)
        {
            return "<null>";
        }

        var path = transform.name;
        var current = transform.parent;
        while (current != null)
        {
            path = $"{current.name}/{path}";
            current = current.parent;
        }

        return path;
    }

    private static bool IsSpectateDeadLabel(Transform? transform)
    {
        if (transform == null)
        {
            return false;
        }

        if (transform.name.IndexOf("DeadOrAlive", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return false;
        }

        var path = BuildPath(transform);
        if (path.IndexOf("DeathScreen/SpectateUI/", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return false;
        }

        return true;
    }

    private static bool IsKnownPlayerUsernameText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var players = StartOfRound.Instance?.allPlayerScripts;
        if (players == null)
        {
            return false;
        }

        var trimmed = value.Trim();
        foreach (var player in players)
        {
            var username = player?.playerUsername;
            if (!string.IsNullOrWhiteSpace(username) &&
                string.Equals(trimmed, username.Trim(), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
