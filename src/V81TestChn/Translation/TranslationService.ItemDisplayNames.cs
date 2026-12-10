using System;
using System.Collections.Generic;

namespace V81TestChn;

internal static partial class TranslationService
{
    // V81 prefab pairs: Item.itemName -> ScanNodeProperties.headerText.
    // Keep the identity and command keys intact; resolve the wording at display time.
    private static readonly Dictionary<string, string> ItemScanHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ammo"] = "Shotgun shell",
        ["Bell"] = "Brass bell",
        ["Brush"] = "Hair brush",
        ["clipboard"] = "Training manual",
        ["Cookie pan"] = "Cookie mold pan",
        ["Gift"] = "Gift box",
        ["Metal sheet"] = "Tattered metal sheet",
        ["Mug"] = "Coffee mug",
        ["Ring"] = "Wedding ring",
        ["Shotgun"] = "Double-barrel"
    };

    internal static bool TryTranslateScannerText(string source, out string translated)
    {
        return TryTranslateKnownDynamicTextTargeted(DynamicTextDomain.HudScanner, source, out translated) ||
               TryTranslateContextualExact("hud.scanner", source, out translated);
    }

    private static bool TryGetItemScanName(string item, out string name)
    {
        name = item;
        if (!ItemScanHeaders.TryGetValue(item, out var header)) return false;
        if (!TryTranslateScannerText(header, out name)) name = header;
        return true;
    }

    private static string GetHudItemName(string item) =>
        TryGetItemScanName(item, out var name) ? name : BuildTerminalLocalizedItemName(item);
}
