using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using System.Reflection;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static class LethalConfigPresentation
{
    private static readonly Dictionary<ConfigDefinition, (string Section, string Label, int Order)> Layout = new();
    private static bool _reportedLayoutError;
    private static bool _reportedRefreshError;
    private static readonly ConditionalWeakTable<object, string[]> OriginalButtonLabels = new();

    static LethalConfigPresentation()
    {
        Add("01 常用与外观", ConfigSections.LanguageLocale,
            ("LanguageLocale", "语言与地区"));
        Add("01 常用与外观", ConfigSections.FontCompatibility,
            ("ChineseFont", "中文字体"));
        Add("01 常用与外观", "04 资源 - 物品贴图",
            ("EnableLocalizedItemTextures", "物品贴图汉化"));
        Add("01 常用与外观", ConfigSections.RadiationWarning,
            ("Enabled", "辐射警告贴图汉化"));
        Add("01 常用与外观", "05 界面 - 玩家名称修复",
            ("EnablePlayerNameFix", "玩家名称修复"));
        Add("01 常用与外观", ConfigSections.InfectionStatus,
            ("TemperatureUnit", "发烧提示温度单位"));
        Add("02 终端输入", "06 终端 - 中文输入",
            ("EnableChineseCommands", "允许中文命令"),
            ("EnablePinyinCommands", "允许完整拼音"),
            ("EnablePinyinInitials", "允许拼音首字母"),
            ("EnableDestinationCommands", "允许星球与公司中文导航"),
            ("ShowChineseCommandGuide", "显示中文命令教程入口"));
        Add("03 语音转文字", ConfigSections.SpeechInput,
            ("Enabled", "启用语音转文字"),
            ("SpeechPackAction", "离线语音包管理（安装 / 卸载）"),
            ("PromptSpeechPackInstall", "启动时询问安装语音包"),
            ("SpeechPackDownloadUrl", "离线语音包下载地址"),
            ("Hotkey", "键盘快捷键"),
            ("MouseHotkey", "鼠标快捷键"),
            ("SilenceSeconds", "结束识别前的静音时长（秒）"),
            ("SuppressOriginalVoice", "识别期间静音原语音"),
            ("ShowStatus", "显示语音识别状态"));
        Add("04 字幕", ConfigSections.CompanySubtitles,
            ("Enabled", "启用公司音频字幕"),
            ("ShowTestSubtitle", "预览测试字幕"),
            ("FontSize", "字幕字号"),
            ("VerticalOffset", "字幕垂直偏移"),
            ("BackgroundOpacity", "字幕背景不透明度"),
            ("AvoidInventorySlots", "避开物品栏"));
        Add("05 HUD 布局", ConfigSections.HudLayout,
            ("HandsFullAboveInventory", "将“双手已满”提示置于物品栏上方"),
            ("TypingAboveInventory", "将输入提示置于物品栏上方"),
            ("HandsFullInventoryGap", "提示与物品栏间距"),
            ("ShowShipMonitorEnglishPlanetName", "飞船屏幕显示星球英文名"));
        Add("06 扩展翻译", ConfigSections.CustomLocalization,
            ("Enabled", "启用自定义词库"),
            ("PreferCustomTranslations", "优先使用自定义译文"),
            ("EnableRegex", "启用自定义正则规则"),
            ("MaxLoadedFiles", "词库文件数上限"),
            ("MaxConfigFileBytes", "单个词库文件大小上限（字节）"),
            ("MaxExactRules", "精确规则数上限"),
            ("MaxIgnoreCaseRules", "忽略大小写规则数上限"),
            ("MaxRegexRules", "正则规则数上限"),
            ("MaxStyleRules", "样式规则数上限"));
        Add("06 扩展翻译", ConfigSections.AutomaticTranslation,
            ("EnableAutomaticTranslation", "启用自动翻译"),
            ("ProviderEndpoint", "翻译服务地址"),
            ("ProviderTimeoutMilliseconds", "翻译请求超时（毫秒）"),
            ("MaxTextLength", "单次翻译文本长度上限"),
            ("MaxPendingRequests", "等待翻译的请求数上限"),
            ("MaxCacheEntries", "自动翻译缓存条数上限"),
            ("LogAutomaticTranslation", "记录自动翻译日志"));
        Add("07 高级性能", ConfigSections.Performance,
            ("MenuTranslationWorkBudgetPerFrame", "每帧菜单翻译预算"),
            ("HudScannerMaxTextsPerUpdate", "扫描器每次更新的文本上限"),
            ("ChatTranslationMaxEntriesPerFrame", "每帧聊天翻译条数上限"),
            ("ChatTranslationMaxCharactersPerFrame", "每帧聊天翻译字符上限"),
            ("LargeModpackTmpHookCacheLimit", "文本拦截缓存上限"),
            ("LargeModpackComponentTextCacheLimit", "组件文本缓存上限"),
            ("LargeModpackHudScannerCacheLimit", "扫描器缓存上限"),
            ("LargeModpackExternalCompatibilityCacheLimit", "第三方兼容缓存上限"),
            ("LargeModpackFontFallbackCacheLimit", "字体回退缓存上限"),
            ("EnableTargetedUiStyleRepairFastGate", "跳过重复的界面样式修复"),
            ("EnableGlobalTmpColorHook", "全局 TMP 颜色拦截"),
            ("EnableGlobalTmpPostSetRepair", "全局 TMP 写入后修复"));
        Add("08 诊断与日志", ConfigSections.DiagnosticsGeneral,
            ("LogRuntimeLocalizationEvents", "记录运行时汉化事件"),
            ("EnableInputUtilsDiagnostics", "记录 InputUtils 键位诊断"),
            ("EnableStartupSplashDiagnostics", "记录启动画面诊断"),
            ("EnableEmojiDiagnostics", "记录表情诊断"),
            ("LogTranslationGuardSkips", "记录受保护的跳过项"),
            ("LogKnownDynamicTranslationHits", "记录动态译文匹配"),
            ("EnableTmpHookPerfCounters", "启用 TMP 性能计数"),
            ("TmpHookPerfLogIntervalSeconds", "性能日志间隔（秒）"));
        Add("08 诊断与日志", "91 诊断 - ESC 性能",
            ("EnableQuickMenuTiming", "测量暂停菜单打开耗时"));
        Add("08 诊断与日志", "90 诊断 - 玩家名称",
            ("EnablePlayerNameDiagnostics", "记录玩家名称诊断"),
            ("PlayerNameDiagnosticLogBudget", "玩家名称日志条数上限"));
        Add("09 漏译收集与资源审计", ConfigSections.DiagnosticsTextCollector,
            ("CollectUntranslatedText", "收集未翻译文本"),
            ("CollectorFlushIntervalSeconds", "收集结果写入间隔（秒）"),
            ("CollectorFlushEveryRecords", "触发写入的记录条数"),
            ("MaxCollectedRecords", "收集记录总数上限"),
            ("CollectorUseFullTranslationCheck", "收集前完整复查译文"));
        Add("09 漏译收集与资源审计", ConfigSections.DiagnosticsFontFallback,
            ("FontFallbackAuditEnabled", "启用字体回退审计"),
            ("FontFallbackAuditBudget", "字体审计日志总数上限"),
            ("FontFallbackAuditMaxLogsPerFrame", "每帧字体审计日志上限"),
            ("FontFallbackAuditPathRegex", "对象路径过滤表达式"),
            ("FontFallbackAuditTextRegex", "文本过滤表达式"),
            ("FontFallbackAuditIncludeTextInfo", "记录详细字形信息"));
        Add("09 漏译收集与资源审计", ConfigSections.RadiationWarningAudit,
            ("Enabled", "启用辐射警告审计"),
            ("SampleCount", "辐射警告采样次数"),
            ("SampleIntervalSeconds", "辐射警告采样间隔（秒）"));
    }

    private static void Add(string section, string storedSection, params (string Key, string Label)[] entries)
    {
        foreach (var entry in entries)
            Layout.Add(new ConfigDefinition(storedSection, entry.Key), (section, entry.Label, Layout.Count));
    }

    // LethalConfig groups ConfigItems in enumeration order. Keep the original bound
    // objects (including callbacks, edit state, defaults and restart requirements).
    private static WeakReference<Component>? _lastList;
    private static WeakReference<object>? _lastMod;

    internal static void TrackDisplayedList(Component list, object mod)
    {
        _lastList = new WeakReference<Component>(list);
        _lastMod = new WeakReference<object>(mod);
        LocaleService.LocaleChanged -= RefreshDisplayedControls;
        LocaleService.LocaleChanged += RefreshDisplayedControls;
    }

    private static void RefreshDisplayedControls(LocalizationLocale _)
    {
        if (Plugin.IsRuntimeShuttingDown ||
            _lastList == null || !_lastList.TryGetTarget(out var list) || list == null ||
            _lastMod == null || !_lastMod.TryGetTarget(out var mod)) return;
        try
        {
            PrepareList(mod);
            // Update labels in place so changing languages preserves collapsed sections, search and pending edits.
            var assembly = list.GetType().Assembly;
            var header = assembly.GetType("LethalConfig.MonoBehaviours.SectionHeader");
            var labelField = header?.GetField("buttonTextMesh");
            if (header != null && labelField != null)
                foreach (var component in list.GetComponentsInChildren(header, true))
                    if (labelField.GetValue(component) is TMP_Text text && text != null)
                    {
                        if (text.text is "展开" or "展開" or "Show") text.text = FrameworkLabel("Show");
                        else if (text.text is "收起" or "Hide") text.text = FrameworkLabel("Hide");
                    }

            var button = assembly.GetType("LethalConfig.MonoBehaviours.Components.GenericButtonController");
            var itemField = button?.GetField("BaseConfigItem", BindingFlags.NonPublic | BindingFlags.Instance);
            var update = button?.GetMethod("UpdateAppearance");
            if (button == null || itemField == null || update == null) return;
            foreach (var component in list.GetComponentsInChildren(button, true))
            {
                var item = itemField.GetValue(component);
                var options = item?.GetType().GetProperty("ButtonOptions")?.GetValue(item);
                if (options == null || !OriginalButtonLabels.TryGetValue(options, out var _)) continue;
                try
                {
                    update.Invoke(component, null);
                }
                catch (Exception ex)
                {
                    if (!_reportedRefreshError)
                    {
                        Plugin.Log?.LogWarning("LethalConfig button refresh failed: " + ex.GetBaseException().Message);
                        _reportedRefreshError = true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (!_reportedRefreshError)
            {
                Plugin.Log?.LogWarning("LethalConfig refresh unavailable: " + ex.GetBaseException().Message);
                _reportedRefreshError = true;
            }
        }
    }

    internal static void PrepareList(object mod)
    {
        try
        {
            const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            var type = mod.GetType();
            var info = type.GetField("ModInfo", instance)?.GetValue(mod);
            if (info == null) return;
            var guid = info.GetType().GetProperty("Guid", instance)?.GetValue(info) as string;
            if (guid != Plugin.PluginGuid && guid != "ainavt.lc.lethalconfig") return;
            if (type.GetField("ConfigItems", instance)?.GetValue(mod) is not IList items || items.Count == 0) return;

            var assembly = type.Assembly;
            var baseItem = assembly.GetType("LethalConfig.ConfigItems.BaseConfigItem", true)!;
            var optionsType = assembly.GetType("LethalConfig.ConfigItems.Options.BaseOptions", true)!;
            var entryProperty = baseItem.GetProperty("BaseConfigEntry", instance)!;
            var optionsProperty = baseItem.GetProperty("Options", instance)!;
            var sectionProperty = optionsType.GetProperty("Section")!;
            var nameProperty = optionsType.GetProperty("Name")!;
            var descriptionProperty = optionsType.GetProperty("Description")!;
            var ordered = new List<(object Item, int Order)>(items.Count);
            foreach (var item in items)
            {
                var rank = int.MaxValue;
                var options = optionsProperty.GetValue(item);
                if (entryProperty.GetValue(item) is ConfigEntryBase entry)
                {
                    if (guid == Plugin.PluginGuid && Layout.TryGetValue(entry.Definition, out var row))
                    {
                        sectionProperty.SetValue(options, AdaptLocaleText(row.Section));
                        nameProperty.SetValue(options, AdaptLocaleText(row.Label));
                        var baseDescription = entry.Description?.Description;
                        if (!string.IsNullOrEmpty(baseDescription))
                        {
                            descriptionProperty.SetValue(options, AdaptLocaleText(baseDescription));
                        }
                        rank = row.Order;
                    }
                    else if (guid == "ainavt.lc.lethalconfig")
                    {
                        sectionProperty.SetValue(options, FrameworkLabel(entry.Definition.Section));
                        nameProperty.SetValue(options, FrameworkLabel(entry.Definition.Key));
                        descriptionProperty.SetValue(options, FrameworkLabel(entry.Description.Description));
                    }
                }
                else if (guid == "ainavt.lc.lethalconfig" && options != null &&
                    options.GetType().Name == "GenericButtonOptions")
                {
                    var caption = options.GetType().GetProperty("ButtonText")!;
                    var properties = new[] { sectionProperty, nameProperty, descriptionProperty, caption };
                    var originals = OriginalButtonLabels.GetValue(options, key =>
                        properties.Select(property => (string)property.GetValue(key)).ToArray());
                    for (int i = 0; i < properties.Length; i++)
                        properties[i].SetValue(options, FrameworkLabel(originals[i]));
                }
                ordered.Add((item!, rank));
            }
            if (guid == Plugin.PluginGuid)
            {
                int index = 0;
                foreach (var row in ordered.OrderBy(row => row.Order)) items[index++] = row.Item;
            }
        }
        catch (Exception ex)
        {
            if (!_reportedLayoutError) Plugin.Log.LogWarning("LethalConfig layout unavailable: " + ex.Message);
            _reportedLayoutError = true;
        }
    }

    internal static string FrameworkLabel(string text)
    {
        var label = text switch
        {
            "Hide" => "收起", "Show" => "展开", "Reset to default" => "恢复默认值",
            "General" => "常规", "Example" => "控件示例", "Button" => "按钮", "Open" => "打开",
            "SectionsDefaultClosed" => "默认收起分组", "HideSearchBars" => "隐藏搜索栏",
            "AddSectionButtons" => "显示分组折叠按钮", "Int Slider" => "整数滑块",
            "Float Slider" => "小数滑块", "Float Step Slider" => "分步滑块",
            "Bool Checkbox" => "开关", "Enum Dropdown" => "枚举下拉框",
            "Text Input" => "文本输入", "Multiline Text Input" => "多行文本输入",
            "Text Input Dropdown" => "文本下拉框", "Hex Color Input" => "十六进制颜色",
            "Int Input" => "整数输入", "Float Input" => "小数输入",
            "Hides all config items by default when AddSectionButtons is enabled." => "启用分组折叠按钮时，默认收起各组。",
            "Hides all search bars." => "隐藏模组和配置搜索栏。",
            "This is an integer slider. You can also type a value in the input field to the right of the slider." => "拖动滑块调整整数，也可以在右侧输入数值。",
            "This is a float slider. You can also type a value in the input field to the right of the slider." => "拖动滑块调整小数，也可以在右侧输入数值。",
            "This is a float step slider. It set values in increments. You can also type a value in the input field to the right of the slider." => "滑块按固定步长调整数值，也可以在右侧输入数值。",
            "This is a bool checkbox." => "勾选以启用，取消勾选以关闭。",
            "This is a enum dropdown." => "从下拉列表中选择一个枚举值。",
            "This is a text input field. It can have a limit of characters too." => "在输入框中填写文本，可以设置字数限制。",
            "This is a text input with an acceptable value list." => "从允许的文本值中选择一项。",
            "This is a hex color input field. You can preview the color and open the color picker by clicking the color!" => "输入十六进制色值，点击预览颜色即可打开取色器。",
            "This is an integer input field." => "在输入框中填写整数。",
            "This is a float input field." => "在输入框中填写小数。",
            "This is a test button with a callback" => "点击按钮以显示测试通知。",
            _ => text
        };
        return AdaptLocaleText(label);
    }

    internal static string? GetEnumDefaultLabel(Type enumType, object value)
    {
        var name = Enum.GetName(enumType, value);
        if (name == null || (enumType != typeof(SpeechPackAction) && enumType != typeof(LocalizationLocale)))
            return name;
        var description = enumType.GetField(name)?.GetCustomAttribute<DescriptionAttribute>()?.Description;
        return description == null ? name : AdaptLocaleText(description);
    }

    internal static string LocalizeInfo(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        text = text.Replace("<b>*This config entry was automatically generated and may require a restart*</b>", "<b>此配置项为自动生成，修改后可能需要重启游戏。</b>")
            .Replace("<b>*REQUIRES RESTART*</b>", "<b>修改后需重启游戏。</b>");
        const string marker = "\n\nDefault: ";
        int index = text.LastIndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return AdaptLocaleText(text);
        var value = text.Substring(index + marker.Length);
        value = value.Replace("\nMin: ", "\n最小值：").Replace("\nMax: ", "\n最大值：");
        var descriptionPrefix = text.Substring(0, index);
        var localized = value switch
        {
            "True" => "开启",
            "False" => "关闭",
            _ => value
        };
        return AdaptLocaleText(descriptionPrefix + "\n\n默认值：" + localized);
    }

    internal static string LocalizeTooltip(string text)
    {
        const string prefix = "<b>Modifying this entry is currently disabled:</b>";
        if (text != null && text.StartsWith(prefix, StringComparison.Ordinal))
            return AdaptLocaleText("<b>当前无法修改此项：</b>" + text.Substring(prefix.Length).Replace("<b>No reason provided.</b>", "<b>未提供原因。</b>"));
        return FrameworkLabel(text!);
    }

    private static string AdaptLocaleText(string text)
    {
        return LocaleService.IsTraditionalChinese
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale(text)
            : text;
    }
}
