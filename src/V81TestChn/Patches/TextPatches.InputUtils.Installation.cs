using System;
using System.Linq;
using HarmonyLib;

namespace V81TestChn;

internal static partial class TextPatches
{
    internal static void RefreshInputUtilsCompatibility(Harmony harmony)
    {
        InputUtilsKeybindLocalizationService.ResetOptionalTypeCache();
        // Optional assemblies may appear after our Awake. Retry only this adapter's
        // cached misses at Start; successful patches are retained and deduplicated.
        foreach (var key in OptionalPatchTypeCache.Where(pair => pair.Value == null &&
                     pair.Key.StartsWith("LethalCompanyInputUtils.", StringComparison.Ordinal)).Select(pair => pair.Key).ToArray())
            OptionalPatchTypeCache.Remove(key);
        var patched = 0;
        InstallInputUtilsCompatibilityPatches(harmony, ref patched);
        InputUtilsKeybindLocalizationService.InstallLocaleOverrides();
        InputUtilsKeybindLocalizationService.PrewarmOptionalPrefabs();
        Plugin.LogRuntimeLocalizationEvent($"InputUtils compatibility startup check: {patched} additional patches");
    }

    private static void InstallInputUtilsCompatibilityPatches(Harmony harmony, ref int patched)
    {
        if (FindLoadedTypeQuiet("LethalCompanyInputUtils.Components.RemapContainerController") != null)
            PatchPrefix(harmony, typeof(KepRemapPanel), "OnEnable", nameof(InputUtilsPanelBeforeEnablePrefix), ref patched, Priority.First);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.LcInputActionApi", "LoadIntoUI", nameof(InputUtilsLoadIntoUiPostfix), ref patched, Priority.Last);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.Localization.LocaleManager", "LoadLocaleData", nameof(InputUtilsLocaleDataLoadedPostfix), ref patched, Priority.Last);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.Localization.LocaleManager", "GetString", nameof(InputUtilsLocaleGetStringPostfix), ref patched, Priority.Last);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.RemapContainerController", "LoadUi", nameof(InputUtilsContainerLoadUiPrefix), ref patched, Priority.First);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.Components.RemapContainerController", "LoadUi", nameof(InputUtilsContainerLoadUiPostfix), ref patched, Priority.Last);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.Components.RemapContainerController", "OnEnable", nameof(InputUtilsContainerOnEnablePostfix), ref patched, Priority.Last);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.LocaleResolver", "OnEnable", nameof(InputUtilsLocaleResolverOnEnablePrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.LocaleResolver", "SetLabel", nameof(InputUtilsLocaleResolverSetLabelPrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.RebindButton", "SetKey", nameof(InputUtilsRebindButtonSetKeyPrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.RebindButton", "OnEnable", nameof(InputUtilsRebindButtonOnEnablePrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.RebindItem", "SetBind", nameof(InputUtilsRebindItemSetBindPrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.Section.SectionHeader", "SetText", nameof(InputUtilsSectionSetTextPrefix), ref patched, Priority.First);
        PatchOptionalPrefix(harmony, "LethalCompanyInputUtils.Components.Section.SectionEntry", "SetText", nameof(InputUtilsSectionSetTextPrefix), ref patched, Priority.First);
        PatchOptionalPostfix(harmony, "LethalCompanyInputUtils.Components.PopOvers.PopOverTextContainer", "SetText", nameof(InputUtilsPopOverTextSetPostfix), ref patched, Priority.Last);
    }
}
