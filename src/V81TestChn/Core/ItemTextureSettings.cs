using BepInEx.Configuration;
using UnityEngine.SceneManagement;

namespace V81TestChn;

internal static class ItemTextureSettings
{
    private static ConfigEntry<bool>? _entry;
    private static string _pluginDir = string.Empty;
    internal static bool Enabled { get; private set; } = true;
    private static bool _inMainMenu;
    internal static bool IsMainMenu() => _inMainMenu;

    internal static void Initialize(string pluginDir, ConfigFile config)
    {
        _pluginDir = pluginDir;
        _entry = config.Bind("04 资源 - 物品贴图", "EnableLocalizedItemTextures", true,
            "汉化可拾取物品、便签和操作手册的贴图。请在游戏主菜单修改，下次进入房间时生效。");
        _inMainMenu = SceneManager.GetActiveScene().name == "MainMenu";
        Enabled = _entry.Value;
        if (Enabled) InitializeManuals();
        SceneManager.activeSceneChanged += OnSceneChanged;
        LiveConfigRegistration.RegisterMainMenuBool(_entry, "物品贴图汉化", IsMainMenu,
            "请返回游戏主菜单修改物品贴图。");
    }

    private static void OnSceneChanged(Scene previous, Scene current) => EnterScene(current.name);

    private static void EnterScene(string name)
    {
        // A single-scene load may already have unloaded the previous scene's handle.
        bool wasInMenu = _inMainMenu;
        _inMainMenu = name == "MainMenu";
        if ((!wasInMenu && !_inMainMenu) || _entry == null || Enabled == _entry.Value) return;
        Enabled = _entry.Value;
        if (Enabled) InitializeManuals();
        else ReleaseManuals();
        EnvironmentTextureLocalizationService.RefreshItemTextures();
    }

    private static void InitializeManuals()
    {
        ClipboardManualLocalizationService.Initialize(_pluginDir);
        StickyNoteLocalizationService.Initialize(_pluginDir);
    }

    private static void ReleaseManuals()
    {
        ClipboardManualLocalizationService.Shutdown();
        StickyNoteLocalizationService.Shutdown();
    }

    internal static void Shutdown()
    {
        SceneManager.activeSceneChanged -= OnSceneChanged;
        ReleaseManuals();
        _entry = null;
        _inMainMenu = false;
        _pluginDir = string.Empty;
    }
}
