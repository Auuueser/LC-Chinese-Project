using System;
using BepInEx.Configuration;
using TMPro;

namespace V81TestChn;

internal static class MapScreenLocalizationService
{
    private static ConfigEntry<bool>? _showEnglishPlanetName;
    private static bool _showEnglishPlanetNameEnabled;
    private static TMP_Text? _activeScreenText;

    internal static bool ShowEnglishPlanetName
    {
        get => _showEnglishPlanetNameEnabled;
        set => _showEnglishPlanetNameEnabled = value;
    }

    internal static void Initialize(ConfigFile config)
    {
        _showEnglishPlanetName = config.Bind(
            ConfigSections.HudLayout,
            "ShowShipMonitorEnglishPlanetName",
            false,
            "在飞船顶部星球监控屏的中文音译名称后附加无括号灰色英文原名（超长星名自动微缩为单行不换行）。默认关闭，即时生效。");
        _showEnglishPlanetName.SettingChanged += OnSettingsChanged;
        _showEnglishPlanetNameEnabled = _showEnglishPlanetName.Value;
        LiveConfigRegistration.RegisterBool(_showEnglishPlanetName);
    }

    internal static void Shutdown()
    {
        if (_showEnglishPlanetName != null)
        {
            _showEnglishPlanetName.SettingChanged -= OnSettingsChanged;
            _showEnglishPlanetName = null;
        }

        _showEnglishPlanetNameEnabled = false;
        _activeScreenText = null;
    }

    private static void OnSettingsChanged(object? sender, EventArgs args)
    {
        _showEnglishPlanetNameEnabled = _showEnglishPlanetName?.Value ?? false;
        RefreshActiveScreen();
    }

    internal static void RefreshActiveScreen()
    {
        if (Plugin.IsRuntimeShuttingDown)
        {
            return;
        }

        TMP_Text? screen = null;
        try
        {
            screen = StartOfRound.Instance?.screenLevelDescription ?? _activeScreenText;
        }
        catch (Exception)
        {
            screen = _activeScreenText;
        }

        if (screen == null)
        {
            return;
        }

        ApplyDescriptionTranslation(screen, "Config.SettingChanged");
    }

    public static bool ApplyDescriptionTranslation(TMP_Text? text, string reason)
    {
        if (text == null)
        {
            return false;
        }

        _activeScreenText = text;
        var original = text.text;
        ApplyTypography(text);
        if (!TranslationService.TryTranslateMapScreenDescription(original, out var translated) ||
            string.Equals(original, translated, StringComparison.Ordinal))
        {
            FontFallbackService.ApplyFallback(text, original);
            RuntimeTextCollector.Record(text, original);
            return false;
        }

        text.text = translated;
        ApplyTypography(text);
        FontFallbackService.ApplyFallback(text, translated);
        Plugin.ReportTranslationHit();
        return true;
    }

    public static void ApplySetTextPrefix(TMP_Text? text, ref string value, string reason)
    {
        if (text == null)
        {
            return;
        }

        _activeScreenText = text;
        ApplyTypography(text);
        FontFallbackService.ApplyFallback(text, value);
        if (TranslationService.TryTranslateMapScreenDescription(value, out var translated))
        {
            value = translated;
            FontFallbackService.ApplyFallback(text, translated);
            Plugin.ReportTranslationHit();
        }
        else
        {
            RuntimeTextCollector.Record(text, value);
        }
    }

    public static void ApplyTypography(TMP_Text? text)
    {
        if (text == null)
        {
            return;
        }

        text.richText = true;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;
        text.characterSpacing = 0f;
        text.wordSpacing = 0f;
        text.lineSpacing = 0f;
        text.paragraphSpacing = 0f;
        if (text.fontSize > 26f)
        {
            text.fontSize = 26f;
        }
    }
}
