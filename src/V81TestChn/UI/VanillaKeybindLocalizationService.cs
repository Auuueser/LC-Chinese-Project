using System;
using System.Collections.Generic;
using TMPro;

namespace V81TestChn;

// V81's serialized RemappableKey.ControlName labels. Binding paths and the
// human-readable key shown by SettingsOption are deliberately left untouched.
internal static class VanillaKeybindLocalizationService
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["REMAP CONTROLS"] = "修改按键绑定", ["REBIND CONTROLLERS"] = "手柄按键绑定",
        ["Push to talk"] = "按键发言", ["Walk forward"] = "向前移动",
        ["Walk back"] = "向后移动", ["Walk left"] = "向左移动", ["Walk right"] = "向右移动",
        ["Jump"] = "跳跃", ["Sprint"] = "冲刺", ["Crouch"] = "下蹲", ["Interact"] = "交互",
        ["Ping scan"] = "扫描", ["Item primary use"] = "物品主要操作",
        ["Item secondary use"] = "物品次要操作", ["Item tertiary use"] = "物品第三操作",
        ["Item drop"] = "丢弃物品", ["Item switch left"] = "切换至左侧物品",
        ["Item switch right"] = "切换至右侧物品", ["Utility Slot"] = "工具槽位",
        ["Item inspect"] = "查看物品", ["Replace furniture"] = "移动家具",
        ["Turn furniture"] = "旋转家具", ["Store furniture"] = "收纳家具",
        ["Dance"] = "跳舞", ["Point"] = "指向", ["Enable chat"] = "打开聊天",
        ["Submit chat"] = "发送聊天"
    };

    internal static bool TryTranslate(string source, out string translated)
    {
        translated = source;
        if (string.IsNullOrEmpty(source) || source.Length > 96) return false;
        var key = source.Trim();
        var colon = key.EndsWith(":", StringComparison.Ordinal);
        if (!Labels.TryGetValue(colon ? key[..^1].TrimEnd() : key, out var label)) return false;
        translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale(label + (colon ? "：" : ""));
        return true;
    }

    internal static bool IsBindingValue(TMP_Text text)
    {
        if (UiTextRoleRegistry.IsProtected(text)) return true;
        var option = text.GetComponentInParent<SettingsOption>(true);
        return option != null && ReferenceEquals(option.currentlyUsedKeyText, text);
    }

    internal static void ApplyText(TMP_Text text)
    {
        if (text == null) return;
        var source = text.text;
        if (!TryTranslate(source, out var translated) ||
            IsBindingValue(text) || MenuFirstFrameLocalizationService.IsProtectedText(text)) return;
        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(text, translated);
        FontFallbackService.ApplyFallback(text, translated);
    }

    internal static void Apply(KepRemapPanel panel)
    {
        if (panel == null || panel.keySlots == null) return;
        // Run after LoadKeybindsUI has assigned ControlName, including resets.
        foreach (var slot in panel.keySlots)
        {
            if (slot == null) continue;
            var label = slot.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) ApplyText(label);
        }
    }
}
