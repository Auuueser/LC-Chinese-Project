using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;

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
        headerText = string.Equals(headerText?.Trim(), "Tip", StringComparison.OrdinalIgnoreCase)
            ? TraditionalChineseOutputAdapter.ConvertForActiveLocale("提示")
            : TranslateDisplayTipText(headerText ?? string.Empty);
        bodyText = TranslateDisplayTipText(bodyText);
    }

    private static string TranslateDisplayTipText(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return source ?? string.Empty;
        if (source.Trim().Equals("Cannot store!", StringComparison.OrdinalIgnoreCase))
            return TraditionalChineseOutputAdapter.ConvertForActiveLocale("无法存入仓库！");
        if (source.Trim().Equals("This furniture contains scrap.", StringComparison.OrdinalIgnoreCase))
            return TraditionalChineseOutputAdapter.ConvertForActiveLocale("这件家具中存放着废料。");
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
        if (TryTranslateHeldItemContextualControlTip(changeTo, out var contextualTip))
        {
            changeTo = contextualTip;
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
                : TryTranslateHeldItemContextualControlTip(source, out var contextualTip)
                    ? contextualTip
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
               trimmed.StartsWith("检查", StringComparison.Ordinal) ||
               trimmed.StartsWith("檢視", StringComparison.Ordinal) ||
               trimmed.StartsWith("檢查", StringComparison.Ordinal);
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
        if (TryApplyCompanyDeskBellCursorTip(player))
        {
            FontFallbackAuditService.RecordCursorTip(player, reason);
            return;
        }

        TargetedUiTranslator.TranslatePlayerCursorTip(player, reason);
        FontFallbackAuditService.RecordCursorTip(player, reason);
    }

    internal static bool TryTranslateHeldItemContextualControlTip(string? source, out string translated)
    {
        translated = source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var trimmed = source.Trim();
        if (!trimmed.StartsWith("Ring bell", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (TranslationService.TryTranslateContextualExact("item.bell", trimmed, out translated))
        {
            return true;
        }

        var bellAction = TranslationService.TryTranslateContextualExact("item.bell", "Ring bell", out var contextualAction)
            ? contextualAction
            : TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u6447\u94c3");
        if (trimmed.Length == "Ring bell".Length)
        {
            translated = bellAction;
            return true;
        }

        var rest = trimmed["Ring bell".Length..].TrimStart();
        if (rest.Length == 0 || (rest[0] != ':' && rest[0] != '\uff1a'))
        {
            return false;
        }

        var payload = rest[1..].Trim();
        if (payload.Length == 0)
        {
            return false;
        }

        translated = bellAction + "\uff1a" + payload;
        return true;
    }

    internal static bool TryTranslateCompanyDeskBellTip(string? source, out string translated)
    {
        translated = source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var trimmed = source.Trim();
        const string englishAction = "Ring bell";
        const string genericBellAction = "\u6447\u94c3";
        const string traditionalBellAction = "\u6416\u9234";
        int prefixLength;
        if (trimmed.StartsWith(englishAction, StringComparison.OrdinalIgnoreCase))
        {
            prefixLength = englishAction.Length;
        }
        else if (trimmed.StartsWith(genericBellAction, StringComparison.Ordinal))
        {
            prefixLength = genericBellAction.Length;
        }
        else if (trimmed.StartsWith(traditionalBellAction, StringComparison.Ordinal))
        {
            prefixLength = traditionalBellAction.Length;
        }
        else
        {
            return false;
        }

        var deskAction = TranslationService.TryTranslateContextualExact("company.desk", englishAction, out var contextualAction)
            ? contextualAction
            : TraditionalChineseOutputAdapter.ConvertForActiveLocale("\u6309\u94c3");
        if (trimmed.Length == prefixLength)
        {
            translated = deskAction;
            return true;
        }

        var rest = trimmed[prefixLength..].TrimStart();
        if (rest.Length == 0 || (rest[0] != ':' && rest[0] != '\uff1a'))
        {
            return false;
        }

        var payload = rest[1..].Trim();
        translated = payload.Length == 0 ? deskAction + "\uff1a" : deskAction + "\uff1a" + payload;
        return true;
    }

    internal static bool MayBeCompanyDeskBellTip(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return false;
        }

        var span = source.AsSpan().TrimStart();
        return span.StartsWith("Ring bell".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
               span.StartsWith("\u6447\u94c3".AsSpan(), StringComparison.Ordinal) ||
               span.StartsWith("\u6416\u9234".AsSpan(), StringComparison.Ordinal);
    }

    private static bool TryApplyCompanyDeskBellCursorTip(PlayerControllerB? player)
    {
        var trigger = player?.hoveringOverTrigger;
        if (trigger == null)
        {
            return false;
        }

        var cursorTip = player?.cursorTip;
        if (!MayBeCompanyDeskBellTip(cursorTip?.text) &&
            !MayBeCompanyDeskBellTip(trigger.hoverTip) &&
            !MayBeCompanyDeskBellTip(trigger.disabledHoverTip))
        {
            return false;
        }

        if (!IsCompanyDeskBellTrigger(trigger))
        {
            return false;
        }

        if (TryTranslateCompanyDeskBellTip(trigger.hoverTip, out var localizedHoverTip))
        {
            trigger.hoverTip = localizedHoverTip;
        }

        if (TryTranslateCompanyDeskBellTip(trigger.disabledHoverTip, out var localizedDisabledTip))
        {
            trigger.disabledHoverTip = localizedDisabledTip;
        }

        if (cursorTip == null || string.IsNullOrWhiteSpace(cursorTip.text))
        {
            return false;
        }

        if (TryTranslateCompanyDeskBellTip(cursorTip.text, out var translated))
        {
            if (!string.Equals(cursorTip.text, translated, StringComparison.Ordinal))
            {
                cursorTip.text = translated;
                Plugin.ReportTranslationHit();
            }

            FontFallbackService.ApplyFallback(cursorTip, translated);
            return true;
        }

        return false;
    }

    private static bool IsCompanyDeskBellTrigger(InteractTrigger? trigger)
    {
        if (trigger == null)
        {
            return false;
        }

        if (trigger.GetComponentInParent<DepositItemsDesk>() != null)
        {
            return true;
        }

        var current = trigger.transform;
        for (var depth = 0; depth < 4 && current != null; depth++, current = current.parent)
        {
            var name = current.name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            if (name.IndexOf("BellDinger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("DepositItemsDesk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Desk", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    public static void ApplyVehicleStaticTexts(VehicleController? vehicle, string reason)
    {
        TargetedUiTranslator.TranslateVehicleStaticTexts(vehicle, reason);
    }
}
