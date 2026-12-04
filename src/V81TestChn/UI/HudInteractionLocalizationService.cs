using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;

namespace V81TestChn;

internal static class HudInteractionLocalizationService
{
    private const string InspectControlTip = "Inspect: [Z]";
    private static GrabbableObject? _controlTipSource;

    public static GrabbableObject? BeginControlTipScope(GrabbableObject source)
    {
        var previous = _controlTipSource;
        _controlTipSource = source;
        return previous;
    }

    public static void EndControlTipScope(GrabbableObject? previous) => _controlTipSource = previous;

    private static StunGrenadeItem? GetLocalControlTipGrenade()
    {
        var player = GameNetworkManager.Instance?.localPlayerController;
        if (player == null || player.isPlayerDead) return null;
        // EquipItem runs before currentlyHeldObjectServer is changed. The scoped
        // native writer identifies the new grenade even when both share an Item.
        var grenade = (_controlTipSource ?? player.currentlyHeldObjectServer) as StunGrenadeItem;
        if (grenade == null || !grenade.IsOwner || grenade.playerHeldBy != player) return null;
        if (_controlTipSource == null && (!grenade.isHeld || grenade.isPocketed)) return null;
        return grenade;
    }

    public static bool IsLocalControlTipSource(StunGrenadeItem grenade) =>
        ReferenceEquals(GetLocalControlTipGrenade(), grenade);

    private static bool IsHudControlTip(TMP_Text text)
    {
        var tips = HUDManager.Instance?.controlTipLines;
        if (tips == null) return false;
        for (var i = 0; i < tips.Length; i++)
            if (ReferenceEquals(text, tips[i])) return true;
        return false;
    }

    public static bool IsLocalGrenadeControlTipText(TMP_Text text) =>
        IsHudControlTip(text) && GetLocalControlTipGrenade() != null;

    public static bool IsHomemadeFlashbang(StunGrenadeItem? grenade)
    {
        var itemName = grenade?.itemProperties?.name;
        return !string.IsNullOrEmpty(itemName) &&
               itemName.StartsWith("DiyFlashbang", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryTranslateGrenadeTextWrite(TMP_Text text, ref string value)
    {
        if (!GrenadeControlTipPolicy.MayBeGrenadeControlTip(value) || !IsHudControlTip(text)) return false;
        var grenade = GetLocalControlTipGrenade();
        if (grenade == null || !GrenadeControlTipPolicy.TryTranslate(value,
                grenade.pinPulled || grenade.dontRequirePullingPin, IsHomemadeFlashbang(grenade), out var translated)) return false;
        value = translated;
        return true;
    }

    private static readonly HashSet<string> VanillaInspectableItemsMissingControlTip = new(StringComparer.OrdinalIgnoreCase)
    {
        "BabyKiwiEgg",
        "MagnifyingGlass",
        "Mug",
        "Toothpaste",
        "TZPInhalant",
        "WalkieTalkie"
    };

    public static void ApplyDisplayTip(ref string headerText, ref string bodyText)
    {
        headerText = string.Equals(headerText?.Trim(), "Tip", StringComparison.OrdinalIgnoreCase) ? "提示" : TranslateDisplayTipText(headerText ?? string.Empty);
        bodyText = TranslateDisplayTipText(bodyText);
    }

    private static string TranslateDisplayTipText(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return source ?? string.Empty;
        if (source.Trim().Equals("Cannot store!", StringComparison.OrdinalIgnoreCase)) return "无法存入仓库！";
        if (source.Trim().Equals("This furniture contains scrap.", StringComparison.OrdinalIgnoreCase)) return "这件家具中存放着废料。";
        if (ExternalEnglishCompatibilityService.TryTranslateDisplayTipText(source, out var externalTranslated))
        {
            return externalTranslated;
        }

        if (ExternalEnglishCompatibilityService.MightContainDisplayTipCompatibilityText(source))
        {
            return source;
        }

        return TargetedUiTranslator.TranslateDynamic(source);
    }

    public static void ApplyDisplayStatusEffect(ref string statusEffect)
    {
        statusEffect = TargetedUiTranslator.TranslateDynamic(statusEffect);
    }

    public static void ApplyControlTipPrefix(ref string changeTo)
    {
        var grenade = GetLocalControlTipGrenade();
        if (grenade != null && GrenadeControlTipPolicy.TryTranslate(changeTo,
                grenade.pinPulled || grenade.dontRequirePullingPin, IsHomemadeFlashbang(grenade), out var translated))
        {
            changeTo = translated;
            return;
        }
        changeTo = TargetedUiTranslator.TranslateDynamicTargeted(changeTo, DynamicTextDomain.HudControlTip);
    }

    public static void ApplyControlTipPostfix(HUDManager? hud, string reason)
    {
        TargetedUiTranslator.TranslateHudControlTips(hud, reason);
        FontFallbackAuditService.RecordControlTips(hud, reason);
    }

    public static void ApplyControlTipMultiplePrefix(ref string[] allLines, Item itemProperties)
    {
        TargetedUiTranslator.TranslateItem(itemProperties);
        if (allLines == null)
        {
            return;
        }

        var grenade = GetLocalControlTipGrenade();
        if (grenade != null && !ReferenceEquals(grenade.itemProperties, itemProperties)) grenade = null;
        for (var i = 0; i < allLines.Length; i++)
        {
            var source = allLines[i];
            var translated = grenade != null && GrenadeControlTipPolicy.TryTranslate(source,
                    grenade.pinPulled || grenade.dontRequirePullingPin, IsHomemadeFlashbang(grenade), out var stateText)
                ? stateText
                : TargetedUiTranslator.TranslateDynamicTargeted(source, DynamicTextDomain.HudControlTip);
            if (string.Equals(source, translated, StringComparison.Ordinal)) continue;
            // Instance state must never be stored in the shared Item.toolTips.
            if (ReferenceEquals(allLines, itemProperties?.toolTips)) allLines = (string[])allLines.Clone();
            allLines[i] = translated;
        }
    }

    public static void ApplyGrabbableItem(GrabbableObject? grabbable)
    {
        if (grabbable == null)
        {
            return;
        }

        EnsureVanillaInspectControlTip(grabbable.itemProperties);
        TargetedUiTranslator.TranslateItem(grabbable.itemProperties);
    }

    private static void EnsureVanillaInspectControlTip(Item? item)
    {
        if (item == null ||
            !item.canBeInspected ||
            !VanillaInspectableItemsMissingControlTip.Contains(item.name))
        {
            return;
        }

        var toolTips = item.toolTips ?? Array.Empty<string>();
        for (var i = 0; i < toolTips.Length; i++)
        {
            if (IsInspectControlTip(toolTips[i]))
            {
                return;
            }
        }

        // Capture the pristine array before adding the missing vanilla HUD prompt.
        OriginalResourceStateService.CaptureItem(item);

        var expanded = new string[toolTips.Length + 1];
        Array.Copy(toolTips, expanded, toolTips.Length);
        expanded[expanded.Length - 1] = InspectControlTip;
        item.toolTips = expanded;
    }

    private static bool IsInspectControlTip(string? controlTip)
    {
        if (string.IsNullOrWhiteSpace(controlTip))
        {
            return false;
        }

        var trimmed = controlTip.TrimStart();
        return trimmed.StartsWith("Inspect", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("查看", StringComparison.Ordinal) ||
               trimmed.StartsWith("检查", StringComparison.Ordinal);
    }

    public static void ApplyGrabbableControlTips(GrabbableObject? grabbable, string reason)
    {
        if (grabbable is StunGrenadeItem stunGrenade)
        {
            TargetedUiTranslator.TranslateStunGrenadeControlTip(stunGrenade, $"{reason}.StunGrenadeItem");
            return;
        }

        TargetedUiTranslator.TranslateHudControlTips(HUDManager.Instance, reason);
    }

    public static void ApplyStunGrenadeControlTip(StunGrenadeItem? grenade, string reason)
    {
        TargetedUiTranslator.TranslateStunGrenadeControlTip(grenade, reason);
    }

    public static void ApplyPlayerCursorTip(PlayerControllerB? player, string reason)
    {
        TargetedUiTranslator.TranslatePlayerCursorTip(player, reason);
        FontFallbackAuditService.RecordCursorTip(player, reason);
    }

    public static void ApplyVehicleStaticTexts(VehicleController? vehicle, string reason)
    {
        TargetedUiTranslator.TranslateVehicleStaticTexts(vehicle, reason);
    }
}
