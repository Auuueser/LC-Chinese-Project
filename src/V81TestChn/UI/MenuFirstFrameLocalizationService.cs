using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

// Serialized labels do not pass through text setters when a panel is enabled.
// Handle only fixed menu wording on the component lifecycle, before rendering.
internal static class MenuFirstFrameLocalizationService
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Master volume"] = "主音量", ["CONTROLS"] = "控制设置",
        ["Voice volume"] = "语音播放音量", ["CREW"] = "船员",
        ["Gamma/Brightness"] = "伽马值/画面亮度",
        ["MODE: Push to talk"] = "模式：按键发言", ["MODE: Voice activation"] = "模式：语音触发",
        ["Look sensitivity"] = "视角灵敏度", ["Invert Y-Axis"] = "反转 Y 轴",
        ["Terrain / Grass Detail"] = "地形 / 草地细节", ["Motion blur"] = "动态模糊",
        ["Pixel Resolution"] = "像素分辨率", ["Indirect lighting"] = "间接光照",
        ["Frame rate cap"] = "帧率上限", ["Display mode"] = "显示模式",
        ["Flip Screen Horizontally"] = "水平翻转画面",
        ["Toggle Sprint"] = "按键切换冲刺", ["Head bobbing"] = "头部晃动",
        ["Arachnophobia Mode"] = "蜘蛛恐惧症模式", ["Resume"] = "继续游戏",
        ["Settings"] = "设置", ["Invite friends"] = "邀请好友", ["Quit"] = "退出游戏",
        ["Confirm changes"] = "确认更改", ["Back"] = "返回",
        ["Change keybinds"] = "修改按键绑定", ["Reset all to default"] = "全部恢复默认设置",
        ["GRAPHICS"] = "图形", ["DISPLAY"] = "画面显示", ["ACCESSIBILITY"] = "辅助功能设置"
    };

    internal static bool TryTranslate(string source, out string translated)
    {
        translated = source;
        if (string.IsNullOrEmpty(source) || source.Length > 96) return false;
        var key = source.Trim();
        var arrow = key.StartsWith(">", StringComparison.Ordinal);
        if (arrow) key = key.Substring(1).TrimStart();
        var colon = key.EndsWith(":", StringComparison.Ordinal);
        var lookup = colon ? key[..^1].TrimEnd() : key;
        if (!Labels.TryGetValue(lookup, out var label)) return false;
        if (arrow && string.Equals(lookup, "Settings", StringComparison.OrdinalIgnoreCase))
            label = "基础设置";
        translated = (arrow ? "> " : "") + label + (colon ? "：" : "");
        if (LocaleService.IsTraditionalChinese)
        {
            translated = TraditionalChineseOutputAdapter.ConvertForActiveLocale(translated);
        }
        return true;
    }

    internal static void ApplyTmp(TMP_Text text)
    {
        if (text == null) return;
        var source = text.text;
        if (!TryTranslateLabel(text, source, out var translated))
        {
            if (VanillaKeybindLocalizationService.TryTranslate(source, out _) &&
                text.GetComponentInParent<KepRemapPanel>(true) != null)
            {
                if (!IsProtectedText(text) && !VanillaKeybindLocalizationService.IsBindingValue(text))
                {
                    LiveLocaleRefreshService.CaptureOriginalText(text, source);
                }

                VanillaKeybindLocalizationService.ApplyText(text);
                LiveLocaleRefreshService.RecordTranslatedText(text, text.text);
            }
            return;
        }
        if (IsProtectedText(text) || VanillaKeybindLocalizationService.IsBindingValue(text)) return;
        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(text, translated);
        FontFallbackService.ApplyFallback(text, translated);
    }

    internal static void ApplyText(Text text)
    {
        if (text == null) return;
        var source = text.text;
        if (!TryTranslateLabel(text, source, out var translated) ||
            IsProtectedText(text)) return;
        LiveLocaleRefreshService.CaptureOriginalText(text, source);
        text.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(text, translated);
    }

    internal static bool TryTranslateLabel(Component text, string source, out string translated)
    {
        if (TryTranslate(source, out translated)) return true;
        // Native V81 serializes this title on an initially inactive panel. Its
        // first OnEnable precedes the budgeted scan attached by EnableUIPanel.
        // Keep the ambiguous word "Credits" out of the global label dictionary.
        if (string.Equals(source, "> Credits", StringComparison.OrdinalIgnoreCase) &&
            TranslationService.TryTranslateContextualExact("menu", "Credits", out var button))
        {
            translated = "> " + button;
            return true;
        }
        if (!string.Equals(source, "Credits", StringComparison.OrdinalIgnoreCase)) return false;
        var label = text.transform;
        var panel = label.parent;
        var root = panel != null ? panel.parent : null;
        if (label.name != "NotificationText" || panel == null || panel.name != "Panel" ||
            root == null || root.name != "CreditsPanel") return false;
        translated = TranslationService.TryTranslateContextualExact("menu", source, out var title)
            ? title
            : (LocaleService.IsTraditionalChinese ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("制作名单") : "制作名单");
        return true;
    }

    // A room name is deliberately never passed through the fixed-label dictionary.
    internal static bool TryTranslateLobbyHeader(string source, out string translated)
    {
        translated = source;
        if (string.IsNullOrEmpty(source)) return false;
        var start = source.LastIndexOf('\n') + 1;
        var line = source.Substring(start);
        if (line.StartsWith("Players: ", StringComparison.Ordinal) && IsPlayerCount(line.Substring(9)))
            translated = source.Substring(0, start) + (LocaleService.IsTraditionalChinese ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("玩家：") : "玩家：") + line.Substring(9);
        else if (start == 0 && line.StartsWith("CREW (", StringComparison.Ordinal) &&
                 line.EndsWith("):", StringComparison.Ordinal) && IsPlayerCount(line.Substring(6, line.Length - 8)))
            translated = (LocaleService.IsTraditionalChinese ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("船员（") : "船员（") + line.Substring(6, line.Length - 8) + "）：";
        else if (start == 0 && string.Equals(line, "CREW:", StringComparison.OrdinalIgnoreCase))
            translated = LocaleService.IsTraditionalChinese ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("船员：") : "船员：";
        return !string.Equals(source, translated, StringComparison.Ordinal);
    }

    private static bool IsPlayerCount(string value)
    {
        var slash = value.IndexOf('/');
        if (slash <= 0 || slash == value.Length - 1) return false;
        for (var i = 0; i < value.Length; i++)
            if (i != slash && (value[i] < '0' || value[i] > '9')) return false;
        return true;
    }

    internal static void ApplyLobbyHeader(QuickMenuManager? menu)
    {
        var header = menu?.playerListPanel?.transform.Find("Image/Header")?.GetComponent<TMP_Text>();
        if (header == null) return;
        var source = header.text;
        if (!TryTranslateLobbyHeader(source, out var translated)) return;
        LiveLocaleRefreshService.CaptureOriginalText(header, source);
        header.text = translated;
        LiveLocaleRefreshService.RecordTranslatedText(header, translated);
        FontFallbackService.ApplyFallback(header, translated);
    }

    internal static bool IsProtectedText(Component text)
    {
        if (UiTextRoleRegistry.IsProtected(text)) return true;
        if (text.GetComponentInParent<TMP_InputField>(true) != null ||
            text.GetComponentInParent<InputField>(true) != null) return true;
        return IsPlayerNameText(text);
    }

    internal static bool IsPlayerNameText(Component text)
    {
        // MoreCompany's serialized player-name field can enable before its slot
        // has been assigned to QuickMenuManager.playerListSlots.
        if (PlayerNameSourceService.IsNameComponent(text) || TranslationGuard.IsPlayerNamePath(text)) return true;
        var lobby = text.GetComponentInParent<LobbySlot>(true);
        if (lobby != null && (ReferenceEquals(lobby.LobbyName, text) || ReferenceEquals(lobby.playerCount, text))) return true;
        return false;
    }
}
