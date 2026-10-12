namespace V81TestChn;

internal static partial class TextPatches
{
    private static void InputUtilsPanelBeforeEnablePrefix(KepRemapPanel __instance)
        => InputUtilsKeybindLocalizationService.PreparePanelBeforeEnable(__instance);

    private static void InputUtilsLoadIntoUiPostfix(KepRemapPanel __0)
    {
        InputUtilsKeybindLocalizationService.Apply(__0, "InputUtils.LcInputActionApi.LoadIntoUI");
    }

    private static void InputUtilsLocaleDataLoadedPostfix()
    {
        InputUtilsKeybindLocalizationService.InstallLocaleOverrides(force: true);
    }

    private static void InputUtilsContainerLoadUiPrefix(object __instance)
        // Startup prepares the serialized template before its first Instantiate.
        // This once-per-container fallback also covers an unusually early UI.
        => InputUtilsKeybindLocalizationService.PrepareContainer(__instance as UnityEngine.Component);

    private static void InputUtilsContainerOnEnablePostfix(object __instance)
    {
        InputUtilsKeybindLocalizationService.LocalizeEnabledCaption(__instance as UnityEngine.Component);
        InputUtilsKeybindLocalizationService.ObserveDrawingAfterEnable(__instance as UnityEngine.Component);
    }

    private static void InputUtilsContainerLoadUiPostfix(object __instance)
        => InputUtilsKeybindLocalizationService.InspectFirstRenderedKeys(__instance as UnityEngine.Component);

    private static void InputUtilsLocaleResolverOnEnablePrefix(object __instance)
        => InputUtilsKeybindLocalizationService.PrepareResolverForDisplay(__instance);

    private static void InputUtilsLocaleResolverSetLabelPrefix(object __instance)
        => InputUtilsKeybindLocalizationService.PrepareResolverForDisplay(__instance);

    private static void InputUtilsLocaleGetStringPostfix(string __0, ref string __result)
        => InputUtilsKeybindLocalizationService.LocalizeToken(__0, ref __result);

    private static void InputUtilsRebindButtonSetKeyPrefix(object __instance)
        => InputUtilsKeybindLocalizationService.PreserveBindingLabel(__instance);

    private static void InputUtilsRebindButtonOnEnablePrefix(object __instance)
        => InputUtilsKeybindLocalizationService.PreserveBindingLabel(__instance);

    private static void InputUtilsRebindItemSetBindPrefix(object __instance, ref string __0, bool __3)
        => InputUtilsKeybindLocalizationService.PrepareActionLabel(__instance, ref __0, __3);

    private static void InputUtilsSectionSetTextPrefix(object __instance, ref string __0)
        => InputUtilsKeybindLocalizationService.PrepareSectionLabel(__instance, ref __0);

    private static void InputUtilsPopOverTextSetPostfix(object __instance)
    {
        InputUtilsKeybindLocalizationService.ApplyPopOverFallback(__instance);
    }
}
