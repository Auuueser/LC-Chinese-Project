using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

// The native Animator owns sprite selection, geometry, color and timing. Only
// the texture returned to the existing Image/CanvasRenderer is localized.
internal static class RadiationWarningPlaybackService
{
    private const string WarningRootPathSuffix = "IngamePlayerHUD/SpecialHUDGraphics/RadiationIncrease";
    private const int NativeWidth = 808;
    private const int NativeHeight = 336;
    private const int NativeTextureCacheLimit = 8;
    private const long MaxTextureBytes = 8L * 1024L * 1024L;
    private static readonly Dictionary<string, string> FrameFiles = new(StringComparer.Ordinal)
    {
        ["RedUIPanelGlitchBWarningRadiation"] = "RedUIPanelGlitchBWarningRadiation [FFCC97E055-2C688E6DC8].png",
        ["RedUIPanelGlitchBWarningRadiationB"] = "RedUIPanelGlitchBWarningRadiationB [7D4ED37952-95F686DE01].png",
        ["RedUIPanelGlitchBWarningRadiationC"] = "RedUIPanelGlitchBWarningRadiationC [7FBAA1AA30-9E2C036778].png",
        ["RedUIPanelGlitchBWarningRadiationD"] = "RedUIPanelGlitchBWarningRadiationD [4877939F7B-47E20481B0].png",
    };
    private static readonly Dictionary<string, Texture2D> LocalizedTextures = new(StringComparer.Ordinal);
    private static readonly Dictionary<Texture, Texture2D?> NativeTextureCache = new();
    private static ConfigEntry<bool>? _enabled;
    private static Image? _panelImage;
    private static string _pluginDir = string.Empty;
    private static bool _ready;

    public static void Initialize(string pluginDir, ConfigFile config)
    {
        Shutdown();
        _pluginDir = pluginDir;
        _enabled = config.Bind(ConfigSections.RadiationWarning, "Enabled", true,
            "汉化核心装置拔出后的辐射警告贴图，沿用原版动画、闪烁、透明度和位置。");
        LoadAllFrames(pluginDir);
        LocaleService.LocaleChanged -= OnLocaleChanged;
        LocaleService.LocaleChanged += OnLocaleChanged;
    }

    private static void LoadAllFrames(string pluginDir)
    {
        foreach (var entry in FrameFiles)
        {
            var texture = LoadTexture(LocaleService.ResolveTexturePath(pluginDir, entry.Value));
            if (texture != null) LocalizedTextures.Add(entry.Key, texture);
        }
        _ready = LocalizedTextures.Count == FrameFiles.Count;
        if (!_ready)
            Plugin.Log.LogWarning("Radiation warning textures are incomplete; preserving native rendering.");
    }

    private static void OnLocaleChanged(LocalizationLocale _)
    {
        if (string.IsNullOrWhiteSpace(_pluginDir)) return;
        NativeTextureCache.Clear();
        // Unity releases these at the end of the frame, after the live Image
        // has been marked dirty and can pick up its new frame from the getter.
        foreach (var texture in LocalizedTextures.Values)
            if (texture != null) UnityEngine.Object.Destroy(texture);
        LocalizedTextures.Clear();
        LoadAllFrames(_pluginDir);
        if (_panelImage != null) _panelImage.SetMaterialDirty();
    }

    public static void ResetForHudLifecycle(HUDManager hudManager, string stage)
    {
        var previousPanel = _panelImage;
        _panelImage = null;
        NativeTextureCache.Clear();
        if (previousPanel != null) previousPanel.SetMaterialDirty();
        AttachPanel(hudManager);
    }

    public static void OnRadiationWarningTriggered(HUDManager hudManager, string stage)
    {
        // Also covers HUDs that create their warning subtree after HUDManager.Start.
        // No duration, coroutine, sprite override or animation restart is needed.
        AttachPanel(hudManager);
    }

    internal static void LocalizeMainTexture(Image image, ref Texture texture)
    {
        // Every other Image exits after a managed reference comparison. There is
        // no name lookup, scene traversal, file IO or allocation on that path.
        if (!ReferenceEquals(image, _panelImage) || !_ready || _enabled?.Value != true || image == null)
            return;
        // Respect another UI owner's explicit override or already replaced result.
        // Reading the raw field avoids overrideSprite's fallback-to-sprite getter.
        if (texture == null || image.m_OverrideSprite != null || image.sprite == null ||
            !ReferenceEquals(image.sprite.texture, texture)) return;

        if (!NativeTextureCache.TryGetValue(texture, out var localized))
        {
            if (NativeTextureCache.Count >= NativeTextureCacheLimit) NativeTextureCache.Clear();
            // Identical dimensions preserve the original sprite's UVs, including
            // the trimmed last frame. Textless or custom frames stay native.
            if (texture.width == NativeWidth && texture.height == NativeHeight)
                LocalizedTextures.TryGetValue(texture.name, out localized);
            NativeTextureCache.Add(texture, localized);
        }
        if (localized != null) texture = localized;
    }

    public static void Shutdown()
    {
        LocaleService.LocaleChanged -= OnLocaleChanged;
        var panel = _panelImage;
        _panelImage = null;
        _pluginDir = string.Empty;
        _ready = false;
        _enabled = null;
        NativeTextureCache.Clear();
        if (panel != null) panel.SetMaterialDirty();
        foreach (var texture in LocalizedTextures.Values)
            if (texture != null) UnityEngine.Object.Destroy(texture);
        LocalizedTextures.Clear();
    }

    private static void AttachPanel(HUDManager hudManager)
    {
        if (hudManager == null) return;
        var root = hudManager.radiationGraphicAnimator?.transform;
        if (!HasExpectedRootPath(root)) return;
        var panel = root!.Find("Panel")?.GetComponent<Image>();
        if (ReferenceEquals(panel, _panelImage)) return;
        var previousPanel = _panelImage;
        _panelImage = panel;
        NativeTextureCache.Clear();
        if (previousPanel != null) previousPanel.SetMaterialDirty();
        if (panel != null) panel.SetMaterialDirty();
    }

    private static bool HasExpectedRootPath(Transform? root)
    {
        if (root == null) return false;
        var path = root.name;
        for (var current = root.parent; current != null; current = current.parent)
            path = current.name + "/" + path;
        return path.EndsWith(WarningRootPathSuffix, StringComparison.Ordinal);
    }

    private static Texture2D? LoadTexture(string path)
    {
        Texture2D? texture = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxTextureBytes) return null;
            var data = File.ReadAllBytes(path);
            // Reject unexpected sizes before decoding. These are fixed native UI
            // frames, not arbitrary full-screen images or sprite atlases.
            if (!HasExpectedPngDimensions(data)) return null;
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, data, true) ||
                texture.width != NativeWidth || texture.height != NativeHeight)
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            texture.name = Path.GetFileNameWithoutExtension(path);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }
        catch (Exception ex)
        {
            if (texture != null) UnityEngine.Object.Destroy(texture);
            Plugin.Log.LogWarning($"Radiation warning texture load failed: {Path.GetFileName(path)}; {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static bool HasExpectedPngDimensions(byte[] data) =>
        data.Length >= 24 && data[0] == 137 && data[1] == 80 && data[2] == 78 && data[3] == 71 &&
        data[4] == 13 && data[5] == 10 && data[6] == 26 && data[7] == 10 &&
        data[12] == 73 && data[13] == 72 && data[14] == 68 && data[15] == 82 &&
        data[16] == 0 && data[17] == 0 && data[18] == 3 && data[19] == 40 &&
        data[20] == 0 && data[21] == 0 && data[22] == 1 && data[23] == 80;
}
