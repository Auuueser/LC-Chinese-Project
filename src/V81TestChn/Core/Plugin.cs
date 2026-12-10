using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace V81TestChn;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency("TerminalFormatter", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.rune580.LethalCompanyInputUtils", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ChuxiaFixes", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("gafoneo.quicksell", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("ainavt.lc.lethalconfig", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("Zaggy1024.OpenBodyCams", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("LCBetterSaves", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.example.Advancedfeatures", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("FlipMods.TooManyEmotes", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("me.swipez.melonloader.morecompany", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("uk.1a3.lobbyimprovements", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("PXC.ShipLootPlus", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "Aueser.LCChineseProject";
    public const string PluginName = "V81 TEST CHN";
    public const string PluginVersion = "3.4.1";

    internal static ManualLogSource Log = null!;

    private readonly Harmony _harmony = new(PluginGuid);
    private static int _translationHits;
    private static bool _isShuttingDown;
    private static bool _cleanupInProgress;
    private static bool _runtimeShutDown;
    private static ConfigEntry<bool>? _logRuntimeLocalizationEvents;
    private static bool _logRuntimeLocalizationEventsFast;
    private ConfigFile? _runtimeConfig;
    private bool _cleanupCompleted;

    internal static bool IsRuntimeShuttingDown => _cleanupInProgress || _runtimeShutDown;
    internal static bool RuntimeLocalizationLogsEnabled => _logRuntimeLocalizationEventsFast;

    private void Awake()
    {
        Log = Logger;
        _runtimeShutDown = false;
        _cleanupInProgress = false;
        var runtimeConfig = CreateRuntimeConfig();
        _logRuntimeLocalizationEvents = runtimeConfig.Bind(
            ConfigSections.DiagnosticsGeneral,
            "LogRuntimeLocalizationEvents",
            false,
            "启用运行时汉化事件的详细汇报日志。默认关闭，避免游戏过程中产生大量日志和 IO。");
        _logRuntimeLocalizationEventsFast = _logRuntimeLocalizationEvents.Value;
        InputUtilsKeybindLocalizationService.DiagnosticsEnabled = runtimeConfig.Bind(
            ConfigSections.DiagnosticsGeneral,
            "EnableInputUtilsDiagnostics",
            false,
            "仅排查重新映射控制页面的键位显示时开启，重启生效。记录首次字体与实际绘制样本；默认关闭，同时停用网格取样与诊断日志，保留键位保护和字体修复。").Value;
        DontDestroyOnLoad(gameObject);
        Application.quitting += OnUnityQuitting;

        var pluginDir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? Paths.PluginPath;
        TryInitialize(nameof(LocaleService), () => { LocaleService.Initialize(runtimeConfig); });
        TryInitialize("StartupSplashLocalizationService", () => { StartupSplashLocalizationService.Initialize(this, pluginDir, runtimeConfig); });
        TryInitialize("ItemTextureSettings", () => ItemTextureSettings.Initialize(pluginDir, runtimeConfig));
        TryInitialize("TerminalFormatter", TerminalFormatterCompatibility.Initialize);
        TryInitialize(nameof(RuntimePerformanceSettings), () => { RuntimePerformanceSettings.Initialize(runtimeConfig); });
        TryInitialize(nameof(TranslationGuard), () => { TranslationGuard.Initialize(runtimeConfig); });
        TryInitialize(nameof(TextPatches), () => { TextPatches.Initialize(runtimeConfig); });
        TryInitialize(nameof(MenuRuntimeHost), () => { MenuRuntimeHost.Initialize(); });
        TryInitialize("CustomLocalizationExtensionService", () => { CustomLocalizationExtensionService.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("ItemIdentityCompatibilityService", () => { ItemIdentityCompatibilityService.Initialize(); });
        try
        {
            TranslationService.Initialize(runtimeConfig);
            TranslationService.Load(pluginDir);
        }
        catch (Exception ex)
        {
            Logger.LogError($"TranslationService.Load failed: {ex.GetType().Name}: {ex.Message}");
        }

        TryInitialize("AutomaticTranslationService", () => { AutomaticTranslationService.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("RuntimeTextCollector", () => { RuntimeTextCollector.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("EnvironmentTextureLocalizationService", () => { EnvironmentTextureLocalizationService.Initialize(pluginDir); });
        TryInitialize("ChatEmojiSpriteService", () => { ChatEmojiSpriteService.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("CompanySubtitleService", () => { CompanySubtitleService.Initialize(runtimeConfig); });
        TryInitialize("HandsFullLayoutService", () => { HandsFullLayoutService.Initialize(runtimeConfig); });
        TryInitialize("MapScreenLocalizationService", () => { MapScreenLocalizationService.Initialize(runtimeConfig); });

        var existingPatchCount = CountOwnHarmonyPatches();
        var manualPatchCount = 0;
        if (existingPatchCount > 0)
        {
            Logger.LogWarning($"Manual patch install skipped; {existingPatchCount} Harmony patches are already owned by {PluginGuid}.");
        }
        else
        {
            manualPatchCount = TextPatches.Install(_harmony);
        }

        if (manualPatchCount == 0 && existingPatchCount == 0)
        {
            Logger.LogWarning("Manual patch count is 0; global text hooks are not installed.");
        }

        // Diagnostics share our Harmony owner: install only after the main
        // duplicate-install guard has checked and installed localization hooks.
        TryInitialize("QuickMenuTimingService", () => QuickMenuTimingService.Initialize(runtimeConfig, _harmony));
        TryInitialize("SpeechPackManagerService", () => SpeechPackManagerService.Initialize(pluginDir, runtimeConfig));
        TryInitialize("SpeechInputService", () => SpeechInputService.Initialize(pluginDir, runtimeConfig, _harmony));
        TryInitialize("TerminalCommandLocalizationService", () => { TerminalCommandLocalizationService.Initialize(runtimeConfig); });
        TryInitialize("FontSelectionService", () => { FontSelectionService.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("FontFallbackService", () => { FontFallbackService.TryLoadFontAsset(pluginDir); });
        TryInitialize("FontFallbackAuditService", () => { FontFallbackAuditService.Initialize(runtimeConfig); });
        TryInitialize("AlertTextureReplacementService", () => { AlertTextureReplacementService.Initialize(pluginDir); });
        TryInitialize("RadiationWarningAuditService", () => { RadiationWarningAuditService.Initialize(runtimeConfig); });
        TryInitialize("RadiationWarningPlaybackService", () => { RadiationWarningPlaybackService.Initialize(pluginDir, runtimeConfig); });
        TryInitialize("EndGameLocalizationService", () => { EndGameLocalizationService.Initialize(pluginDir); });
        TryInitialize("TargetedUiTranslator", () => { TargetedUiTranslator.Initialize(); });

        // Verbose runtime marker; keep code available for future diagnostics without adding startup log noise.
        // Logger.LogInfo($"Runtime marker: lean-hooks-v72-warning-graft; fontCompatibility=primary-fallback-only; fontAssetAwake=minimal-restored; fallback=relay-only-plus-whitelist; relaySync=hud-start-plus-color-sync-plus-exact-path-watcher; fixedSceneLabels=relay-scene-watcher-plus-exact-text; translationCfg=first-source-wins-no-command-alias-cfg-terminal-zhCN-skipped; translationRegexSafety=known-slow-cfg-fastpath; hostStageMarkers=enabled; roomCreateProbe=diagnostics-suppressed; systemOnlineMode=original-tmp-exact-path-only; terminalInput=untranslated-safe; terminalUiRootTranslation=disabled; terminalLoadNewNodeFallback=disabled; terminalInputFieldGlobalTmpHooks=disabled; terminalOutput=body-cn-command-pages-bilingual-full-structured-safe; endgameLocalization=original-image-sprite-replacement-clean-reference-textures-plus-statsboxes-candidate-fix; spectateDeadLocalization=early-hooked; warningTextureLocalization=animator-following-sprite-substitution; manualPatchCount={manualPatchCount}; harmonyPatchedMethods={CountOwnHarmonyPatches()}");
        Logger.LogInfo($"{PluginName} loaded. Entries: {TranslationService.EntryCount}; manualPatchCount={manualPatchCount}; harmonyPatchedMethods={CountOwnHarmonyPatches()}");
    }

    private void Start()
    {
        if (!IsRuntimeShuttingDown)
            TryInitialize("InputUtilsCompatibility", () => TextPatches.RefreshInputUtilsCompatibility(_harmony));
    }

    private ConfigFile CreateRuntimeConfig()
    {
        _runtimeConfig = Config;
        return _runtimeConfig;
    }

    private void OnApplicationQuit()
    {
        _isShuttingDown = true;
        Log.LogInfo("Plugin OnApplicationQuit");
        CleanupPlugin();
    }

    private void OnDestroy()
    {
        Log.LogInfo($"Plugin OnDestroy; shuttingDown={_isShuttingDown}");
        if (!_isShuttingDown && Application.isPlaying)
        {
            Log.LogWarning("Preserving Harmony patches after early OnDestroy because the application is still running.");
            return;
        }

        CleanupPlugin();
    }

    private void OnUnityQuitting()
    {
        _isShuttingDown = true;
        Log.LogInfo("Plugin Application.quitting");
        CleanupPlugin();
    }

    private void CleanupPlugin()
    {
        if (_cleanupCompleted)
        {
            return;
        }

        _cleanupCompleted = true;
        Application.quitting -= OnUnityQuitting;
        _cleanupInProgress = true;
        _runtimeShutDown = true;
        TryCleanup("SpeechPackPromptUiService.Shutdown", SpeechPackPromptUiService.Shutdown);
        TryCleanup("MainMenuLocaleSwitcherUiService.Shutdown", MainMenuLocaleSwitcherUiService.Shutdown);
        TryCleanup("SpeechPackManagerService.Shutdown", SpeechPackManagerService.Shutdown);
        TryCleanup("SpeechInputService.Shutdown", SpeechInputService.Shutdown);
        TryCleanup("ChatImeService.Clear", ChatImeService.Clear);
        TryCleanup("MenuRuntimeHost.Shutdown", MenuRuntimeHost.Shutdown);
        TryCleanup("Harmony.UnpatchSelf", _harmony.UnpatchSelf);
        TryCleanup("OriginalResourceStateService.RestoreAll", () => { OriginalResourceStateService.RestoreAll(); });
        TryCleanup("ItemIdentityCompatibilityService.Shutdown", () => { ItemIdentityCompatibilityService.Shutdown(); });
        TryCleanup("TextPatches.Clear", () => { TextPatches.Clear(); });
        TryCleanup("TranslationGuard.Clear", () => { TranslationGuard.Clear(); });
        TryCleanup("TargetedUiTranslator.Shutdown", () => { TargetedUiTranslator.Shutdown(); });
        TryCleanup("TranslationService.ClearCaches", () => { TranslationService.ClearCaches(); });
        TryCleanup("CustomLocalizationExtensionService.Shutdown", () => { CustomLocalizationExtensionService.Shutdown(); });
        TryCleanup("CompanySubtitleService.Shutdown", () => { CompanySubtitleService.Shutdown(); });
        TryCleanup("HandsFullLayoutService.Shutdown", HandsFullLayoutService.Shutdown);
        TryCleanup("MapScreenLocalizationService.Shutdown", MapScreenLocalizationService.Shutdown);
        TryCleanup("ChatEmojiSpriteService.Shutdown", () => { ChatEmojiSpriteService.Shutdown(); });
        TryCleanup("FontFallbackAuditService.Shutdown", () => { FontFallbackAuditService.Shutdown(); });
        TryCleanup("TerminalCommandLocalizationService.Shutdown", () => { TerminalCommandLocalizationService.Shutdown(); });
        TryCleanup("FontSelectionService.Shutdown", () => { FontSelectionService.Shutdown(); });
        TryCleanup("InputUtils.ReleasePreparedTemplates", InputUtilsKeybindLocalizationService.ReleasePreparedTemplates);
        TryCleanup("FontFallbackService.Shutdown", () => { FontFallbackService.Shutdown(); });
        TryCleanup("ItemTextureSettings.Shutdown", ItemTextureSettings.Shutdown);
        TryCleanup("StartupSplashLocalizationService.Shutdown", () => { StartupSplashLocalizationService.Shutdown(); });
        TryCleanup("EnvironmentTextureLocalizationService.Shutdown", () => { EnvironmentTextureLocalizationService.Shutdown(); });
        TryCleanup("SpiderSafeModeLocalizationService.Shutdown", () => { SpiderSafeModeLocalizationService.Shutdown(); });
        TryCleanup("AlertTextureReplacementService.Shutdown", () => { AlertTextureReplacementService.Shutdown(); });
        TryCleanup("RadiationWarningAuditService.Shutdown", () => { RadiationWarningAuditService.Shutdown(); });
        TryCleanup("RadiationWarningPlaybackService.Shutdown", () => { RadiationWarningPlaybackService.Shutdown(); });
        TryCleanup("EndGameLocalizationService.Shutdown", () => { EndGameLocalizationService.Shutdown(); });
        TryCleanup("RuntimeTextCollector.Shutdown", () => { RuntimeTextCollector.Shutdown(); });
        TryCleanup("AutomaticTranslationService.Shutdown", () => { AutomaticTranslationService.Shutdown(); });
        TryCleanup(nameof(LocaleService), LocaleService.Shutdown);
        _cleanupInProgress = false;
    }

    private static void TryInitialize(string name, Action initialize)
    {
        try
        {
            initialize();
        }
        catch (Exception ex)
        {
            Log.LogError($"{name} initialization failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    internal static void TryCleanup(string name, Action cleanup)
    {
        try
        {
            cleanup();
        }
        catch (Exception ex)
        {
            Log.LogWarning($"{name} cleanup failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    internal static void ReportTranslationHit()
    {
        _translationHits++;
    }

    internal static void LogRuntimeLocalizationEvent(string message)
    {
        if (_logRuntimeLocalizationEventsFast && !string.IsNullOrWhiteSpace(message))
        {
            Log.LogInfo(message);
        }
    }

    internal static void LogTargetedTranslation(string reason, int translated, int seen)
    {
        if (reason == "HUDManager.UpdateScanNodes")
        {
            // High-frequency scanner refresh log; keep this exact log available for future diagnostics.
            // Log.LogInfo($"Targeted translation {reason}: {translated}/{seen}, totalHits={_translationHits}, untranslated={RuntimeTextCollector.Count}");
            return;
        }

        // Low-value summary log; keep code available for future diagnostics without flooding LogOutput.log.
        // Log.LogInfo($"Targeted translation {reason}: {translated}/{seen}, totalHits={_translationHits}, untranslated={RuntimeTextCollector.Count}");
    }

    internal static void LogPatchEntry(string reason)
    {
        // Low-value patch-entry log; keep code available for future diagnostics without flooding LogOutput.log.
        // Log.LogInfo($"Patch entry {reason}");
    }

    private static int CountOwnHarmonyPatches()
    {
        return Harmony.GetAllPatchedMethods()
            .Count(method => Harmony.GetPatchInfo(method)?.Owners.Contains(PluginGuid) == true);
    }
}

