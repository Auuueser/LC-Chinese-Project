using System;
using System.Text;
using TMPro;

namespace V81TestChn;

internal static partial class TextPatches
{
    private static void StunGrenadeItemSetControlTipForGrenadePrefix(StunGrenadeItem __instance,
        out GrabbableObject? __state)
    {
        __state = HudInteractionLocalizationService.BeginControlTipScope(__instance);
    }

    private static void ItemControlTipsFinalizer(GrabbableObject? __state)
    {
        HudInteractionLocalizationService.EndControlTipScope(__state);
    }

    private static bool TryHandleGrenadeControlTipWrite(TMP_Text text, ref string value)
    {
        var source = value;
        if (!HudInteractionLocalizationService.TryTranslateGrenadeTextWrite(text, ref value)) return false;
        ApplyTmpHookFallback(text, value);
        // This result depends on the held instance and pin state. Do not put it
        // in the source-only translation cache, including on delayed HUD writes.
        MarkTmpSetTextPostfixSkip(text, value);
        if (!string.Equals(source, value, StringComparison.Ordinal)) Plugin.ReportTranslationHit();
        return true;
    }

    private static bool TryHandleGrenadeControlTipWrite(TMP_Text text, ref StringBuilder value)
    {
        if (value == null || value.Length == 0 || value.Length > 160 ||
            !HudInteractionLocalizationService.IsLocalGrenadeControlTipText(text)) return false;
        var source = value.ToString();
        var translated = source;
        if (!TryHandleGrenadeControlTipWrite(text, ref translated)) return false;
        if (!string.Equals(source, translated, StringComparison.Ordinal)) value = new StringBuilder(translated);
        return true;
    }
}
