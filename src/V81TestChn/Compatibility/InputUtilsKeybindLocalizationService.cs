using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static class InputUtilsKeybindLocalizationService
{
    // Read once at startup. Disabled diagnostics must not inspect meshes or
    // retain per-label reporting state during normal menu use.
    internal static bool DiagnosticsEnabled { get; set; }

    private const string RebindButtonTypeName = "LethalCompanyInputUtils.Components.RebindButton";
    private const string ContainerTypeName = "LethalCompanyInputUtils.Components.RemapContainerController";
    private static Type? _containerType;
    private static bool _containerTypeResolved;
    private static bool _localeFieldResolved;
    private static FieldInfo? _localeEntriesField;
    private static bool _containerFieldResolved;
    private static FieldInfo? _currentContainerField;
    private static readonly Dictionary<(Type, string), FieldInfo?> LabelFields = new();
    private sealed class PreparedRoot { }
    private sealed class TokenState
    {
        internal string Token = string.Empty;
        internal string Display = string.Empty;
    }
    private sealed class LocalizedTextState
    {
        internal string Source = string.Empty;
        internal string Display = string.Empty;
    }
    private static ConditionalWeakTable<Component, PreparedRoot> PreparedRoots = new();
    private static readonly ConditionalWeakTable<TMP_Text, PreparedRoot> ScopedTexts = new();
    private static readonly ConditionalWeakTable<TMP_Text, TokenState> LabelTokens = new();
    private static ConditionalWeakTable<TMP_Text, LocalizedTextState> LocalizedTexts = new();
    private static EventInfo? _localeChangedEvent;
    private static Delegate? _localeChangedHandler;
    private static bool _localeChangedLookupAttempted;
    private static bool _localeChangedSubscribed;
    private static IDictionary<string, string>? _installedLocaleEntries;
    // Keep the prepared asset alive across scene unloads, and recheck the actual
    // bundle asset before each newly created remap panel starts instantiating it.
    private static GameObject? _preparedPrefab;
    private static MethodInfo? _loadPrefabMethod;
    private static ConditionalWeakTable<KepRemapPanel, PreparedRoot> PreparedPanels = new();
    private sealed class FirstKeyRender
    {
        internal readonly List<TMP_Text> Labels = new();
        internal List<TMP_Text>? DrawingLabels;
        internal bool Inspected;
        internal int RenderReports;
        internal int RenderAnomalies;
    }
    private static ConditionalWeakTable<Component, FirstKeyRender> FirstKeyRenders = new();
    private static ConditionalWeakTable<TMP_Text, FirstKeyRender> FinalRenderRoots = new();

    private static readonly Dictionary<string, string> LocaleTokenEntries = new(StringComparer.Ordinal)
    {
        ["Context.Global"] = "全局",
        ["Context.Local"] = "本地",
        ["OverridePriority.PreferGlobal"] = "优先使用全局绑定",
        ["OverridePriority.PreferLocal"] = "优先使用本地绑定",
        ["OverridePriority.GlobalOnly"] = "仅使用全局绑定",
        ["OverridePriority.LocalOnly"] = "仅使用本地绑定",
        ["RebindButton.ResetToDefault.PopOver"] = "恢复默认绑定",
        ["RebindButton.RemoveBind.PopOver"] = "移除绑定",
        ["RebindButton.NotSupportedDeviceBind.PopOver"] = "此设备不支持该绑定",
        ["RebindButton.DisabledByOverride.PopOver"] =
            "此按键绑定正被[OppositeContext]设置覆盖。\n\n" +
            "点击左上角的“[OppositeContext]”按钮可以查看对应设置。\n\n" +
            "也可以通过该按钮下方显示“[BindingOverridePriorityConfigValue]”的下拉框调整加载优先级。[OptionalPreferPriority]",
        ["RebindButton.DisabledByOverride.PopOver.Optional"] =
            "\n\n当前优先级为“[BindingOverridePriorityConfigValue]”。重新绑定此项（相同或不同按键）即可解决。",
        ["BindingOverrideContextSwitch.Info.PopOver"] =
            "你可以在这里切换当前查看或编辑的按键设置。\n\n" +
            "全局 - 这些按键设置独立于当前模组包或配置档案保存。\n\n" +
            "本地 - 这些按键设置随当前模组包、配置档案或手动安装保存，更新模组包或配置档案时可能被覆盖。\n\n" +
            "原版《致命公司》的按键设置始终按全局设置保存。",
        ["BindingOverridePriorityDropdown.Info.PopOver"] =
            "决定加载按键设置时的优先级。\n\n" +
            "优先使用全局绑定 - 全局按键设置优先于模组包、配置档案或手动安装中的设置\n\n" +
            "优先使用本地绑定 - 模组包、配置档案或手动安装中的按键设置优先于全局设置\n\n" +
            "仅使用全局绑定 - 只使用全局按键设置\n\n" +
            "仅使用本地绑定 - 只使用模组包、配置档案或手动安装中的按键设置",
        ["LegacyControls.Button.Label"] = "显示旧版按键（{0} 项）"
    };

    private static readonly Dictionary<string, string> ExactEntries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["REMAP CONTROLS"] = "修改按键绑定",
        ["Lethal Company"] = "致命公司",
        ["Keyboard/Mouse"] = "键盘/鼠标",
        ["Keyboard & Mouse"] = "键盘/鼠标",
        ["Controller"] = "手柄",
        ["Global"] = "全局",
        ["Local"] = "本地",
        ["Prefer Global"] = "优先使用全局绑定",
        ["Prefer Local"] = "优先使用本地绑定",
        ["Global Only"] = "仅使用全局绑定",
        ["Local Only"] = "仅使用本地绑定",
        ["Set to defaults"] = "恢复默认设置",
        ["> Set to defaults"] = "> 恢复默认设置",
        ["Back"] = "返回",
        ["> Back"] = "> 返回"
    };

    public static bool ShouldPreservePhysicalKeyLabel(TMP_Text? text, string? value)
    {
        if (UiTextRoleRegistry.IsProtected(text)) return true;
        // "Enter" is also a valid standalone control-tip action in the base game. Only bypass
        // that translation when InputUtils is writing the physical keyboard binding label.
        if (text == null || !string.Equals(value, "Enter", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (VanillaKeybindLocalizationService.IsBindingValue(text))
        {
            UiTextRoleRegistry.PreservePhysicalKey(text);
            return true;
        }

        var parents = text.GetComponentsInParent<MonoBehaviour>(true);
        foreach (var parent in parents)
        {
            if (parent != null && string.Equals(parent.GetType().FullName, RebindButtonTypeName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static void Apply(KepRemapPanel? panel, string reason)
    {
        if (panel == null) return;
        // The independent InputUtils rows were already localized at their setters.
        // The old adapter used to walk those rows again on every panel opening.
        VanillaKeybindLocalizationService.Apply(panel);
        LocalizeEnabledCaption(ReadCurrentContainer());
    }

    internal static void PreparePanelBeforeEnable(KepRemapPanel? panel)
    {
        if (panel == null) return;
        var prepared = PreparedPanels.TryGetValue(panel, out _);
        if (prepared && _preparedPrefab != null && ReadCurrentContainer() != null) return;
        if (PrewarmOptionalPrefabs(refreshAsset: true) && !prepared) PreparedPanels.Add(panel, new PreparedRoot());
    }

    internal static bool PrewarmOptionalPrefabs(bool refreshAsset = false)
    {
        EnsureLocaleChangedSubscribed();
        if (!refreshAsset && _preparedPrefab != null) return true;
        if (_loadPrefabMethod == null)
        {
            var assetsType = AccessTools.TypeByName("LethalCompanyInputUtils.Utils.Assets");
            var load = assetsType?.GetMethod("Load", BindingFlags.Public | BindingFlags.Static);
            if (load == null || !load.IsGenericMethodDefinition) return false;
            _loadPrefabMethod = load.MakeGenericMethod(typeof(GameObject));
        }
        try
        {
            // Load the same in-memory prefab the framework uses. No instantiation,
            // disk writes, input registration, or forced canvas updates happen here.
            var prefab = _loadPrefabMethod.Invoke(null,
                new object[] { "Prefabs/InputUtilsRemapContainer.prefab" }) as GameObject;
            if (prefab == null) return false;
            PreparePrefab(prefab);
            _preparedPrefab = prefab;
            PrepareContainer(ReadCurrentContainer());
            return true;
        }
        catch (Exception ex)
        {
            Plugin.LogRuntimeLocalizationEvent($"InputUtils prefab preparation skipped: {ex.GetBaseException().Message}");
            return false;
        }
    }

    internal static void InspectFirstRenderedKeys(Component? container)
    {
        if (container == null) return;
        var state = FirstKeyRenders.GetValue(container, CreateFirstKeyRender);
        if (state.Inspected) return;
        state.Inspected = true;
        try { NativeKeyFontService.CheckFirstRenderedKeys(state.Labels); }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"InputUtils first-open typography check skipped: {ex.GetBaseException().Message}");
        }
        finally
        {
            state.Labels.Clear();
            // A new active prefab can enable before LoadUi creates its rows.
            // Schedule here too; the probe coalesces both callbacks in one frame.
            if (DiagnosticsEnabled && state.DrawingLabels != null)
                NativeKeyDrawingProbe.Schedule(container, state.DrawingLabels);
        }
    }

    private static FirstKeyRender CreateFirstKeyRender(Component _) => new();

    internal static void TrackPhysicalBindingLabel(TMP_Text text)
    {
        if (!_containerTypeResolved)
        {
            _containerType = AccessTools.TypeByName(ContainerTypeName);
            _containerTypeResolved = true;
        }
        if (_containerType == null || text.GetComponentInParent(_containerType, true) is not { } container) return;
        var state = FirstKeyRenders.GetValue(container, CreateFirstKeyRender);
        if (DiagnosticsEnabled) FinalRenderRoots.GetValue(text, _ => state);
        if (!state.Inspected) state.Labels.Add(text);
    }

    internal static void ReportFinalKeyRender(TMP_Text text, TMP_FontAsset original,
        TMP_FontAsset? rendered, bool ownedElement, bool foreignAtlas, bool anomaly)
    {
        if (!DiagnosticsEnabled || !FinalRenderRoots.TryGetValue(text, out var state)) return;
        var drawingLabels = state.DrawingLabels ??= new List<TMP_Text>(6);
        for (var i = drawingLabels.Count - 1; i >= 0; i--)
            if (drawingLabels[i] == null) drawingLabels.RemoveAt(i);
        if (drawingLabels.Count < 6 && !drawingLabels.Contains(text)) drawingLabels.Add(text);
        if (anomaly)
        {
            if (state.RenderAnomalies >= 2) return;
            state.RenderAnomalies++;
        }
        else
        {
            if (state.RenderReports >= 6) return;
            state.RenderReports++;
        }
        var key = text.text.Length <= 16 ? text.text : text.text.Substring(0, 16);
        Plugin.Log.LogInfo($"InputUtils key final render: key={key}; font={original.name}; " +
            $"glyph={rendered?.name}; nativeElement={ownedElement}; foreignAtlas={foreignAtlas}; sourceCurrent=True; anomaly={anomaly}");
    }

    internal static void ObserveDrawingAfterEnable(Component? container)
    {
        if (DiagnosticsEnabled && container != null && FirstKeyRenders.TryGetValue(container, out var state) &&
            state.DrawingLabels != null)
            NativeKeyDrawingProbe.Schedule(container, state.DrawingLabels);
    }

    internal static void ObserveShownPanel(GameObject? panel)
    {
        if (!DiagnosticsEnabled || panel == null || panel.GetComponent<KepRemapPanel>() is not { } owner) return;
        var container = ReadCurrentContainer();
        if (container == null || !ReferenceEquals(container.GetComponentInParent<KepRemapPanel>(true), owner)) return;
        ObserveDrawingAfterEnable(container);
    }

    internal static void ReleasePreparedTemplates()
    {
        UnsubscribeLocaleChanged();
        _preparedPrefab = null;
        _loadPrefabMethod = null;
        PreparedRoots = new();
        PreparedPanels = new();
        FirstKeyRenders = new();
        FinalRenderRoots = new();
        LocalizedTexts = new();
    }

    internal static void EnsureLocaleChangedSubscribed()
    {
        if (_localeChangedSubscribed || Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        if (!_localeChangedLookupAttempted)
        {
            _localeChangedLookupAttempted = true;
            var localeServiceType = typeof(InputUtilsKeybindLocalizationService).Assembly.GetType("V81TestChn.LocaleService");
            var eventInfo = localeServiceType?.GetEvent("LocaleChanged", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var handlerType = eventInfo?.EventHandlerType;
            var invokeParams = handlerType?.GetMethod("Invoke")?.GetParameters();
            if (eventInfo != null && handlerType != null && invokeParams is { Length: 1 })
            {
                var genericHandler = typeof(InputUtilsKeybindLocalizationService).GetMethod(
                    nameof(OnLocaleChangedBridge),
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (genericHandler != null)
                {
                    var closedHandler = genericHandler.MakeGenericMethod(invokeParams[0].ParameterType);
                    _localeChangedEvent = eventInfo;
                    _localeChangedHandler = Delegate.CreateDelegate(handlerType, closedHandler);
                }
            }
        }

        if (_localeChangedEvent == null || _localeChangedHandler == null)
        {
            return;
        }

        _localeChangedEvent.RemoveEventHandler(null, _localeChangedHandler);
        _localeChangedEvent.AddEventHandler(null, _localeChangedHandler);
        _localeChangedSubscribed = true;
    }

    internal static void UnsubscribeLocaleChanged()
    {
        if (!_localeChangedSubscribed)
        {
            return;
        }

        try
        {
            if (_localeChangedEvent != null && _localeChangedHandler != null)
            {
                _localeChangedEvent.RemoveEventHandler(null, _localeChangedHandler);
            }
        }
        finally
        {
            _localeChangedSubscribed = false;
        }
    }

    private static void OnLocaleChangedBridge<TLocale>(TLocale _)
    {
        OnLocaleChanged();
    }

    internal static void OnLocaleChanged()
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        try
        {
            PreparedRoots = new();
            PreparedPanels = new();
            _preparedPrefab = null;
            InstallLocaleOverrides(force: true);
            var currentContainer = ReadCurrentContainer();
            if (currentContainer != null)
            {
                PrepareContainer(currentContainer);
                LocalizeEnabledCaption(currentContainer);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"InputUtils locale refresh skipped: {ex.GetBaseException().Message}");
        }
    }

    internal static void PreparePrefab(GameObject? prefab)
    {
        EnsureLocaleChangedSubscribed();
        if (prefab == null || PreparedRoots.TryGetValue(prefab.transform, out _)) return;
        PreparedRoots.Add(prefab.transform, new PreparedRoot());
        try
        {
            PrepareReferencedPrefabs(prefab.GetComponentsInChildren<MonoBehaviour>(true), templates: true);
            ApplyRoot(prefab.transform, "InputUtils.PrefabBeforeInstantiation");
        }
        catch
        {
            PreparedRoots.Remove(prefab.transform);
            throw;
        }
    }

    internal static void PrepareContainer(Component? container)
    {
        EnsureLocaleChangedSubscribed();
        if (container == null || PreparedRoots.TryGetValue(container, out _)) return;
        PreparedRoots.Add(container, new PreparedRoot());
        try
        {
            PrepareReferencedPrefabs(container.GetComponentsInChildren<MonoBehaviour>(true), templates: false);
            ApplyRoot(container, "InputUtils.ContainerBeforeLoadUi");
        }
        catch (Exception ex)
        {
            PreparedRoots.Remove(container);
            Plugin.LogRuntimeLocalizationEvent($"InputUtils container preparation skipped: {ex.GetBaseException().Message}");
        }
    }

    private static void PrepareReferencedPrefabs(MonoBehaviour[] components, bool templates)
    {
        foreach (var component in components)
        {
            if (component == null) continue;
            switch (component.GetType().FullName)
            {
                case RebindButtonTypeName:
                    if (templates) NativeKeyFontService.RegisterTemplate(ReadLabel(component, "bindLabel"));
                    else PreserveBindingLabel(component);
                    break;
                case "LethalCompanyInputUtils.Components.LocaleResolver":
                    PrepareResolverForDisplay(component);
                    break;
                case "LethalCompanyInputUtils.Components.BindsListController":
                    PreparePrefab(ReadField(component, "sectionHeaderPrefab") as GameObject);
                    PreparePrefab(ReadField(component, "rebindItemPrefab") as GameObject);
                    PreparePrefab(ReadField(component, "spacerPrefab") as GameObject);
                    break;
                case "LethalCompanyInputUtils.Components.Section.SectionListController":
                    PreparePrefab(ReadField(component, "sectionEntryPrefab") as GameObject);
                    break;
            }
        }
    }

    private static Component? ReadCurrentContainer()
    {
        if (!_containerFieldResolved)
        {
            var apiType = AccessTools.TypeByName("LethalCompanyInputUtils.LcInputActionApi");
            _currentContainerField = apiType == null ? null : AccessTools.Field(apiType, "ContainerInstance");
            _containerFieldResolved = true;
        }
        return _currentContainerField?.GetValue(null) as Component;
    }

    internal static bool TryLocalizeTextWrite(TMP_Text text, ref string value)
    {
        if (text == null || UiTextRoleRegistry.IsProtected(text) || string.IsNullOrEmpty(value)) return false;
        if (LabelTokens.TryGetValue(text, out var previous) && !LocaleTokenEntries.ContainsKey(value) &&
            !string.Equals(value, previous.Display, StringComparison.Ordinal)) LabelTokens.Remove(text);
        if (LocalizedTexts.TryGetValue(text, out var previousLocalized) &&
            !string.Equals(value, previousLocalized.Source, StringComparison.Ordinal) &&
            !string.Equals(value, previousLocalized.Display, StringComparison.Ordinal)) LocalizedTexts.Remove(text);
        if (value.Length > 96 ||
            !TryTranslate(value, out var localized) || !IsScopedText(text) ||
            MenuFirstFrameLocalizationService.IsProtectedText(text)) return false;
        RememberToken(text, value);
        RememberLocalizedText(text, value, localized);
        value = localized;
        return true;
    }

    private static bool IsScopedText(TMP_Text text)
    {
        if (ScopedTexts.TryGetValue(text, out _)) return true;
        if (!_containerTypeResolved)
        {
            _containerType = AccessTools.TypeByName(ContainerTypeName);
            _containerTypeResolved = true;
        }
        if (_containerType == null || text.GetComponentInParent(_containerType, true) == null) return false;
        ScopedTexts.Add(text, new PreparedRoot());
        return true;
    }

    private static void RememberToken(TMP_Text text, string source)
    {
        if (!LocaleTokenEntries.TryGetValue(source, out var display)) return;
        var state = LabelTokens.GetValue(text, CreateTokenState);
        state.Token = source;
        state.Display = TraditionalChineseOutputAdapter.ConvertForActiveLocale(display);
    }

    private static TokenState CreateTokenState(TMP_Text _) => new();

    private static void RememberLocalizedText(TMP_Text text, string source, string display)
    {
        var state = LocalizedTexts.GetValue(text, CreateLocalizedTextState);
        state.Source = source;
        state.Display = display;
    }

    private static LocalizedTextState CreateLocalizedTextState(TMP_Text _) => new();

    internal static void PrepareResolverForDisplay(object resolver)
    {
        if (ReadLabel(resolver, "label") is not { } label) return;
        var source = label.text;
        var fromLabel = ReadField(resolver, "getTokenFromLabel") is true;
        // A no-notify dropdown refresh updates its caption without enabling the
        // resolver's label-discovery flag. Reconcile that latest token as well.
        // A custom resolver token outside our framework vocabulary stays owned
        // by InputUtils, including its normal unknown-token behavior.
        if (!fromLabel && ReadField(resolver, "token") is string currentToken && currentToken.Length != 0 &&
            !LocaleTokenEntries.ContainsKey(currentToken)) return;
        if (!LocaleTokenEntries.ContainsKey(source) && LabelTokens.TryGetValue(label, out var previous) &&
            string.Equals(source, previous.Display, StringComparison.Ordinal)) source = previous.Token;
        if (!LocaleTokenEntries.ContainsKey(source)) return;
        RememberToken(label, source);
        // Keep the token separate from the translated display. The framework's
        // own SetLabel then resolves/expands it synchronously instead of polling
        // a Chinese caption with ContainsToken on subsequent Update calls.
        WriteField(resolver, "token", source);
        WriteField(resolver, "getTokenFromLabel", false);
    }

    internal static void LocalizeEnabledCaption(Component? container)
    {
        if (container == null || ReadField(container, "overridePriorityDropdown") is not TMP_Dropdown dropdown ||
            dropdown.captionText == null || dropdown.value < 0 || dropdown.value >= dropdown.options.Count) return;
        var source = dropdown.options[dropdown.value]?.text;
        if (!TryTranslate(source, out var localized)) return;
        RememberToken(dropdown.captionText, source!);
        dropdown.captionText.SetText(localized, true);
        FontFallbackService.ApplyFallback(dropdown.captionText, localized);
    }

    internal static void ApplyRoot(Component? panel, string reason)
    {
        if (panel == null)
        {
            return;
        }
        if (panel.GetType().FullName == ContainerTypeName)
        {
            _containerType = panel.GetType();
            _containerTypeResolved = true;
        }

        InstallLocaleOverrides();

        var translated = 0;
        var seen = 0;
        foreach (var text in panel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text == null)
            {
                continue;
            }

            seen++;
            var currentText = text.text;
            if (UiTextRoleRegistry.IsProtected(text))
            {
                continue;
            }

            var source = currentText;
            if (!TryTranslate(source, out var localized))
            {
                if (!LocalizedTexts.TryGetValue(text, out var previousState) ||
                    !string.Equals(currentText, previousState.Display, StringComparison.Ordinal) ||
                    !TryTranslate(previousState.Source, out localized))
                {
                    continue;
                }

                source = previousState.Source;
            }

            if (VanillaKeybindLocalizationService.IsBindingValue(text) ||
                MenuFirstFrameLocalizationService.IsProtectedText(text))
            {
                continue;
            }

            if (string.Equals(currentText, localized, StringComparison.Ordinal))
            {
                RememberLocalizedText(text, source, localized);
                continue;
            }

            RememberToken(text, source);
            RememberLocalizedText(text, source, localized);
            NativeKeyFontService.Prepare(text.font);
            text.SetText(localized, true);
            FontFallbackService.ApplyFallback(text, localized);
            translated++;
            Plugin.ReportTranslationHit();
        }

        foreach (var dropdown in panel.GetComponentsInChildren<TMP_Dropdown>(true))
        {
            if (dropdown == null)
            {
                continue;
            }

            var changed = false;
            foreach (var option in dropdown.options)
            {
                // These are localization IDs in the installed prefab. Keep them
                // intact so the upstream resolver and locale reloads still work.
                if (option != null && LocaleTokenEntries.ContainsKey(option.text)) continue;
                if (option == null || !TryTranslate(option.text, out var localized) ||
                    string.Equals(option.text, localized, StringComparison.Ordinal))
                {
                    continue;
                }

                option.text = localized;
                changed = true;
                translated++;
                Plugin.ReportTranslationHit();
            }

            if (!changed)
            {
                if (dropdown.captionText != null && dropdown.value >= 0 && dropdown.value < dropdown.options.Count &&
                    TryTranslate(dropdown.options[dropdown.value]?.text, out var caption))
                {
                    RememberToken(dropdown.captionText, dropdown.options[dropdown.value].text);
                    dropdown.captionText.SetText(caption, true);
                    FontFallbackService.ApplyFallback(dropdown.captionText, caption);
                }
                continue;
            }

            dropdown.RefreshShownValue();
            if (dropdown.captionText != null)
            {
                FontFallbackService.ApplyFallback(dropdown.captionText, dropdown.captionText.text);
            }
        }

        Plugin.LogTargetedTranslation(reason, translated, seen);
    }

    internal static void OnTextEnabled(TMP_Text text)
    {
        var translated = text?.text ?? string.Empty;
        if (text == null || !TryLocalizeTextWrite(text, ref translated)) return;
        NativeKeyFontService.Prepare(text.font);
        text.SetText(translated, true);
        FontFallbackService.ApplyFallback(text, translated);
    }

    internal static void ResetOptionalTypeCache()
    {
        _containerTypeResolved = false;
        _localeFieldResolved = false;
        _containerFieldResolved = false;
        _currentContainerField = null;
        _installedLocaleEntries = null;
    }

    internal static TMP_Text? ReadLabel(object instance, string field)
        => ReadField(instance, field) as TMP_Text;

    private static object? ReadField(object instance, string field)
    {
        var key = (instance.GetType(), field);
        if (!LabelFields.TryGetValue(key, out var info))
            LabelFields[key] = info = AccessTools.Field(key.Item1, field);
        return info?.GetValue(instance);
    }

    private static void WriteField(object instance, string field, object value)
    {
        var key = (instance.GetType(), field);
        if (!LabelFields.TryGetValue(key, out var info)) LabelFields[key] = info = AccessTools.Field(key.Item1, field);
        info?.SetValue(instance, value);
    }

    internal static void PreserveBindingLabel(object instance)
    {
        var label = ReadLabel(instance, "bindLabel");
        NativeKeyFontService.Capture(label);
        NativeKeyFontService.Restore(label);
    }

    internal static void PrepareActionLabel(object instance, ref string controlName, bool isBaseGame)
    {
        var label = ReadLabel(instance, "controlNameLabel");
        if (!isBaseGame)
        {
            UiTextRoleRegistry.Preserve(label);
            return;
        }
        UiTextRoleRegistry.Release(label);
        if (VanillaKeybindLocalizationService.TryTranslate(controlName, out var translated)) controlName = translated;
    }

    internal static void PrepareSectionLabel(object instance, ref string sectionName)
    {
        var label = ReadLabel(instance, "label");
        if (!string.Equals(sectionName, "Lethal Company", StringComparison.OrdinalIgnoreCase))
        {
            UiTextRoleRegistry.Preserve(label);
            return;
        }
        UiTextRoleRegistry.Release(label);
        sectionName = TraditionalChineseOutputAdapter.ConvertForActiveLocale("致命公司");
    }

    internal static void LocalizeToken(string token, ref string result)
    {
        // Placeholder expansion belongs to LocaleManager; override those templates
        // before lookup via LoadLocaleData/LoadUi, rather than returning raw tokens.
        if (LocaleTokenEntries.TryGetValue(token, out var translated) && translated.IndexOf('[') < 0)
            result = TraditionalChineseOutputAdapter.ConvertForActiveLocale(translated);
    }

    public static void InstallLocaleOverrides(bool force = false)
    {
        EnsureLocaleChangedSubscribed();
        if (!_localeFieldResolved)
        {
            var localeManagerType = AccessTools.TypeByName("LethalCompanyInputUtils.Localization.LocaleManager");
            _localeEntriesField = localeManagerType == null ? null : AccessTools.Field(localeManagerType, "LocaleEntries");
            _localeFieldResolved = true;
        }
        if (_localeEntriesField?.GetValue(null) is not IDictionary<string, string> localeEntries)
        {
            return;
        }
        if (!force && ReferenceEquals(localeEntries, _installedLocaleEntries)) return;

        foreach (var entry in LocaleTokenEntries)
        {
            localeEntries[entry.Key] = TraditionalChineseOutputAdapter.ConvertForActiveLocale(entry.Value);
        }
        _installedLocaleEntries = localeEntries;
    }

    public static void ApplyPopOverFallback(object? instance)
    {
        if (instance is not Component component)
        {
            return;
        }

        var label = component.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            FontFallbackService.ApplyFallback(label, label.text);
        }
    }

    private static bool TryTranslate(string? source, out string translated)
    {
        translated = source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var trimmed = source.Trim();
        if (LocaleTokenEntries.TryGetValue(trimmed, out var tokenValue) && tokenValue.IndexOf('[') < 0)
        {
            translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale(tokenValue);
            return true;
        }
        var arrow = trimmed.StartsWith(">", StringComparison.Ordinal);
        var label = arrow ? trimmed.Substring(1).TrimStart() : trimmed;
        if (ExactEntries.TryGetValue(label, out var exact))
        {
            var replacement = TraditionalChineseOutputAdapter.ConvertForActiveLocale((arrow ? "> " : "") + exact);
            translated = source.Length == trimmed.Length ? replacement : source.Replace(trimmed, replacement);
            return true;
        }

        if (VanillaKeybindLocalizationService.TryTranslate(source, out translated)) return true;
        return TryTranslateLegacyControls(trimmed, out translated);
    }

    private static bool TryTranslateLegacyControls(string source, out string translated)
    {
        translated = source;
        const string prefix = "> Show Legacy Controls (";
        const string suffix = " present)";
        if (!source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !source.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var countText = source.Substring(prefix.Length, source.Length - prefix.Length - suffix.Length).Trim();
        if (!int.TryParse(countText, out var count))
        {
            return false;
        }

        translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale($"> 显示旧版按键（{count} 项）");
        return true;
    }
}
