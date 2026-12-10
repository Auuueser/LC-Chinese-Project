using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

internal static class LiveLocaleRefreshService
{
    private const int MaxEntries = 4096;
    private const int MaxDropdownEntries = 512;

    private static readonly Dictionary<int, CapturedEntry> Entries = new(256);
    private static readonly LinkedList<int> InsertionOrder = new();
    private static readonly List<int> StaleIds = new(128);
    private static readonly List<CapturedSnapshot> RefreshSnapshot = new(256);

    private static readonly Dictionary<int, CapturedDropdownEntry> DropdownEntries = new(64);
    private static readonly LinkedList<int> DropdownInsertionOrder = new();
    private static readonly List<int> StaleDropdownIds = new(32);
    private static readonly List<CapturedDropdownSnapshot> DropdownRefreshSnapshot = new(64);

    private static readonly HashSet<int> RefreshedComponentIds = new(256);
    private static readonly List<TMP_Text> TmpScanBuffer = new(128);
    private static readonly List<Text> UiTextScanBuffer = new(64);
    private static bool _lastAppliedWasTraditional;

    [ThreadStatic]
    private static bool _isRefreshing;

    internal static bool IsRefreshing => _isRefreshing;

    private sealed class CapturedEntry
    {
        public CapturedEntry(
            WeakReference<Component> reference,
            string originalText,
            int parentId,
            LinkedListNode<int> orderNode)
        {
            Ref = reference;
            OriginalText = originalText;
            ParentId = parentId;
            OrderNode = orderNode;
        }

        public WeakReference<Component> Ref { get; set; }
        public string OriginalText { get; set; }
        public string? LastTranslatedText { get; set; }
        public int ParentId { get; set; }
        public LinkedListNode<int> OrderNode { get; }
    }

    private readonly struct CapturedSnapshot
    {
        public CapturedSnapshot(int id, CapturedEntry entry)
        {
            Id = id;
            Entry = entry;
        }

        public int Id { get; }
        public CapturedEntry Entry { get; }
    }

    private sealed class CapturedOptionText
    {
        public CapturedOptionText(string originalText)
        {
            OriginalText = originalText;
        }

        public string OriginalText { get; set; }
        public string? LastTranslatedText { get; set; }
    }

    private sealed class CapturedDropdownEntry
    {
        public CapturedDropdownEntry(
            WeakReference<Component> reference,
            int parentId,
            LinkedListNode<int> orderNode)
        {
            Ref = reference;
            ParentId = parentId;
            OrderNode = orderNode;
        }

        public WeakReference<Component> Ref { get; set; }
        public int ParentId { get; set; }
        public Dictionary<int, CapturedOptionText> Options { get; } = new();
        public LinkedListNode<int> OrderNode { get; }
    }

    private readonly struct CapturedDropdownSnapshot
    {
        public CapturedDropdownSnapshot(int id, CapturedDropdownEntry entry)
        {
            Id = id;
            Entry = entry;
        }

        public int Id { get; }
        public CapturedDropdownEntry Entry { get; }
    }

    internal static void CaptureOriginalText(Component? component, string? originalText)
    {
        if (component == null || string.IsNullOrWhiteSpace(originalText))
        {
            return;
        }

        if (component is not TMP_Text && component is not Text)
        {
            return;
        }

        if (UiTextRoleRegistry.IsProtected(component))
        {
            return;
        }

        var source = originalText!;
        var id = component.GetInstanceID();
        var parentId = GetParentInstanceId(component);
        var hasCjk = ContainsCjk(source);

        if (Entries.TryGetValue(id, out var existing))
        {
            var sameTarget = existing.ParentId == parentId &&
                             existing.Ref.TryGetTarget(out var target) &&
                             target != null &&
                             ReferenceEquals(target, component);

            if (sameTarget)
            {
                // Never overwrite a captured original with already-Chinese/translated text.
                if (hasCjk ||
                    string.Equals(existing.OriginalText, source, StringComparison.Ordinal) ||
                    string.Equals(existing.LastTranslatedText, source, StringComparison.Ordinal))
                {
                    return;
                }

                // Dynamic component received new untranslated source text.
                existing.OriginalText = source;
                existing.LastTranslatedText = null;
                return;
            }

            if (hasCjk)
            {
                if (!existing.Ref.TryGetTarget(out var oldTarget) || oldTarget == null)
                {
                    RemoveEntry(id, existing);
                }

                return;
            }

            existing.Ref = new WeakReference<Component>(component);
            existing.OriginalText = source;
            existing.LastTranslatedText = null;
            existing.ParentId = parentId;
            return;
        }

        if (hasCjk)
        {
            return;
        }

        InsertEntry(id, component, source, parentId);
    }

    internal static void RecordTranslatedText(Component? component, string? translatedText)
    {
        if (component == null || string.IsNullOrEmpty(translatedText))
        {
            return;
        }

        var id = component.GetInstanceID();
        if (!Entries.TryGetValue(id, out var existing))
        {
            return;
        }

        if (existing.ParentId == GetParentInstanceId(component) &&
            existing.Ref.TryGetTarget(out var target) &&
            target != null &&
            ReferenceEquals(target, component))
        {
            existing.LastTranslatedText = translatedText;
        }
    }

    internal static void CaptureDropdownOptionText(Component? dropdown, int optionIndex, string? originalText)
    {
        if (dropdown == null || optionIndex < 0 || string.IsNullOrWhiteSpace(originalText))
        {
            return;
        }

        if (dropdown is not TMP_Dropdown && dropdown is not Dropdown)
        {
            return;
        }

        if (UiTextRoleRegistry.IsProtected(dropdown))
        {
            return;
        }

        var source = originalText!;
        var hasCjk = ContainsCjk(source);
        var id = dropdown.GetInstanceID();
        var parentId = GetParentInstanceId(dropdown);

        if (DropdownEntries.TryGetValue(id, out var existing))
        {
            var sameTarget = existing.ParentId == parentId &&
                             existing.Ref.TryGetTarget(out var target) &&
                             target != null &&
                             ReferenceEquals(target, dropdown);

            if (!sameTarget)
            {
                if (hasCjk)
                {
                    if (!existing.Ref.TryGetTarget(out var oldTarget) || oldTarget == null)
                    {
                        RemoveDropdownEntry(id, existing);
                    }

                    return;
                }

                existing.Ref = new WeakReference<Component>(dropdown);
                existing.ParentId = parentId;
                existing.Options.Clear();
            }

            if (existing.Options.TryGetValue(optionIndex, out var existingOption))
            {
                if (hasCjk ||
                    string.Equals(existingOption.OriginalText, source, StringComparison.Ordinal) ||
                    string.Equals(existingOption.LastTranslatedText, source, StringComparison.Ordinal))
                {
                    return;
                }

                existingOption.OriginalText = source;
                existingOption.LastTranslatedText = null;
                return;
            }

            if (hasCjk)
            {
                return;
            }

            existing.Options[optionIndex] = new CapturedOptionText(source);
            return;
        }

        if (hasCjk)
        {
            return;
        }

        var created = InsertDropdownEntry(id, dropdown, parentId);
        created.Options[optionIndex] = new CapturedOptionText(source);
    }

    internal static void RecordDropdownOptionTranslatedText(Component? dropdown, int optionIndex, string? translatedText)
    {
        if (dropdown == null || optionIndex < 0 || string.IsNullOrEmpty(translatedText))
        {
            return;
        }

        var id = dropdown.GetInstanceID();
        if (!DropdownEntries.TryGetValue(id, out var existing))
        {
            return;
        }

        if (existing.ParentId == GetParentInstanceId(dropdown) &&
            existing.Ref.TryGetTarget(out var target) &&
            target != null &&
            ReferenceEquals(target, dropdown) &&
            existing.Options.TryGetValue(optionIndex, out var option))
        {
            option.LastTranslatedText = translatedText;
        }
    }

    internal static void RefreshActiveUi()
    {
        RefreshActiveUi(_lastAppliedWasTraditional ? LocalizationLocale.ZhTW : LocalizationLocale.ZhCN);
    }

    internal static void RefreshActiveUi(LocalizationLocale previousLocale)
    {
        if (Plugin.IsRuntimeShuttingDown || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            // (a) Reset translation caches & menu scan epochs so nothing skips re-translation.
            TargetedUiTranslator.ClearCaches();

            var isTraditional = LocaleService.IsTraditionalChinese;
            var previousWasSimplified = previousLocale == LocalizationLocale.ZhCN;

            RefreshedComponentIds.Clear();

            // (b) Re-translate every live captured dropdown option list and text component
            //     from its captured original source string.
            RefreshCapturedDropdowns(isTraditional);
            RefreshCapturedEntries(isTraditional);

            // (c) Refresh active MenuManager, QuickMenuManager, and uncaptured live scene UI texts
            //     (including LethalConfig UI or dynamic menu texts localized before capture).
            RefreshMenuManagers(isTraditional, previousWasSimplified);
            RefreshQuickMenuManagers(isTraditional, previousWasSimplified);
            RefreshUncapturedSceneUiTexts(isTraditional, previousWasSimplified);

            _lastAppliedWasTraditional = isTraditional;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"LiveLocaleRefreshService.RefreshActiveUi failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            RefreshedComponentIds.Clear();
            RefreshSnapshot.Clear();
            StaleIds.Clear();
            DropdownRefreshSnapshot.Clear();
            StaleDropdownIds.Clear();
            TmpScanBuffer.Clear();
            UiTextScanBuffer.Clear();
            _isRefreshing = false;
        }
    }

    internal static void OnSceneUnloaded()
    {
        PruneDeadEntries();
        PruneDeadDropdownEntries();
    }

    internal static void Shutdown()
    {
        Entries.Clear();
        InsertionOrder.Clear();
        StaleIds.Clear();
        RefreshSnapshot.Clear();
        DropdownEntries.Clear();
        DropdownInsertionOrder.Clear();
        StaleDropdownIds.Clear();
        DropdownRefreshSnapshot.Clear();
        RefreshedComponentIds.Clear();
        TmpScanBuffer.Clear();
        UiTextScanBuffer.Clear();
        _lastAppliedWasTraditional = false;
        _isRefreshing = false;
    }

    private static void RefreshCapturedDropdowns(bool isTraditional)
    {
        DropdownRefreshSnapshot.Clear();
        StaleDropdownIds.Clear();

        foreach (var pair in DropdownEntries)
        {
            DropdownRefreshSnapshot.Add(new CapturedDropdownSnapshot(pair.Key, pair.Value));
        }

        for (var i = 0; i < DropdownRefreshSnapshot.Count; i++)
        {
            var item = DropdownRefreshSnapshot[i];
            var entry = item.Entry;
            if (!entry.Ref.TryGetTarget(out var component) || component == null)
            {
                StaleDropdownIds.Add(item.Id);
                continue;
            }

            if (!component.gameObject.scene.IsValid())
            {
                continue;
            }

            if (GetParentInstanceId(component) != entry.ParentId)
            {
                StaleDropdownIds.Add(item.Id);
                continue;
            }

            if (UiTextRoleRegistry.IsProtected(component))
            {
                continue;
            }

            if (component is TMP_Dropdown tmpDropdown)
            {
                RefreshTmpDropdownOptions(tmpDropdown, entry, isTraditional);
                continue;
            }

            if (component is Dropdown uiDropdown)
            {
                RefreshUiDropdownOptions(uiDropdown, entry, isTraditional);
            }
        }

        RemoveStaleDropdownIds();
    }

    private static void RefreshTmpDropdownOptions(
        TMP_Dropdown dropdown,
        CapturedDropdownEntry entry,
        bool isTraditional)
    {
        var options = dropdown.options;
        if (options == null || options.Count == 0)
        {
            return;
        }

        var changed = false;
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (option == null || !entry.Options.TryGetValue(i, out var captured))
            {
                continue;
            }

            var currentText = option.text;
            var action = ClassifyCapturedTextForRefresh(currentText, captured.OriginalText, captured.LastTranslatedText);
            if (action == CapturedTextRefreshAction.SkipStale)
            {
                entry.Options.Remove(i);
                continue;
            }

            if (action == CapturedTextRefreshAction.AdoptNewSourceAndTranslate)
            {
                captured.OriginalText = currentText!;
                captured.LastTranslatedText = null;
            }

            if (TryTranslateDropdownOptionSource(captured.OriginalText, isTraditional, out var translated))
            {
                if (!string.Equals(option.text, translated, StringComparison.Ordinal))
                {
                    option.text = translated;
                    changed = true;
                }

                captured.LastTranslatedText = translated;
            }
        }

        if (changed)
        {
            TargetedUiTranslator.SafeRefreshShownValue(dropdown);
        }

        var caption = dropdown.captionText;
        if (caption != null)
        {
            ForceRefreshTmpFontAndMesh(caption, caption.text);
            RefreshedComponentIds.Add(caption.GetInstanceID());
        }
    }

    private static void RefreshUiDropdownOptions(
        Dropdown dropdown,
        CapturedDropdownEntry entry,
        bool isTraditional)
    {
        var options = dropdown.options;
        if (options == null || options.Count == 0)
        {
            return;
        }

        var changed = false;
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (option == null || !entry.Options.TryGetValue(i, out var captured))
            {
                continue;
            }

            var currentText = option.text;
            var action = ClassifyCapturedTextForRefresh(currentText, captured.OriginalText, captured.LastTranslatedText);
            if (action == CapturedTextRefreshAction.SkipStale)
            {
                entry.Options.Remove(i);
                continue;
            }

            if (action == CapturedTextRefreshAction.AdoptNewSourceAndTranslate)
            {
                captured.OriginalText = currentText!;
                captured.LastTranslatedText = null;
            }

            if (TryTranslateDropdownOptionSource(captured.OriginalText, isTraditional, out var translated))
            {
                if (!string.Equals(option.text, translated, StringComparison.Ordinal))
                {
                    option.text = translated;
                    changed = true;
                }

                captured.LastTranslatedText = translated;
            }
        }

        if (changed)
        {
            TargetedUiTranslator.SafeRefreshShownValue(dropdown);
        }

        var caption = dropdown.captionText;
        if (caption != null)
        {
            caption.SetAllDirty();
            RefreshedComponentIds.Add(caption.GetInstanceID());
        }
    }

    private static bool TryTranslateDropdownOptionSource(string originalText, bool isTraditional, out string translated)
    {
        translated = originalText;
        if (string.IsNullOrEmpty(originalText))
        {
            return false;
        }

        if (TranslationService.TryTranslateKnownDynamicTextFast(originalText, out translated) ||
            TranslationService.TryTranslateFastExact(originalText, out translated) ||
            TranslationService.TryTranslate(originalText, out translated))
        {
            return true;
        }

        if (ContainsCjk(originalText))
        {
            translated = isTraditional
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(originalText)
                : originalText;
            return true;
        }

        translated = originalText;
        return false;
    }

    private static void RefreshCapturedEntries(bool isTraditional)
    {
        RefreshSnapshot.Clear();
        StaleIds.Clear();

        foreach (var pair in Entries)
        {
            RefreshSnapshot.Add(new CapturedSnapshot(pair.Key, pair.Value));
        }

        for (var i = 0; i < RefreshSnapshot.Count; i++)
        {
            var item = RefreshSnapshot[i];
            var entry = item.Entry;
            if (!entry.Ref.TryGetTarget(out var component) || component == null)
            {
                StaleIds.Add(item.Id);
                continue;
            }

            if (!component.gameObject.scene.IsValid())
            {
                continue;
            }

            if (GetParentInstanceId(component) != entry.ParentId)
            {
                StaleIds.Add(item.Id);
                continue;
            }

            if (RefreshedComponentIds.Contains(item.Id))
            {
                continue;
            }

            if (IsProtectedForLiveRefresh(component))
            {
                continue;
            }

            // Never rewrite player-authored room names in the QuickMenu lobby header.
            if (component is TMP_Text lobbyHeaderTmp && IsQuickMenuLobbyHeader(lobbyHeaderTmp))
            {
                RefreshLobbyHeaderText(lobbyHeaderTmp, isTraditional);
                RefreshedComponentIds.Add(item.Id);
                continue;
            }

            var currentText = ReadComponentText(component);
            var action = ClassifyCapturedTextForRefresh(currentText, entry.OriginalText, entry.LastTranslatedText);
            if (action == CapturedTextRefreshAction.SkipStale)
            {
                // Component text was cleared or replaced with a different localized string;
                // drop stale cache instead of restoring the previous message.
                StaleIds.Add(item.Id);
                continue;
            }

            if (action == CapturedTextRefreshAction.AdoptNewSourceAndTranslate)
            {
                entry.OriginalText = currentText!;
                entry.LastTranslatedText = null;
            }

            if (TryTranslateSourceForComponent(component, entry.OriginalText, isTraditional, out var translated))
            {
                ApplyRefreshedText(component, translated);
                entry.LastTranslatedText = translated;
                RefreshedComponentIds.Add(item.Id);
            }
        }

        RemoveStaleIds();
    }

    internal enum CapturedTextRefreshAction
    {
        SkipStale,
        RetranslateStoredOriginal,
        AdoptNewSourceAndTranslate
    }

    internal static CapturedTextRefreshAction ClassifyCapturedTextForRefresh(
        string? currentText,
        string storedOriginalText,
        string? lastTranslatedText)
    {
        if (string.IsNullOrEmpty(currentText))
        {
            return CapturedTextRefreshAction.SkipStale;
        }

        if (string.Equals(currentText, storedOriginalText, StringComparison.Ordinal) ||
            (!string.IsNullOrEmpty(lastTranslatedText) &&
             string.Equals(currentText, lastTranslatedText, StringComparison.Ordinal)))
        {
            return CapturedTextRefreshAction.RetranslateStoredOriginal;
        }

        if (!ContainsCjk(currentText!))
        {
            return CapturedTextRefreshAction.AdoptNewSourceAndTranslate;
        }

        return CapturedTextRefreshAction.SkipStale;
    }

    private static void RefreshMenuManagers(bool isTraditional, bool previousWasSimplified)
    {
        var menus = UnityEngine.Object.FindObjectsOfType<MenuManager>(true);
        if (menus == null || menus.Length == 0)
        {
            return;
        }

        for (var i = 0; i < menus.Length; i++)
        {
            var menu = menus[i];
            if (menu == null || !menu.gameObject.scene.IsValid())
            {
                continue;
            }

            TargetedUiTranslator.TranslateMenuManager(menu, "LiveLocaleRefresh.MenuManager");
            RefreshHierarchyUncapturedTexts(menu.gameObject, isTraditional, previousWasSimplified);

            var rootCanvas = (menu.menuButtons != null ? menu.menuButtons : menu.gameObject).GetComponentInParent<Canvas>(true);
            if (rootCanvas != null && !ReferenceEquals(rootCanvas.gameObject, menu.gameObject))
            {
                RefreshHierarchyUncapturedTexts(rootCanvas.gameObject, isTraditional, previousWasSimplified);
            }
        }
    }

    private static void RefreshQuickMenuManagers(bool isTraditional, bool previousWasSimplified)
    {
        var quickMenus = UnityEngine.Object.FindObjectsOfType<QuickMenuManager>(true);
        if (quickMenus == null || quickMenus.Length == 0)
        {
            return;
        }

        for (var i = 0; i < quickMenus.Length; i++)
        {
            var quickMenu = quickMenus[i];
            if (quickMenu == null || !quickMenu.gameObject.scene.IsValid())
            {
                continue;
            }

            var lobbyHeader = quickMenu.playerListPanel?.transform.Find("Image/Header")?.GetComponent<TMP_Text>();
            if (lobbyHeader != null)
            {
                RefreshLobbyHeaderText(lobbyHeader, isTraditional);
                RefreshedComponentIds.Add(lobbyHeader.GetInstanceID());
            }

            TargetedUiTranslator.TranslateQuickMenu(quickMenu, "LiveLocaleRefresh.QuickMenu");
            RefreshHierarchyUncapturedTexts(quickMenu.gameObject, isTraditional, previousWasSimplified);
            RefreshHierarchyUncapturedTexts(quickMenu.mainButtonsPanel, isTraditional, previousWasSimplified);
            RefreshHierarchyUncapturedTexts(quickMenu.playerListPanel, isTraditional, previousWasSimplified);
            RefreshHierarchyUncapturedTexts(quickMenu.leaveGameConfirmPanel, isTraditional, previousWasSimplified);
            RefreshHierarchyUncapturedTexts(quickMenu.ConfirmKickUserPanel, isTraditional, previousWasSimplified);
            RefreshHierarchyUncapturedTexts(quickMenu.debugMenuUI, isTraditional, previousWasSimplified);
        }
    }

    private static void RefreshUncapturedSceneUiTexts(bool isTraditional, bool previousWasSimplified)
    {
        var allTmpTexts = UnityEngine.Object.FindObjectsOfType<TMP_Text>(true);
        if (allTmpTexts != null)
        {
            for (var i = 0; i < allTmpTexts.Length; i++)
            {
                RefreshSingleUncapturedComponent(allTmpTexts[i], isTraditional, previousWasSimplified);
            }
        }

        var allUiTexts = UnityEngine.Object.FindObjectsOfType<Text>(true);
        if (allUiTexts != null)
        {
            for (var i = 0; i < allUiTexts.Length; i++)
            {
                RefreshSingleUncapturedComponent(allUiTexts[i], isTraditional, previousWasSimplified);
            }
        }
    }

    private static void RefreshHierarchyUncapturedTexts(GameObject? root, bool isTraditional, bool previousWasSimplified)
    {
        if (root == null)
        {
            return;
        }

        TmpScanBuffer.Clear();
        root.GetComponentsInChildren(includeInactive: true, TmpScanBuffer);
        for (var i = 0; i < TmpScanBuffer.Count; i++)
        {
            RefreshSingleUncapturedComponent(TmpScanBuffer[i], isTraditional, previousWasSimplified);
        }

        TmpScanBuffer.Clear();

        UiTextScanBuffer.Clear();
        root.GetComponentsInChildren(includeInactive: true, UiTextScanBuffer);
        for (var i = 0; i < UiTextScanBuffer.Count; i++)
        {
            RefreshSingleUncapturedComponent(UiTextScanBuffer[i], isTraditional, previousWasSimplified);
        }

        UiTextScanBuffer.Clear();
    }

    private static void RefreshSingleUncapturedComponent(Component? component, bool isTraditional, bool previousWasSimplified)
    {
        if (component == null || !component.gameObject.scene.IsValid())
        {
            return;
        }

        var id = component.GetInstanceID();
        if (!RefreshedComponentIds.Add(id))
        {
            return;
        }

        if (component is TMP_Text headerTmp && IsQuickMenuLobbyHeader(headerTmp))
        {
            RefreshLobbyHeaderText(headerTmp, isTraditional);
            return;
        }

        if (IsProtectedForLiveRefresh(component))
        {
            if (component is TMP_Text protectedTmp && !UiTextRoleRegistry.IsPhysicalKey(protectedTmp))
            {
                ForceRefreshTmpFontAndMesh(protectedTmp, protectedTmp.text);
            }

            return;
        }

        var currentText = ReadComponentText(component);
        if (string.IsNullOrWhiteSpace(currentText))
        {
            return;
        }

        var parentId = GetParentInstanceId(component);

        if (!ContainsCjk(currentText!))
        {
            if (TryTranslateSourceForComponent(component, currentText!, isTraditional, out var translated) &&
                !string.Equals(currentText, translated, StringComparison.Ordinal))
            {
                InsertOrUpdateBaseline(id, component, currentText!, translated, parentId);
                ApplyRefreshedText(component, translated);
            }
            else if (component is TMP_Text tmp)
            {
                ForceRefreshTmpFontAndMesh(tmp, currentText);
            }

            return;
        }

        // Uncaptured component already displays Chinese text (e.g. LethalConfig UI or pre-capture text).
        if (isTraditional)
        {
            var adapted = TraditionalChineseOutputAdapter.ConvertForActiveLocale(currentText!);
            if (previousWasSimplified && !Entries.ContainsKey(id))
            {
                // Snapshot the Simplified Chinese baseline so switching back to ZhCN is lossless.
                InsertEntry(id, component, currentText!, parentId);
                if (Entries.TryGetValue(id, out var entry))
                {
                    entry.LastTranslatedText = adapted;
                }
            }

            ApplyRefreshedText(component, adapted);
        }
        else if (component is TMP_Text tmp)
        {
            ForceRefreshTmpFontAndMesh(tmp, currentText);
        }
    }

    private static void RefreshLobbyHeaderText(TMP_Text header, bool isTraditional)
    {
        var current = header.text;
        if (string.IsNullOrEmpty(current))
        {
            return;
        }

        var rewritten = RewriteLobbyHeaderSuffixOnly(current, isTraditional);
        ApplyRefreshedText(header, rewritten);
    }

    // Preserves any player-authored room name line verbatim; only re-localizes the
    // trailing Players/CREW count suffix.
    private static string RewriteLobbyHeaderSuffixOnly(string source, bool isTraditional)
    {
        var start = source.LastIndexOf('\n') + 1;
        var prefix = start > 0 ? source.Substring(0, start) : string.Empty;
        var line = source.Substring(start);

        if (TryExtractPlayersCount(line, out var playerCount))
        {
            var playersLabel = isTraditional
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("玩家：")
                : "玩家：";
            return prefix + playersLabel + playerCount;
        }

        if (start == 0)
        {
            if (TryExtractCrewCount(line, out var crewCount))
            {
                var crewPrefix = isTraditional
                    ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("船员（")
                    : "船员（";
                return crewPrefix + crewCount + "）：";
            }

            if (string.Equals(line, "CREW:", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(line, "船员：", StringComparison.Ordinal) ||
                string.Equals(line, "船員：", StringComparison.Ordinal))
            {
                return isTraditional
                    ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("船员：")
                    : "船员：";
            }
        }

        return source;
    }

    private static bool TryExtractPlayersCount(string line, out string count)
    {
        count = string.Empty;
        string? remainder = null;
        if (line.StartsWith("Players: ", StringComparison.Ordinal))
        {
            remainder = line.Substring(9);
        }
        else if (line.StartsWith("玩家：", StringComparison.Ordinal))
        {
            remainder = line.Substring(3);
        }
        else if (line.StartsWith("玩家:", StringComparison.Ordinal))
        {
            remainder = line.Substring(3).TrimStart();
        }

        if (remainder == null || !IsPlayerCount(remainder))
        {
            return false;
        }

        count = remainder;
        return true;
    }

    private static bool TryExtractCrewCount(string line, out string count)
    {
        count = string.Empty;
        string? remainder = null;
        if (line.StartsWith("CREW (", StringComparison.Ordinal) && line.EndsWith("):", StringComparison.Ordinal))
        {
            remainder = line.Substring(6, line.Length - 8);
        }
        else if ((line.StartsWith("船员（", StringComparison.Ordinal) || line.StartsWith("船員（", StringComparison.Ordinal)) &&
                 line.EndsWith("）：", StringComparison.Ordinal))
        {
            remainder = line.Substring(3, line.Length - 5);
        }

        if (remainder == null || !IsPlayerCount(remainder))
        {
            return false;
        }

        count = remainder;
        return true;
    }

    private static bool IsPlayerCount(string value)
    {
        var slash = value.IndexOf('/');
        if (slash <= 0 || slash == value.Length - 1)
        {
            return false;
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (i != slash && (value[i] < '0' || value[i] > '9'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsQuickMenuLobbyHeader(Component component)
    {
        var transform = component.transform;
        if (transform == null || !string.Equals(transform.name, "Header", StringComparison.Ordinal))
        {
            return false;
        }

        var parent = transform.parent;
        if (parent == null || !string.Equals(parent.name, "Image", StringComparison.Ordinal))
        {
            return false;
        }

        var panel = parent.parent;
        if (panel == null)
        {
            return false;
        }

        var quickMenu = panel.GetComponentInParent<QuickMenuManager>(true);
        return quickMenu != null && ReferenceEquals(quickMenu.playerListPanel, panel.gameObject);
    }

    private static bool TryTranslateSourceForComponent(
        Component component,
        string originalText,
        bool isTraditional,
        out string translated)
    {
        translated = originalText;
        if (string.IsNullOrEmpty(originalText))
        {
            return false;
        }

        if (MenuFirstFrameLocalizationService.TryTranslateLabel(component, originalText, out translated))
        {
            return true;
        }

        if (MenuFirstFrameLocalizationService.TryTranslateLobbyHeader(originalText, out translated))
        {
            return true;
        }

        if (component is TMP_Text &&
            component.GetComponentInParent<KepRemapPanel>(true) != null &&
            VanillaKeybindLocalizationService.TryTranslate(originalText, out translated))
        {
            return true;
        }

        if (TranslationService.TryTranslateKnownDynamicTextFast(originalText, out translated))
        {
            return true;
        }

        if (TranslationService.TryTranslateFastExact(originalText, out translated))
        {
            return true;
        }

        if (TranslationService.TryTranslate(originalText, out translated))
        {
            return true;
        }

        if (ContainsCjk(originalText))
        {
            translated = isTraditional
                ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(originalText)
                : originalText;
            return true;
        }

        translated = originalText;
        return false;
    }

    private static void ApplyRefreshedText(Component component, string translated)
    {
        if (component is TMP_Text tmp)
        {
            if (!string.Equals(tmp.text, translated, StringComparison.Ordinal))
            {
                tmp.text = translated;
            }

            ForceRefreshTmpFontAndMesh(tmp, translated);
            return;
        }

        if (component is Text uiText)
        {
            if (!string.Equals(uiText.text, translated, StringComparison.Ordinal))
            {
                uiText.text = translated;
            }

            uiText.SetAllDirty();
        }
    }

    private static void ForceRefreshTmpFontAndMesh(TMP_Text tmp, string? textValue)
    {
        if (tmp == null || UiTextRoleRegistry.IsPhysicalKey(tmp))
        {
            return;
        }

        FontFallbackService.ApplyFallback(tmp, textValue);
        tmp.havePropertiesChanged = true;
        tmp.SetAllDirty();
        if (tmp.isActiveAndEnabled)
        {
            tmp.ForceMeshUpdate(true, true);
        }
    }

    private static bool IsProtectedForLiveRefresh(Component component)
    {
        if (UiTextRoleRegistry.IsProtected(component) || MenuFirstFrameLocalizationService.IsProtectedText(component))
        {
            return true;
        }

        if (component is TMP_Text tmp)
        {
            if (VanillaKeybindLocalizationService.IsBindingValue(tmp))
            {
                return true;
            }

            var hud = HUDManager.Instance;
            if (hud != null && ReferenceEquals(hud.chatText, tmp))
            {
                return true;
            }

            if (SignalTranslatorLocalizationService.IsPlayerMessageText(tmp))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ReadComponentText(Component component)
    {
        if (component is TMP_Text tmp)
        {
            return tmp.text;
        }

        if (component is Text uiText)
        {
            return uiText.text;
        }

        return null;
    }

    private static void InsertOrUpdateBaseline(
        int id,
        Component component,
        string originalText,
        string translatedText,
        int parentId)
    {
        if (Entries.TryGetValue(id, out var existing))
        {
            existing.Ref = new WeakReference<Component>(component);
            existing.OriginalText = originalText;
            existing.LastTranslatedText = translatedText;
            existing.ParentId = parentId;
            return;
        }

        InsertEntry(id, component, originalText, parentId);
        if (Entries.TryGetValue(id, out var created))
        {
            created.LastTranslatedText = translatedText;
        }
    }

    private static void InsertEntry(int id, Component component, string originalText, int parentId)
    {
        if (Entries.Count >= MaxEntries)
        {
            PruneDeadEntries();
            while (Entries.Count >= MaxEntries && InsertionOrder.First is { } oldest)
            {
                Entries.Remove(oldest.Value);
                InsertionOrder.RemoveFirst();
            }
        }

        var node = InsertionOrder.AddLast(id);
        Entries[id] = new CapturedEntry(
            new WeakReference<Component>(component),
            originalText,
            parentId,
            node);
    }

    private static CapturedDropdownEntry InsertDropdownEntry(int id, Component dropdown, int parentId)
    {
        if (DropdownEntries.Count >= MaxDropdownEntries)
        {
            PruneDeadDropdownEntries();
            while (DropdownEntries.Count >= MaxDropdownEntries && DropdownInsertionOrder.First is { } oldest)
            {
                DropdownEntries.Remove(oldest.Value);
                DropdownInsertionOrder.RemoveFirst();
            }
        }

        var node = DropdownInsertionOrder.AddLast(id);
        var entry = new CapturedDropdownEntry(
            new WeakReference<Component>(dropdown),
            parentId,
            node);
        DropdownEntries[id] = entry;
        return entry;
    }

    private static void PruneDeadEntries()
    {
        StaleIds.Clear();
        foreach (var pair in Entries)
        {
            if (!pair.Value.Ref.TryGetTarget(out var target) || target == null)
            {
                StaleIds.Add(pair.Key);
            }
        }

        RemoveStaleIds();
    }

    private static void PruneDeadDropdownEntries()
    {
        StaleDropdownIds.Clear();
        foreach (var pair in DropdownEntries)
        {
            if (!pair.Value.Ref.TryGetTarget(out var target) || target == null)
            {
                StaleDropdownIds.Add(pair.Key);
            }
        }

        RemoveStaleDropdownIds();
    }

    private static void RemoveStaleIds()
    {
        for (var i = 0; i < StaleIds.Count; i++)
        {
            var staleId = StaleIds[i];
            if (Entries.TryGetValue(staleId, out var entry))
            {
                RemoveEntry(staleId, entry);
            }
        }

        StaleIds.Clear();
    }

    private static void RemoveStaleDropdownIds()
    {
        for (var i = 0; i < StaleDropdownIds.Count; i++)
        {
            var staleId = StaleDropdownIds[i];
            if (DropdownEntries.TryGetValue(staleId, out var entry))
            {
                RemoveDropdownEntry(staleId, entry);
            }
        }

        StaleDropdownIds.Clear();
    }

    private static void RemoveEntry(int id, CapturedEntry entry)
    {
        Entries.Remove(id);
        if (entry.OrderNode.List == InsertionOrder)
        {
            InsertionOrder.Remove(entry.OrderNode);
        }
    }

    private static void RemoveDropdownEntry(int id, CapturedDropdownEntry entry)
    {
        DropdownEntries.Remove(id);
        if (entry.OrderNode.List == DropdownInsertionOrder)
        {
            DropdownInsertionOrder.Remove(entry.OrderNode);
        }
    }

    private static int GetParentInstanceId(Component? component)
    {
        var parent = component == null ? null : component.transform.parent;
        return parent == null ? 0 : parent.GetInstanceID();
    }

    private static bool ContainsCjk(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if ((ch >= '\u3400' && ch <= '\u9FFF') ||
                (ch >= '\uF900' && ch <= '\uFAFF'))
            {
                return true;
            }
        }

        return false;
    }
}
