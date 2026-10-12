using TMPro;
using UnityEngine;

namespace V81TestChn;

internal static partial class TextPatches
{
    private static bool NativeKeyTmpGetTextElementPrefix(TMP_Text __instance, uint __0,
        ref bool __4, ref TMP_TextElement __result)
    {
        if (Plugin.IsRuntimeShuttingDown || !NativeKeyFontService.TryResolveNativeAscii(__instance, __0, out var character)) return true;
        __4 = false;
        __result = character!;
        return false;
    }

    private static void NativeKeyTmpBeforeRenderPrefix(TextMeshProUGUI __instance)
    {
        if (!Plugin.IsRuntimeShuttingDown) NativeKeyFontService.PrepareActualRender(__instance);
    }

    private static void NativeKeyTmpMeshGeneratedPostfix(TextMeshProUGUI __instance)
    {
        if (!Plugin.IsRuntimeShuttingDown) NativeKeyFontService.ReportActualRender(__instance);
    }

    // A cloned binding label is enabled before RebindItem.SetBind / SetKey.
    // Its serialized marker supplies the original typography before TMP loads it.
    private static void NativeKeyTmpInitializePrefix(TextMeshProUGUI __instance)
    {
        if (!Plugin.IsRuntimeShuttingDown) NativeKeyFontService.Protect(__instance);
    }

    private static void NativeKeyTmpOnEnablePostfix(TextMeshProUGUI __instance)
    {
        if (!Plugin.IsRuntimeShuttingDown) NativeKeyFontService.Restore(__instance);
    }

    private static void NativeKeyTmpFontSetterPrefix(TMP_Text __instance, ref TMP_FontAsset value)
    {
        if (!Plugin.IsRuntimeShuttingDown &&
            NativeKeyFontService.TryGetTypography(__instance, out var font, out _, out _) && font != null)
            value = font;
    }

    private static void NativeKeyTmpMaterialSetterPrefix(TMP_Text __instance, ref Material value)
    {
        if (!Plugin.IsRuntimeShuttingDown &&
            NativeKeyFontService.TryGetTypography(__instance, out _, out var material, out _) && material != null)
            value = material;
    }

    private static bool TryHandleInputUtilsTextWrite(TMP_Text text, ref string value)
    {
        if (InputUtilsKeybindLocalizationService.ShouldPreservePhysicalKeyLabel(text, value))
        {
            // Physical keys keep the captured native font. Third-party names
            // still receive Chinese fallback when their actual name needs it.
            if (UiTextRoleRegistry.IsPhysicalKey(text)) NativeKeyFontService.Restore(text);
            else ApplyTmpHookFallback(text, value);
            MarkTmpSetTextPostfixSkip(text, value);
            return true;
        }

        if (!InputUtilsKeybindLocalizationService.TryLocalizeTextWrite(text, ref value)) return false;
        ApplyTmpHookFallback(text, value);
        MarkTmpSetTextPostfixSkipForTranslatedOutput(text, value);
        return true;
    }
}
