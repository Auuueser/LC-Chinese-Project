using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace V81TestChn;

internal static class TargetedUiTranslator
{
    [System.ThreadStatic]
    private static int _dropdownRefreshDepth;

    private static readonly HashSet<int> QuickMenuTranslated = new();
    private static readonly MenuFrameBudget MenuBudget = new();
    private static readonly long MenuTimeBudgetTicks = Math.Max(1, System.Diagnostics.Stopwatch.Frequency * 3 / 4000); // 0.75 ms
    internal static bool HasMenuTime() => MenuBudget.HasTimeRemaining(Time.frameCount,
        System.Diagnostics.Stopwatch.GetTimestamp(), MenuTimeBudgetTicks);
    private static bool SpendMenuComponent() => HasMenuTime() &&
        MenuBudget.TrySpendComponent(Time.frameCount, RuntimePerformanceSettings.MenuTranslationWorkBudgetPerFrame);
    private static bool SpendMenuNode() => HasMenuTime() &&
        MenuBudget.TrySpendNode(Time.frameCount, RuntimePerformanceSettings.MenuTranslationWorkBudgetPerFrame);
    private static readonly HashSet<int> HudChatOutputTranslationPending = new();
    private static readonly HashSet<int> HudChatOutputTranslationRunning = new();
    private static readonly Dictionary<int, int> HudChatOutputTranslationGenerations = new();
    private static readonly BoundedCache<int, ProcessedTextState> TranslationProcessedCache = new(16384);
    private static readonly BoundedCache<int, List<int>> TmpDropdownOptionTextCache = new(16384);
    private static readonly BoundedCache<int, List<int>> DropdownOptionTextCache = new(16384);
    private static readonly Dictionary<int, ChatOutputState> ChatOutputStates = new();
    private static readonly Dictionary<int, CursorTipState> CursorTipStates = new();
    private static readonly Dictionary<int, PlanetRiskTextPair> PlanetRiskTextPairCache = new();
    private static readonly Dictionary<int, TMP_Text[]> DebugMenuStateTextCache = new();
    private static readonly List<TMP_Dropdown> TmpDropdownScanBuffer = new();
    private static readonly List<Dropdown> DropdownScanBuffer = new();
    private static readonly List<TMP_Text> TmpTextScanBuffer = new();
    private static readonly List<Text> UiTextScanBuffer = new();
    private static readonly List<TextMesh> TextMeshScanBuffer = new();
    private static readonly List<InteractTrigger> InteractTriggerScanBuffer = new();
    private static readonly List<TMP_Text> PlanetRiskTmpTextScanBuffer = new();
    private static readonly HashSet<int> HudEventSeenObjects = new();
    private const int ChatLineCacheLimit = 256;
    private const int ChatHistoryReferenceLimit = 1024;
    private const float PlanetInfoSummaryMiddleThreshold = 0.68f;
    private const float PlanetInfoSummaryAutoSizeMinScale = 0.84f;
    private const string PlanetRiskTitleObjectName = "HazardLevel";
    private const string PlanetRiskTitleLocalizedText = "\u5371\u9669\u7b49\u7ea7\uff1a";
    private const string PlanetRiskValueObjectName = "HazardLevelLetter";
    private const int PlanetRiskMergeLogLimit = 6;
    private const string ChallengeSaveCollectedLabelObjectName = "V81TestChn_ChallengeCollectedLabel";
    private const float ChallengeSaveAmountBandMin = 0.50f;
    private const float ChallengeSaveLabelBandMin = 0.12f;
    private const float ChallengeSaveLabelBandMax = 0.52f;
    private static bool _sceneUnloadSubscribed;
    private static bool _hudChatOutputDeferredByRoundTransition;
    private static int _planetRiskMergeLogRemaining = PlanetRiskMergeLogLimit;
    [System.ThreadStatic]
    private static int _planetRiskTextMutationDepth;

    private readonly struct ProcessedTextState
    {
        public ProcessedTextState(int parentId, int textHash, int styleHash)
        {
            ParentId = parentId;
            TextHash = textHash;
            StyleHash = styleHash;
        }

        public int ParentId { get; }
        public int TextHash { get; }
        public int StyleHash { get; }
    }

    private sealed class ChatOutputState
    {
        public int HistoryValidationCursor;
        public int HistoryKnownCount;
        public readonly BoundedCache<int, string?> HistoryEntryReferences = new(ChatHistoryReferenceLimit);
        public string? LastOriginalText;
        public string? LastTranslatedText;
        public readonly Dictionary<string, string?> LineTranslationCache = new(StringComparer.Ordinal);
    }

    private sealed class CursorTipState
    {
        public int ParentId;
        public string? LastOriginalText;
        public string? LastTranslatedText;
    }

    private sealed class PlanetRiskTextPair
    {
        public TMP_Text? HudRiskText;
        public TMP_Text? Title;
        public TMP_Text? Value;
        public int HudRiskTextId;
        public int TitleParentId;
        public int ValueParentId;
    }

    private sealed class TranslationCounts
    {
        public int Translated;
        public int Seen;
    }

    public static void Initialize()
    {
        if (_sceneUnloadSubscribed)
        {
            return;
        }

        SceneManager.sceneUnloaded += OnSceneUnloaded;
        _sceneUnloadSubscribed = true;
    }

    public static void Shutdown()
    {
        if (_sceneUnloadSubscribed)
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _sceneUnloadSubscribed = false;
        }

        LiveLocaleRefreshService.Shutdown();
        ClearCaches();
    }

    public static void ClearCaches()
    {
        QuickMenuTranslated.Clear();
        MenuTranslationScan.ResetEpoch();
        HudChatOutputTranslationPending.Clear();
        HudChatOutputTranslationRunning.Clear();
        HudChatOutputTranslationGenerations.Clear();
        _hudChatOutputDeferredByRoundTransition = false;
        TranslationProcessedCache.Clear();
        TmpDropdownOptionTextCache.Clear();
        DropdownOptionTextCache.Clear();
        ChatOutputStates.Clear();
        CursorTipStates.Clear();
        PlanetRiskTextPairCache.Clear();
        DebugMenuStateTextCache.Clear();
        HudEventSeenObjects.Clear();
        RoundTransitionTextThrottle.Reset();
        ClearScanBuffers();
        QuickMenuPreparationService.OnTranslationCachesCleared();
    }

    private static void FillScanBuffer<T>(GameObject root, bool includeInactive, List<T> buffer)
        where T : Component
    {
        buffer.Clear();
        root.GetComponentsInChildren(includeInactive, buffer);
    }

    private static void ClearScanBuffers()
    {
        TmpDropdownScanBuffer.Clear();
        DropdownScanBuffer.Clear();
        TmpTextScanBuffer.Clear();
        UiTextScanBuffer.Clear();
        TextMeshScanBuffer.Clear();
        InteractTriggerScanBuffer.Clear();
        PlanetRiskTmpTextScanBuffer.Clear();
    }

    private static void OnSceneUnloaded(Scene scene)
    {
        Plugin.TryCleanup(nameof(LiveLocaleRefreshService), LiveLocaleRefreshService.OnSceneUnloaded);
        Plugin.TryCleanup(nameof(CustomLocalizationExtensionService), CustomLocalizationExtensionService.ClearRuntimeCaches);
        // This also clears our own UI caches via ClearHudRuntimeCaches.
        Plugin.TryCleanup(nameof(TextPatches), TextPatches.ClearSceneRuntimeCaches);
    }

    public static (int translated, int seen) TranslateRoot(GameObject? root, string reason)
    {
        if (root == null)
        {
            return (0, 0);
        }

        var seen = new HashSet<int>();
        var result = TranslateGameObject(root, seen);
        Plugin.LogTargetedTranslation(reason, result.translated, result.seen);
        return result;
    }

    public static (int translated, int seen) TranslateMenuPanelOnce(GameObject? root, string reason)
    {
        // Even an inactive panel retains its request and starts on activation.
        ScheduleMenuPanelOnce(null, root, reason);
        return (0, 0);
    }

    public static bool ScheduleMenuPanelOnce(MonoBehaviour? owner, GameObject? root, string reason)
    {
        if (root != null) MenuTranslationScan.For(root).Request(reason);
        return true;
    }

    public static (int translated, int seen) TranslateQuickMenuLeaveGamePanel(GameObject? panel, string reason)
    {
        if (panel == null)
        {
            return (0, 0);
        }

        // LeaveGame enables this small confirmation panel before its postfix.
        // Apply exact wording now, before the frame renders; a deferred scan
        // alone permits one English frame, especially immediately after joining.
        foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            var source = text.text;
            if (MenuFirstFrameLocalizationService.IsProtectedText(text) ||
                !TranslationService.TryTranslateFastExact(source, out var value) ||
                string.Equals(source, value, StringComparison.Ordinal)) continue;
            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = value;
            LiveLocaleRefreshService.RecordTranslatedText(text, value);
            FontFallbackService.ApplyFallback(text, value);
        }
        foreach (var text in panel.GetComponentsInChildren<Text>(true))
        {
            var source = text.text;
            if (MenuFirstFrameLocalizationService.IsProtectedText(text) ||
                !TranslationService.TryTranslateFastExact(source, out var value) ||
                string.Equals(source, value, StringComparison.Ordinal)) continue;
            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = value;
            LiveLocaleRefreshService.RecordTranslatedText(text, value);
        }
        return TranslateMenuPanelOnce(panel, reason);
    }

    public static (int translated, int seen) TranslateMenuManager(MenuManager menu, string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        Add(TranslateGameObject(menu.gameObject, seen));
        Add(TranslateRootOnly(menu.menuButtons, seen));
        Add(TranslateRootOnly(menu.menuNotification, seen));
        Add(TranslateRootOnly(menu.loadingScreen, seen));
        Add(TranslateRootOnly(menu.lanButtonContainer, seen));
        Add(TranslateRootOnly(menu.lanWarningContainer, seen));
        Add(TranslateRootOnly(menu.joinCrewButtonContainer, seen));
        Add(TranslateRootOnly(menu.serverListUIContainer, seen));
        Add(TranslateRootOnly(menu.NewsPanel, seen));
        Add(TranslateRootOnly(menu.HostSettingsScreen, seen));
        Add(TranslateRootOnly(menu.HostSettingsOptionsLAN, seen));
        Add(TranslateRootOnly(menu.HostSettingsOptionsNormal, seen));
        Add(TranslateRootOnly(menu.hostSettingsPanel, seen));
        Add(TranslateRootOnly(menu.PleaseConfirmChangesSettingsPanel, seen));
        Add(TranslateRootOnly(menu.KeybindsPanel, seen));
        Add(TranslateRootOnly(menu.leaderboardContainer, seen));
        Add(TranslateRootOnly(menu.inputFieldGameObject, seen));

        TranslateTmp(menu.menuNotificationText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.menuNotificationButtonText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.loadingText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.launchedInLanModeText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.tipTextHostSettings, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.logText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.privatePublicDescription, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.currentMicrophoneText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.changesNotAppliedText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.settingsBackButton, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.submittedRankText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.leaderboardHeaderText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.leaderboardLoadingText, seen, ref translated, ref totalSeen);
        TranslateTmp(menu.HoverTipText, seen, ref translated, ref totalSeen);

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);

        void Add((int translated, int seen) part)
        {
            translated += part.translated;
            totalSeen += part.seen;
        }
    }

    public static (int translated, int seen) TranslatePreInit(PreInitSceneScript script, string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        Add(TranslateGameObject(script.gameObject, seen));
        Add(TranslateRootOnly(script.continueButton, seen));
        Add(TranslateRootOnly(script.OnlineModeButton, seen));
        Add(TranslateRootOnly(script.FileCorruptedPanel, seen));
        Add(TranslateRootOnly(script.FileCorruptedDialoguePanel, seen));
        Add(TranslateRootOnly(script.FileCorruptedRestartButton, seen));
        Add(TranslateRootOnly(script.restartingGameText, seen));
        Add(TranslateRootOnly(script.launchSettingsPanelsContainer, seen));

        if (script.LaunchSettingsPanels != null)
        {
            foreach (var panel in script.LaunchSettingsPanels)
            {
                Add(TranslateRootOnly(panel, seen));
            }
        }

        TranslateTmp(script.headerText, seen, ref translated, ref totalSeen);

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);

        void Add((int translated, int seen) part)
        {
            translated += part.translated;
            totalSeen += part.seen;
        }
    }

    public static (int translated, int seen) TranslateQuickMenu(QuickMenuManager menu, string reason)
    {
        ScheduleQuickMenu(menu, reason);
        return (0, 0);
    }

    public static bool ScheduleQuickMenu(QuickMenuManager? menu, string reason)
    {
        if (menu == null) return true;
        // Each root has its own lifecycle/completion. A hidden player list or a
        // replacement root must not inherit completion from the main buttons.
        ScheduleMenuPanelOnce(menu, menu.mainButtonsPanel, reason + ".buttons");
        ScheduleMenuPanelOnce(menu, menu.playerListPanel, reason + ".players");
        var debugMenu = menu.debugMenuUI;
        if (debugMenu != null)
        {
            TranslateDebugMenuBeforeFirstRender(menu, reason + ".debug-before-render");
            if (debugMenu.activeInHierarchy) TranslateDebugMenuStateLabels(debugMenu);
            MenuTranslationScan.For(debugMenu).Request(reason + ".debug", debugMenu.GetInstanceID());
        }

        if (!QuickMenuTranslated.Contains(menu.GetInstanceID()))
        {
            var seen = new HashSet<int>();
            var translated = 0;
            var totalSeen = 0;
            TranslateTmp(menu.interactTipText, seen, ref translated, ref totalSeen);
            TranslateTmp(menu.leaveGameClarificationText, seen, ref translated, ref totalSeen);
            TranslateTmp(menu.ConfirmKickPlayerText, seen, ref translated, ref totalSeen);
            TranslateTmp(menu.currentMicrophoneText, seen, ref translated, ref totalSeen);
            TranslateTmp(menu.changesNotAppliedText, seen, ref translated, ref totalSeen);
            TranslateTmp(menu.settingsBackButton, seen, ref translated, ref totalSeen);
            QuickMenuTranslated.Add(menu.GetInstanceID());
            Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        }
        return true;
    }

    internal static void ForgetMenuRoot(int instanceId)
    {
        DebugMenuStateTextCache.Remove(instanceId);
        QuickMenuTranslated.Remove(instanceId);
    }

    public static (int translated, int seen) TranslateHud(HUDManager hud, string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        Add(TranslateGameObject(hud.gameObject, seen));
        Add(TranslateRootOnly(hud.HUDContainer, seen));
        Add(TranslateHudElement(hud.Inventory, seen));
        Add(TranslateHudElement(hud.Chat, seen));
        Add(TranslateHudElement(hud.PlayerInfo, seen));
        Add(TranslateHudElement(hud.Tooltips, seen));
        Add(TranslateHudElement(hud.Clock, seen));

        TranslateTmpArray(hud.controlTipLines, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.buildModeControlTip, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.loadingText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.planetInfoSummaryText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.planetInfoHeaderText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.planetRiskLevelText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.tipsPanelBody, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.tipsPanelHeader, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.globalNotificationText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.dialogeBoxHeaderText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.dialogeBoxText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.spectatingPlayerText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.spectatorTipText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.holdButtonToEndGameEarlyText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.holdButtonToEndGameEarlyVotesText, seen, ref translated, ref totalSeen);
        TranslateTmp(hud.EndOfRunStatsText, seen, ref translated, ref totalSeen);

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);

        void Add((int translated, int seen) part)
        {
            translated += part.translated;
            totalSeen += part.seen;
        }
    }

    public static (int translated, int seen) TranslateHudPlanetInfo(HUDManager hud, string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        TranslateTmpTargeted(hud.planetInfoHeaderText, DynamicTextDomain.PlanetInfo, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.planetInfoSummaryText, DynamicTextDomain.PlanetInfo, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.planetRiskLevelText, DynamicTextDomain.PlanetInfo, seen, ref translated, ref totalSeen);
        ApplyPlanetInfoPresentation(hud);

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateDebugMenuBeforeFirstRender(
        QuickMenuManager? menu,
        string reason)
    {
        var root = menu?.debugMenuUI;
        if (root == null || !Application.isEditor)
        {
            return (0, 0);
        }

        var instanceId = root.GetInstanceID();
        if (DebugMenuStateTextCache.ContainsKey(instanceId))
        {
            return TranslateDebugMenuStateLabels(root);
        }

        // LethalDevMode exposes the game's original developer panel during
        // QuickMenuManager.Start. Translate only its small TMP set before the
        // first frame is rendered; the rest of QuickMenu remains budgeted.
        var texts = root.GetComponentsInChildren<TMP_Text>(includeInactive: true);
        var seenObjects = new HashSet<int>();
        var stateTexts = new List<TMP_Text>(4);
        var translated = 0;
        var seen = 0;
        foreach (var text in texts)
        {
            TranslateTmp(text, seenObjects, ref translated, ref seen);
            if (text != null && TryTranslateDebugMenuStateLabel(text, out var stateChanged))
            {
                stateTexts.Add(text);
                if (stateChanged)
                {
                    translated++;
                }
            }
        }

        DebugMenuStateTextCache[instanceId] = stateTexts.ToArray();
        Plugin.LogTargetedTranslation(reason, translated, seen);
        return (translated, seen);
    }

    private static void ApplyPlanetInfoPresentation(HUDManager hud)
    {
        ApplyPlanetInfoSummaryPresentation(hud.planetInfoSummaryText);
        ApplyPlanetRiskPresentation(hud.planetRiskLevelText, FindPlanetRiskTitle(hud));
    }

    private static void ApplyPlanetInfoSummaryPresentation(TMP_Text? text)
    {
        if (text == null)
        {
            return;
        }

        text.richText = true;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;

        var maxFontSize = text.fontSize;
        if (maxFontSize > 0f)
        {
            text.enableAutoSizing = true;
            text.fontSizeMax = maxFontSize;
            text.fontSizeMin = Mathf.Min(text.fontSizeMin > 0f ? text.fontSizeMin : maxFontSize, maxFontSize * PlanetInfoSummaryAutoSizeMinScale);
        }

        var rect = text.rectTransform == null ? default : text.rectTransform.rect;
        if (rect.width <= 1f || rect.height <= 1f)
        {
            text.alignment = TextAlignmentOptions.TopLeft;
            return;
        }

        var preferredHeight = text.GetPreferredValues(text.text, rect.width, 0f).y;
        text.alignment = preferredHeight > 0f && preferredHeight <= rect.height * PlanetInfoSummaryMiddleThreshold
            ? TextAlignmentOptions.MidlineLeft
            : TextAlignmentOptions.TopLeft;
    }

    private static void ApplyPlanetRiskPresentation(TMP_Text? text, TMP_Text? title)
    {
        if (text == null)
        {
            return;
        }

        text.richText = true;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.alignment = TextAlignmentOptions.MidlineLeft;

        ApplyPlanetRiskValuePresentation(text, title, text.text, assignRiskText: true);
    }

    public static bool TryPrepareHudPlanetRiskValue(HUDManager? hud, TMP_Text? riskText, string? sourceValue, string reason, out string preparedValue)
    {
        preparedValue = string.Empty;
        if (hud == null || riskText == null || string.IsNullOrWhiteSpace(sourceValue))
        {
            return false;
        }

        return ApplyPlanetRiskValuePresentation(riskText, null, sourceValue, false, reason, out preparedValue);
    }

    public static bool FinalizeHudPlanetRiskValue(HUDManager? hud, TMP_Text? riskText, string reason)
    {
        if (hud == null || riskText == null || string.IsNullOrWhiteSpace(riskText.text))
        {
            return false;
        }

        var title = FindPlanetRiskTitle(hud);
        return ApplyPlanetRiskValuePresentation(riskText, title, riskText.text, assignRiskText: true, reason, out _);
    }

    public static bool TryMergeHudPlanetRiskValue(HUDManager? hud, TMP_Text? riskText, string? sourceValue, string reason, out string preparedValue)
    {
        return TryHandleHudPlanetRiskText(hud, riskText, sourceValue, reason, out preparedValue);
    }

    public static bool TryHandleHudPlanetRiskText(HUDManager? hud, TMP_Text? text, string? sourceValue, string reason, out string preparedValue)
    {
        preparedValue = string.Empty;
        if (_planetRiskTextMutationDepth > 0 ||
            hud == null ||
            text == null ||
            string.IsNullOrWhiteSpace(sourceValue) ||
            !IsHudPlanetRiskTextCandidate(hud, text))
        {
            return false;
        }

        ResolvePlanetRiskTextPair(hud, text, out var title, out var valueText);
        var isValueText = ReferenceEquals(text, valueText) || IsPlanetRiskValueObject(text);
        var isTitleText = ReferenceEquals(text, title) || IsPlanetRiskTitleObject(text) || IsPlanetRiskTitle(sourceValue);
        var sourceRiskValue = NormalizePlanetRiskValue(sourceValue);
        var localizedRiskTitle = GetLocalizedPlanetRiskTitleText();
        if (isTitleText && !isValueText && string.IsNullOrWhiteSpace(sourceRiskValue))
        {
            preparedValue = localizedRiskTitle;
            var titleText = title ?? text;
            ApplyPlanetRiskTitlePresentation(titleText);
            FontFallbackService.ApplyFallback(titleText, preparedValue);
            if (!ReferenceEquals(text, titleText))
            {
                SetPlanetRiskTitleOnlyText(titleText);
            }

            CachePlanetRiskTextPair(hud, titleText, valueText);
            return true;
        }

        var valueSource = isValueText ? sourceValue : valueText?.text;
        if (string.IsNullOrWhiteSpace(valueSource))
        {
            if (isTitleText && valueText != null)
            {
                preparedValue = localizedRiskTitle;
                return true;
            }

            valueSource = sourceValue;
        }

        var value = isValueText ? sourceRiskValue : NormalizePlanetRiskValue(valueSource);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (title != null)
        {
            ApplyPlanetRiskTitlePresentation(title);
            var combinedText = localizedRiskTitle + value;
            if (ReferenceEquals(text, title))
            {
                preparedValue = combinedText;
                FontFallbackService.ApplyFallback(title, combinedText);
            }
            else
            {
                preparedValue = isValueText ? string.Empty : combinedText;
                SetPlanetRiskTitleText(title, value);
            }

            if (valueText != null &&
                !ReferenceEquals(text, valueText) &&
                !string.IsNullOrEmpty(valueText.text))
            {
                SetPlanetRiskValueText(valueText, string.Empty);
            }

            LogPlanetRiskMerge(reason, isValueText ? text : valueText ?? text, title, value);
            return true;
        }

        preparedValue = value;
        FontFallbackService.ApplyFallback(text, preparedValue);
        return true;
    }

    public static bool IsHudPlanetRiskTextCandidate(HUDManager? hud, TMP_Text? text)
    {
        if (hud == null || text == null)
        {
            return false;
        }

        return ReferenceEquals(text, hud.planetRiskLevelText) || HasPlanetRiskObjectName(text);
    }

    private static bool ApplyPlanetRiskValuePresentation(TMP_Text riskText, TMP_Text? title, string? sourceValue, bool assignRiskText)
    {
        return ApplyPlanetRiskValuePresentation(riskText, title, sourceValue, assignRiskText, "planet-risk.presentation", out _);
    }

    private static bool ApplyPlanetRiskValuePresentation(TMP_Text riskText, TMP_Text? title, string? sourceValue, bool assignRiskText, string reason, out string preparedValue)
    {
        var value = NormalizePlanetRiskValue(sourceValue);
        if (string.IsNullOrWhiteSpace(value))
        {
            preparedValue = string.Empty;
            return false;
        }

        riskText.richText = true;
        riskText.enableWordWrapping = false;
        riskText.overflowMode = TextOverflowModes.Overflow;
        riskText.alignment = TextAlignmentOptions.MidlineLeft;

        if (!assignRiskText || title == null)
        {
            preparedValue = value;
            FontFallbackService.ApplyFallback(riskText, preparedValue);
            if (assignRiskText && !string.Equals(riskText.text, preparedValue, StringComparison.Ordinal))
            {
                riskText.text = preparedValue;
            }

            return true;
        }

        preparedValue = string.Empty;
        ApplyPlanetRiskTitlePresentation(title);
        SetPlanetRiskTitleText(title, value);
        if (assignRiskText && !string.IsNullOrEmpty(riskText.text))
        {
            riskText.text = string.Empty;
        }

        LogPlanetRiskMerge(reason, riskText, title, value);
        return true;
    }

    private static void ResolvePlanetRiskTextPair(HUDManager hud, TMP_Text text, out TMP_Text? title, out TMP_Text? value)
    {
        if (TryGetCachedPlanetRiskTextPair(hud, out title, out value) &&
            (ReferenceEquals(text, title) ||
             ReferenceEquals(text, value) ||
             (title != null && IsPlanetRiskTitleObject(text)) ||
             (value != null && IsPlanetRiskValueObject(text))))
        {
            return;
        }

        title = FindPlanetRiskTitleUncached(hud);
        value = FindPlanetRiskValue(hud, text, title);
        if (value == null && title != null)
        {
            value = FindPlanetRiskValueSibling(title);
        }

        if (title == null && value != null)
        {
            title = FindPlanetRiskTitleSibling(value) ?? FindPlanetRiskTitleUncached(hud);
        }

        CachePlanetRiskTextPair(hud, title, value);
    }

    private static bool TryGetCachedPlanetRiskTextPair(HUDManager hud, out TMP_Text? title, out TMP_Text? value)
    {
        title = null;
        value = null;
        var hudId = hud.GetInstanceID();
        if (!PlanetRiskTextPairCache.TryGetValue(hudId, out var cached))
        {
            return false;
        }

        var riskText = hud.planetRiskLevelText;
        if (!ReferenceEquals(cached.HudRiskText, riskText) ||
            cached.HudRiskTextId != GetComponentInstanceId(riskText))
        {
            PlanetRiskTextPairCache.Remove(hudId);
            return false;
        }

        title = IsCachedPlanetRiskTextValid(cached.Title, cached.TitleParentId) ? cached.Title : null;
        value = IsCachedPlanetRiskTextValid(cached.Value, cached.ValueParentId) ? cached.Value : null;
        if (title != null || value != null)
        {
            return true;
        }

        PlanetRiskTextPairCache.Remove(hudId);
        return false;
    }

    private static void CachePlanetRiskTextPair(HUDManager hud, TMP_Text? title, TMP_Text? value)
    {
        if (title == null && value == null)
        {
            return;
        }

        var riskText = hud.planetRiskLevelText;
        PlanetRiskTextPairCache[hud.GetInstanceID()] = new PlanetRiskTextPair
        {
            HudRiskText = riskText,
            HudRiskTextId = GetComponentInstanceId(riskText),
            Title = title,
            Value = value,
            TitleParentId = GetParentInstanceId(title),
            ValueParentId = GetParentInstanceId(value)
        };
    }

    private static bool IsCachedPlanetRiskTextValid(TMP_Text? text, int parentId)
    {
        return text != null && GetParentInstanceId(text) == parentId;
    }

    private static int GetComponentInstanceId(Component? component)
    {
        return component == null ? 0 : component.GetInstanceID();
    }

    private static TMP_Text? FindPlanetRiskTitle(HUDManager hud)
    {
        if (TryGetCachedPlanetRiskTextPair(hud, out var title, out _) && title != null)
        {
            return title;
        }

        title = FindPlanetRiskTitleUncached(hud);
        if (title != null)
        {
            CachePlanetRiskTextPair(hud, title, FindPlanetRiskValueSibling(title));
        }

        return title;
    }

    private static TMP_Text? FindPlanetRiskTitleUncached(HUDManager hud)
    {
        TMP_Text? best = null;
        var bestScore = float.MaxValue;
        var riskText = hud.planetRiskLevelText;
        if (IsPlanetRiskTitleObject(riskText) || IsPlanetRiskTitle(riskText?.text))
        {
            return riskText;
        }

        var sibling = FindPlanetRiskTitleSibling(riskText);
        if (sibling != null)
        {
            return sibling;
        }

        try
        {
            FillScanBuffer(hud.gameObject, includeInactive: true, PlanetRiskTmpTextScanBuffer);
            foreach (var text in PlanetRiskTmpTextScanBuffer)
            {
                if (ReferenceEquals(text, riskText))
                {
                    continue;
                }

                if (IsPlanetRiskTitle(text.text))
                {
                    if (riskText == null)
                    {
                        return text;
                    }

                    var score = ScorePlanetRiskTitleCandidate(text, riskText);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = text;
                    }
                }
            }
        }
        finally
        {
            PlanetRiskTmpTextScanBuffer.Clear();
        }

        return best;
    }

    private static TMP_Text? FindPlanetRiskValue(HUDManager hud, TMP_Text text, TMP_Text? title)
    {
        if (IsPlanetRiskValueObject(text))
        {
            return text;
        }

        var value = FindPlanetRiskValueSibling(text) ?? FindPlanetRiskValueSibling(title);
        if (value != null)
        {
            return value;
        }

        var riskText = hud.planetRiskLevelText;
        if (riskText != null && !ReferenceEquals(riskText, title) && !IsPlanetRiskTitleObject(riskText))
        {
            return riskText;
        }

        return null;
    }

    private static TMP_Text? FindPlanetRiskTitleSibling(TMP_Text? riskText)
    {
        var parent = riskText?.transform.parent;
        if (parent == null)
        {
            return null;
        }

        var title = parent.Find(PlanetRiskTitleObjectName)?.GetComponent<TMP_Text>();
        if (title != null && !ReferenceEquals(title, riskText))
        {
            return title;
        }

        try
        {
            FillScanBuffer(parent.gameObject, includeInactive: true, PlanetRiskTmpTextScanBuffer);
            foreach (var text in PlanetRiskTmpTextScanBuffer)
            {
                if (text == null || ReferenceEquals(text, riskText))
                {
                    continue;
                }

                if (string.Equals(text.name, PlanetRiskTitleObjectName, StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }
            }
        }
        finally
        {
            PlanetRiskTmpTextScanBuffer.Clear();
        }

        return null;
    }

    private static TMP_Text? FindPlanetRiskValueSibling(TMP_Text? text)
    {
        var parent = text?.transform.parent;
        if (parent == null)
        {
            return null;
        }

        var value = parent.Find(PlanetRiskValueObjectName)?.GetComponent<TMP_Text>();
        if (value != null && !ReferenceEquals(value, text))
        {
            return value;
        }

        try
        {
            FillScanBuffer(parent.gameObject, includeInactive: true, PlanetRiskTmpTextScanBuffer);
            foreach (var childText in PlanetRiskTmpTextScanBuffer)
            {
                if (childText == null || ReferenceEquals(childText, text))
                {
                    continue;
                }

                if (IsPlanetRiskValueObject(childText))
                {
                    return childText;
                }
            }
        }
        finally
        {
            PlanetRiskTmpTextScanBuffer.Clear();
        }

        return null;
    }

    private static float ScorePlanetRiskTitleCandidate(TMP_Text title, TMP_Text riskText)
    {
        var titlePosition = title.transform.position;
        var riskPosition = riskText.transform.position;
        var score = Mathf.Abs(titlePosition.y - riskPosition.y) * 1000f + Mathf.Abs(titlePosition.x - riskPosition.x);
        if (title.transform.parent == riskText.transform.parent)
        {
            score -= 250f;
        }

        if (title.gameObject.activeInHierarchy)
        {
            score -= 100f;
        }

        return score;
    }

    private static bool IsPlanetRiskTitle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = StripSimpleRichTextTags(text).Trim();
        return string.Equals(trimmed, "HAZARD LEVEL:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("HAZARD LEVEL:", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "Risk level:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("Risk level:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith(PlanetRiskTitleLocalizedText, StringComparison.Ordinal) ||
               trimmed.StartsWith("\u5371\u96aa\u7b49\u7d1a\uff1a", StringComparison.Ordinal) ||
               trimmed.StartsWith("\u5371\u96aa\u7b49\u7d1a:", StringComparison.Ordinal) ||
               trimmed.StartsWith("\u98ce\u9669\u7ea7\u522b:", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u98ce\u9669\u7ea7\u522b\uff1a", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u98ce\u9669\u7ea7\u522b:", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u5371\u9669\u7b49\u7ea7\uff1a", StringComparison.Ordinal) ||
               string.Equals(trimmed, "\u5371\u9669\u7b49\u7ea7:", StringComparison.Ordinal);
    }

    private static bool HasPlanetRiskObjectName(TMP_Text? text)
    {
        return IsPlanetRiskTitleObject(text) || IsPlanetRiskValueObject(text);
    }

    private static bool IsPlanetRiskTitleObject(TMP_Text? text)
    {
        return text != null && string.Equals(text.name, PlanetRiskTitleObjectName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPlanetRiskValueObject(TMP_Text? text)
    {
        return text != null && string.Equals(text.name, PlanetRiskValueObjectName, StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyPlanetRiskTitlePresentation(TMP_Text title)
    {
        title.richText = true;
        title.enableWordWrapping = false;
        title.overflowMode = TextOverflowModes.Overflow;
        title.alignment = TextAlignmentOptions.MidlineLeft;
    }

    private static string GetLocalizedPlanetRiskTitleText()
    {
        return LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(PlanetRiskTitleLocalizedText)
            : PlanetRiskTitleLocalizedText;
    }

    private static void SetPlanetRiskTitleText(TMP_Text title, string value)
    {
        var combinedText = GetLocalizedPlanetRiskTitleText() + value;
        if (!string.Equals(title.text, combinedText, StringComparison.Ordinal))
        {
            _planetRiskTextMutationDepth++;
            try
            {
                title.text = combinedText;
            }
            finally
            {
                _planetRiskTextMutationDepth--;
            }
        }

        FontFallbackService.ApplyFallback(title, combinedText);
    }

    private static void SetPlanetRiskTitleOnlyText(TMP_Text title)
    {
        var localizedTitle = GetLocalizedPlanetRiskTitleText();
        if (!string.Equals(title.text, localizedTitle, StringComparison.Ordinal))
        {
            _planetRiskTextMutationDepth++;
            try
            {
                title.text = localizedTitle;
            }
            finally
            {
                _planetRiskTextMutationDepth--;
            }
        }

        FontFallbackService.ApplyFallback(title, localizedTitle);
    }

    private static void SetPlanetRiskValueText(TMP_Text valueText, string value)
    {
        _planetRiskTextMutationDepth++;
        try
        {
            valueText.text = value;
        }
        finally
        {
            _planetRiskTextMutationDepth--;
        }
    }

    private static void LogPlanetRiskMerge(string reason, TMP_Text riskText, TMP_Text title, string value)
    {
        if (!Plugin.RuntimeLocalizationLogsEnabled)
        {
            return;
        }

        if (_planetRiskMergeLogRemaining <= 0)
        {
            return;
        }

        _planetRiskMergeLogRemaining--;
        Plugin.Log.LogInfo(
            $"PlanetRiskMerge[{reason}] value={value} titlePath={BuildTransformPath(title.transform)} titleText={title.text} valuePath={BuildTransformPath(riskText.transform)} valueObject={riskText.name} expectedValueObject={PlanetRiskValueObjectName}");
    }

    private static string BuildTransformPath(Transform? transform)
    {
        if (transform == null)
        {
            return "<null>";
        }

        var parts = new Stack<string>();
        var current = transform;
        while (current != null)
        {
            parts.Push(current.name);
            current = current.parent;
        }

        return string.Join("/", parts);
    }

    private static string NormalizePlanetRiskValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = ExtractPlanetRiskValue(StripSimpleRichTextTags(value).Trim());
        if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.PlanetInfo, trimmed, out var translated))
        {
            return ExtractPlanetRiskValue(translated.Trim());
        }

        return trimmed;
    }

    private static string ExtractPlanetRiskValue(string value)
    {
        foreach (var label in new[]
                 {
                     PlanetRiskTitleLocalizedText,
                     "\u5371\u96aa\u7b49\u7d1a\uff1a",
                     "\u5371\u96aa\u7b49\u7d1a:",
                     "\u98ce\u9669\u7ea7\u522b:",
                     "\u5371\u9669\u7b49\u7ea7\uff1a",
                     "\u5371\u9669\u7b49\u7ea7:",
                     "HAZARD LEVEL:",
                     "Risk level:"
                 })
        {
            if (value.StartsWith(label, StringComparison.OrdinalIgnoreCase))
            {
                return value[label.Length..].Trim();
            }
        }

        return value;
    }

    private static string StripSimpleRichTextTags(string value)
    {
        if (value.IndexOf('<') < 0)
        {
            return value;
        }

        var result = new System.Text.StringBuilder(value.Length);
        var inTag = false;
        foreach (var ch in value)
        {
            if (ch == '<')
            {
                inTag = true;
                continue;
            }

            if (inTag)
            {
                if (ch == '>')
                {
                    inTag = false;
                }

                continue;
            }

            result.Append(ch);
        }

        return result.ToString();
    }

    public static (int translated, int seen) TranslateHudChatPrompts(HUDManager hud, string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        TranslateTmp(hud.typingIndicator, seen, ref translated, ref totalSeen);
        if (hud.chatTextField?.placeholder is TMP_Text placeholder)
        {
            TranslateTmp(placeholder, seen, ref translated, ref totalSeen);
        }

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateHudChatOutput(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return (0, 0);
        }

        var needsContinuation = TranslateHudChatOutputPass(hud, out var translated, out var seen);

        Plugin.LogTargetedTranslation(reason, translated, seen);
        if (needsContinuation)
        {
            ScheduleHudChatOutput(hud, reason + ".continuation");
        }

        return (translated, seen);
    }

    private static bool TranslateHudChatOutputPass(HUDManager hud, out int translated, out int seen)
    {
        var state = GetChatOutputState(hud);
        translated = TranslateHudChatHistory(hud, state, out var historyPending);
        seen = 0;
        var visiblePending = false;

        if (hud.chatText != null)
        {
            seen++;
            if (TranslateHudChatTextBudgeted(hud.chatText, state, out var textChanged, out visiblePending))
            {
                translated++;
                if (textChanged)
                {
                    Plugin.ReportTranslationHit();
                }
            }
        }

        return historyPending || visiblePending;
    }

    public static bool IsHudChatOutputTranslationPending(HUDManager? hud)
    {
        return hud != null && HudChatOutputTranslationPending.Contains(hud.GetInstanceID());
    }

    public static bool ShouldBypassHudChatOutputTmpText(TMP_Text? text, string? value, string reason)
    {
        if (text == null)
        {
            return false;
        }

        var hud = HUDManager.Instance;
        if (hud == null || !ReferenceEquals(text, hud.chatText))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(value) &&
            !ChatWorkBudgetPolicy.ExceedsCharacterBudget(
                value,
                RuntimePerformanceSettings.ChatTranslationMaxCharactersPerFrame))
        {
            FontFallbackService.ApplyFallback(text, value);
        }

        if (RoundTransitionTextThrottle.ShouldDeferHudChatOutput())
        {
            MarkHudChatOutputTranslationPending(hud);
            return true;
        }

        if (IsHudChatOutputTranslationPending(hud))
        {
            return true;
        }

        MarkHudChatOutputTranslationPending(hud);
        ScheduleHudChatOutput(hud, reason);
        return true;
    }

    public static bool ShouldBypassPendingHudChatOutputTmpText(TMP_Text? text)
    {
        if (text == null)
        {
            return false;
        }

        var hud = HUDManager.Instance;
        return hud != null &&
               ReferenceEquals(text, hud.chatText) &&
               (RoundTransitionTextThrottle.ShouldDeferHudChatOutput() ||
                IsHudChatOutputTranslationPending(hud));
    }

    public static void MarkHudChatOutputTranslationPending(HUDManager? hud)
    {
        if (hud == null || Plugin.IsRuntimeShuttingDown || !hud.isActiveAndEnabled)
        {
            return;
        }

        if (RoundTransitionTextThrottle.ShouldDeferHudChatOutput())
        {
            _hudChatOutputDeferredByRoundTransition = true;
            return;
        }

        var instanceId = hud.GetInstanceID();
        HudChatOutputTranslationPending.Add(instanceId);
        IncrementHudChatOutputTranslationGeneration(instanceId);
    }

    public static void ScheduleHudChatOutput(HUDManager? hud, string reason)
    {
        if (hud == null || Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        if (RoundTransitionTextThrottle.ShouldDeferHudChatOutput())
        {
            _hudChatOutputDeferredByRoundTransition = true;
            return;
        }

        var instanceId = hud.GetInstanceID();
        HudChatOutputTranslationPending.Add(instanceId);
        if (HudChatOutputTranslationRunning.Contains(instanceId))
        {
            return;
        }

        if (!hud.isActiveAndEnabled)
        {
            HudChatOutputTranslationPending.Remove(instanceId);
            HudChatOutputTranslationGenerations.Remove(instanceId);
            return;
        }

        try
        {
            var scheduledGeneration = GetHudChatOutputTranslationGeneration(instanceId);
            HudChatOutputTranslationRunning.Add(instanceId);
            hud.StartCoroutine(TranslateHudChatOutputDeferred(hud, reason, instanceId, scheduledGeneration));
        }
        catch (Exception ex)
        {
            HudChatOutputTranslationPending.Remove(instanceId);
            HudChatOutputTranslationRunning.Remove(instanceId);
            HudChatOutputTranslationGenerations.Remove(instanceId);
            Plugin.Log.LogWarning($"HUD chat output translation scheduling failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static IEnumerator TranslateHudChatOutputDeferred(HUDManager hud, string reason, int instanceId, int scheduledGeneration)
    {
        var needsContinuation = false;
        try
        {
            yield return null;

            if (Plugin.IsRuntimeShuttingDown || hud == null || !hud.isActiveAndEnabled)
            {
                yield break;
            }

            needsContinuation = TranslateHudChatOutputPass(hud, out var translated, out var seen);
            Plugin.LogTargetedTranslation(reason + ".deferred", translated, seen);
        }
        finally
        {
            HudChatOutputTranslationRunning.Remove(instanceId);
            var currentGeneration = GetHudChatOutputTranslationGeneration(instanceId);
            if (!Plugin.IsRuntimeShuttingDown &&
                hud != null &&
                hud.isActiveAndEnabled &&
                (currentGeneration != scheduledGeneration || needsContinuation))
            {
                HudChatOutputTranslationPending.Add(instanceId);
                ScheduleHudChatOutput(hud, reason + ".coalesced");
            }
            else
            {
                HudChatOutputTranslationPending.Remove(instanceId);
                HudChatOutputTranslationGenerations.Remove(instanceId);
            }
        }
    }

    private static int IncrementHudChatOutputTranslationGeneration(int instanceId)
    {
        HudChatOutputTranslationGenerations.TryGetValue(instanceId, out var current);
        var next = current == int.MaxValue ? 1 : current + 1;
        HudChatOutputTranslationGenerations[instanceId] = next;
        return next;
    }

    private static int GetHudChatOutputTranslationGeneration(int instanceId)
    {
        return HudChatOutputTranslationGenerations.TryGetValue(instanceId, out var generation)
            ? generation
            : 0;
    }

    public static void FlushHudChatOutputDeferredByRoundTransition(HUDManager? hud, string reason)
    {
        if (!_hudChatOutputDeferredByRoundTransition)
        {
            return;
        }

        _hudChatOutputDeferredByRoundTransition = false;
        ScheduleHudChatOutput(hud, reason);
    }

    private static ChatOutputState GetChatOutputState(HUDManager hud)
    {
        var id = hud.GetInstanceID();
        if (ChatOutputStates.TryGetValue(id, out var state))
        {
            return state;
        }

        if (ChatOutputStates.Count >= 8)
        {
            ChatOutputStates.Clear();
        }

        state = new ChatOutputState();
        ChatOutputStates[id] = state;
        return state;
    }

    private static int TranslateHudChatHistory(HUDManager hud, ChatOutputState state, out bool needsContinuation)
    {
        needsContinuation = false;
        if (hud.ChatMessageHistory == null)
        {
            state.HistoryValidationCursor = 0;
            state.HistoryKnownCount = 0;
            state.HistoryEntryReferences.Clear();
            return 0;
        }

        var count = hud.ChatMessageHistory.Count;
        if (count == 0)
        {
            state.HistoryValidationCursor = 0;
            state.HistoryKnownCount = 0;
            state.HistoryEntryReferences.Clear();
            return 0;
        }

        if (count < state.HistoryKnownCount)
        {
            state.HistoryEntryReferences.Clear();
            state.HistoryValidationCursor = 0;
        }
        state.HistoryKnownCount = count;

        var trackedStart = Math.Max(0, count - ChatHistoryReferenceLimit);
        if (state.HistoryValidationCursor < trackedStart || state.HistoryValidationCursor >= count)
        {
            state.HistoryValidationCursor = trackedStart;
        }

        var start = state.HistoryValidationCursor;
        var end = Math.Min(count, start + RuntimePerformanceSettings.ChatTranslationMaxEntriesPerFrame);
        var translated = 0;
        for (var i = start; i < end; i++)
        {
            var entry = hud.ChatMessageHistory[i];
            if (state.HistoryEntryReferences.TryGetValue(i, out var previousEntry) &&
                ReferenceEquals(entry, previousEntry))
            {
                continue;
            }

            if (ChatWorkBudgetPolicy.ExceedsCharacterBudget(
                    entry,
                    RuntimePerformanceSettings.ChatTranslationMaxCharactersPerFrame))
            {
                state.HistoryEntryReferences.Set(i, entry, ChatHistoryReferenceLimit);
                continue;
            }

            if (TryTranslateChatLineCached(state, entry, out var rewritten) &&
                !string.Equals(entry, rewritten, StringComparison.Ordinal))
            {
                hud.ChatMessageHistory[i] = rewritten;
                translated++;
            }

            state.HistoryEntryReferences.Set(i, hud.ChatMessageHistory[i], ChatHistoryReferenceLimit);
        }

        if (end < count)
        {
            state.HistoryValidationCursor = end;
            needsContinuation = true;
        }
        else
        {
            state.HistoryValidationCursor = trackedStart;
        }

        return translated;
    }

    private static bool TranslateHudChatTextBudgeted(
        TMP_Text chatText,
        ChatOutputState state,
        out bool changedText,
        out bool needsContinuation)
    {
        changedText = false;
        needsContinuation = false;
        var current = chatText.text;
        if (string.IsNullOrEmpty(current))
        {
            state.LastOriginalText = current;
            state.LastTranslatedText = current;
            return false;
        }

        var characterBudget = RuntimePerformanceSettings.ChatTranslationMaxCharactersPerFrame;
        var visibleLineLimit = Math.Max(1, RuntimePerformanceSettings.ChatTranslationMaxEntriesPerFrame * 4);
        if (ChatWorkBudgetPolicy.ExceedsCharacterBudget(current, characterBudget) ||
            ChatWorkBudgetPolicy.ExceedsLineBudget(current, visibleLineLimit))
        {
            // One-shot translation avoids stale-snapshot starvation. Hard character and line caps
            // keep pathological third-party bulk output byte-for-byte unchanged with bounded work.
            state.LastOriginalText = null;
            state.LastTranslatedText = null;
            return false;
        }

        if (string.Equals(current, state.LastTranslatedText, StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(current, state.LastOriginalText, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(state.LastTranslatedText) &&
                !string.Equals(current, state.LastTranslatedText, StringComparison.Ordinal))
            {
                chatText.text = state.LastTranslatedText;
                FontFallbackService.ApplyFallback(chatText, state.LastTranslatedText);
                changedText = true;
                return true;
            }

            return false;
        }

        var changed = TryTranslateChatTextCached(state, current, out var rewritten) &&
                      !string.Equals(current, rewritten, StringComparison.Ordinal);
        state.LastOriginalText = current;
        state.LastTranslatedText = rewritten;
        FontFallbackService.ApplyFallback(chatText, rewritten);
        if (!changed)
        {
            return false;
        }

        chatText.text = rewritten;
        changedText = true;
        return true;
    }

    private static bool TryTranslateChatTextCached(ChatOutputState state, string source, out string translated)
    {
        translated = source;
        var newlineIndex = source.IndexOf('\n');
        if (newlineIndex < 0)
        {
            return TryTranslateChatLineCached(state, source, out translated);
        }

        var changed = false;
        var inPlayerMessage = false;
        var lineStart = 0;
        System.Text.StringBuilder? builder = null;
        while (lineStart <= source.Length)
        {
            var lineEnd = source.IndexOf('\n', lineStart);
            var hasNewline = lineEnd >= 0;
            if (!hasNewline)
            {
                lineEnd = source.Length;
            }

            var lineLength = lineEnd - lineStart;
            var line = lineLength == 0 ? string.Empty : source.Substring(lineStart, lineLength);
            inPlayerMessage |= TranslationService.ChatDynamicTranslator.IsPlayerMessage(line);
            var authored = inPlayerMessage;
            if (inPlayerMessage && line.TrimEnd().EndsWith("'</color>", StringComparison.OrdinalIgnoreCase))
                inPlayerMessage = false;
            if (!authored && TryTranslateChatLineCached(state, line, out var rewrittenLine) &&
                !string.Equals(line, rewrittenLine, StringComparison.Ordinal))
            {
                builder ??= new System.Text.StringBuilder(source.Length + 16);
                if (!changed && lineStart > 0)
                {
                    builder.Append(source, 0, lineStart);
                }

                builder.Append(rewrittenLine);
                changed = true;
            }
            else if (changed)
            {
                builder!.Append(line);
            }

            if (!hasNewline)
            {
                break;
            }

            if (changed)
            {
                builder!.Append('\n');
            }

            lineStart = lineEnd + 1;
        }

        if (!changed)
        {
            return false;
        }

        translated = builder!.ToString();
        return true;
    }

    private static bool TryTranslateChatLineCached(ChatOutputState state, string source, out string translated)
    {
        translated = source;
        if (string.IsNullOrWhiteSpace(source) || TranslationService.ChatDynamicTranslator.IsPlayerMessage(source))
        {
            return false;
        }

        if (ContainsCjk(source) && !TranslationService.ChatDynamicTranslator.CanHandleCheap(source) &&
            !ExternalEnglishCompatibilityService.CanHandleCheap(source))
        {
            return false;
        }

        if (state.LineTranslationCache.TryGetValue(source, out var cached))
        {
            if (cached == null)
            {
                return false;
            }

            translated = cached;
            return true;
        }

        if (state.LineTranslationCache.Count >= ChatLineCacheLimit)
        {
            state.LineTranslationCache.Clear();
        }

        if (!TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.ChatOutput, source, out translated) ||
            string.Equals(source, translated, StringComparison.Ordinal))
        {
            state.LineTranslationCache[source] = null;
            translated = source;
            return false;
        }

        state.LineTranslationCache[source] = translated;
        return true;
    }

    public static (int translated, int seen) TranslateHudControlTips(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return (0, 0);
        }

        HudEventSeenObjects.Clear();
        var translated = 0;
        var totalSeen = 0;
        TranslateTmpArrayTargeted(hud.controlTipLines, DynamicTextDomain.HudControlTip, HudEventSeenObjects, ref translated, ref totalSeen);
        HudEventSeenObjects.Clear();
        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateHudScrapItemBoxes(HUDManager? hud, string reason)
    {
        if (hud?.ScrapItemBoxes == null)
        {
            return (0, 0);
        }

        HudEventSeenObjects.Clear();
        var translated = 0;
        var totalSeen = 0;
        foreach (var box in hud.ScrapItemBoxes)
        {
            if (box == null)
            {
                continue;
            }

            TranslateTmpTargeted(box.headerText, DynamicTextDomain.HudRewards, HudEventSeenObjects, ref translated, ref totalSeen);
            TranslateTmpTargeted(box.valueText, DynamicTextDomain.HudRewards, HudEventSeenObjects, ref translated, ref totalSeen);
        }

        HudEventSeenObjects.Clear();
        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateStunGrenadeControlTip(StunGrenadeItem? grenade, string reason)
    {
        var hud = HUDManager.Instance;
        if (grenade == null || hud?.controlTipLines == null ||
            !HudInteractionLocalizationService.IsLocalControlTipSource(grenade))
        {
            return (0, 0);
        }

        var translated = 0;
        var seen = 0;
        foreach (var text in hud.controlTipLines)
        {
            if (text == null || string.IsNullOrWhiteSpace(text.text))
            {
                continue;
            }

            if (!GrenadeControlTipPolicy.TryTranslate(text.text,
                    grenade.pinPulled || grenade.dontRequirePullingPin,
                    HudInteractionLocalizationService.IsHomemadeFlashbang(grenade), out var rewritten)) continue;
            seen++;
            if (!string.Equals(rewritten, text.text, StringComparison.Ordinal))
            {
                text.text = rewritten;
                translated++;
                Plugin.ReportTranslationHit();
            }

            FontFallbackService.ApplyFallback(text, text.text);
        }

        Plugin.LogTargetedTranslation(reason, translated, seen);
        return (translated, seen);
    }

    public static (int translated, int seen) TranslatePlayerCursorTip(PlayerControllerB? player, string reason)
    {
        var text = player?.cursorTip;
        if (text == null || string.IsNullOrWhiteSpace(text.text))
        {
            return (0, 0);
        }

        var source = text.text;
        var id = text.GetInstanceID();
        var parentId = GetParentInstanceId(text);
        if (!CursorTipStates.TryGetValue(id, out var state) || state.ParentId != parentId)
        {
            state = new CursorTipState { ParentId = parentId };
            CursorTipStates[id] = state;
        }

        if (string.Equals(source, state.LastTranslatedText, StringComparison.Ordinal))
        {
            if (!WasTranslationProcessed(text, source))
            {
                ApplyTmpStyleRepairs(text, source, "TargetedUiTranslator.TMP.HudControlTip");
                MarkTranslationProcessed(text, source);
            }

            Plugin.LogTargetedTranslation(reason, 0, 1);
            return (0, 1);
        }

        if (state.LastTranslatedText != null &&
            string.Equals(source, state.LastOriginalText, StringComparison.Ordinal) &&
            !string.Equals(source, state.LastTranslatedText, StringComparison.Ordinal))
        {
            text.text = state.LastTranslatedText;
            if (!WasTranslationProcessed(text, state.LastTranslatedText))
            {
                ApplyTmpStyleRepairs(text, state.LastTranslatedText, "TargetedUiTranslator.TMP.HudControlTip");
                MarkTranslationProcessed(text, state.LastTranslatedText);
            }

            Plugin.ReportTranslationHit();
            Plugin.LogTargetedTranslation(reason, 1, 1);
            return (1, 1);
        }

        if (TranslationService.TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.HudControlTip, source, out var value) &&
            !string.Equals(source, value, StringComparison.Ordinal))
        {
            text.text = value;
            state.LastOriginalText = source;
            state.LastTranslatedText = value;
            ApplyTmpStyleRepairs(text, value, "TargetedUiTranslator.TMP.HudControlTip");
            Plugin.ReportTranslationHit();
            MarkTranslationProcessed(text, value);
            Plugin.LogTargetedTranslation(reason, 1, 1);
            return (1, 1);
        }

        state.LastOriginalText = source;
        state.LastTranslatedText = source;
        ApplyTmpStyleRepairs(text, source, "TargetedUiTranslator.TMP.HudControlTip");
        MarkTranslationProcessed(text, source);
        Plugin.LogTargetedTranslation(reason, 0, 1);
        return (0, 1);
    }

    public static (int translated, int seen) TranslateVehicleStaticTexts(VehicleController? vehicle, string reason)
    {
        if (vehicle == null)
        {
            return (0, 0);
        }

        var seenObjects = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;
        Add(TranslateGameObject(vehicle.gameObject, seenObjects));

        try
        {
            FillScanBuffer(vehicle.gameObject, includeInactive: true, InteractTriggerScanBuffer);
            foreach (var trigger in InteractTriggerScanBuffer)
            {
                if (trigger == null)
                {
                    continue;
                }

                TranslateInteractTriggerField(trigger.hoverTip, out trigger.hoverTip, ref translated, ref totalSeen);
                TranslateInteractTriggerField(trigger.disabledHoverTip, out trigger.disabledHoverTip, ref translated, ref totalSeen);
                TranslateInteractTriggerField(trigger.holdTip, out trigger.holdTip, ref translated, ref totalSeen);
            }
        }
        finally
        {
            InteractTriggerScanBuffer.Clear();
        }

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);

        void Add((int translated, int seen) part)
        {
            translated += part.translated;
            totalSeen += part.seen;
        }
    }

    private static void TranslateInteractTriggerField(string? source, out string? translatedValue, ref int translated, ref int totalSeen)
    {
        translatedValue = source;
        if (string.IsNullOrWhiteSpace(source))
        {
            return;
        }

        totalSeen++;
        var value = TranslateDynamicTargeted(source, DynamicTextDomain.HudControlTip);
        if (string.Equals(source, value, StringComparison.Ordinal))
        {
            return;
        }

        translatedValue = value;
        translated++;
        Plugin.ReportTranslationHit();
    }

    public static (int translated, int seen) TranslateHudPlayersFiredScreen(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return (0, 0);
        }

        var seenObjects = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;
        TranslateTmpTargeted(hud.EndOfRunStatsText, DynamicTextDomain.EndGame, seenObjects, ref translated, ref totalSeen);
        if (hud.playersFiredAnimator != null)
        {
            Add(TranslateGameObject(hud.playersFiredAnimator.gameObject, seenObjects));
        }

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);

        void Add((int translated, int seen) part)
        {
            translated += part.translated;
            totalSeen += part.seen;
        }
    }

    public static (int translated, int seen) TranslateHudVoteAndDeadlineText(HUDManager? hud, string reason)
    {
        if (hud == null)
        {
            return (0, 0);
        }

        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;
        TranslateTmpTargeted(hud.holdButtonToEndGameEarlyText, DynamicTextDomain.EndGame, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.holdButtonToEndGameEarlyVotesText, DynamicTextDomain.EndGame, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.profitQuotaDaysLeftText, DynamicTextDomain.EndGame, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.profitQuotaDaysLeftText2, DynamicTextDomain.EndGame, seen, ref translated, ref totalSeen);
        TranslateTmpTargeted(hud.reachedProfitQuotaBonusText, DynamicTextDomain.EndGame, seen, ref translated, ref totalSeen);
        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateSaveFileSlot(SaveFileUISlot? slot, string reason)
    {
        if (slot == null)
        {
            return (0, 0);
        }

        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;
        TranslateTmpTargeted(slot.fileStatsText, DynamicTextDomain.HudRewards, seen, ref translated, ref totalSeen);
        ApplyChallengeSaveCollectedLayout(slot);
        TranslateTmp(slot.fileNotCompatibleAlert, seen, ref translated, ref totalSeen);
        TranslateTmp(slot.specialTipText, seen, ref translated, ref totalSeen);
        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    private static void ApplyChallengeSaveCollectedLayout(SaveFileUISlot slot)
    {
        var text = slot.fileStatsText;
        if (text == null)
        {
            return;
        }

        var existingLabel = FindChallengeSaveCollectedLabel(text);
        if (slot.fileNum != -1 || !text.enabled)
        {
            if (existingLabel != null)
            {
                existingLabel.enabled = false;
            }

            return;
        }

        var amount = string.Empty;
        if (!TryParseChallengeSaveCollectedAmount(text.text, out amount))
        {
            // Re-applying the targeted translator must be idempotent after the original
            // combined string has already been split into the amount and label objects.
            if (existingLabel == null || string.IsNullOrWhiteSpace(text.text))
            {
                return;
            }

            amount = text.text.Trim();
        }

        var label = existingLabel ?? CreateChallengeSaveCollectedLabel(text);
        if (label == null)
        {
            return;
        }

        text.text = amount;
        text.richText = false;
        text.enableWordWrapping = false;
        text.enableAutoSizing = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.alignment = TextAlignmentOptions.MidlineRight;
        ApplyChallengeSaveVerticalBand(text.rectTransform, ChallengeSaveAmountBandMin, 1f);
        FontFallbackService.ApplyFallback(text, amount);

        const string collected = "\u5df2\u6536\u96c6";
        label.text = collected;
        label.enabled = true;
        label.richText = false;
        label.enableWordWrapping = false;
        label.enableAutoSizing = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = TextAlignmentOptions.MidlineRight;
        label.raycastTarget = false;
        ApplyChallengeSaveVerticalBand(label.rectTransform, ChallengeSaveLabelBandMin, ChallengeSaveLabelBandMax);
        FontFallbackService.ApplyFallback(label, collected);
    }

    private static TMP_Text? FindChallengeSaveCollectedLabel(TMP_Text source)
    {
        var parent = source.transform.parent;
        return parent?.Find(ChallengeSaveCollectedLabelObjectName)?.GetComponent<TMP_Text>();
    }

    private static TMP_Text? CreateChallengeSaveCollectedLabel(TMP_Text source)
    {
        var parent = source.transform.parent;
        if (parent == null)
        {
            return null;
        }

        var label = UnityEngine.Object.Instantiate(source, parent, false);
        label.gameObject.name = ChallengeSaveCollectedLabelObjectName;
        label.transform.SetAsLastSibling();
        return label;
    }

    private static void ApplyChallengeSaveVerticalBand(RectTransform rectTransform, float minY, float maxY)
    {
        rectTransform.anchorMin = new Vector2(rectTransform.anchorMin.x, minY);
        rectTransform.anchorMax = new Vector2(rectTransform.anchorMax.x, maxY);
        rectTransform.anchoredPosition = new Vector2(rectTransform.anchoredPosition.x, 0f);
        rectTransform.sizeDelta = new Vector2(rectTransform.sizeDelta.x, 0f);
    }

    internal static bool TryParseChallengeSaveCollectedAmount(string? source, out string amount)
    {
        amount = string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var trimmed = source.Trim();
        const string suffix = " \u5df2\u6536\u96c6";
        if (!trimmed.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        amount = trimmed.Substring(0, trimmed.Length - suffix.Length).Trim();
        if (amount.Length == 0)
        {
            return false;
        }

        return true;
    }

    public static (int translated, int seen) TranslateAutosaveTextInLoadedScenes(string reason)
    {
        var seen = new HashSet<int>();
        var translated = 0;
        var totalSeen = 0;

        for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            var scene = SceneManager.GetSceneAt(sceneIndex);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                continue;
            }

            foreach (var root in scene.GetRootGameObjects())
            {
                try
                {
                    FillScanBuffer(root, includeInactive: true, TmpTextScanBuffer);
                    TranslateAutosaveText(TmpTextScanBuffer, seen, ref translated, ref totalSeen);

                    FillScanBuffer(root, includeInactive: true, UiTextScanBuffer);
                    TranslateAutosaveText(UiTextScanBuffer, seen, ref translated, ref totalSeen);

                    FillScanBuffer(root, includeInactive: true, TextMeshScanBuffer);
                    TranslateAutosaveText(TextMeshScanBuffer, seen, ref translated, ref totalSeen);
                }
                finally
                {
                    ClearScanBuffers();
                }
            }
        }

        Plugin.LogTargetedTranslation(reason, translated, totalSeen);
        return (translated, totalSeen);
    }

    public static (int translated, int seen) TranslateLobbySlotStatic(LobbySlot slot, string reason)
    {
        var seen = new HashSet<int>();
        var result = TranslateGameObject(slot.gameObject, seen);
        Plugin.LogTargetedTranslation(reason, result.translated, result.seen);
        return result;
    }

    public static string TranslateDynamic(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return source ?? string.Empty;
        }

        return TranslationService.TranslateComposite(source);
    }

    public static string TranslateDynamicTargeted(string? source, DynamicTextDomain domain)
    {
        if (string.IsNullOrEmpty(source))
        {
            return source ?? string.Empty;
        }

        return TranslationService.TryTranslateKnownDynamicTextTargeted(domain, source, out var translated)
            ? translated
            : TranslationService.TranslateComposite(source);
    }

    public static void TranslateItem(Item? item)
    {
        if (item == null)
        {
            return;
        }

        OriginalResourceStateService.CaptureItem(item);
        if (ItemIdentityCompatibilityService.TryTranslateItemName(item))
        {
            Plugin.ReportTranslationHit();
        }

        if (item.toolTips == null)
        {
            return;
        }

        for (var i = 0; i < item.toolTips.Length; i++)
        {
            var translated = TranslationService.TranslateHeldItemControlTip(item.toolTips[i]);
            if (translated != item.toolTips[i])
            {
                item.toolTips[i] = translated;
                Plugin.ReportTranslationHit();
            }
        }
    }

    private static void TranslateAutosaveText(IEnumerable<TMP_Text> texts, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        foreach (var text in texts)
        {
            if (text == null || !seenObjects.Add(text.GetInstanceID()) || !IsAutosavingText(text.text))
            {
                continue;
            }

            totalSeen++;
            var source = text.text;
            if (TranslationService.TryTranslate(source, out var value))
            {
                LiveLocaleRefreshService.CaptureOriginalText(text, source);
                text.text = value;
                LiveLocaleRefreshService.RecordTranslatedText(text, value);
                FontFallbackService.ApplyFallback(text, value);
                translated++;
                Plugin.ReportTranslationHit();
            }
        }
    }

    private static void TranslateAutosaveText(IEnumerable<Text> texts, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        foreach (var text in texts)
        {
            if (text == null || !seenObjects.Add(text.GetInstanceID()) || !IsAutosavingText(text.text))
            {
                continue;
            }

            totalSeen++;
            var source = text.text;
            if (TranslationService.TryTranslate(source, out var value))
            {
                LiveLocaleRefreshService.CaptureOriginalText(text, source);
                text.text = value;
                LiveLocaleRefreshService.RecordTranslatedText(text, value);
                translated++;
                Plugin.ReportTranslationHit();
            }
        }
    }

    private static void TranslateAutosaveText(IEnumerable<TextMesh> texts, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        foreach (var text in texts)
        {
            if (text == null || !seenObjects.Add(text.GetInstanceID()) || !IsAutosavingText(text.text))
            {
                continue;
            }

            totalSeen++;
            if (TranslationService.TryTranslate(text.text, out var value))
            {
                text.text = value;
                translated++;
                Plugin.ReportTranslationHit();
            }
        }
    }

    private static bool IsAutosavingText(string? text)
    {
        return string.Equals(text?.Trim(), "Autosaving...", StringComparison.OrdinalIgnoreCase);
    }

    private static (int translated, int seen) TranslateHudElement(HUDElement element, HashSet<int> seenObjects)
    {
        return element.canvasGroup == null ? (0, 0) : TranslateGameObject(element.canvasGroup.gameObject, seenObjects);
    }

    private static (int translated, int seen) TranslateRootOnly(GameObject? root, HashSet<int> seenObjects)
    {
        return root == null ? (0, 0) : TranslateGameObject(root, seenObjects);
    }

    private static (int translated, int seen) TranslateRootOnly(GameObject? root, HashSet<int> seenObjects, bool includeInactive)
    {
        return root == null ? (0, 0) : TranslateGameObject(root, seenObjects, includeInactive);
    }

    private static (int translated, int seen) TranslateTmpRoot(TMP_Text? text, HashSet<int> seenObjects)
    {
        var root = text == null ? null : text.transform.parent?.gameObject;
        return root == null ? (0, 0) : TranslateGameObject(root, seenObjects);
    }

    private static (int translated, int seen) TranslateGameObject(GameObject root, HashSet<int> seenObjects)
    {
        return TranslateGameObject(root, seenObjects, includeInactive: true);
    }

    private static (int translated, int seen) TranslateGameObject(GameObject root, HashSet<int> seenObjects, bool includeInactive)
    {
        var translated = 0;
        var totalSeen = 0;

        try
        {
            FillScanBuffer(root, includeInactive, TmpDropdownScanBuffer);
            foreach (var dropdown in TmpDropdownScanBuffer)
            {
                TranslateTmpDropdown(dropdown, ref translated);
            }

            FillScanBuffer(root, includeInactive, DropdownScanBuffer);
            foreach (var dropdown in DropdownScanBuffer)
            {
                TranslateDropdown(dropdown, ref translated);
            }

            FillScanBuffer(root, includeInactive, TmpTextScanBuffer);
            foreach (var text in TmpTextScanBuffer)
            {
                TranslateTmp(text, seenObjects, ref translated, ref totalSeen);
            }

            FillScanBuffer(root, includeInactive, UiTextScanBuffer);
            foreach (var text in UiTextScanBuffer)
            {
                TranslateUiText(text, seenObjects, ref translated, ref totalSeen);
            }

            FillScanBuffer(root, includeInactive, TextMeshScanBuffer);
            foreach (var text in TextMeshScanBuffer)
            {
                TranslateTextMesh(text, seenObjects, ref translated, ref totalSeen);
            }
        }
        finally
        {
            ClearScanBuffers();
        }

        return (translated, totalSeen);
    }

    internal static IEnumerator TranslateMenuRootBudgeted(GameObject root, string reason, int debugMenuRootId)
    {
        var counts = new TranslationCounts();
        var seen = new HashSet<int>();
        // Include inactive descendants: visibility changes cannot silently skip
        // half a subtree and still mark the panel complete.
        yield return TranslateGameObjectBudgeted(root, seen, includeInactive: true, counts, debugMenuRootId);
        Plugin.LogTargetedTranslation(reason, counts.Translated, counts.Seen);
    }

    private static (int translated, int seen) TranslateDebugMenuStateLabels(
        GameObject? root)
    {
        if (root == null)
        {
            return (0, 0);
        }

        var translated = 0;
        var seen = 0;
        var instanceId = root.GetInstanceID();
        if (!DebugMenuStateTextCache.TryGetValue(instanceId, out var stateTexts))
        {
            stateTexts = root.GetComponentsInChildren<TMP_Text>(includeInactive: true);
            DebugMenuStateTextCache[instanceId] = stateTexts;
        }

        foreach (var text in stateTexts)
        {
            if (text == null)
            {
                continue;
            }

            var source = text.text;
            var enabledLocalized = LocaleService.IsTraditionalChinese
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u5df2\u542f\u7528")
                : "\u5df2\u542f\u7528";
            var disabledLocalized = LocaleService.IsTraditionalChinese
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u5df2\u7981\u7528")
                : "\u5df2\u7981\u7528";
            var localized = source switch
            {
                "Enabled" => enabledLocalized,
                "Disabled" => disabledLocalized,
                "\u5df2\u542f\u7528" => enabledLocalized,
                "\u5df2\u555f\u7528" => enabledLocalized,
                "\u5df2\u5553\u7528" => enabledLocalized,
                "\u5df2\u7981\u7528" => disabledLocalized,
                _ => null
            };

            if (localized == null)
            {
                continue;
            }

            seen++;
            if (string.Equals(source, localized, StringComparison.Ordinal))
            {
                continue;
            }

            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = localized;
            LiveLocaleRefreshService.RecordTranslatedText(text, localized);
            FontFallbackService.ApplyFallback(text, localized);
            MarkTranslationProcessed(text, localized);
            Plugin.ReportTranslationHit();
            translated++;
        }

        return (translated, seen);
    }

    private static IEnumerator TranslateGameObjectBudgeted(
        GameObject root,
        HashSet<int> seenObjects,
        bool includeInactive,
        TranslationCounts counts,
        int debugMenuRootId = 0)
    {
        var scan = root.GetComponent<MenuTranslationScan>();
        var debugStateTexts = debugMenuRootId != 0 ? new List<TMP_Text>(4) : null;
        var pending = new Stack<Transform>(64);
        pending.Push(root.transform);
        while (pending.Count > 0)
        {
            while (!SpendMenuNode()) yield return null;
            var current = pending.Pop();
            if (current == null || (!includeInactive && !current.gameObject.activeInHierarchy))
            {
                continue;
            }

            for (var childIndex = current.childCount - 1; childIndex >= 0; childIndex--)
            {
                // A mod can put hundreds of rows under one transform. Charge
                // discovery as well as visitation, and recheck after yielding.
                while (!SpendMenuNode()) yield return null;
                if (current == null) break;
                if (childIndex >= current.childCount) continue;
                pending.Push(current.GetChild(childIndex));
            }

            if (current == null) continue;
            if (current.TryGetComponent<TMP_Dropdown>(out var tmpDropdown))
            {
                yield return TranslateMenuOptionsBudgeted(tmpDropdown, () => tmpDropdown.options,
                    option => option.text, (option, value) => option.text = value,
                    TmpDropdownOptionTextCache, () => SafeRefreshShownValue(tmpDropdown), counts);
            }

            if (current == null) continue;
            if (current.TryGetComponent<Dropdown>(out var dropdown))
            {
                yield return TranslateMenuOptionsBudgeted(dropdown, () => dropdown.options,
                    option => option.text, (option, value) => option.text = value,
                    DropdownOptionTextCache, () => SafeRefreshShownValue(dropdown), counts);
            }

            if (current == null) continue;
            if (current.TryGetComponent<TMP_Text>(out var tmpText))
            {
                while (!SpendMenuComponent()) yield return null;
                if (current == null || tmpText == null) continue;
                scan?.RecordText(tmpText);
                TranslateTmp(tmpText, seenObjects, ref counts.Translated, ref counts.Seen);
                if (debugStateTexts != null && TryTranslateDebugMenuStateLabel(tmpText, out var stateChanged))
                {
                    debugStateTexts.Add(tmpText);
                    if (stateChanged)
                    {
                        counts.Translated++;
                    }
                }
            }

            if (current.TryGetComponent<Text>(out var uiText))
            {
                while (!SpendMenuComponent()) yield return null;
                if (current == null || uiText == null) continue;
                scan?.RecordText(uiText);
                TranslateUiText(uiText, seenObjects, ref counts.Translated, ref counts.Seen);
            }

            if (current.TryGetComponent<TextMesh>(out var textMesh))
            {
                while (!SpendMenuComponent()) yield return null;
                if (current == null) continue;
                TranslateTextMesh(textMesh, seenObjects, ref counts.Translated, ref counts.Seen);
            }
        }

        if (debugStateTexts != null)
        {
            DebugMenuStateTextCache[debugMenuRootId] = debugStateTexts.ToArray();
        }
    }

    private static bool TryTranslateDebugMenuStateLabel(TMP_Text text, out bool changed)
    {
        changed = false;
        var source = text.text;
        var enabledLocalized = LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u5df2\u542f\u7528")
            : "\u5df2\u542f\u7528";
        var disabledLocalized = LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u5df2\u7981\u7528")
            : "\u5df2\u7981\u7528";
        var localized = source switch
        {
            "Enabled" => enabledLocalized,
            "Disabled" => disabledLocalized,
            "\u5df2\u542f\u7528" => enabledLocalized,
            "\u5df2\u555f\u7528" => enabledLocalized,
            "\u5df2\u5553\u7528" => enabledLocalized,
            "\u5df2\u7981\u7528" => disabledLocalized,
            _ => null
        };

        if (localized == null)
        {
            return false;
        }

        if (string.Equals(source, localized, StringComparison.Ordinal))
        {
            return true;
        }

        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = localized;
        LiveLocaleRefreshService.RecordTranslatedText(text, localized);
        FontFallbackService.ApplyFallback(text, localized);
        MarkTranslationProcessed(text, localized);
        Plugin.ReportTranslationHit();
        changed = true;
        return true;
    }

    internal static void TranslateMenuComponentBeforeRender(Component text)
    {
        if (MenuFirstFrameLocalizationService.IsProtectedText(text)) return;
        if (text is TMP_Text tmp) TranslateTmpOpenFrameFast(tmp);
        else if (text is Text legacy) TranslateUiTextOpenFrameFast(legacy);
    }

    private static void TranslateTmpOpenFrameFast(TMP_Text? text)
    {
        if (text == null || IsInputFieldTextComponent(text) || IsLobbySlotDynamicText(text))
        {
            return;
        }

        var source = text.text;
        if (!TryTranslateFastUiText(source, out var translated) ||
            string.Equals(source, translated, StringComparison.Ordinal))
        {
            return;
        }

        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(text, translated);
        FontFallbackService.ApplyFallback(text, translated);
        MarkTranslationProcessed(text, translated);
        Plugin.ReportTranslationHit();
    }

    private static void TranslateUiTextOpenFrameFast(Text? text)
    {
        if (text == null)
        {
            return;
        }

        var source = text.text;
        if (!TryTranslateFastUiText(source, out var translated) ||
            string.Equals(source, translated, StringComparison.Ordinal))
        {
            return;
        }

        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(text, translated);
        MarkTranslationProcessed(text, translated);
        Plugin.ReportTranslationHit();
    }

    private static void TranslateTextMeshOpenFrameFast(TextMesh? text)
    {
        if (text == null ||
            !TryTranslateFastUiText(text.text, out var translated) ||
            string.Equals(text.text, translated, StringComparison.Ordinal))
        {
            return;
        }

        text.text = translated;
        MarkTranslationProcessed(text, translated);
        Plugin.ReportTranslationHit();
    }

    private static void TranslateTmpDropdownOptionsFastExact(TMP_Dropdown? dropdown)
    {
        if (dropdown?.options == null)
        {
            return;
        }

        var changed = false;
        for (var i = 0; i < dropdown.options.Count; i++)
        {
            var option = dropdown.options[i];
            if (option == null)
            {
                continue;
            }

            var source = option.text;
            if (!TryTranslateFastUiText(source, out var translated) ||
                string.Equals(source, translated, StringComparison.Ordinal))
            {
                continue;
            }

            LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
            option.text = translated;
            LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, translated);
            changed = true;
            Plugin.ReportTranslationHit();
        }

        if (changed)
        {
            SafeRefreshShownValue(dropdown);
        }
    }

    private static void TranslateDropdownOptionsFastExact(Dropdown? dropdown)
    {
        if (dropdown?.options == null)
        {
            return;
        }

        var changed = false;
        for (var i = 0; i < dropdown.options.Count; i++)
        {
            var option = dropdown.options[i];
            if (option == null)
            {
                continue;
            }

            var source = option.text;
            if (!TryTranslateFastUiText(source, out var translated) ||
                string.Equals(source, translated, StringComparison.Ordinal))
            {
                continue;
            }

            LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
            option.text = translated;
            LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, translated);
            changed = true;
            Plugin.ReportTranslationHit();
        }

        if (changed)
        {
            SafeRefreshShownValue(dropdown);
        }
    }

    private static void TranslateTmpArray(TMP_Text[]? texts, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        if (texts == null)
        {
            return;
        }

        foreach (var text in texts)
        {
            TranslateTmp(text, seenObjects, ref translated, ref totalSeen);
        }
    }

    private static void TranslateTmpArrayTargeted(
        TMP_Text[]? texts,
        DynamicTextDomain domain,
        HashSet<int> seenObjects,
        ref int translated,
        ref int totalSeen)
    {
        if (texts == null)
        {
            return;
        }

        foreach (var text in texts)
        {
            TranslateTmpTargeted(text, domain, seenObjects, ref translated, ref totalSeen);
        }
    }

    private static void TranslateTmpTargeted(
        TMP_Text? text,
        DynamicTextDomain domain,
        HashSet<int> seenObjects,
        ref int translated,
        ref int totalSeen)
    {
        if (text == null || !seenObjects.Add(text.GetInstanceID()))
        {
            return;
        }

        totalSeen++;
        if (UiTextRoleRegistry.IsProtected(text)) return;
        var source = text.text;
        var alreadyProcessed = WasTranslationProcessed(text, source);
        if (TranslationService.TryTranslateKnownDynamicTextTargeted(domain, source, out var value) &&
            !string.Equals(source, value, StringComparison.Ordinal))
        {
            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = value;
            LiveLocaleRefreshService.RecordTranslatedText(text, value);
            ApplyTmpStyleRepairs(text, value, $"TargetedUiTranslator.TMP.{domain}");
            translated++;
            Plugin.ReportTranslationHit();
            MarkTranslationProcessed(text, value);
            return;
        }

        if (alreadyProcessed)
        {
            return;
        }

        ApplyTmpStyleRepairs(text, text.text, $"TargetedUiTranslator.TMP.{domain}");
        MarkTranslationProcessed(text, text.text);
    }

    private static void TranslateTmp(TMP_Text? text, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        if (text == null || !seenObjects.Add(text.GetInstanceID()))
        {
            return;
        }

        // Scans translate before invoking the setter. A setter role guard cannot
        // undo an already-translated value (e.g. physical Enter -> 进入).
        // Keep keys and identities out of both translation and style/cache work.
        if (UiTextRoleRegistry.IsProtected(text))
        {
            totalSeen++;
            return;
        }

        if (IsInputFieldTextComponent(text))
        {
            totalSeen++;
            if (WasTranslationProcessed(text, text.text))
            {
                return;
            }

            ApplyTmpStyleRepairs(text, text.text, "TargetedUiTranslator.TMP.Input");
            MarkTranslationProcessed(text, text.text);
            return;
        }

        if (IsLobbySlotDynamicText(text) || MenuFirstFrameLocalizationService.IsPlayerNameText(text))
        {
            totalSeen++;
            if (WasTranslationProcessed(text, text.text))
            {
                return;
            }

            ApplyTmpStyleRepairs(text, text.text, "TargetedUiTranslator.TMP.Lobby");
            MarkTranslationProcessed(text, text.text);
            return;
        }

        totalSeen++;
        var source = text.text;
        if (WasTranslationProcessed(text, source))
        {
            return;
        }

        if (TryTranslateStaticUiText(source, out var value))
        {
            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = value;
            LiveLocaleRefreshService.RecordTranslatedText(text, value);
            ApplyTmpStyleRepairs(text, value, "TargetedUiTranslator.TMP");
            translated++;
            Plugin.ReportTranslationHit();
            MarkTranslationProcessed(text, value);
        }
        else
        {
            ApplyTmpStyleRepairs(text, source, "TargetedUiTranslator.TMP");
            RuntimeTextCollector.Record(text, source);
            MarkTranslationProcessed(text, source);
        }
    }

    private static void TranslateUiText(Text? text, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        if (text == null || !seenObjects.Add(text.GetInstanceID()))
        {
            return;
        }

        totalSeen++;
        if (UiTextRoleRegistry.IsProtected(text)) return;
        var source = text.text;
        if (WasTranslationProcessed(text, source))
        {
            return;
        }

        if (TryTranslateStaticUiText(source, out var value))
        {
            LiveLocaleRefreshService.CaptureOriginalText(text, source);
            text.text = value;
            LiveLocaleRefreshService.RecordTranslatedText(text, value);
            ApplyUiStyleRepairs(text, "TargetedUiTranslator.UI.Text", value);
            translated++;
            Plugin.ReportTranslationHit();
            MarkTranslationProcessed(text, value);
        }
        else
        {
            ApplyUiStyleRepairs(text, "TargetedUiTranslator.UI.Text", source);
            RuntimeTextCollector.Record(text, source);
            MarkTranslationProcessed(text, source);
        }
    }

    private static void TranslateTextMesh(TextMesh? text, HashSet<int> seenObjects, ref int translated, ref int totalSeen)
    {
        if (text == null || !seenObjects.Add(text.GetInstanceID()))
        {
            return;
        }

        totalSeen++;
        if (UiTextRoleRegistry.IsProtected(text)) return;
        if (WasTranslationProcessed(text, text.text))
        {
            return;
        }

        if (TryTranslateStaticUiText(text.text, out var value))
        {
            text.text = value;
            ApplyTextMeshStyleRepairs(text, "TargetedUiTranslator.TextMesh", value);
            translated++;
            Plugin.ReportTranslationHit();
            MarkTranslationProcessed(text, value);
        }
        else
        {
            ApplyTextMeshStyleRepairs(text, "TargetedUiTranslator.TextMesh", text.text);
            MarkTranslationProcessed(text, text.text);
        }
    }

    private static bool TryTranslateStaticUiText(string? source, out string translated)
    {
        if (TryTranslateFastUiText(source, out translated))
        {
            return true;
        }

        if (TranslationService.TryTranslate(source, out translated))
        {
            return true;
        }

        return AutomaticTranslationService.TryTranslateOrQueue(source, out translated);
    }

    private static bool TryTranslateFastUiText(string? source, out string translated)
    {
        if (TranslationService.TryTranslateKnownDynamicTextFast(source, out translated))
        {
            return true;
        }

        return TranslationService.TryTranslateFastExact(source, out translated);
    }

    private static bool WasTranslationProcessed(Component component, string? text)
    {
        if (!RuntimePerformanceSettings.EnableTargetedUiStyleRepairFastGate)
        {
            return false;
        }

        var id = component.GetInstanceID();
        var state = new ProcessedTextState(GetParentInstanceId(component), GetTextHash(text), GetStyleHash(component));
        return TranslationProcessedCache.TryGetValue(id, out var cached) &&
            cached.ParentId == state.ParentId &&
            cached.TextHash == state.TextHash &&
            cached.StyleHash == state.StyleHash;
    }

    private static void MarkTranslationProcessed(Component component, string? text)
    {
        var componentId = component.GetInstanceID();
        TranslationProcessedCache.Set(
            componentId,
            new ProcessedTextState(GetParentInstanceId(component), GetTextHash(text), GetStyleHash(component)),
            RuntimePerformanceSettings.ComponentTextCacheLimit);
    }

    private static int GetStyleHash(Component component)
    {
        unchecked
        {
            if (component is TMP_Text tmp)
            {
                var hash = 17;
                hash = (hash * 31) + (tmp.font == null ? 0 : tmp.font.GetInstanceID());
                hash = (hash * 31) + tmp.color.GetHashCode();
                hash = (hash * 31) + tmp.fontSize.GetHashCode();
                return hash;
            }

            if (component is Text uiText)
            {
                var hash = 23;
                hash = (hash * 31) + (uiText.font == null ? 0 : uiText.font.GetInstanceID());
                hash = (hash * 31) + uiText.color.GetHashCode();
                hash = (hash * 31) + uiText.fontSize;
                return hash;
            }

            if (component is TextMesh textMesh)
            {
                var hash = 29;
                hash = (hash * 31) + (textMesh.font == null ? 0 : textMesh.font.GetInstanceID());
                hash = (hash * 31) + textMesh.color.GetHashCode();
                hash = (hash * 31) + textMesh.fontSize.GetHashCode();
                return hash;
            }

            return 0;
        }
    }

    private static void ApplyTmpStyleRepairs(TMP_Text text, string? value, string stage)
    {
        if (UiTextRoleRegistry.IsPhysicalKey(text)) return;
        FontFallbackService.ApplyFallback(text, value);
        AlertTextureReplacementService.TryReplaceSystemOnlineText(text, stage);
        CustomLocalizationExtensionService.ApplyStyle(text, value, allowRegexStyle: true);
    }

    private static void ApplyUiStyleRepairs(Text text, string stage, string? value)
    {
        AlertTextureReplacementService.TryReplaceSystemOnlineText(text, stage);
        CustomLocalizationExtensionService.ApplyStyle(text, value, allowRegexStyle: true);
    }

    private static void ApplyTextMeshStyleRepairs(TextMesh text, string stage, string? value)
    {
        AlertTextureReplacementService.TryReplaceSystemOnlineText(text, stage);
        CustomLocalizationExtensionService.ApplyStyle(text, value, allowRegexStyle: true);
    }

    private static int GetParentInstanceId(Component? component)
    {
        var parent = component == null ? null : component.transform.parent;
        return parent == null ? 0 : parent.GetInstanceID();
    }

    private static int GetTextHash(string? text)
    {
        return text == null ? 0 : text.GetHashCode();
    }

    private static bool ContainsCjk(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if ((ch >= '\u3400' && ch <= '\u9fff') ||
                (ch >= '\uf900' && ch <= '\ufaff'))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerator TranslateMenuOptionsBudgeted<T>(UnityEngine.Object dropdown,
        Func<IList<T>?> options, Func<T, string?> read, Action<T, string> write,
        BoundedCache<int, List<int>> cache, Action refresh, TranslationCounts counts) where T : class
    {
        if (dropdown == null) yield break;
        var dropdownComponent = dropdown as Component;
        var id = dropdown.GetInstanceID();
        yield return BudgetedMenuOptions.Run(() => dropdown != null, options, SpendMenuComponent,
            (option, index) =>
            {
                var source = read(option);
                if (WasDropdownOptionProcessed(cache, id, index, source)) return false;
                var changed = TranslationService.TryTranslate(source, out var translated) ||
                    AutomaticTranslationService.TryTranslateOrQueue(source, out translated);
                if (changed)
                {
                    LiveLocaleRefreshService.CaptureDropdownOptionText(dropdownComponent, index, source);
                    write(option, translated);
                    LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdownComponent, index, translated);
                    counts.Translated++;
                    Plugin.ReportTranslationHit();
                }
                MarkDropdownOptionProcessed(cache, id, index, read(option));
                return changed;
            }, refresh);
    }

    private static void TranslateTmpDropdown(TMP_Dropdown? dropdown, ref int translated)
    {
        if (dropdown?.options == null)
        {
            return;
        }

        var changed = false;
        var dropdownId = dropdown.GetInstanceID();
        for (var i = 0; i < dropdown.options.Count; i++)
        {
            var option = dropdown.options[i];
            if (option == null)
            {
                continue;
            }

            var source = option.text;
            if (WasDropdownOptionProcessed(TmpDropdownOptionTextCache, dropdownId, i, source))
            {
                continue;
            }

            if (TranslationService.TryTranslate(source, out var value))
            {
                LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
                option.text = value;
                LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, value);
                translated++;
                changed = true;
                Plugin.ReportTranslationHit();
            }
            else if (AutomaticTranslationService.TryTranslateOrQueue(source, out value))
            {
                LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
                option.text = value;
                LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, value);
                translated++;
                changed = true;
                Plugin.ReportTranslationHit();
            }

            MarkDropdownOptionProcessed(TmpDropdownOptionTextCache, dropdownId, i, option.text);
        }

        if (changed)
        {
            SafeRefreshShownValue(dropdown);
        }
    }

    private static void TranslateDropdown(Dropdown? dropdown, ref int translated)
    {
        if (dropdown?.options == null)
        {
            return;
        }

        var changed = false;
        var dropdownId = dropdown.GetInstanceID();
        for (var i = 0; i < dropdown.options.Count; i++)
        {
            var option = dropdown.options[i];
            if (option == null)
            {
                continue;
            }

            var source = option.text;
            if (WasDropdownOptionProcessed(DropdownOptionTextCache, dropdownId, i, source))
            {
                continue;
            }

            if (TranslationService.TryTranslate(source, out var value))
            {
                LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
                option.text = value;
                LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, value);
                translated++;
                changed = true;
                Plugin.ReportTranslationHit();
            }
            else if (AutomaticTranslationService.TryTranslateOrQueue(source, out value))
            {
                LiveLocaleRefreshService.CaptureDropdownOptionText(dropdown, i, source);
                option.text = value;
                LiveLocaleRefreshService.RecordDropdownOptionTranslatedText(dropdown, i, value);
                translated++;
                changed = true;
                Plugin.ReportTranslationHit();
            }

            MarkDropdownOptionProcessed(DropdownOptionTextCache, dropdownId, i, option.text);
        }

        if (changed)
        {
            SafeRefreshShownValue(dropdown);
        }
    }

    internal static bool IsDropdownRefreshActive()
    {
        return _dropdownRefreshDepth > 0;
    }

    private static bool WasDropdownOptionProcessed(BoundedCache<int, List<int>> cache, int dropdownId, int optionIndex, string? text)
    {
        return cache.TryGetValue(dropdownId, out var hashes) &&
            optionIndex >= 0 &&
            optionIndex < hashes.Count &&
            hashes[optionIndex] == GetTextHash(text);
    }

    private static void MarkDropdownOptionProcessed(BoundedCache<int, List<int>> cache, int dropdownId, int optionIndex, string? text)
    {
        if (!cache.TryGetValue(dropdownId, out var hashes))
        {
            hashes = new List<int>();
            cache.Set(dropdownId, hashes, RuntimePerformanceSettings.ComponentTextCacheLimit);
        }

        while (hashes.Count <= optionIndex)
        {
            hashes.Add(0);
        }

        hashes[optionIndex] = GetTextHash(text);
    }

    internal static void SafeRefreshShownValue(TMP_Dropdown dropdown)
    {
        if (dropdown == null)
        {
            return;
        }

        _dropdownRefreshDepth++;
        try
        {
            dropdown.RefreshShownValue();
        }
        finally
        {
            _dropdownRefreshDepth--;
        }
    }

    internal static void SafeRefreshShownValue(Dropdown dropdown)
    {
        if (dropdown == null)
        {
            return;
        }

        _dropdownRefreshDepth++;
        try
        {
            dropdown.RefreshShownValue();
        }
        finally
        {
            _dropdownRefreshDepth--;
        }
    }

    private static bool IsInputFieldTextComponent(TMP_Text? text)
    {
        if (text == null)
        {
            return false;
        }

        var inputField = text.GetComponentInParent<TMP_InputField>(true);
        if (inputField == null)
        {
            return false;
        }

        return ReferenceEquals(inputField.textComponent, text);
    }

    private static bool IsLobbySlotDynamicText(TMP_Text? text)
    {
        if (text == null)
        {
            return false;
        }

        var slot = text.GetComponentInParent<LobbySlot>(true);
        return slot != null && (ReferenceEquals(slot.LobbyName, text) || ReferenceEquals(slot.playerCount, text));
    }
}
