using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

namespace V81TestChn;

// Physical key labels keep the typography serialized by their original prefab.
// Capture before cloning so a later callback cannot become the "original" font.
internal static class NativeKeyFontService
{
    private sealed class PreparedFont
    {
        internal readonly Dictionary<uint, TMP_Character> NativeAscii;
        internal PreparedFont(Dictionary<uint, TMP_Character> nativeAscii) => NativeAscii = nativeAscii;
    }
    private sealed class Typography
    {
        internal readonly TMP_FontAsset? Font;
        internal readonly Material? Material;
        internal readonly float FontSize;
        internal readonly bool AutoSizing;
        internal bool Restoring;
        internal bool RenderReported;
        internal bool RenderAnomalyReported;

        internal Typography(TMP_FontAsset? font, Material? material, float fontSize, bool autoSizing)
        {
            Font = font;
            Material = material;
            FontSize = fontSize;
            AutoSizing = autoSizing;
        }
    }

    private static ConditionalWeakTable<TMP_FontAsset, PreparedFont> Prepared = new();
    private static ConditionalWeakTable<TMP_Text, Typography> Typographies = new();

    internal static void RegisterTemplate(TMP_Text? text)
    {
        if (text == null || text.font == null) return;
        var marker = text.GetComponent<NativeKeyTypographyMarker>();
        if (marker == null) marker = text.gameObject.AddComponent<NativeKeyTypographyMarker>();
        if (!ReferenceEquals(marker.Target, text))
        {
            marker.Target = text;
            marker.OriginalFont = text.font;
            marker.OriginalMaterial = text.fontSharedMaterial;
            marker.OriginalFontSize = text.fontSize;
            marker.OriginalAutoSizing = text.enableAutoSizing;
        }
        Capture(text);
    }

    internal static void Capture(TMP_Text? text)
    {
        if (text == null) return;
        UiTextRoleRegistry.PreservePhysicalKey(text);
        var captured = Typographies.TryGetValue(text, out _);
        if (!captured && text.font == null)
        {
            var marker = text.GetComponent<NativeKeyTypographyMarker>();
            if (marker == null || !ReferenceEquals(marker.Target, text) || marker.OriginalFont == null) return;
        }
        var typography = Typographies.GetValue(text, CaptureTypography);
        Prepare(typography.Font);
        if (!captured) InputUtilsKeybindLocalizationService.TrackPhysicalBindingLabel(text);
    }

    private static Typography CaptureTypography(TMP_Text text)
    {
        var marker = text.GetComponent<NativeKeyTypographyMarker>();
        return marker != null && ReferenceEquals(marker.Target, text)
            ? new Typography(marker.OriginalFont, marker.OriginalMaterial, marker.OriginalFontSize, marker.OriginalAutoSizing)
            : new Typography(text.font, text.fontSharedMaterial, text.fontSize, text.enableAutoSizing);
    }

    internal static bool Protect(TMP_Text? text)
    {
        if (text == null) return false;
        if (!UiTextRoleRegistry.IsPhysicalKey(text))
        {
            var marker = text.GetComponent<NativeKeyTypographyMarker>();
            if (marker == null || !ReferenceEquals(marker.Target, text)) return false;
        }
        Capture(text);
        Restore(text);
        return true;
    }

    internal static bool TryGetTypography(TMP_Text? text, out TMP_FontAsset? font,
        out Material? material, out float fontSize)
    {
        font = null;
        material = null;
        fontSize = 0;
        if (text == null) return false;
        if (!UiTextRoleRegistry.IsPhysicalKey(text))
        {
            var marker = text.GetComponent<NativeKeyTypographyMarker>();
            if (marker == null || !ReferenceEquals(marker.Target, text)) return false;
            Capture(text);
        }
        if (!Typographies.TryGetValue(text, out var typography))
        {
            Capture(text);
            if (!Typographies.TryGetValue(text, out typography)) return false;
        }
        font = typography.Font;
        material = typography.Material;
        fontSize = typography.FontSize;
        return true;
    }

    internal static void Restore(TMP_Text? text)
    {
        if (!TryGetTypography(text, out var font, out var material, out var fontSize) ||
            font == null || text == null) return;
        if (!Typographies.TryGetValue(text, out var typography) || typography.Restoring) return;
        // Set only changed values. These are the same public TMP properties as the
        // original control; stencil materials and controller glyph Images stay owned by TMP/InputUtils.
        typography.Restoring = true;
        try
        {
            if (!ReferenceEquals(text.font, font)) text.font = font;
            if (material != null && !ReferenceEquals(text.fontSharedMaterial, material)) text.fontSharedMaterial = material;
            // TMP changes fontSize while fitting this label. Writing the fitted
            // result back also overwrites fontSizeBase and dirties layout again.
            if (!typography.AutoSizing && text.fontSize != fontSize) text.fontSize = fontSize;
        }
        finally { typography.Restoring = false; }
    }

    internal static void Release(TMP_Text? text)
    {
        if (text == null) return;
        Typographies.Remove(text);
        var marker = text.GetComponent<NativeKeyTypographyMarker>();
        // Invalidate immediately; relying on delayed Object.Destroy would protect
        // a reused non-key label until the end of the frame.
        if (marker != null && ReferenceEquals(marker.Target, text)) marker.Target = null;
    }

    internal static void Prepare(TMP_FontAsset? font)
    {
        if (font != null) Prepared.GetValue(font, PrepareOnce);
    }

    // The final TMP parser must not inherit a fallback inserted into the shared
    // font lookup after LoadUi. Resolve owned ASCII from the serialized snapshot.
    // Unregistered labels and non-ASCII never bypass TMP's normal resolution.
    internal static bool TryResolveNativeAscii(TMP_Text text, uint unicode, out TMP_Character? character)
    {
        character = null;
        return unicode is >= 32 and <= 126 && text is not null &&
            Typographies.TryGetValue(text, out var typography) && typography.Font is not null &&
            Prepared.TryGetValue(typography.Font, out var prepared) &&
            prepared.NativeAscii.TryGetValue(unicode, out character);
    }

    internal static void PrepareActualRender(TMP_Text text)
    {
        if (!Typographies.TryGetValue(text, out var typography) || typography.Font == null) return;
        var changed = !ReferenceEquals(text.font, typography.Font) ||
            (typography.Material != null && !ReferenceEquals(text.fontSharedMaterial, typography.Material));
        Restore(text);
        if (changed) text.havePropertiesChanged = true;
    }

    internal static void ReportActualRender(TMP_Text text)
    {
        if (!InputUtilsKeybindLocalizationService.DiagnosticsEnabled) return;
        if (!Typographies.TryGetValue(text, out var typography) || typography.RenderAnomalyReported || typography.Font == null) return;
        var info = text.textInfo;
        var source = text.text;
        if (string.IsNullOrEmpty(source) || info == null || info.characterCount != source.Length ||
            info.characterInfo.Length < source.Length) return;
        // LoadUi may expose a previous placeholder's textInfo. Report only a
        // completed mesh whose characters actually agree with the current key.
        var owned = true;
        for (var i = 0; i < source.Length; i++)
        {
            var actual = info.characterInfo[i];
            if (actual.character != source[i]) return;
            if (source[i] is >= ' ' and <= '~' &&
                TryResolveNativeAscii(text, source[i], out var expected) &&
                !ReferenceEquals(actual.textElement, expected)) owned = false;
        }
        var foreignAtlas = HasForeignRendererAtlas(text, typography.Font);
        var anomaly = !owned || foreignAtlas || !ReferenceEquals(text.font, typography.Font);
        if (typography.RenderReported && !anomaly) return;
        typography.RenderReported = true;
        typography.RenderAnomalyReported = anomaly;
        InputUtilsKeybindLocalizationService.ReportFinalKeyRender(text, typography.Font,
            info.characterInfo[0].fontAsset, owned, foreignAtlas, anomaly);
    }

    // LoadUi has already run the upstream layout pass. Inspect each new page
    // once, including the actual rendered glyphs rather than just text.font.
    internal static void CheckFirstRenderedKeys(IReadOnlyList<TMP_Text> registeredLabels)
    {
        var fonts = new HashSet<TMP_FontAsset>();
        var changedFonts = new HashSet<TMP_FontAsset>();
        var labels = 0;
        var glyphMismatches = 0;
        var materialMismatches = 0;
        var refreshed = 0;
        var unresolved = 0;
        var unrendered = 0;
        var samples = InputUtilsKeybindLocalizationService.DiagnosticsEnabled ? new List<string>(4) : null;
        foreach (var text in registeredLabels)
        {
            if (!UiTextRoleRegistry.IsPhysicalKey(text) ||
                !TryGetTypography(text, out var font, out _, out _) || font == null) continue;
            labels++;
            Restore(text);
            // The shared asset may have been used by translated captions since
            // startup preparation. Refresh only its serialized native ASCII.
            if (fonts.Add(font) && RestoreNativeAscii(font, font.characterTable, font.characterLookupTable) > 0)
                changedFonts.Add(font);
            var info = text.textInfo;
            if (samples != null && samples.Count < 4 && !string.IsNullOrEmpty(text.text))
            {
                var glyphFont = info != null && info.characterCount > 0 && info.characterInfo.Length > 0
                    ? info.characterInfo[0].fontAsset?.name : "pending";
                var key = text.text.Length <= 16 ? text.text : text.text.Substring(0, 16);
                samples.Add($"{key}:font={font.name},glyph={glyphFont},size={text.fontSize:0.##}");
            }
            if (info == null || info.characterCount == 0) unrendered++;
            var wrongGlyph = info != null && HasForeignAsciiGlyph(info.characterInfo, info.characterCount, font);
            var wrongMaterial = HasForeignRendererAtlas(text, font);
            if (wrongGlyph) glyphMismatches++;
            if (wrongMaterial) materialMismatches++;
            if (string.IsNullOrEmpty(text.text) || (!wrongGlyph && !wrongMaterial && !changedFonts.Contains(font))) continue;
            // No full page rebuild or Canvas.ForceUpdateCanvases. Reparse only
            // the affected physical label, once for this newly built container.
            text.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: true);
            refreshed++;
            info = text.textInfo;
            if ((info != null && HasForeignAsciiGlyph(info.characterInfo, info.characterCount, font)) ||
                HasForeignRendererAtlas(text, font)) unresolved++;
        }
        if (samples != null)
            Plugin.Log.LogInfo($"InputUtils first-open key typography: labels={labels}; nativeFonts={fonts.Count}; " +
                $"glyphMismatches={glyphMismatches}; materialMismatches={materialMismatches}; " +
                $"refreshed={refreshed}; unresolved={unresolved}; unrendered={unrendered}; samples=[{string.Join("; ", samples)}]");
    }

    internal static bool HasForeignAsciiGlyph(TMP_CharacterInfo[]? characters, int count, TMP_FontAsset expected)
    {
        if (characters == null || count <= 0) return false;
        for (var i = 0; i < Math.Min(count, characters.Length); i++)
        {
            var character = characters[i];
            if (character.isVisible && character.character >= 32 && character.character <= 126 &&
                character.fontAsset is not null && !ReferenceEquals(character.fontAsset, expected)) return true;
        }
        return false;
    }

    private static bool HasForeignRendererAtlas(TMP_Text text, TMP_FontAsset font)
    {
        // Missing or not-yet-rendered materials are not proof of a replacement.
        // Stencil instances with the same atlas remain entirely TMP-owned.
        if (text is not TextMeshProUGUI ui || ui.canvasRenderer == null || ui.canvasRenderer.materialCount == 0)
            return false;
        var material = ui.canvasRenderer.GetMaterial(0);
        if (material == null || !material.HasProperty("_MainTex")) return false;
        var texture = material.GetTexture("_MainTex");
        var atlas = font.atlasTexture;
        return texture != null && atlas != null && texture != atlas;
    }

    private static PreparedFont PrepareOnce(TMP_FontAsset font)
    {
        var nativeAscii = new Dictionary<uint, TMP_Character>(95);
        try
        {
            // This getter initializes TMP's serialized glyph definitions once.
            var lookup = font.characterLookupTable;
            RestoreNativeAscii(font, font.characterTable, lookup);
            foreach (var character in font.characterTable)
                if (character != null && character.unicode is >= 32 and <= 126 && ReferenceEquals(character.textAsset, font))
                    nativeAscii[character.unicode] = character;
        }
        catch (Exception ex)
        {
            Plugin.LogRuntimeLocalizationEvent($"Native key font preparation skipped: {ex.Message}");
        }
        return new PreparedFont(nativeAscii);
    }

    internal static int RestoreNativeAscii(TMP_FontAsset owner, IReadOnlyList<TMP_Character> characters,
        Dictionary<uint, TMP_Character> lookup)
    {
        var changed = 0;
        for (var i = 0; i < characters.Count; i++)
        {
            var character = characters[i];
            if (character == null || character.unicode < 32 || character.unicode > 126 ||
                !ReferenceEquals(character.textAsset, owner)) continue;
            if (lookup.TryGetValue(character.unicode, out var cached) && ReferenceEquals(cached, character)) continue;
            lookup[character.unicode] = character;
            changed++;
        }
        return changed;
    }

    internal static void Clear()
    {
        Prepared = new();
        Typographies = new();
    }
}
