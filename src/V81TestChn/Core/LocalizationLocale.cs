using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using BepInEx.Configuration;
using UnityEngine.SceneManagement;

namespace V81TestChn;

public enum LocalizationLocale
{
    [Description("简体中文（中国大陆）")]
    ZhCN,
    [Description("繁體中文（中國台灣）")]
    ZhTW,
    [Description("繁體中文（中國香港）")]
    ZhHK,
    [Description("繁體中文（中國澳門）")]
    ZhMO
}

internal static class LocaleService
{
    private static LocalizationLocale _currentLocale = LocalizationLocale.ZhCN;
    private static ConfigEntry<LocalizationLocale>? _localeEntry;
    private static int _pendingLocaleChange = -1;
    private static int _mainThreadId;
    [ThreadStatic]
    private static bool _suppressSettingChangedQueue;
    private static bool _initialized;
    private static bool _inMainMenu;
    private static bool _sceneSubscribed;
    internal static Func<bool>? MainMenuCheckOverride;

    public static LocalizationLocale CurrentLocale => _currentLocale;
    public static string CurrentLocaleCode => GetLocaleCode(_currentLocale);
    public static bool IsTraditionalChinese => _currentLocale != LocalizationLocale.ZhCN;
    public static event Action<LocalizationLocale>? LocaleChanged;

    internal static bool IsMainMenu()
        => MainMenuCheckOverride != null ? MainMenuCheckOverride() : _inMainMenu;

    internal static bool CanSwitchLocaleAtRuntime()
        => !_initialized || IsMainMenu();

    public static string GetLocaleCode(LocalizationLocale locale) => locale switch
    {
        LocalizationLocale.ZhCN => "zh-CN",
        LocalizationLocale.ZhTW => "zh-TW",
        LocalizationLocale.ZhHK => "zh-HK",
        LocalizationLocale.ZhMO => "zh-MO",
        _ => "zh-CN"
    };

    public static string GetDisplayName(LocalizationLocale locale) => locale switch
    {
        LocalizationLocale.ZhCN => "简体中文（中国大陆）",
        LocalizationLocale.ZhTW => "繁體中文（中國台灣）",
        LocalizationLocale.ZhHK => "繁體中文（中國香港）",
        LocalizationLocale.ZhMO => "繁體中文（中國澳門）",
        _ => "简体中文（中国大陆）"
    };

    internal static void Initialize(ConfigFile config)
    {
        if (_localeEntry != null)
        {
            _localeEntry.SettingChanged -= OnLocaleSettingChanged;
        }

        _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        _localeEntry = config.Bind(
            ConfigSections.LanguageLocale,
            "LanguageLocale",
            LocalizationLocale.ZhCN,
            "语言与地区设置：ZhCN（简体中文 - 中国大陆）、ZhTW（繁體中文 - 中國台灣）、ZhHK（繁體中文 - 中國香港）、ZhMO（繁體中文 - 中國澳門）。请在游戏主菜单切换，切换后界面文本与默认字体立即实时刷新，无需重启游戏。");

        var configured = NormalizeLocale(_localeEntry.Value);
        _currentLocale = configured;
        Interlocked.Exchange(ref _pendingLocaleChange, -1);
        SubscribeSceneTracking();
        _initialized = true;
        _localeEntry.SettingChanged += OnLocaleSettingChanged;
        LiveConfigRegistration.RegisterMainMenuEnum(
            _localeEntry,
            "语言与地区",
            IsMainMenu,
            "请返回游戏主菜单切换语言与地区。");
    }

    public static void SetLocale(LocalizationLocale locale)
    {
        var normalized = NormalizeLocale(locale);
        if (_currentLocale == normalized)
        {
            return;
        }

        ApplyLocaleCore(normalized, invokeEvent: true);
    }

    internal static void ApplyPendingLocaleChange()
    {
        var pending = Interlocked.Exchange(ref _pendingLocaleChange, -1);
        if (pending < 0)
        {
            return;
        }

        SetLocaleForRuntime((LocalizationLocale)pending);
    }

    internal static void SetLocalePreference(LocalizationLocale locale)
    {
        var normalized = NormalizeLocale(locale);
        if (!CanSwitchLocaleAtRuntime())
        {
            RevertEntryToCurrentLocale();
            Plugin.Log?.LogInfo($"Ignored runtime language switch to '{GetLocaleCode(normalized)}' outside MainMenu.");
            return;
        }

        var isMainThread = _mainThreadId == 0 || Thread.CurrentThread.ManagedThreadId == _mainThreadId;

        if (_localeEntry != null && NormalizeLocale(_localeEntry.Value) != normalized)
        {
            if (isMainThread)
            {
                _suppressSettingChangedQueue = true;
                try
                {
                    _localeEntry.Value = normalized;
                }
                finally
                {
                    _suppressSettingChangedQueue = false;
                }
            }
            else
            {
                _localeEntry.Value = normalized;
            }
        }

        if (isMainThread)
        {
            Interlocked.Exchange(ref _pendingLocaleChange, -1);
            SetLocaleForRuntime(normalized);
        }
        else
        {
            Interlocked.Exchange(ref _pendingLocaleChange, (int)normalized);
        }
    }

    internal static void SetLocaleForRuntime(LocalizationLocale locale)
    {
        var normalized = NormalizeLocale(locale);
        if (_currentLocale == normalized)
        {
            return;
        }

        if (!CanSwitchLocaleAtRuntime())
        {
            RevertEntryToCurrentLocale();
            Plugin.Log?.LogInfo($"Ignored runtime language switch to '{GetLocaleCode(normalized)}' outside MainMenu; return to MainMenu to switch locale.");
            return;
        }

        var previousLocale = _currentLocale;
        try
        {
            ApplyLocaleCore(normalized, invokeEvent: false);
            TextPatches.ClearLocaleDependentCaches();
            FontFallbackService.RefreshForLocaleChange();
            LiveLocaleRefreshService.RefreshActiveUi(previousLocale);
            InvokeLocaleChanged(normalized);
            Plugin.Log?.LogInfo($"Language locale switched to: {GetLocaleCode(normalized)} ({GetDisplayName(normalized)})");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"Language locale switch to '{normalized}' failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void ApplyLocaleCore(LocalizationLocale normalized, bool invokeEvent)
    {
        _currentLocale = normalized;
        TranslationService.ReloadForLocaleChange();
        if (invokeEvent)
        {
            InvokeLocaleChanged(normalized);
        }
    }

    private static void InvokeLocaleChanged(LocalizationLocale normalized)
    {
        var handlers = LocaleChanged;
        if (handlers == null)
        {
            return;
        }

        foreach (var subscriber in handlers.GetInvocationList())
        {
            if (subscriber is not Action<LocalizationLocale> callback)
            {
                continue;
            }

            try
            {
                callback(normalized);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning(
                    $"LocaleChanged listener '{callback.Method.DeclaringType?.Name}.{callback.Method.Name}' failed for '{GetLocaleCode(normalized)}': {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    internal static void Shutdown()
    {
        if (_localeEntry != null)
        {
            _localeEntry.SettingChanged -= OnLocaleSettingChanged;
            _localeEntry = null;
        }

        if (_sceneSubscribed)
        {
            try
            {
                SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            }
            catch
            {
                // Best-effort cleanup outside Unity runtime.
            }

            _sceneSubscribed = false;
        }

        Interlocked.Exchange(ref _pendingLocaleChange, -1);
        _mainThreadId = 0;
        _suppressSettingChangedQueue = false;
        _initialized = false;
        _inMainMenu = false;
        MainMenuCheckOverride = null;
        _currentLocale = LocalizationLocale.ZhCN;
        LocaleChanged = null;
    }

    private static void SubscribeSceneTracking()
    {
        try
        {
            _inMainMenu = string.Equals(SceneManager.GetActiveScene().name, "MainMenu", StringComparison.Ordinal);
            if (!_sceneSubscribed)
            {
                SceneManager.activeSceneChanged += OnActiveSceneChanged;
                _sceneSubscribed = true;
            }
        }
        catch
        {
            _inMainMenu = false;
        }
    }

    private static void OnActiveSceneChanged(Scene previous, Scene current)
    {
        _inMainMenu = string.Equals(current.name, "MainMenu", StringComparison.Ordinal);
    }

    private static void RevertEntryToCurrentLocale()
    {
        if (_localeEntry == null || NormalizeLocale(_localeEntry.Value) == _currentLocale)
        {
            return;
        }

        _suppressSettingChangedQueue = true;
        try
        {
            _localeEntry.Value = _currentLocale;
        }
        finally
        {
            _suppressSettingChangedQueue = false;
        }
    }

    public static IEnumerable<string> ResolveRuntimeJsonPaths(string pluginDir, LocalizationLocale? localeOverride = null)
    {
        var locale = NormalizeLocale(localeOverride ?? _currentLocale);
        if (locale != LocalizationLocale.ZhCN)
        {
            var code = GetLocaleCode(locale);
            yield return Path.Combine(pluginDir, "V81TestChn", "translations-clean", $"{code}.runtime.json");
            yield return Path.Combine(pluginDir, "translations-clean", $"{code}.runtime.json");
        }

        yield return Path.Combine(pluginDir, "V81TestChn", "translations-clean", "zh-CN.runtime.json");
        yield return Path.Combine(pluginDir, "translations-clean", "zh-CN.runtime.json");
    }

    public static IEnumerable<string> ResolveLocaleRulesPaths(string pluginDir, LocalizationLocale? localeOverride = null)
    {
        var locale = NormalizeLocale(localeOverride ?? _currentLocale);
        if (locale == LocalizationLocale.ZhCN)
        {
            yield break;
        }

        var code = GetLocaleCode(locale);
        yield return Path.Combine(pluginDir, "V81TestChn", "translations-clean", $"locale-rules.{code}.json");
        yield return Path.Combine(pluginDir, "translations-clean", $"locale-rules.{code}.json");
    }

    public static string ResolveTexturePath(string pluginDir, string fileName)
    {
        return ResolveTexturePathInDirectory(Path.Combine(pluginDir, "textures"), fileName);
    }

    public static string ResolveTexturePathInDirectory(string baseTextureDir, string fileName)
    {
        if (IsTraditionalChinese)
        {
            var regionalPath = Path.Combine(baseTextureDir, CurrentLocaleCode, fileName);
            if (File.Exists(regionalPath))
            {
                return regionalPath;
            }

            var sharedTraditionalPath = Path.Combine(baseTextureDir, "zh-Hant", fileName);
            if (File.Exists(sharedTraditionalPath))
            {
                return sharedTraditionalPath;
            }
        }

        return Path.Combine(baseTextureDir, fileName);
    }

    private static void OnLocaleSettingChanged(object sender, EventArgs args)
    {
        if (_localeEntry == null || _suppressSettingChangedQueue)
        {
            return;
        }

        Interlocked.Exchange(ref _pendingLocaleChange, (int)NormalizeLocale(_localeEntry.Value));
    }

    private static LocalizationLocale NormalizeLocale(LocalizationLocale locale)
    {
        return Enum.IsDefined(typeof(LocalizationLocale), locale)
            ? locale
            : LocalizationLocale.ZhCN;
    }
}
