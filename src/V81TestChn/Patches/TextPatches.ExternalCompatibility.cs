using System;
using System.Collections;
using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static partial class TextPatches
{
    private static void QuickSellFancyChatDisplayPrefix(ref string message, ref string title)
    {
        if (Plugin.IsRuntimeShuttingDown) return;
        try
        {
            var localizedMessage = message;
            var localizedTitle = title;
            QuickSellLocalizationService.TranslateDisplay(ref localizedMessage, ref localizedTitle);
            message = localizedMessage;
            title = localizedTitle;
        }
        catch (Exception ex) { Plugin.Log.LogWarning("QuickSell display localization skipped: " + ex.Message); }
    }

    private const string AdvancedFeaturesGradeLabelLocalized = "\u8bc4\u7ea7";
    private const string AdvancedFeaturesGradeLabelTraditional = "\u8a55\u7d1a";
    private const string TooManyEmotesSyncTipEnglish = "[E] Sync emote";
    private const string TooManyEmotesSyncTipLocalized = "[E] \u540c\u6b65\u52a8\u4f5c";
    private const string TooManyEmotesSyncTipTraditional = "[E] \u540c\u6b65\u52d5\u4f5c";
    private static readonly WaitForSeconds AdvancedFeaturesGradeRepairFirstDelay = new(2.35f);
    private static readonly WaitForSeconds AdvancedFeaturesGradeRepairSecondDelay = new(1.25f);
    private static readonly List<TMP_Text> AdvancedFeaturesTmpBuffer = new(64);
    private static readonly HashSet<int> AdvancedFeaturesGradeTextIds = new();

    private static void LethalConfigListPrefix(Component __instance, object __0)
    {
        LethalConfigPresentation.TrackDisplayedList(__instance, __0);
        LethalConfigPresentation.PrepareList(__0);
    }

    private static void LethalConfigInfoPrefix(ref string __0) => __0 = LethalConfigPresentation.LocalizeInfo(__0);

    private static void LethalConfigTooltipPrefix(ref string __0) => __0 = LethalConfigPresentation.LocalizeTooltip(__0);

    private static void LethalConfigModInfoPostfix(ref string __result) =>
        __result = __result.Replace("\n*This mod entry was automatically generated as it does not use LethalConfig directly.",
            TraditionalChineseOutputAdapter.ConvertForActiveLocale("\n此模组的配置由 LethalConfig 自动生成。"));

    private static void LethalConfigPickerPostfix(Component __instance) =>
        ExternalEnglishCompatibilityUiService.TranslateRoot(__instance.gameObject, true, "LethalConfig.ColorPicker.Open");

    private static IEnumerable<HarmonyLib.CodeInstruction> LethalConfigFoldLabels(IEnumerable<HarmonyLib.CodeInstruction> instructions)
    {
        var lookup = typeof(LethalConfigPresentation).GetMethod(nameof(LethalConfigPresentation.FrameworkLabel), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.opcode == System.Reflection.Emit.OpCodes.Ldstr && instruction.operand is "Show" or "Hide")
                yield return new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Call, lookup);
        }
    }

    private static IEnumerable<HarmonyLib.CodeInstruction> LethalConfigEnumDefaults(IEnumerable<HarmonyLib.CodeInstruction> instructions)
    {
        var enumName = typeof(Enum).GetMethod(nameof(Enum.GetName), new[] { typeof(Type), typeof(object) });
        var localized = typeof(LethalConfigPresentation).GetMethod(nameof(LethalConfigPresentation.GetEnumDefaultLabel), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == System.Reflection.Emit.OpCodes.Call && Equals(instruction.operand, enumName))
                instruction.operand = localized;
            yield return instruction;
        }
    }

    private static void LethalConfigConfigMenuOpenPostfix(object __instance)
    {
        FontSelectionService.RefreshChoices();
        if (__instance is Component component)
        {
            ExternalEnglishCompatibilityUiService.TranslateRoot(component.gameObject, includeInactive: true, "LethalConfig.ConfigMenu.Open");
        }
    }

    private static void LethalConfigNotificationSetContentPrefix(ref string text, ref string button)
    {
        if (ExternalEnglishCompatibilityService.TryTranslateFast(text, out var translatedText))
        {
            text = translatedText;
        }

        if (ExternalEnglishCompatibilityService.TryTranslateFast(button, out var translatedButton))
        {
            button = translatedButton;
        }
    }

    private static void LethalConfigNotificationOpenPostfix(object __instance)
    {
        if (__instance is Component component)
        {
            ExternalEnglishCompatibilityUiService.TranslateRoot(component.gameObject, includeInactive: true, "LethalConfig.ConfigMenuNotification.Open");
        }
    }

    private static void OpenBodyCamsOverlayUpdateTextPostfix(TMP_Text ___textRenderer)
    {
        ExternalEnglishCompatibilityUiService.TranslateTmpTextKnownNonInput(___textRenderer, "OpenBodyCams.OverlayManager.UpdateText");
    }

    private static void TranslateTooManyEmotesMenu(HUDManager hud)
    {
        var menuRoot = hud.HUDContainer?.transform.parent?.Find("EmotesRadialMenu");
        if (menuRoot != null)
        {
            ExternalEnglishCompatibilityUiService.TranslateRoot(
                menuRoot.gameObject,
                includeInactive: true,
                "HUDManager.Start.TooManyEmotesMenu");
        }
    }

    private static void TooManyEmotesPlayerLateUpdatePrefix(PlayerControllerB __instance)
    {
        if (Plugin.IsRuntimeShuttingDown || __instance == null || __instance != GameNetworkManager.Instance?.localPlayerController)
        {
            return;
        }

        var cursorTip = __instance.cursorTip;
        if (cursorTip == null || !IsTooManyEmotesLocalizedSyncTip(cursorTip.text))
        {
            return;
        }

        try
        {
            _restoringLateWriterCursorTipSource = true;
            cursorTip.text = TooManyEmotesSyncTipEnglish;
        }
        finally
        {
            _restoringLateWriterCursorTipSource = false;
        }
    }

    private static void TooManyEmotesPlayerLateUpdatePostfix(PlayerControllerB __instance)
    {
        if (Plugin.IsRuntimeShuttingDown || __instance == null || __instance != GameNetworkManager.Instance?.localPlayerController)
        {
            return;
        }

        var cursorTip = __instance.cursorTip;
        if (cursorTip == null || !string.Equals(cursorTip.text, TooManyEmotesSyncTipEnglish, StringComparison.Ordinal))
        {
            return;
        }

        HudInteractionLocalizationService.ApplyPlayerCursorTip(__instance, "TooManyEmotes.PlayerControllerB.LateUpdate");
    }

    private static bool IsTooManyEmotesLocalizedSyncTip(string? value)
    {
        if (value == null || value.Length < 4 || !value.StartsWith("[E] ", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(value, TooManyEmotesSyncTipLocalized, StringComparison.Ordinal) ||
            string.Equals(value, TooManyEmotesSyncTipTraditional, StringComparison.Ordinal))
        {
            return true;
        }

        var activeLocalized = TraditionalChineseOutputAdapter.ConvertForActiveLocale(TooManyEmotesSyncTipLocalized);
        return !string.Equals(activeLocalized, TooManyEmotesSyncTipLocalized, StringComparison.Ordinal) &&
               !string.Equals(activeLocalized, TooManyEmotesSyncTipTraditional, StringComparison.Ordinal) &&
               string.Equals(value, activeLocalized, StringComparison.Ordinal);
    }

    private static void SteamworksShowGamepadTextInputPrefix(ref string description)
    {
        if (string.Equals(description, "Type command", StringComparison.Ordinal) &&
            TranslationService.TryTranslate(description, out var translated))
        {
            description = translated;
        }
    }

    private static void TmpInputFieldOnEnablePostfix(TMP_InputField __instance)
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        ChatEmojiSpriteService.ApplyToText(__instance?.textComponent);
        ExternalEnglishCompatibilityUiService.TranslateTmpInputPlaceholder(__instance, "TMP_InputField.OnEnable");
    }

    private static void BetterSavesInitializeBetterSavesPostfix()
    {
        var filesPanel = GameObject.Find("Canvas/MenuContainer/LobbyHostSettings/FilesPanel");
        ExternalEnglishCompatibilityUiService.TranslateRoot(filesPanel, includeInactive: true, "BetterSaves.InitializeBetterSaves");
    }

    private static void BetterSavesDeleteFileButtonUpdateFileToDeletePostfix(int ___fileToDelete, TMP_Text ___deleteFileText)
    {
        if (___fileToDelete <= 0 || ___deleteFileText == null)
        {
            return;
        }

        if (ExternalEnglishCompatibilityService.TryTranslateBetterSavesDeleteFilePrompt(___deleteFileText.text, ___fileToDelete, out var translated))
        {
            ApplyTranslatedTmpText(___deleteFileText, translated, "BetterSaves.DeleteFileButton.UpdateFileToDelete");
        }
        else
        {
            ExternalEnglishCompatibilityUiService.TranslateTmpText(___deleteFileText, "BetterSaves.DeleteFileButton.UpdateFileToDelete");
        }

        var confirmationRoot = GameObject.Find("Canvas/MenuContainer/DeleteFileConfirmation");
        ExternalEnglishCompatibilityUiService.TranslateRoot(confirmationRoot, includeInactive: true, "BetterSaves.DeleteFileConfirmation");
    }

    private static void AdvancedFeaturesEndscreenOpenPrefix()
    {
        RestoreAdvancedFeaturesEndscreenSourceData();
        NormalizeHudEndGameGradeLetterSource(HUDManager.Instance?.statsUIElements?.gradeLetter);
    }

    private static void AdvancedFeaturesEndscreenOpenPostfix(GameObject ___Container)
    {
        ExternalEnglishCompatibilityUiService.TranslateRoot(___Container, includeInactive: true, "AdvancedFeatures.Endscreen.Open");
        RegisterAdvancedFeaturesGradeText(TryGetAdvancedFeaturesGradeTextByPrefabPath(___Container));
        StartAdvancedFeaturesGradeRepair(___Container);
    }

    private static void RestoreAdvancedFeaturesEndscreenSourceData()
    {
        var hud = HUDManager.Instance;
        var round = StartOfRound.Instance;
        var elements = hud?.statsUIElements;
        var players = round?.allPlayerScripts;
        var notes = elements?.playerNotesText;
        var states = elements?.playerStates;
        if (elements == null || players == null || notes == null || states == null)
        {
            return;
        }

        var playerStats = round?.gameStats?.allPlayerStats;
        var count = Math.Min(players.Length, Math.Min(notes.Length, states.Length));
        var restoredNotes = 0;
        var restoredStates = 0;

        _restoringAdvancedFeaturesEndscreenSource = true;
        try
        {
            for (var index = 0; index < count; index++)
            {
                var player = players[index];
                if (player == null)
                {
                    continue;
                }

                var activePlayer = player.disconnectedMidGame || player.isPlayerDead || player.isPlayerControlled;
                var noteText = notes[index];
                if (noteText != null)
                {
                    var sourceNotes = BuildAdvancedFeaturesPlayerNotesSource(
                        activePlayer,
                        playerStats != null && index < playerStats.Length ? playerStats[index]?.playerNotes : null);
                    noteText.text = sourceNotes;
                    restoredNotes++;
                }

                var stateImage = states[index];
                if (stateImage == null)
                {
                    continue;
                }

                if (!activePlayer)
                {
                    stateImage.enabled = false;
                    continue;
                }

                stateImage.enabled = true;
                stateImage.sprite = player.isPlayerDead
                    ? player.causeOfDeath == CauseOfDeath.Abandoned
                        ? elements.missingIcon
                        : elements.deceasedIcon
                    : elements.aliveIcon;
                restoredStates++;
            }
        }
        finally
        {
            _restoringAdvancedFeaturesEndscreenSource = false;
        }

        if (Plugin.RuntimeLocalizationLogsEnabled)
        {
            Plugin.Log.LogInfo(
                $"AdvancedFeatures.Endscreen.Open source restored: notes={restoredNotes}, states={restoredStates}");
        }
    }

    private static string BuildAdvancedFeaturesPlayerNotesSource(bool activePlayer, IReadOnlyList<string>? playerNotes)
    {
        if (!activePlayer)
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder("Notes: \n");
        if (playerNotes == null)
        {
            return builder.ToString();
        }

        for (var index = 0; index < 3 && index < playerNotes.Count; index++)
        {
            builder.Append("* ");
            builder.Append(playerNotes[index]);
            builder.Append('\n');
        }

        return builder.ToString();
    }

    private static void ApplyTranslatedTmpText(TMP_Text text, string translated, string reason)
    {
        if (string.Equals(text.text, translated, System.StringComparison.Ordinal))
        {
            return;
        }

        text.text = translated;
        FontFallbackService.ApplyFallback(text, translated);
        Plugin.ReportTranslationHit();
    }

    private static void StartAdvancedFeaturesGradeRepair(GameObject? container)
    {
        var hud = HUDManager.Instance;
        if (container == null || hud == null)
        {
            return;
        }

        hud.StartCoroutine(RepairAdvancedFeaturesGradeTextDeferred(container));
    }

    private static IEnumerator RepairAdvancedFeaturesGradeTextDeferred(GameObject container)
    {
        yield return AdvancedFeaturesGradeRepairFirstDelay;
        RepairAdvancedFeaturesGradeText(container, "AdvancedFeatures.Endscreen.Open.delayed-grade-1");
        yield return AdvancedFeaturesGradeRepairSecondDelay;
        RepairAdvancedFeaturesGradeText(container, "AdvancedFeatures.Endscreen.Open.delayed-grade-2");
    }

    private static void RepairAdvancedFeaturesGradeText(GameObject? container, string reason)
    {
        if (container == null)
        {
            return;
        }

        var grade = ResolveCurrentEndgameGradeLetter();
        if (grade.Length == 0)
        {
            return;
        }

        var directGradeText = TryGetAdvancedFeaturesGradeTextByPrefabPath(container);
        RegisterAdvancedFeaturesGradeText(directGradeText);
        if (directGradeText != null)
        {
            if (TryBuildAdvancedFeaturesDirectGradeValueText(directGradeText.text, grade, out var repairedDirectValue))
            {
                PrepareAdvancedFeaturesGradeTextForDisplay(directGradeText);
                directGradeText.text = repairedDirectValue;
                Plugin.ReportTranslationHit();
                Plugin.LogTargetedTranslation(reason + ".direct-grade", 1, 1);
                return;
            }

            if (TryNormalizeVanillaEndgameGradeLetter(directGradeText.text, out var existingGrade) &&
                string.Equals(existingGrade, grade, StringComparison.Ordinal))
            {
                PrepareAdvancedFeaturesGradeTextForDisplay(directGradeText);
                return;
            }
        }

        try
        {
            container.GetComponentsInChildren(includeInactive: true, AdvancedFeaturesTmpBuffer);
            foreach (var text in AdvancedFeaturesTmpBuffer)
            {
                if (text == null ||
                    !TryFindNearbyAdvancedFeaturesGradeLabel(text, AdvancedFeaturesTmpBuffer, out var nearbyLabel) ||
                    !TryBuildAdvancedFeaturesGradeValueText(text.text, nearbyLabel, grade, out var repairedValue))
                {
                    continue;
                }

                text.text = repairedValue;
                FontFallbackService.ApplyFallback(text, repairedValue);
                Plugin.ReportTranslationHit();
                Plugin.LogTargetedTranslation(reason, 1, AdvancedFeaturesTmpBuffer.Count);
                return;
            }

            foreach (var text in AdvancedFeaturesTmpBuffer)
            {
                if (text == null ||
                    !TryBuildAdvancedFeaturesGradeDisplayText(text.text, grade, out var repairedDisplay))
                {
                    continue;
                }

                text.text = repairedDisplay;
                FontFallbackService.ApplyFallback(text, repairedDisplay);
                Plugin.ReportTranslationHit();
                Plugin.LogTargetedTranslation(reason, 1, AdvancedFeaturesTmpBuffer.Count);
                return;
            }
        }
        finally
        {
            AdvancedFeaturesTmpBuffer.Clear();
        }
    }

    private static TMP_Text? TryGetAdvancedFeaturesGradeTextByPrefabPath(GameObject container)
    {
        var root = container.transform;
        if (root.childCount <= 2)
        {
            return null;
        }

        var bottom = root.GetChild(2);
        if (bottom.childCount <= 1)
        {
            return null;
        }

        var gradeRow = bottom.GetChild(1);
        if (gradeRow.childCount <= 1)
        {
            return null;
        }

        return gradeRow.GetChild(1).GetComponent<TMP_Text>();
    }

    private static void RegisterAdvancedFeaturesGradeText(TMP_Text? text)
    {
        if (text == null)
        {
            return;
        }

        AdvancedFeaturesGradeTextIds.Add(text.GetInstanceID());
    }

    private static bool TryNormalizeAdvancedFeaturesGradeTextValue(TMP_Text? text, string? value, out string normalized)
    {
        normalized = string.Empty;
        if (text == null || !AdvancedFeaturesGradeTextIds.Contains(text.GetInstanceID()))
        {
            return false;
        }

        if (!TryNormalizeVanillaEndgameGradeLetter(value, out normalized))
        {
            return false;
        }

        if (LooksLikeAdvancedFeaturesGradeText(text))
        {
            return true;
        }

        AdvancedFeaturesGradeTextIds.Remove(text.GetInstanceID());
        return false;
    }

    private static bool LooksLikeAdvancedFeaturesGradeText(TMP_Text text)
    {
        var transform = text.transform;
        return string.Equals(text.name, "Grade", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(transform.parent?.name, "Grade", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(transform.parent?.parent?.name, "Bottom", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrepareAdvancedFeaturesGradeTextForDisplay(TMP_Text text)
    {
        text.gameObject.SetActive(true);
        text.enabled = true;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        if (text.color.a < 0.9f)
        {
            var color = text.color;
            color.a = 1f;
            text.color = color;
        }
    }

    private static string ResolveCurrentEndgameGradeLetter()
    {
        if (TryNormalizeVanillaEndgameGradeLetter(HUDManager.Instance?.statsUIElements?.gradeLetter?.text, out var grade))
        {
            return grade;
        }

        return TryResolveCurrentEndgameGradeLetterFromRoundState(out var calculatedGrade) ? calculatedGrade : string.Empty;
    }

    private static bool TryResolveCurrentEndgameGradeLetterFromRoundState(out string grade)
    {
        grade = string.Empty;

        var roundManager = RoundManager.Instance;
        var startOfRound = StartOfRound.Instance;
        var playersManager = HUDManager.Instance?.playersManager ?? startOfRound;
        var playerScripts = playersManager?.allPlayerScripts;
        if (roundManager == null || startOfRound == null || playerScripts == null)
        {
            return false;
        }

        var playersDead = 0;
        var playersControlled = 0;
        for (var i = 0; i < playerScripts.Length; i++)
        {
            var player = playerScripts[i];
            if (player == null || (!player.disconnectedMidGame && !player.isPlayerDead && !player.isPlayerControlled))
            {
                continue;
            }

            if (player.isPlayerDead)
            {
                playersDead++;
            }
            else if (player.isPlayerControlled)
            {
                playersControlled++;
            }
        }

        return TryBuildAdvancedFeaturesGradeLetterFromRoundState(
            startOfRound.allPlayersDead,
            playersControlled,
            startOfRound.connectedPlayersAmount,
            playersDead,
            roundManager.scrapCollectedInLevel,
            roundManager.totalScrapValueInLevel,
            out grade);
    }

    private static bool TryBuildAdvancedFeaturesGradeLetterFromRoundState(
        bool allPlayersDead,
        int playersControlled,
        int connectedPlayersAmount,
        int playersDead,
        int scrapCollected,
        float totalScrap,
        out string grade)
    {
        grade = string.Empty;
        if (allPlayersDead)
        {
            grade = "F";
            return true;
        }

        var score = 0;
        if (playersControlled == connectedPlayersAmount + 1)
        {
            score++;
        }
        else if (playersDead > 1)
        {
            score--;
        }

        if (totalScrap > 0f)
        {
            var scrapRatio = scrapCollected / totalScrap;
            if (scrapRatio >= 0.99f)
            {
                score += 2;
            }
            else if (scrapRatio >= 0.6f)
            {
                score++;
            }
            else if (scrapRatio <= 0.25f)
            {
                score--;
            }
        }

        switch (score)
        {
            case -1:
                grade = "D";
                return true;
            case 0:
                grade = "C";
                return true;
            case 1:
                grade = "B";
                return true;
            case 2:
                grade = "A";
                return true;
            case 3:
                grade = "S";
                return true;
            default:
                return false;
        }
    }

    private static bool TryFindNearbyAdvancedFeaturesGradeLabel(TMP_Text candidate, List<TMP_Text> texts, out string label)
    {
        label = string.Empty;

        var candidateTransform = candidate.transform;
        var parent = candidateTransform.parent;
        var grandParent = parent?.parent;
        for (var i = 0; i < texts.Count; i++)
        {
            var other = texts[i];
            if (other == null || ReferenceEquals(other, candidate) || !IsAdvancedFeaturesGradeLabelText(other.text))
            {
                continue;
            }

            var otherParent = other.transform.parent;
            var otherGrandParent = otherParent?.parent;
            if (otherParent != parent &&
                otherParent != grandParent &&
                otherGrandParent != parent &&
                otherGrandParent != grandParent)
            {
                continue;
            }

            label = other.text;
            return true;
        }

        return false;
    }

    private static bool TryBuildAdvancedFeaturesGradeDisplayText(string? current, string? grade, out string repaired)
    {
        repaired = current ?? string.Empty;
        if (!TryNormalizeVanillaEndgameGradeLetter(grade, out var gradeValue))
        {
            return false;
        }

        var text = current?.Trim();
        if (string.IsNullOrEmpty(text) || IsVanillaEndgameGradeLetter(text) || !IsAdvancedFeaturesGradeLabelText(text))
        {
            return false;
        }

        repaired = TraditionalChineseOutputAdapter.ConvertForActiveLocale(AdvancedFeaturesGradeLabelLocalized) + " " + gradeValue;
        return true;
    }

    private static bool TryBuildAdvancedFeaturesGradeValueText(string? current, string? nearbyLabel, string? grade, out string repaired)
    {
        repaired = current ?? string.Empty;
        if (!TryNormalizeVanillaEndgameGradeLetter(grade, out var gradeValue) ||
            !string.IsNullOrWhiteSpace(current) ||
            !IsAdvancedFeaturesGradeLabelText(nearbyLabel))
        {
            return false;
        }

        repaired = gradeValue;
        return true;
    }

    private static bool TryBuildAdvancedFeaturesDirectGradeValueText(string? current, string? grade, out string repaired)
    {
        repaired = current ?? string.Empty;
        if (!TryNormalizeVanillaEndgameGradeLetter(grade, out var gradeValue))
        {
            return false;
        }

        if (string.Equals(current?.Trim(), gradeValue, StringComparison.Ordinal))
        {
            return false;
        }

        repaired = gradeValue;
        return true;
    }

    private static bool IsAdvancedFeaturesGradeLabelText(string? value)
    {
        var text = value?.Trim();
        if (text == null || text.Length == 0)
        {
            return false;
        }

        if (string.Equals(text, "Grade", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(text, "Grade:", StringComparison.OrdinalIgnoreCase) ||
            MatchesAdvancedFeaturesGradeLabel(text, AdvancedFeaturesGradeLabelLocalized) ||
            MatchesAdvancedFeaturesGradeLabel(text, AdvancedFeaturesGradeLabelTraditional))
        {
            return true;
        }

        var activeLocalized = TraditionalChineseOutputAdapter.ConvertForActiveLocale(AdvancedFeaturesGradeLabelLocalized);
        return !string.Equals(activeLocalized, AdvancedFeaturesGradeLabelLocalized, StringComparison.Ordinal) &&
               !string.Equals(activeLocalized, AdvancedFeaturesGradeLabelTraditional, StringComparison.Ordinal) &&
               MatchesAdvancedFeaturesGradeLabel(text, activeLocalized);
    }

    private static bool MatchesAdvancedFeaturesGradeLabel(string text, string label)
    {
        return string.Equals(text, label, StringComparison.Ordinal) ||
               string.Equals(text, label + ":", StringComparison.Ordinal) ||
               string.Equals(text, label + "\uff1a", StringComparison.Ordinal);
    }

    private static bool IsVanillaEndgameGradeLetter(string? value)
    {
        return TryNormalizeVanillaEndgameGradeLetter(value, out _);
    }

    private static bool TryNormalizeVanillaEndgameGradeLetter(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length != 1)
        {
            return false;
        }

        normalized = trimmed[0] switch
        {
            'F' or '\uff26' => "F",
            'D' or '\uff24' => "D",
            'C' or '\uff23' => "C",
            'B' or '\uff22' => "B",
            'A' or '\uff21' => "A",
            'S' or '\uff33' => "S",
            _ => string.Empty
        };

        return normalized.Length != 0;
    }
}
