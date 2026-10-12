using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

namespace V81TestChn;

// Adapters register displayed keys and identities before the first text write.
// Protection follows the component's purpose, never the word or a mod name.
internal static class UiTextRoleRegistry
{
    private sealed class Marker { internal bool PhysicalKey; }
    private static ConditionalWeakTable<Component, Marker> Protected = new();

    internal static void Preserve(Component? text)
    {
        if (text == null) return;
        if (IsPhysicalKey(text)) NativeKeyFontService.Release(text as TMP_Text);
        Protected.GetValue(text, CreateMarker).PhysicalKey = false;
    }

    private static Marker CreateMarker(Component _) => new();

    internal static void PreservePhysicalKey(Component? text)
    {
        if (text != null) Protected.GetValue(text, CreateMarker).PhysicalKey = true;
    }

    internal static bool IsPhysicalKey(Component? text)
        => text != null && Protected.TryGetValue(text, out var marker) && marker.PhysicalKey;

    internal static bool IsProtected(Component? text)
        => text != null && Protected.TryGetValue(text, out _);

    internal static void Release(Component? text)
    {
        if (text == null) return;
        if (IsPhysicalKey(text)) NativeKeyFontService.Release(text as TMP_Text);
        Protected.Remove(text);
    }

    internal static void Clear() => Protected = new();
}
